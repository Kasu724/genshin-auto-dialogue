#include "run.hpp"
#include "settings.hpp"

#include <shellapi.h>

namespace dialogue {
namespace {

constexpr wchar_t AppName[] = L"Genshin Auto Dialogue";
constexpr wchar_t WindowClass[] = L"GenshinDialogue.TrayWindow";
#ifdef GENSHIN_DIALOGUE_TEST_TARGET
constexpr wchar_t InstanceName[] = L"Local\\GenshinDialogue.Tray.NativeTest";
#else
constexpr wchar_t InstanceName[] = L"Local\\GenshinDialogue.Tray";
#endif

constexpr UINT TrayMessage = WM_APP + 1;
constexpr UINT TrayIconId = 1;
constexpr UINT_PTR RunTimerId = 1;
constexpr int FirstShortcutId = 1;
constexpr int SecondShortcutId = 2;
constexpr UINT OpenSettingsCommand = 1;
constexpr UINT ToggleRunCommand = 2;
constexpr UINT QuitCommand = 3;

UINT ShortcutModifiers(UINT shortcut) {
    UINT modifiers = 0;
    if (shortcut & ShortcutShift) modifiers |= MOD_SHIFT;
    if (shortcut & ShortcutControl) modifiers |= MOD_CONTROL;
    if (shortcut & ShortcutAlt) modifiers |= MOD_ALT;
    return modifiers;
}

std::wstring Win32Error(std::wstring_view action, DWORD error) {
    std::wstring message(action);
    message += L" (Win32 ";
    message += std::to_wstring(error);
    message += L").";
    return message;
}

class TrayApp final : private SettingsActions {
public:
    explicit TrayApp(HINSTANCE instance)
        : instance_(instance), preferences_(LoadPreferences()), settings_(instance, preferences_, *this) {}

    bool Initialize() {
        taskbar_created_ = RegisterWindowMessageW(L"TaskbarCreated");
        WNDCLASSW window_class{};
        window_class.lpfnWndProc = WindowProc;
        window_class.hInstance = instance_;
        window_class.lpszClassName = WindowClass;
        if (!RegisterClassW(&window_class) ||
            !CreateWindowExW(WS_EX_TOOLWINDOW, WindowClass, AppName, WS_POPUP,
                0, 0, 0, 0, nullptr, nullptr, instance_, this)) {
            ShowStartupError(Win32Error(L"Could not create the tray window", GetLastError()));
            return false;
        }

        AddTrayIcon();
        if (RegisterShortcut(FirstShortcutId, preferences_.shortcut)) {
            shortcut_id_ = FirstShortcutId;
        } else {
            shortcut_issue_ = Win32Error(L"Shortcut unavailable", GetLastError());
        }

        if (!preferences_.launch_in_tray || !icon_added_) {
            ShowSettings();
        }
        return true;
    }

    int RunMessageLoop() {
        MSG message{};
        for (;;) {
            const BOOL result = GetMessageW(&message, nullptr, 0, 0);
            if (result <= 0) {
                if (result < 0 && hwnd_) DestroyWindow(hwnd_);
                return result < 0 ? 1 : static_cast<int>(message.wParam);
            }
            if (settings_.HandleShortcutMessage(message) ||
                (settings_.handle() && IsDialogMessageW(settings_.handle(), &message))) {
                continue;
            }
            TranslateMessage(&message);
            DispatchMessageW(&message);
        }
    }

    static void ShowStartupError(const std::wstring& message) {
        MessageBoxW(nullptr, message.c_str(), AppName, MB_OK | MB_ICONERROR);
    }

private:
    static LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wp, LPARAM lp) {
        if (message == WM_NCCREATE) {
            const auto* creation = reinterpret_cast<const CREATESTRUCTW*>(lp);
            auto* app = static_cast<TrayApp*>(creation->lpCreateParams);
            app->hwnd_ = window;
            SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(app));
        }
        auto* app = reinterpret_cast<TrayApp*>(GetWindowLongPtrW(window, GWLP_USERDATA));
        return app ? app->OnMessage(window, message, wp, lp) : DefWindowProcW(window, message, wp, lp);
    }

    LRESULT OnMessage(HWND window, UINT message, WPARAM wp, LPARAM lp) {
        if (taskbar_created_ && message == taskbar_created_) {
            AddTrayIcon();
            return 0;
        }

        switch (message) {
        case WM_HOTKEY:
            if (shortcut_id_ && wp == static_cast<WPARAM>(shortcut_id_) &&
                LOWORD(lp) == ShortcutModifiers(preferences_.shortcut) &&
                HIWORD(lp) == LOWORD(preferences_.shortcut) && !settings_.CapturingShortcut()) {
                ToggleRun();
            }
            return 0;
        case WM_TIMER:
            if (wp == RunTimerId && run_.running()) {
                KillTimer(hwnd_, RunTimerId);
                run_.Tick();
                ScheduleTap();
                if (!run_.running()) RefreshRun();
            }
            return 0;
        case TrayMessage:
            HandleTrayAction(wp, lp);
            return 0;
        case WM_CLOSE:
            DestroyWindow(window);
            return 0;
        case WM_ENDSESSION:
            if (wp) DestroyWindow(window);
            return 0;
        case WM_DESTROY:
            KillTimer(hwnd_, RunTimerId);
            run_.Stop();
            if (shortcut_id_) UnregisterHotKey(hwnd_, shortcut_id_);
            if (icon_added_) {
                auto icon = TrayIconData();
                Shell_NotifyIconW(NIM_DELETE, &icon);
            }
            PostQuitMessage(0);
            return 0;
        case WM_NCDESTROY:
            hwnd_ = nullptr;
            SetWindowLongPtrW(window, GWLP_USERDATA, 0);
            break;
        }
        return DefWindowProcW(window, message, wp, lp);
    }

    void ToggleRun() override {
        KillTimer(hwnd_, RunTimerId);
        if (run_.running()) {
            run_.Stop();
        } else {
            const auto stop_after = preferences_.auto_stop_enabled
                ? std::optional{preferences_.auto_stop_seconds} : std::nullopt;
            run_.Start(preferences_.interval_ms, preferences_.variation_percent, stop_after);
            ScheduleTap();
        }
        RefreshRun();
    }

    void ScheduleTap() {
        if (run_.running() && !SetTimer(hwnd_, RunTimerId, run_.NextDelay(), nullptr)) {
            run_.Stop(Win32Error(L"Could not schedule taps", GetLastError()));
        }
    }

    bool RegisterShortcut(int id, UINT shortcut) const {
        return RegisterHotKey(hwnd_, id, ShortcutModifiers(shortcut) | MOD_NOREPEAT, LOWORD(shortcut)) != FALSE;
    }

    bool ChangeShortcut(UINT shortcut, std::wstring& error) override {
        if (!IsSupportedShortcut(shortcut)) {
            error = L"This shortcut is unavailable.";
            return false;
        }
        if (shortcut_id_ && shortcut == preferences_.shortcut) return true;

        const int next_id = shortcut_id_ == FirstShortcutId ? SecondShortcutId : FirstShortcutId;
        if (!RegisterShortcut(next_id, shortcut)) {
            error = Win32Error(L"Could not register the shortcut", GetLastError());
            return false;
        }
        if (!SavePreference(L"Shortcut", shortcut)) {
            UnregisterHotKey(hwnd_, next_id);
            error = L"Windows could not save the shortcut.";
            return false;
        }

        if (shortcut_id_) UnregisterHotKey(hwnd_, shortcut_id_);
        shortcut_id_ = next_id;
        preferences_.shortcut = shortcut;
        shortcut_issue_.clear();
        settings_.UpdateShortcut(shortcut_issue_);
        return true;
    }

    void Quit() override { PostMessageW(hwnd_, WM_CLOSE, 0, 0); }

    void ShowSettings() {
        settings_.UpdateRun(run_.running(), run_.status());
        settings_.UpdateShortcut(shortcut_issue_);
        settings_.Show();
    }

    NOTIFYICONDATAW TrayIconData() const {
        NOTIFYICONDATAW icon{};
        icon.cbSize = sizeof(icon);
        icon.hWnd = hwnd_;
        icon.uID = TrayIconId;
        return icon;
    }

    void SetTooltip(NOTIFYICONDATAW& icon) const {
        std::wstring tooltip = AppName;
        tooltip += L": ";
        tooltip += run_.status();
        wcsncpy_s(icon.szTip, tooltip.c_str(), _TRUNCATE);
    }

    void AddTrayIcon() {
        auto icon = TrayIconData();
        icon.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
        icon.uCallbackMessage = TrayMessage;
        icon.hIcon = LoadIconW(nullptr, IDI_APPLICATION);
        SetTooltip(icon);
        icon_added_ = Shell_NotifyIconW(NIM_ADD, &icon) != FALSE;
        icon.uVersion = NOTIFYICON_VERSION_4;
        icon_version4_ = icon_added_ && Shell_NotifyIconW(NIM_SETVERSION, &icon);
    }

    void RefreshRun() {
        settings_.UpdateRun(run_.running(), run_.status());
        if (icon_added_) {
            auto icon = TrayIconData();
            icon.uFlags = NIF_TIP | NIF_SHOWTIP;
            SetTooltip(icon);
            Shell_NotifyIconW(NIM_MODIFY, &icon);
        }
    }

    void HandleTrayAction(WPARAM wp, LPARAM lp) {
        const UINT action = LOWORD(lp);
        if (action == WM_CONTEXTMENU || (!icon_version4_ && action == WM_RBUTTONUP)) {
            POINT point{};
            if (icon_version4_) {
                point = {static_cast<short>(LOWORD(wp)), static_cast<short>(HIWORD(wp))};
            } else {
                GetCursorPos(&point);
            }
            ShowTrayMenu(point);
        } else if (action == WM_LBUTTONDBLCLK || action == NIN_KEYSELECT) {
            ShowSettings();
        }
    }

    void ShowTrayMenu(POINT point) {
        HMENU menu = CreatePopupMenu();
        if (!menu) return;

        const std::wstring shortcut = shortcut_issue_.empty()
            ? L"Shortcut: " + ShortcutText(preferences_.shortcut) : shortcut_issue_;
        AppendMenuW(menu, MF_STRING | MF_GRAYED, 0, run_.status().c_str());
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING, OpenSettingsCommand, L"&Open Settings");
        AppendMenuW(menu, MF_STRING, ToggleRunCommand, run_.running() ? L"S&top" : L"&Start");
        AppendMenuW(menu, MF_STRING | MF_GRAYED, 0, shortcut.c_str());
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING, QuitCommand, L"&Quit");

        // Windows requires the menu owner to be foreground for tray menu dismissal.
        SetForegroundWindow(hwnd_);
        const UINT command = static_cast<UINT>(TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_NONOTIFY,
            point.x, point.y, 0, hwnd_, nullptr));
        PostMessageW(hwnd_, WM_NULL, 0, 0);
        DestroyMenu(menu);
        switch (command) {
        case OpenSettingsCommand: ShowSettings(); break;
        case ToggleRunCommand: ToggleRun(); break;
        case QuitCommand: Quit(); break;
        }
    }

    HINSTANCE instance_;
    Preferences preferences_;
    SettingsWindow settings_;
    DialogueRun run_;
    HWND hwnd_ = nullptr;
    UINT taskbar_created_ = 0;
    int shortcut_id_ = 0;
    std::wstring shortcut_issue_;
    bool icon_added_ = false;
    bool icon_version4_ = false;
};

} // namespace
} // namespace dialogue

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int) {
    SetLastError(ERROR_SUCCESS);
    HANDLE singleton = CreateMutexExW(nullptr, dialogue::InstanceName, 0, SYNCHRONIZE);
    const DWORD error = GetLastError();
    if (!singleton) {
        if (error != ERROR_ACCESS_DENIED) {
            dialogue::TrayApp::ShowStartupError(dialogue::Win32Error(L"Could not check for an existing instance", error));
        }
        return 1;
    }
    if (error == ERROR_ALREADY_EXISTS) {
        CloseHandle(singleton);
        return 0;
    }

    int result = 1;
    {
        dialogue::TrayApp app(instance);
        if (app.Initialize()) result = app.RunMessageLoop();
    }
    CloseHandle(singleton);
    return result;
}

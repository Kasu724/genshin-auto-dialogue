#include "settings.hpp"

#include "resources.h"

#include <windowsx.h>

#include <algorithm>
#include <array>
#include <cerrno>
#include <cstdlib>
#include <iterator>
#include <limits>
#include <optional>
#include <string>

namespace dialogue {
namespace {
// WinForms Keys bit flags: Shift=0x10000, Control=0x20000, Alt=0x40000.
constexpr UINT kModifiers = ShortcutControl | ShortcutShift | ShortcutAlt;
constexpr UINT kMaximumInterval = 119999;
constexpr UINT kMaximumVariation = 100;
constexpr UINT FitRunStatusMessage = WM_APP;
constexpr wchar_t kAutoStopEnabled[] = L"AutoStopEnabled";
constexpr wchar_t kAutoStopSeconds[] = L"AutoStopSeconds";
constexpr wchar_t kIntervalMilliseconds[] = L"IntervalMilliseconds";
constexpr wchar_t kVariationPercent[] = L"VariationPercent";

const wchar_t* RegistryPath() {
#ifdef GENSHIN_DIALOGUE_TEST_TARGET
    return L"Software\\GenshinDialogueTrayNativeTest";
#else
    return L"Software\\GenshinDialogueTray";
#endif
}

bool ReadDword(const wchar_t* name, DWORD& value) {
    DWORD size = sizeof(value);
    return RegGetValueW(HKEY_CURRENT_USER, RegistryPath(), name,
                        RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS;
}

bool IsVirtualKeyDefined(UINT key) {
    if (key < VK_BACK || key > 0xFE) return false;
    switch (key) {
    case 0x07: case 0x0A: case 0x0B: case 0x0E: case 0x0F:
    case 0x3A: case 0x3B: case 0x3C: case 0x3D: case 0x3E: case 0x3F: case 0x40:
    case 0x5E: case 0x5F: case 0x88: case 0x89: case 0x8A: case 0x8B:
    case 0x8C: case 0x8D: case 0x8E: case 0x8F:
    case 0x97: case 0x98: case 0x99: case 0x9A: case 0x9B: case 0x9C:
    case 0x9D: case 0x9E: case 0x9F: case 0xB8: case 0xB9:
    case 0xC1: case 0xC2: case 0xC3: case 0xC4: case 0xC5: case 0xC6:
    case 0xC7: case 0xC8: case 0xC9: case 0xCA: case 0xCB: case 0xCC:
    case 0xCD: case 0xCE: case 0xCF: case 0xD0: case 0xD1: case 0xD2:
    case 0xD3: case 0xD4: case 0xD5: case 0xD6: case 0xD7: case 0xD8:
    case 0xD9: case 0xDA: case 0xE0: case 0xE1: case 0xE2: case 0xE3:
    case 0xE4: case 0xE6: case 0xE7: case 0xE8: case 0xE9: case 0xEA:
    case 0xEB: case 0xEC: case 0xED: case 0xEE: case 0xEF: case 0xF0:
    case 0xF1: case 0xF2: case 0xF3: case 0xF4: case 0xF5: case 0xF6:
    case 0xF7: case 0xF8: case 0xF9: case 0xFA: case 0xFB: case 0xFC:
    case 0xFD: return false;
    default: return true;
    }
}

UINT CurrentModifiers() {
    UINT result = 0;
    if ((GetKeyState(VK_CONTROL) & 0x8000) != 0) result |= ShortcutControl;
    if ((GetKeyState(VK_SHIFT) & 0x8000) != 0) result |= ShortcutShift;
    if ((GetKeyState(VK_MENU) & 0x8000) != 0) result |= ShortcutAlt;
    return result;
}

std::wstring KeyName(UINT key) {
    LONG scan = static_cast<LONG>(MapVirtualKeyW(key, MAPVK_VK_TO_VSC)) << 16;
    if (key >= VK_NUMPAD0 && key <= VK_DIVIDE) scan |= 1L << 24;
    std::array<wchar_t, 80> name{};
    int length = GetKeyNameTextW(scan, name.data(), static_cast<int>(name.size()));
    if (length > 0) return std::wstring(name.data(), static_cast<size_t>(length));
    return L"Key " + std::to_wstring(key);
}

void SetCheck(HWND window, int control, bool checked) {
    CheckDlgButton(window, control, checked ? BST_CHECKED : BST_UNCHECKED);
}

std::optional<UINT> ReadNumberInRange(HWND edit, UINT minimum, UINT maximum) {
    wchar_t text[32]{};
    const auto capacity = static_cast<int>(std::size(text));
    if (GetWindowTextLengthW(edit) >= capacity || !GetWindowTextW(edit, text, capacity) ||
        text[0] < L'0' || text[0] > L'9') return std::nullopt;

    wchar_t* end = nullptr;
    errno = 0;
    const unsigned long value = std::wcstoul(text, &end, 10);
    if (errno == ERANGE || *end != L'\0' || value < minimum || value > maximum) return std::nullopt;
    return static_cast<UINT>(value);
}
} // namespace

Preferences LoadPreferences() {
    Preferences result;
    DWORD value = 0;
    if (ReadDword(L"LaunchInTray", value)) result.launch_in_tray = value == 1;
    if (ReadDword(L"CloseToTray", value)) result.close_to_tray = value != 0;
    if (ReadDword(kAutoStopEnabled, value)) result.auto_stop_enabled = value != 0;
    if (ReadDword(L"Shortcut", value) && IsSupportedShortcut(value)) result.shortcut = value;
    if (ReadDword(kIntervalMilliseconds, value) && value >= 1 && value <= kMaximumInterval)
        result.interval_ms = value;
    if (ReadDword(kVariationPercent, value) && value <= kMaximumVariation)
        result.variation_percent = value;
    if (ReadDword(kAutoStopSeconds, value) && value != 0) result.auto_stop_seconds = value;
    return result;
}

bool SavePreference(const wchar_t* name, DWORD value) {
    if (name == nullptr) return false;
    HKEY key = nullptr;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, RegistryPath(), 0, nullptr, 0,
                        KEY_SET_VALUE, nullptr, &key, nullptr) != ERROR_SUCCESS) return false;
    const DWORD status = RegSetValueExW(key, name, 0, REG_DWORD,
                                        reinterpret_cast<const BYTE*>(&value), sizeof(value));
    RegCloseKey(key);
    return status == ERROR_SUCCESS;
}

bool IsSupportedShortcut(UINT shortcut) {
    const UINT modifiers = shortcut & 0xFFFF0000u;
    const UINT key = shortcut & 0xFFFFu;
    if ((modifiers & ~kModifiers) != 0 || !IsVirtualKeyDefined(key)
        || key == VK_F12 || key == VK_SHIFT || key == VK_CONTROL || key == VK_MENU
        || key == VK_LWIN || key == VK_RWIN || (key >= VK_LSHIFT && key <= VK_RMENU)) return false;
    return (modifiers & (ShortcutControl | ShortcutAlt)) != 0 || (key >= VK_F1 && key <= VK_F24);
}

std::wstring ShortcutText(UINT shortcut) {
    std::wstring result;
    if ((shortcut & ShortcutControl) != 0) result += L"Ctrl+";
    if ((shortcut & ShortcutAlt) != 0) result += L"Alt+";
    if ((shortcut & ShortcutShift) != 0) result += L"Shift+";
    result += KeyName(shortcut & 0xFFFFu);
    return result;
}

SettingsWindow::SettingsWindow(HINSTANCE instance, Preferences& preferences, SettingsActions& actions)
    : instance_(instance), preferences_(preferences), actions_(actions) {}

SettingsWindow::~SettingsWindow() {
    if (window_ != nullptr && IsWindow(window_)) DestroyWindow(window_);
}

void SettingsWindow::Show() {
    if (window_ == nullptr || !IsWindow(window_)) {
        window_ = CreateDialogParamW(instance_, MAKEINTRESOURCEW(IDD_SETTINGS), nullptr,
                                     DialogProc, reinterpret_cast<LPARAM>(this));
        if (window_ == nullptr) return;
        InitializeControls();
    }
    ShowWindow(window_, SW_SHOWNORMAL);
    SetForegroundWindow(window_);
    SetFocus(GetDlgItem(window_, IDC_RUN));
}

void SettingsWindow::UpdateRun(bool running, std::wstring_view status) {
    running_ = running;
    run_status_.assign(status);
    if (!window_) return;
    SetWindowTextW(GetDlgItem(window_, IDC_RUN), running ? L"Stop" : L"Start");
    SetWindowTextW(GetDlgItem(window_, IDC_INDICATOR), L"●");
    SetWindowTextW(GetDlgItem(window_, IDC_STATUS), run_status_.c_str());
    InvalidateRect(GetDlgItem(window_, IDC_INDICATOR), nullptr, TRUE);
    FitRunStatus();
}

void SettingsWindow::FitRunStatus() {
    const HWND status = GetDlgItem(window_, IDC_STATUS);
    RECT text_bounds{};
    RECT minimum{0, 0, 0, SETTINGS_STATUS_HEIGHT};
    if (!GetClientRect(status, &text_bounds) || !MapDialogRect(window_, &minimum)) return;

    const LONG width = text_bounds.right;
    const LONG current_height = text_bounds.bottom;
    const HDC dc = GetDC(status);
    if (!dc) return;
    const auto font = reinterpret_cast<HFONT>(SendMessageW(status, WM_GETFONT, 0, 0));
    const HGDIOBJ previous_font = font ? SelectObject(dc, font) : nullptr;
    const int text_height = DrawTextW(dc, run_status_.c_str(), -1, &text_bounds, DT_CALCRECT | DT_WORDBREAK);
    if (previous_font) SelectObject(dc, previous_font);
    ReleaseDC(status, dc);

    const LONG height = std::max<LONG>(minimum.bottom, text_height);
    const LONG change = height - current_height;
    if (!change) return;

    constexpr UINT position_flags = SWP_NOZORDER | SWP_NOACTIVATE;
    SetWindowPos(status, nullptr, 0, 0, width, height, position_flags | SWP_NOMOVE);

    RECT first_row{};
    GetWindowRect(GetDlgItem(window_, IDC_HOTKEY), &first_row);
    for (HWND control = GetWindow(window_, GW_CHILD); control; control = GetWindow(control, GW_HWNDNEXT)) {
        RECT bounds{};
        if (!GetWindowRect(control, &bounds) || bounds.top < first_row.top) continue;
        POINT position{bounds.left, bounds.top};
        ScreenToClient(window_, &position);
        SetWindowPos(control, nullptr, position.x, position.y + change, 0, 0, position_flags | SWP_NOSIZE);
    }

    RECT bounds{};
    GetWindowRect(window_, &bounds);
    const LONG window_height = bounds.bottom - bounds.top + change;
    LONG top = bounds.top;
    MONITORINFO monitor{};
    monitor.cbSize = sizeof(monitor);
    if (change > 0 && GetMonitorInfoW(MonitorFromWindow(window_, MONITOR_DEFAULTTONEAREST), &monitor)) {
        top = std::max(monitor.rcWork.top, std::min(top, monitor.rcWork.bottom - window_height));
    }
    SetWindowPos(window_, nullptr, bounds.left, top, bounds.right - bounds.left, window_height, position_flags);
}

void SettingsWindow::UpdateShortcut(std::wstring_view issue) {
    shortcut_issue_.assign(issue);
    if (window_ && !capturing_) SetNotice(shortcut_issue_);
}

bool SettingsWindow::CapturingShortcut() const { return capturing_; }
HWND SettingsWindow::handle() const { return window_; }

bool SettingsWindow::HandleShortcutMessage(const MSG& message) {
    if (!capturing_ || (message.message != WM_KEYDOWN && message.message != WM_SYSKEYDOWN)) return false;
    const UINT key = static_cast<UINT>(message.wParam);
    if (key == VK_ESCAPE) {
        CancelCapture();
        return true;
    }
    if (key == VK_TAB) {
        CancelCapture();
        return false;
    }
    if (key == VK_SHIFT || key == VK_CONTROL || key == VK_MENU ||
        (key >= VK_LSHIFT && key <= VK_RMENU)) return true;
    const UINT shortcut = CurrentModifiers() | (key & 0xFFFFu);
    if (!IsSupportedShortcut(shortcut)) {
        SetNotice(L"Use a function key other than F12, or hold Ctrl or Alt with a key.");
        return true;
    }

    capturing_ = false;
    std::wstring error;
    if (actions_.ChangeShortcut(shortcut, error)) {
        preferences_.shortcut = shortcut;
        shortcut_issue_.clear();
    } else {
        shortcut_issue_ = error;
    }
    RestoreShortcutDisplay();
    return true;
}

INT_PTR CALLBACK SettingsWindow::DialogProc(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    auto* self = reinterpret_cast<SettingsWindow*>(GetWindowLongPtrW(window, DWLP_USER));
    if (message == WM_INITDIALOG) {
        self = reinterpret_cast<SettingsWindow*>(lparam);
        SetWindowLongPtrW(window, DWLP_USER, reinterpret_cast<LONG_PTR>(self));
        self->window_ = window;
    }
    return self ? self->OnMessage(message, wparam, lparam) : FALSE;
}

INT_PTR SettingsWindow::OnMessage(UINT message, WPARAM wparam, LPARAM lparam) {
    switch (message) {
    case WM_INITDIALOG:
        return TRUE;
    case WM_COMMAND:
        if (initializing_) return TRUE;
        switch (LOWORD(wparam)) {
        case IDC_RUN:
            if (HIWORD(wparam) == BN_CLICKED) actions_.ToggleRun();
            return TRUE;
        case IDC_HOTKEY:
            if (HIWORD(wparam) == BN_CLICKED) capturing_ ? CancelCapture() : BeginCapture();
            return TRUE;
        case IDC_INTERVAL:
        case IDC_VARIATION:
        case IDC_AUTO_STOP_SECONDS:
            if (HIWORD(wparam) == EN_CHANGE || HIWORD(wparam) == EN_KILLFOCUS) {
                SaveNumber(LOWORD(wparam), HIWORD(wparam) == EN_KILLFOCUS);
            }
            return TRUE;
        case IDC_AUTO_STOP:
            if (HIWORD(wparam) == BN_CLICKED) {
                SaveBoolean(IDC_AUTO_STOP, kAutoStopEnabled, preferences_.auto_stop_enabled,
                            L"Windows could not save the auto-stop setting.");
                EnableWindow(GetDlgItem(window_, IDC_AUTO_STOP_SECONDS), preferences_.auto_stop_enabled);
            }
            return TRUE;
        case IDC_LAUNCH_TRAY:
            if (HIWORD(wparam) == BN_CLICKED) {
                SaveBoolean(IDC_LAUNCH_TRAY, L"LaunchInTray", preferences_.launch_in_tray,
                            L"Windows could not save the startup setting.");
            }
            return TRUE;
        case IDC_CLOSE_TRAY:
            if (HIWORD(wparam) == BN_CLICKED) {
                SaveBoolean(IDC_CLOSE_TRAY, L"CloseToTray", preferences_.close_to_tray,
                            L"Windows could not save the close setting.");
            }
            return TRUE;
        case IDC_MINIMIZE:
            if (HIWORD(wparam) == BN_CLICKED) ShowWindow(window_, SW_HIDE);
            return TRUE;
        }
        break;
    case WM_CLOSE:
        OnClose();
        return TRUE;
    case WM_SIZE:
        if (wparam == SIZE_MINIMIZED) ShowWindow(window_, SW_HIDE);
        return TRUE;
    case WM_DPICHANGED:
        // Measure again after the dialog manager has scaled the font and controls.
        PostMessageW(window_, FitRunStatusMessage, 0, 0);
        break;
    case FitRunStatusMessage:
        FitRunStatus();
        return TRUE;
    case WM_ACTIVATE:
        if (LOWORD(wparam) == WA_INACTIVE) CancelCapture();
        break;
    case WM_CTLCOLORSTATIC:
        if (GetDlgItem(window_, IDC_INDICATOR) == reinterpret_cast<HWND>(lparam)) {
            HDC dc = reinterpret_cast<HDC>(wparam);
            SetTextColor(dc,
                         running_ ? RGB(46, 139, 87) : RGB(178, 34, 34));
            SetBkMode(dc, TRANSPARENT);
            return reinterpret_cast<INT_PTR>(GetSysColorBrush(COLOR_3DFACE));
        }
        break;
    }
    return FALSE;
}

void SettingsWindow::InitializeControls() {
    initializing_ = true;
    SetDlgItemTextW(window_, IDC_INTERVAL, std::to_wstring(preferences_.interval_ms).c_str());
    SetDlgItemTextW(window_, IDC_VARIATION, std::to_wstring(preferences_.variation_percent).c_str());
    SetDlgItemTextW(window_, IDC_AUTO_STOP_SECONDS, std::to_wstring(preferences_.auto_stop_seconds).c_str());
    SetCheck(window_, IDC_AUTO_STOP, preferences_.auto_stop_enabled);
    EnableWindow(GetDlgItem(window_, IDC_AUTO_STOP_SECONDS), preferences_.auto_stop_enabled);
    SetCheck(window_, IDC_LAUNCH_TRAY, preferences_.launch_in_tray);
    SetCheck(window_, IDC_CLOSE_TRAY, preferences_.close_to_tray);
    RestoreShortcutDisplay();
    UpdateRun(running_, run_status_);
    initializing_ = false;
}

void SettingsWindow::SetNotice(std::wstring_view text) {
    if (window_) SetWindowTextW(GetDlgItem(window_, IDC_NOTICE), std::wstring(text).c_str());
}

void SettingsWindow::RestoreShortcutDisplay() {
    if (!window_) return;
    SetWindowTextW(GetDlgItem(window_, IDC_HOTKEY), ShortcutText(preferences_.shortcut).c_str());
    SetNotice(shortcut_issue_);
}

void SettingsWindow::BeginCapture() {
    capturing_ = true;
    SetWindowTextW(GetDlgItem(window_, IDC_HOTKEY), L"Press shortcut…");
    SetNotice(L"Press the new hotkey. Esc cancels.");
    SetFocus(GetDlgItem(window_, IDC_HOTKEY));
}

void SettingsWindow::CancelCapture() {
    if (!capturing_) return;
    capturing_ = false;
    RestoreShortcutDisplay();
}

void SettingsWindow::SaveNumber(int control, bool losing_focus) {
    const bool auto_stop = control == IDC_AUTO_STOP_SECONDS;
    if (auto_stop && !preferences_.auto_stop_enabled) return;

    struct NumberSetting {
        UINT& saved;
        const wchar_t* name;
        UINT minimum;
        UINT maximum;
        const wchar_t* invalid_notice;
        const wchar_t* save_error;
    };
    const NumberSetting interval{preferences_.interval_ms, kIntervalMilliseconds, 1, kMaximumInterval,
        L"Enter an interval from 1 to 119999 ms.", L"Windows could not save the tap interval."};
    const NumberSetting variation{preferences_.variation_percent, kVariationPercent, 0, kMaximumVariation,
        L"Enter a whole percentage from 0 to 100.", L"Windows could not save the variation."};
    const NumberSetting duration{preferences_.auto_stop_seconds, kAutoStopSeconds, 1, std::numeric_limits<UINT>::max(),
        L"Enter an auto-stop duration in whole seconds, at least 1.", L"Windows could not save the auto-stop duration."};
    const auto& setting = auto_stop ? duration : (control == IDC_VARIATION ? variation : interval);
    const auto value = ReadNumberInRange(GetDlgItem(window_, control), setting.minimum, setting.maximum);
    const wchar_t* notice = nullptr;
    if (!value) {
        if (!losing_focus) return;
        notice = setting.invalid_notice;
    } else if (*value == setting.saved) {
        return;
    } else if (SavePreference(setting.name, *value)) {
        setting.saved = *value;
        SetNotice(shortcut_issue_);
        return;
    } else {
        notice = setting.save_error;
    }

    if (losing_focus) {
        initializing_ = true;
        SetDlgItemTextW(window_, control, std::to_wstring(setting.saved).c_str());
        initializing_ = false;
    }
    SetNotice(notice);
}

void SettingsWindow::SaveBoolean(int control, const wchar_t* name, bool& value, const wchar_t* error) {
    const bool candidate = IsDlgButtonChecked(window_, control) == BST_CHECKED;
    if (candidate == value) return;
    if (SavePreference(name, candidate ? 1u : 0u)) {
        value = candidate;
        SetNotice(shortcut_issue_);
    } else {
        SetCheck(window_, control, value);
        SetNotice(error);
    }
}

void SettingsWindow::OnClose() {
    CancelCapture();
    if (preferences_.close_to_tray) ShowWindow(window_, SW_HIDE);
    else actions_.Quit();
}

} // namespace dialogue

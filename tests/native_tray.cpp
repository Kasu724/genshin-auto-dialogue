#include "resources.h"

#include <Windows.h>
#include <psapi.h>

#include <iostream>
#include <iterator>
#include <stdexcept>
#include <string>

namespace {

constexpr wchar_t TestKey[] = L"Software\\GenshinDialogueTrayNativeTest";
constexpr wchar_t TrayWindowClass[] = L"GenshinDialogue.TrayWindow";
constexpr wchar_t ReceiverClass[] = L"DialogueNativeTransportReceiver";
constexpr UINT CountTapsMessage = WM_APP + 2;
constexpr DWORD Shortcut = 0x00070000 | VK_F11;
constexpr UINT Modifiers = MOD_CONTROL | MOD_ALT | MOD_SHIFT;

void Check(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

template <typename Condition>
bool WaitFor(Condition condition) {
    const ULONGLONG end = GetTickCount64() + 3000;
    do {
        if (condition()) return true;
        Sleep(20);
    } while (GetTickCount64() < end);
    return false;
}

struct WindowLookup {
    DWORD pid;
    const wchar_t* class_name;
    HWND window = nullptr;
};

HWND FindWindowFor(DWORD pid, const wchar_t* class_name) {
    WindowLookup result{pid, class_name};
    EnumWindows([](HWND window, LPARAM parameter) -> BOOL {
        auto& lookup = *reinterpret_cast<WindowLookup*>(parameter);
        DWORD owner = 0;
        GetWindowThreadProcessId(window, &owner);
        if (owner != lookup.pid) return TRUE;

        wchar_t name[80]{};
        GetClassNameW(window, name, static_cast<int>(std::size(name)));
        if (std::wstring_view(name) != lookup.class_name) return TRUE;
        lookup.window = window;
        return FALSE;
    }, reinterpret_cast<LPARAM>(&result));
    return result.window;
}

DWORD_PTR Message(HWND window, UINT id, WPARAM wp = 0, LPARAM lp = 0) {
    DWORD_PTR result = 0;
    Check(window && SendMessageTimeoutW(window, id, wp, lp, SMTO_ABORTIFHUNG | SMTO_BLOCK, 1000, &result),
        "Controlled window did not handle the test message");
    return result;
}

std::wstring Text(HWND window) {
    wchar_t buffer[256]{};
    Message(window, WM_GETTEXT, std::size(buffer), reinterpret_cast<LPARAM>(buffer));
    return buffer;
}

void ChangeCheckBox(HWND settings, int id, bool checked) {
    HWND control = GetDlgItem(settings, id);
    Message(control, BM_SETCHECK, checked ? BST_CHECKED : BST_UNCHECKED);
    Message(settings, WM_COMMAND, MAKEWPARAM(id, BN_CLICKED), reinterpret_cast<LPARAM>(control));
}

class TestPreferences {
public:
    TestPreferences() {
        DWORD disposition = 0;
        Check(RegCreateKeyExW(HKEY_CURRENT_USER, TestKey, 0, nullptr, 0, KEY_READ | KEY_WRITE,
            nullptr, &key_, &disposition) == ERROR_SUCCESS, "Could not create isolated preferences");
        if (disposition == REG_OPENED_EXISTING_KEY) {
            RegCloseKey(key_);
            throw std::runtime_error("Isolated test preferences already exist");
        }
    }

    ~TestPreferences() {
        RegCloseKey(key_);
        RegDeleteTreeW(HKEY_CURRENT_USER, TestKey);
    }

    void Set(const wchar_t* name, DWORD value) const {
        Check(RegSetValueExW(key_, name, 0, REG_DWORD, reinterpret_cast<const BYTE*>(&value), sizeof(value)) ==
            ERROR_SUCCESS, "Could not seed isolated preferences");
    }

    DWORD Read(const wchar_t* name) const {
        DWORD value = 0;
        DWORD size = sizeof(value);
        Check(RegGetValueW(key_, nullptr, name, RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS,
            "Expected a persisted test preference");
        return value;
    }

private:
    HKEY key_ = nullptr;
};

class TestProcess {
public:
    explicit TestProcess(const wchar_t* executable, const wchar_t* argument = nullptr) {
        STARTUPINFOW startup{};
        startup.cb = sizeof(startup);
        auto command_line = L"\"" + std::wstring(executable) + L"\"";
        if (argument) command_line += L" " + std::wstring(argument);
        Check(CreateProcessW(executable, command_line.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr,
            &startup, &process_), "Could not launch a controlled process");
        CloseHandle(process_.hThread);
    }

    ~TestProcess() {
        if (!Exited(0)) {
            HWND window = FindWindowFor(pid(), TrayWindowClass);
            if (!window) window = FindWindowFor(pid(), ReceiverClass);
            if (window) PostMessageW(window, WM_CLOSE, 0, 0);
            if (!Exited(1000)) TerminateProcess(process_.hProcess, 1);
        }
        CloseHandle(process_.hProcess);
    }

    DWORD pid() const { return process_.dwProcessId; }
    bool Exited(DWORD limit) const { return WaitForSingleObject(process_.hProcess, limit) == WAIT_OBJECT_0; }

    void ReportMemory() const {
        PROCESS_MEMORY_COUNTERS_EX counters{};
        counters.cb = sizeof(counters);
        if (K32GetProcessMemoryInfo(process_.hProcess, reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&counters),
            sizeof(counters))) {
            constexpr double mib = 1024.0 * 1024.0;
            std::cout << "Native tray sample (MiB): working set = " << static_cast<double>(counters.WorkingSetSize) / mib
                      << ", private bytes = " << static_cast<double>(counters.PrivateUsage) / mib << '\n';
        }
    }

private:
    PROCESS_INFORMATION process_{};
};

HWND OpenSettings(const TestProcess& process, HWND tray) {
    Message(tray, WM_APP + 1, 0, WM_LBUTTONDBLCLK);
    HWND settings = FindWindowFor(process.pid(), L"#32770");
    Check(settings && IsWindowVisible(settings), "Tray notification did not reopen Settings");
    return settings;
}

void VerifyRepeats(HWND settings, HWND tray, const wchar_t* receiver_executable) {
    TestProcess receiver(receiver_executable, L"--serve");
    HWND window = nullptr;
    Check(WaitFor([&] { window = FindWindowFor(receiver.pid(), ReceiverClass); return IsWindowVisible(window); }),
        "The separate receiver did not open");
    auto tap_count = [window] {
        const auto count = static_cast<LRESULT>(Message(window, CountTapsMessage));
        Check(count >= 0, "Separate receiver saw an unexpected activation or key sequence");
        return count;
    };
    const HWND foreground = GetForegroundWindow();
    Check(foreground && foreground != window, "Separate receiver acquired foreground unexpectedly");
    const HWND run_button = GetDlgItem(settings, IDC_RUN);
    auto toggle_run = [tray] { Message(tray, WM_HOTKEY, 1, MAKELPARAM(Modifiers, VK_F11)); };
    auto running = [run_button] { return Text(run_button) == L"Stop"; };
    Message(GetDlgItem(settings, IDC_INTERVAL), WM_SETTEXT, 0, reinterpret_cast<LPARAM>(L"120"));
    toggle_run();
    Check(running(), "Start did not arm the native repeat loop");
    Check(WaitFor([&] { return tap_count() >= 2; }), "Native repeat loop did not reach the separate receiver");
    Check(GetForegroundWindow() == foreground, "Foreground changed during the background repeat test");

    toggle_run();
    Check(!running(), "Stop did not disarm the native repeat loop");
    const auto stopped_count = tap_count();
    Sleep(350);
    Check(tap_count() == stopped_count, "Receiver got another tap after Stop");

    const HWND duration = GetDlgItem(settings, IDC_AUTO_STOP_SECONDS);
    Message(duration, WM_SETTEXT, 0, reinterpret_cast<LPARAM>(L"1"));
    Message(duration, WM_SETTEXT, 0, reinterpret_cast<LPARAM>(L"0"));
    Message(settings, WM_COMMAND, MAKEWPARAM(IDC_AUTO_STOP_SECONDS, EN_KILLFOCUS), reinterpret_cast<LPARAM>(duration));
    Check(Text(duration) == L"1", "An invalid duration did not restore the saved value");

    const ULONGLONG timed_start = GetTickCount64();
    toggle_run();
    Check(running(), "The one-second run did not start");
    ChangeCheckBox(settings, IDC_AUTO_STOP, false);
    Check(!IsWindowEnabled(duration), "Turning off auto-stop should disable the duration field");
    Check(WaitFor([&] { return !running(); }), "The active run lost its deadline after a settings edit");
    Check(GetTickCount64() - timed_start >= 1000 &&
              Text(GetDlgItem(settings, IDC_STATUS)).find(L"Auto-stop limit reached") != std::wstring::npos,
          "The one-second run did not report its configured timeout");
    Check(tap_count() > stopped_count, "The timed run stopped without sending any taps");

    toggle_run();
    Check(running(), "The run with auto-stop disabled did not start");
    Sleep(1100);
    const auto untimed_count = tap_count();
    Check(running() && WaitFor([&] { return tap_count() > untimed_count; }),
        "Turning off auto-stop did not allow taps past the saved duration");

    ShowWindowAsync(window, SW_SHOWMINNOACTIVE);
    Check(WaitFor([&] { return IsIconic(window) != FALSE; }), "Could not minimize the controlled receiver");
    Check(WaitFor([&] { return !running(); }), "An untimed run did not stop after minimizing the receiver");
    const auto minimized_count = tap_count();
    toggle_run();
    Check(!running() && tap_count() == minimized_count, "A minimized receiver was eligible for input");
    std::cout << "Cross-process repeats, foreground preservation, auto-stop, and target loss passed.\n";
}

void VerifyLifecycle(const wchar_t* executable, const wchar_t* receiver_executable) {
    TestPreferences preferences;
    preferences.Set(L"Shortcut", Shortcut);
    {
        TestProcess app(executable);
        HWND settings = nullptr;
        Check(WaitFor([&] { settings = FindWindowFor(app.pid(), L"#32770"); return IsWindowVisible(settings); }),
            "Settings did not open on default launch");
        HWND tray = FindWindowFor(app.pid(), TrayWindowClass);
        Check(Text(settings) == L"Genshin Auto Dialogue" && Text(tray) == L"Genshin Auto Dialogue",
            "Settings and the tray window should use the renamed app title");
        Check(Text(GetDlgItem(settings, IDC_RUN)) == L"Start", "App did not start off");
        Check(Text(GetDlgItem(settings, IDC_INTERVAL)) == L"500", "Default interval was not restored");
        Check(Text(GetDlgItem(settings, IDC_VARIATION)) == L"15", "Variation should default to 15 percent");
        const HWND duration = GetDlgItem(settings, IDC_AUTO_STOP_SECONDS);
        Check(Message(GetDlgItem(settings, IDC_AUTO_STOP), BM_GETCHECK) == BST_CHECKED &&
            IsWindowEnabled(duration) && Text(duration) == L"300", "Auto-stop should default to 300 seconds");
        Check(Message(GetDlgItem(settings, IDC_CLOSE_TRAY), BM_GETCHECK) == BST_CHECKED,
            "Close to tray should default to checked");
        Check(!RegisterHotKey(nullptr, 1, Modifiers, VK_F11), "App did not reserve the saved shortcut");

        Message(tray, WM_HOTKEY, 1, MAKELPARAM(Modifiers, VK_F11));
        Check(Text(GetDlgItem(settings, IDC_STATUS)).size() > 3 && Text(GetDlgItem(settings, IDC_RUN)) == L"Start",
            "Hotkey should report a missing controlled receiver and leave the app off");
        VerifyRepeats(settings, tray, receiver_executable);

        Message(settings, WM_SYSCOMMAND, SC_CLOSE);
        Check(!IsWindowVisible(settings) && !app.Exited(0), "Checked X did not hide without quitting");
        app.ReportMemory();
        settings = OpenSettings(app, tray);
        Message(settings, WM_SYSCOMMAND, SC_MINIMIZE);
        Check(!IsWindowVisible(settings) && !app.Exited(0), "Title-bar Minimize did not hide to tray");
        settings = OpenSettings(app, tray);

        Message(GetDlgItem(settings, IDC_INTERVAL), WM_SETTEXT, 0, reinterpret_cast<LPARAM>(L"750"));
        Check(preferences.Read(L"IntervalMilliseconds") == 750, "Interval did not save");
        const HWND variation = GetDlgItem(settings, IDC_VARIATION);
        Message(variation, WM_SETTEXT, 0, reinterpret_cast<LPARAM>(L"100"));
        Check(preferences.Read(L"VariationPercent") == 100, "Variation should accept 100 percent");
        Message(variation, WM_SETTEXT, 0, reinterpret_cast<LPARAM>(L"101"));
        Message(settings, WM_COMMAND, MAKEWPARAM(IDC_VARIATION, EN_KILLFOCUS), reinterpret_cast<LPARAM>(variation));
        Check(Text(variation) == L"100" && preferences.Read(L"VariationPercent") == 100,
            "An invalid variation did not restore the saved value");
        Message(variation, WM_SETTEXT, 0, reinterpret_cast<LPARAM>(L"0"));
        Check(preferences.Read(L"VariationPercent") == 0, "Variation should accept zero percent");
        Check(preferences.Read(L"AutoStopEnabled") == 0 && preferences.Read(L"AutoStopSeconds") == 1,
            "Auto-stop preferences did not save");
        ChangeCheckBox(settings, IDC_LAUNCH_TRAY, true);
        ChangeCheckBox(settings, IDC_CLOSE_TRAY, false);
        Check(preferences.Read(L"LaunchInTray") == 1 && preferences.Read(L"CloseToTray") == 0,
            "Tray settings did not save");
        PostMessageW(settings, WM_SYSCOMMAND, SC_CLOSE, 0);
        Check(app.Exited(3000), "Unchecked X did not quit");
        Check(RegisterHotKey(nullptr, 1, Modifiers, VK_F11), "Quit did not release the shortcut");
        UnregisterHotKey(nullptr, 1);
    }
    {
        TestProcess app(executable);
        HWND tray = nullptr;
        Check(WaitFor([&] { tray = FindWindowFor(app.pid(), TrayWindowClass); return tray != nullptr; }),
            "Tray window did not open after relaunch");
        Check(!IsWindowVisible(FindWindowFor(app.pid(), L"#32770")), "Launch directly to tray did not persist");
        const HWND settings = OpenSettings(app, tray);
        Check(Text(GetDlgItem(settings, IDC_INTERVAL)) == L"750" &&
            Text(GetDlgItem(settings, IDC_VARIATION)) == L"0" &&
            Message(GetDlgItem(settings, IDC_CLOSE_TRAY), BM_GETCHECK) == BST_UNCHECKED,
            "Saved settings did not survive a relaunch");
        const HWND duration = GetDlgItem(settings, IDC_AUTO_STOP_SECONDS);
        Check(Message(GetDlgItem(settings, IDC_AUTO_STOP), BM_GETCHECK) == BST_UNCHECKED &&
            !IsWindowEnabled(duration) && Text(duration) == L"1", "Auto-stop preferences did not survive a relaunch");
        ChangeCheckBox(settings, IDC_AUTO_STOP, true);
        Check(IsWindowEnabled(duration) && Text(duration) == L"1", "Re-enabling auto-stop should keep its duration");
        PostMessageW(settings, WM_SYSCOMMAND, SC_CLOSE, 0);
        Check(app.Exited(3000), "Relaunched test app did not quit");
    }
}

} // namespace

int wmain(int argc, wchar_t** argv) {
    try {
        Check(argc == 3, "Expected paths to the isolated tray build and controlled receiver");
        VerifyLifecycle(argv[1], argv[2]);
        std::cout << "Tray lifecycle passed.\n";
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}

#include <Windows.h>

#include "../native/game.hpp"

#include <string>
#include <string_view>
#include <vector>

namespace {

constexpr UINT FKey = 'F';
constexpr UINT CountTapsMessage = WM_APP + 2;

struct SeenMessage final {
    UINT message;
    WPARAM wparam;
    LPARAM lparam;
};

std::vector<SeenMessage> g_messages;

bool HasTapAt(size_t index);

LRESULT CALLBACK ReceiverProc(HWND hwnd, UINT message, WPARAM wparam, LPARAM lparam) {
    if (message == CountTapsMessage) {
        const size_t count = g_messages.size() / 3;
        for (size_t i = 0; i < count; ++i) {
            if (!HasTapAt(i * 3)) return -1;
        }
        return static_cast<LRESULT>(count);
    }
    if (message == WM_ACTIVATE || message == WM_KEYDOWN || message == WM_KEYUP || message == WM_CHAR) {
        g_messages.push_back({message, wparam, lparam});
        return 0;
    }
    if (message == WM_CLOSE) {
        DestroyWindow(hwnd);
        return 0;
    }
    if (message == WM_DESTROY) {
        PostQuitMessage(0);
        return 0;
    }
    return DefWindowProcW(hwnd, message, wparam, lparam);
}

bool Check(bool condition, const wchar_t* message) {
    if (condition) return true;
    OutputDebugStringW(message);
    OutputDebugStringW(L"\n");
    return false;
}

void PumpFor(DWORD milliseconds) {
    const ULONGLONG end = GetTickCount64() + milliseconds;
    MSG message{};
    while (GetTickCount64() < end) {
        while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE)) {
            DispatchMessageW(&message);
        }
        Sleep(5);
    }
}

bool HasTapAt(size_t index) {
    const auto& activate = g_messages[index];
    const auto& down = g_messages[index + 1];
    const auto& up = g_messages[index + 2];
    if (activate.message != WM_ACTIVATE || activate.wparam != WA_ACTIVE) return false;
    if (down.message != WM_KEYDOWN || down.wparam != FKey) return false;
    if (up.message != WM_KEYUP || up.wparam != FKey) return false;
    const UINT scan = MapVirtualKeyW(FKey, MAPVK_VK_TO_VSC);
    const LPARAM expected_down = static_cast<LPARAM>(1u | (scan << 16));
    const LPARAM expected_up = static_cast<LPARAM>(1u | (scan << 16) | (1u << 30) | (1u << 31));
    return down.lparam == expected_down && up.lparam == expected_up;
}

} // namespace

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR command_line, int) {
    constexpr wchar_t kClassName[] = L"DialogueNativeTransportReceiver";
    WNDCLASSW window_class{};
    window_class.lpfnWndProc = ReceiverProc;
    window_class.hInstance = instance;
    window_class.lpszClassName = kClassName;
    if (RegisterClassW(&window_class) == 0) return 10;

    // This is the only visible top-level window. WS_EX_NOACTIVATE keeps the user's
    // existing foreground app in place while the production transport targets it.
    HWND receiver = CreateWindowExW(WS_EX_NOACTIVATE, kClassName, L"Native transport receiver",
                                    WS_OVERLAPPEDWINDOW, CW_USEDEFAULT, CW_USEDEFAULT,
                                    320, 200, nullptr, nullptr, instance, nullptr);
    if (receiver == nullptr) return 11;
    ShowWindow(receiver, SW_SHOWNOACTIVATE);
    UpdateWindow(receiver);

    if (std::wstring_view(command_line) == L"--serve") {
        MSG message{};
        while (GetMessageW(&message, nullptr, 0, 0) > 0) DispatchMessageW(&message);
        return 0;
    }

    const HWND foreground_before = GetForegroundWindow();
    if (!Check(foreground_before != nullptr && foreground_before != receiver,
               L"Receiver unexpectedly became foreground; test stopped without sending F.")) return 12;

    std::wstring reason;
    const auto target = dialogue::FindGameWindow(reason);
    if (!Check(target.has_value() && target->hwnd == receiver,
               L"FindGameWindow did not identify the unique controlled receiver.")) return 13;

    // An already-expired run must stop before activation or either key message.
    if (!Check(!dialogue::TapGameWindow(*target, GetTickCount64(), reason),
               L"Expired run was not rejected.")) return 14;
    PumpFor(30);
    if (!Check(g_messages.empty(), L"Expired run delivered a message.")) return 15;

    // Background delivery must preserve the existing foreground window and deliver
    // activation, F-down, F-up in order with the standard scan/state bits.
    if (!Check(dialogue::TapGameWindow(*target, GetTickCount64() + 5000, reason),
               L"Controlled F tap failed.")) return 16;
    PumpFor(50);
    if (!Check(g_messages.size() == 3 && HasTapAt(0),
               L"Receiver did not get exactly activation then F down/up.")) return 17;
    if (!Check(GetForegroundWindow() == foreground_before,
               L"Foreground changed during the background tap.")) return 18;

    // Destroy the pinned HWND and verify it cannot be retargeted or receive a later tap.
    PostMessageW(receiver, WM_CLOSE, 0, 0);
    PumpFor(50);
    if (!Check(!IsWindow(receiver), L"Controlled receiver did not close.")) return 19;
    const size_t prior_count = g_messages.size();
    if (!Check(!dialogue::TapGameWindow(*target, GetTickCount64() + 5000, reason),
               L"Stale pinned target was accepted.")) return 20;
    if (!Check(g_messages.size() == prior_count,
               L"Stale-target failure delivered another receiver message.")) return 21;

    return 0;
}

#include "game.hpp"

#include <cerrno>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string_view>

namespace {

bool ParseNumber(const wchar_t* text, int base, unsigned long long& value) {
    if (*text < L'0' || *text > L'9') return false;
    wchar_t* end = nullptr;
    errno = 0;
    value = std::wcstoull(text, &end, base);
    return end != text && !*end && errno != ERANGE;
}

} // namespace

int wmain(int argc, wchar_t** argv) {
    unsigned long long handle = 0;
    unsigned long long delay = 0;
    if (argc != 5 || std::wstring_view(argv[1]) != L"--one-tap" ||
        !ParseNumber(argv[2], 0, handle) || !handle || !ParseNumber(argv[3], 10, delay) || delay > 30000) {
        std::wcerr << L"Usage: GenshinDialogueProbe --one-tap <foreground-HWND> <delay-ms> <report-path>\n";
        return 2;
    }

    std::wofstream report{std::filesystem::path(argv[4])};
    if (!report) {
        std::wcerr << L"Could not open the report path.\n";
        return 2;
    }

    const HWND expected_foreground = reinterpret_cast<HWND>(handle);
    Sleep(static_cast<DWORD>(delay));
    const auto foreground_before = GetForegroundWindow();
    if (foreground_before != expected_foreground) {
        report << L"Skipped input. The expected window was not foreground.\n";
        return 1;
    }

    std::wstring reason;
    const auto target = dialogue::FindGameWindow(reason);
    if (!target || target->hwnd == expected_foreground) {
        if (target) reason = L"The probe requires a separate foreground window";
        report << L"Skipped input. " << reason << L".\n";
        return 1;
    }

    const bool queued = dialogue::TapGameWindow(*target, GetTickCount64() + 1000, reason, expected_foreground);
    report << (queued ? L"Queued one F down/up pair. Check the visible game response.\n" : L"Tap did not complete. ");
    if (!queued) report << reason << L"\n";
    report << L"Foreground before: " << foreground_before << L"\nForeground after: " << GetForegroundWindow() << L"\n";
    return queued ? 0 : 1;
}

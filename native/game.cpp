#include "game.hpp"

#include <TlHelp32.h>

#include <algorithm>
#include <iterator>
#include <string_view>
#include <vector>

namespace dialogue {
namespace {

#ifdef GENSHIN_DIALOGUE_TEST_TARGET
constexpr wchar_t GameImage[] = L"DialogueTestReceiver.exe";
#else
constexpr wchar_t GameImage[] = L"GenshinImpact.exe";
#endif

constexpr WPARAM FKey = 'F';
constexpr UINT ActivationTimeoutMs = 250;
constexpr UINT ActivationFlags = SMTO_BLOCK | SMTO_ABORTIFHUNG | SMTO_ERRORONEXIT;

std::wstring GameError(std::wstring_view action, DWORD error) {
    std::wstring reason(action);
    reason += L" failed (Win32 ";
    reason += std::to_wstring(error);
    reason += L").";
    if (error == ERROR_ACCESS_DENIED) {
        reason += L" Run this app as administrator if Genshin is elevated.";
    }
    return reason;
}

bool MatchesGameImage(std::wstring_view path) {
    const auto name = path.substr(path.find_last_of(L"\\/") + 1);
    return CompareStringOrdinal(name.data(), static_cast<int>(name.size()), GameImage, -1, TRUE) == CSTR_EQUAL;
}

DWORD VerifyImage(HANDLE process, bool& matches) {
    wchar_t buffer[MAX_PATH];
    DWORD length = static_cast<DWORD>(std::size(buffer));
    if (QueryFullProcessImageNameW(process, 0, buffer, &length)) {
        matches = MatchesGameImage({buffer, length});
        return ERROR_SUCCESS;
    }

    const DWORD error = GetLastError();
    if (error != ERROR_INSUFFICIENT_BUFFER) return error;
    std::wstring long_path(32768, L'\0');
    length = static_cast<DWORD>(long_path.size());
    if (!QueryFullProcessImageNameW(process, 0, long_path.data(), &length)) return GetLastError();
    matches = MatchesGameImage({long_path.data(), length});
    return ERROR_SUCCESS;
}

DWORD ReadCreationTime(HANDLE process, ULONGLONG& time) {
    FILETIME created{}, exited{}, kernel{}, user{};
    if (!GetProcessTimes(process, &created, &exited, &kernel, &user)) return GetLastError();
    time = (static_cast<ULONGLONG>(created.dwHighDateTime) << 32) | created.dwLowDateTime;
    return ERROR_SUCCESS;
}

bool MatchesWindowOwner(const Target& target) {
    DWORD pid = 0;
    return GetWindowThreadProcessId(target.hwnd, &pid) == target.thread_id && pid == target.process_id;
}

bool SameTarget(const Target& first, const Target& second) {
    return first.hwnd == second.hwnd && first.thread_id == second.thread_id &&
        first.process_id == second.process_id && first.process_created == second.process_created;
}

bool OwnsWindow(const Target& target) {
    if (!MatchesWindowOwner(target)) return false;
    const HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, target.process_id);
    if (!process) return false;

    ULONGLONG created = 0;
    const DWORD error = ReadCreationTime(process, created);
    CloseHandle(process);
    return error == ERROR_SUCCESS && created == target.process_created && MatchesWindowOwner(target);
}

bool FindGameProcesses(std::vector<DWORD>& processes, std::wstring& reason) {
    const HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snapshot == INVALID_HANDLE_VALUE) {
        reason = GameError(L"Process snapshot", GetLastError());
        return false;
    }

    PROCESSENTRY32W entry{};
    entry.dwSize = sizeof(entry);
    BOOL has_entry = Process32FirstW(snapshot, &entry);
    while (has_entry) {
        if (MatchesGameImage(entry.szExeFile)) processes.push_back(entry.th32ProcessID);
        has_entry = Process32NextW(snapshot, &entry);
    }
    const DWORD error = GetLastError();
    CloseHandle(snapshot);
    if (error == ERROR_NO_MORE_FILES) return true;
    reason = GameError(L"Process enumeration", error);
    return false;
}

struct WindowSearch {
    std::vector<DWORD> processes;
    std::optional<Target> candidate;
    DWORD error = ERROR_SUCCESS;
    bool ambiguous = false;
    bool minimized = false;
};

BOOL CALLBACK CheckWindow(HWND hwnd, LPARAM data) {
    auto& search = *reinterpret_cast<WindowSearch*>(data);
    if (!IsWindowVisible(hwnd)) return TRUE;

    Target target{hwnd};
    target.thread_id = GetWindowThreadProcessId(hwnd, &target.process_id);
    if (!target.thread_id ||
        std::find(search.processes.begin(), search.processes.end(), target.process_id) == search.processes.end()) {
        return TRUE;
    }
    if (IsIconic(hwnd)) {
        search.minimized = true;
        return TRUE;
    }

    const HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, target.process_id);
    if (!process) {
        search.error = GetLastError();
        return TRUE;
    }

    bool matches = false;
    DWORD error = VerifyImage(process, matches);
    if (!error && matches) error = ReadCreationTime(process, target.process_created);
    CloseHandle(process);
    if (error) {
        search.error = error;
    } else if (matches && MatchesWindowOwner(target)) {
        if (search.candidate) search.ambiguous = true;
        search.candidate = target;
    }
    return TRUE;
}

bool Revalidate(const Target& target, std::wstring& reason) {
    const auto current = FindGameWindow(reason);
    if (!current) return false;
    if (SameTarget(target, *current)) return true;
    reason = L"Game window changed";
    return false;
}

bool ReadyToSend(HWND foreground, std::optional<ULONGLONG> deadline, std::wstring& reason) {
    if (deadline && GetTickCount64() >= *deadline) {
        reason = AutoStopReached;
        return false;
    }
    if (GetForegroundWindow() != foreground) {
        reason = L"Foreground changed before F key-down";
        return false;
    }
    return true;
}

} // namespace

std::optional<Target> FindGameWindow(std::wstring& reason) {
    WindowSearch search;
    if (!FindGameProcesses(search.processes, reason)) return std::nullopt;
    if (search.processes.empty()) {
        reason = std::wstring(GameImage) + L" is closed";
        return std::nullopt;
    }

    if (!EnumWindows(CheckWindow, reinterpret_cast<LPARAM>(&search))) {
        reason = GameError(L"Window enumeration", GetLastError());
    } else if (search.ambiguous) {
        reason = L"Multiple eligible game windows";
    } else if (search.error) {
        reason = GameError(L"Target process verification", search.error);
    } else if (!search.candidate) {
        reason = search.minimized ? L"Game window is minimized" : L"No visible game window";
    } else if (!MatchesWindowOwner(*search.candidate) || !IsWindowVisible(search.candidate->hwnd) ||
        IsIconic(search.candidate->hwnd)) {
        reason = L"Game window lost eligibility";
    } else {
        reason.clear();
        return search.candidate;
    }
    return std::nullopt;
}

bool TapGameWindow(const Target& target, std::optional<ULONGLONG> deadline, std::wstring& reason,
    HWND expected_foreground) {
    const HWND foreground = GetForegroundWindow();
    if (!foreground || (expected_foreground && foreground != expected_foreground)) {
        reason = L"The expected foreground window is unavailable";
        return false;
    }
    if (!ReadyToSend(foreground, deadline, reason) || !Revalidate(target, reason)) return false;

    const UINT scan = MapVirtualKeyW(static_cast<UINT>(FKey), MAPVK_VK_TO_VSC);
    if (!scan) {
        reason = L"Windows could not resolve the F scan code";
        return false;
    }

    if (foreground != target.hwnd) {
        if (!ReadyToSend(foreground, deadline, reason)) return false;
        DWORD_PTR handled = 0;
        SetLastError(ERROR_SUCCESS);
        if (!SendMessageTimeoutW(target.hwnd, WM_ACTIVATE, WA_ACTIVE, 0, ActivationFlags, ActivationTimeoutMs, &handled)) {
            const DWORD error = GetLastError();
            reason = GameError(L"WM_ACTIVATE", error ? error : ERROR_TIMEOUT);
            return false;
        }
        if (!ReadyToSend(foreground, deadline, reason) || !Revalidate(target, reason)) return false;
    }

    if (!ReadyToSend(foreground, deadline, reason)) return false;
    const auto down = static_cast<LPARAM>(1u | (scan << 16));
    const auto up = static_cast<LPARAM>(1u | (scan << 16) | (1u << 30) | (1u << 31));
    if (!PostMessageW(target.hwnd, WM_KEYDOWN, FKey, down)) {
        reason = GameError(L"F key-down", GetLastError());
        return false;
    }

    // Release only to the original target, even if it became minimized after key-down.
    if (!OwnsWindow(target)) {
        reason = L"Pinned game window changed before F key-up";
        return false;
    }
    if (!PostMessageW(target.hwnd, WM_KEYUP, FKey, up)) {
        reason = GameError(L"F key-up", GetLastError());
        return false;
    }
    if (GetForegroundWindow() != foreground) {
        reason = L"Foreground changed during F delivery";
        return false;
    }
    return true;
}

} // namespace dialogue

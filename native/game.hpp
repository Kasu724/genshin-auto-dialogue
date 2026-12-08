#pragma once

#include <Windows.h>

#include <optional>
#include <string>

namespace dialogue {

// A window is pinned to its HWND, owning process/thread, and process creation time.
struct Target final {
    HWND hwnd{};
    DWORD process_id{};
    DWORD thread_id{};
    ULONGLONG process_created{};
};

// Locates one visible, non-minimized top-level window owned by the compile-time game target.
std::optional<Target> FindGameWindow(std::wstring& reason);

// Sends a guarded F key pair to the pinned target. run_deadline_ms is an absolute
// GetTickCount64 deadline. A probe can also require a specific foreground HWND.
bool TapGameWindow(const Target& target, ULONGLONG run_deadline_ms, std::wstring& reason,
    HWND expected_foreground = nullptr);

} // namespace dialogue

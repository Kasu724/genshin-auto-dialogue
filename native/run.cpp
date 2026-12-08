#include "run.hpp"

#include <algorithm>

namespace dialogue {

void DialogueRun::Start(UINT interval_ms, std::optional<UINT> auto_stop_seconds) {
    if (running()) {
        return;
    }

    std::wstring reason;
    target_ = FindGameWindow(reason);
    if (!target_) {
        Stop(reason);
        return;
    }

    interval_ms_ = interval_ms;
    const ULONGLONG now = GetTickCount64();
    deadline_.reset();
    if (auto_stop_seconds) deadline_ = now + static_cast<ULONGLONG>(*auto_stop_seconds) * 1000;
    next_tap_ = now + interval_ms_;
    status_ = L"Running";
}

void DialogueRun::Stop(std::wstring_view reason) {
    target_.reset();
    status_ = L"Off";
    if (!reason.empty()) {
        status_ += L" — ";
        status_ += reason;
    }
}

void DialogueRun::Tick() {
    if (!target_) {
        return;
    }

    const ULONGLONG now = GetTickCount64();
    if (deadline_ && now >= *deadline_) {
        Stop(AutoStopReached);
        return;
    }
    if (now < next_tap_) {
        return;
    }

    std::wstring reason;
    if (!TapGameWindow(*target_, deadline_, reason)) {
        Stop(reason);
        return;
    }

    // Schedule from the completed tap so delayed messages never cause catch-up taps.
    next_tap_ = GetTickCount64() + interval_ms_;
}

UINT DialogueRun::NextDelay() const {
    const ULONGLONG next = std::min(next_tap_, deadline_.value_or(next_tap_));
    const ULONGLONG now = GetTickCount64();
    return next > now ? static_cast<UINT>(next - now) : 1;
}

} // namespace dialogue

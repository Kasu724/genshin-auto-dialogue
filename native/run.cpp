#include "run.hpp"

#include <algorithm>

namespace dialogue {

void DialogueRun::Start(UINT interval_ms, UINT variation_percent, std::optional<UINT> auto_stop_seconds) {
    if (running()) {
        return;
    }

    std::wstring reason;
    target_ = FindGameWindow(reason);
    if (!target_) {
        Stop(reason);
        return;
    }

    // Keep the range symmetric when 100% variation would allow a zero delay.
    const UINT variation = std::min(interval_ms * variation_percent / 100, interval_ms - 1);
    tap_delay_ = std::uniform_int_distribution<UINT>(interval_ms - variation, interval_ms + variation);
    const ULONGLONG now = GetTickCount64();
    deadline_.reset();
    if (auto_stop_seconds) deadline_ = now + static_cast<ULONGLONG>(*auto_stop_seconds) * 1000;
    next_tap_ = now + tap_delay_(random_);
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
    next_tap_ = GetTickCount64() + tap_delay_(random_);
}

UINT DialogueRun::NextDelay() const {
    const ULONGLONG next = std::min(next_tap_, deadline_.value_or(next_tap_));
    const ULONGLONG now = GetTickCount64();
    return next > now ? static_cast<UINT>(next - now) : 1;
}

} // namespace dialogue

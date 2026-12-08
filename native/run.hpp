#pragma once

#include "game.hpp"

#include <optional>
#include <random>
#include <string>
#include <string_view>

namespace dialogue {

class DialogueRun {
public:
    void Start(UINT interval_ms, UINT variation_percent, std::optional<UINT> auto_stop_seconds);
    void Stop(std::wstring_view reason = {});
    void Tick();

    bool running() const { return target_.has_value(); }
    const std::wstring& status() const { return status_; }
    UINT NextDelay() const;

private:
    std::optional<Target> target_;
    std::wstring status_ = L"Off";
    std::mt19937 random_{std::random_device{}()};
    std::uniform_int_distribution<UINT> tap_delay_;
    std::optional<ULONGLONG> deadline_;
    ULONGLONG next_tap_ = 0;
};

} // namespace dialogue

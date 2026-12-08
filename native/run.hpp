#pragma once

#include "game.hpp"

#include <optional>
#include <string>
#include <string_view>

namespace dialogue {

class DialogueRun {
public:
    void Start(UINT interval_ms, std::optional<UINT> auto_stop_seconds);
    void Stop(std::wstring_view reason = {});
    void Tick();

    bool running() const { return target_.has_value(); }
    const std::wstring& status() const { return status_; }
    UINT NextDelay() const;

private:
    std::optional<Target> target_;
    std::wstring status_ = L"Off";
    UINT interval_ms_ = 0;
    std::optional<ULONGLONG> deadline_;
    ULONGLONG next_tap_ = 0;
};

} // namespace dialogue

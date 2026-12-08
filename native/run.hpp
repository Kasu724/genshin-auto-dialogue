#pragma once

#include "game.hpp"

#include <optional>
#include <string>
#include <string_view>

namespace dialogue {

inline constexpr UINT RunLimitMs = 120'000;

class DialogueRun {
public:
    void Start(UINT interval_ms);
    void Stop(std::wstring_view reason = {});
    void Tick();

    bool running() const { return target_.has_value(); }
    const std::wstring& status() const { return status_; }
    UINT NextDelay() const;

private:
    std::optional<Target> target_;
    std::wstring status_ = L"Off";
    UINT interval_ms_ = 0;
    ULONGLONG deadline_ = 0;
    ULONGLONG next_tap_ = 0;
};

} // namespace dialogue

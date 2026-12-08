#pragma once

#include <windows.h>

#include <string>
#include <string_view>

namespace dialogue {

inline constexpr UINT ShortcutShift = 0x00010000u;
inline constexpr UINT ShortcutControl = 0x00020000u;
inline constexpr UINT ShortcutAlt = 0x00040000u;

struct Preferences {
    bool launch_in_tray = false;
    bool close_to_tray = true;
    bool auto_stop_enabled = true;
    UINT shortcut = ShortcutControl | ShortcutAlt | VK_F9;
    UINT interval_ms = 500;
    UINT variation_percent = 15;
    UINT auto_stop_seconds = 300;
};

Preferences LoadPreferences();
bool SavePreference(const wchar_t* name, DWORD value);
bool IsSupportedShortcut(UINT shortcut);
std::wstring ShortcutText(UINT shortcut);

struct SettingsActions {
    virtual void ToggleRun() = 0;
    virtual bool ChangeShortcut(UINT shortcut, std::wstring& error) = 0;
    virtual void Quit() = 0;
protected:
    ~SettingsActions() = default;
};

class SettingsWindow {
public:
    SettingsWindow(HINSTANCE instance, Preferences& preferences, SettingsActions& actions);
    ~SettingsWindow();
    SettingsWindow(const SettingsWindow&) = delete;
    SettingsWindow& operator=(const SettingsWindow&) = delete;

    void Show();
    void UpdateRun(bool running, std::wstring_view status);
    void UpdateShortcut(std::wstring_view issue);
    bool CapturingShortcut() const;
    // Call before IsDialogMessageW; true means this key message was consumed.
    bool HandleShortcutMessage(const MSG& message);
    HWND handle() const;

private:
    static INT_PTR CALLBACK DialogProc(HWND window, UINT message, WPARAM wparam, LPARAM lparam);
    INT_PTR OnMessage(UINT message, WPARAM wparam, LPARAM lparam);
    void InitializeControls();
    void FitRunStatus();
    void SetNotice(std::wstring_view text);
    void RestoreShortcutDisplay();
    void BeginCapture();
    void CancelCapture();
    void SaveNumber(int control, bool losing_focus);
    void SaveBoolean(int control, const wchar_t* name, bool& value, const wchar_t* error);
    void OnClose();

    HINSTANCE instance_;
    Preferences& preferences_;
    SettingsActions& actions_;
    HWND window_ = nullptr;
    bool capturing_ = false;
    bool initializing_ = false;
    bool running_ = false;
    std::wstring run_status_ = L"Off";
    std::wstring shortcut_issue_;
};

} // namespace dialogue

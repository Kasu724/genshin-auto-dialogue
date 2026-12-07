# Implementation and verification plan

Read the [design](design.md) before writing code. Work in the existing Windows repository. The initial plan uses .NET 10 WinForms with no additional runtime libraries. `dotnet` was unavailable on PATH during the earlier check. Verify the SDK before starting and use the [official .NET SDK installer](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if needed.

## 1. Prove the background transport

Build a small, one-shot probe with two paths. The test path targets a purpose-built WinForms receiver that logs `WM_KEYDOWN` and `WM_KEYUP`. The game path can send exactly one tap per deliberate invocation to the verified Genshin window. Keep any test-target override in the test or probe project.

Use `PostMessageW` with `VK_F` and `SetLastError` enabled. Construct `lParam` from a repeat count of one and the scan code from `MapVirtualKeyW`. Set the previous-state and transition bits on key-up. Check each result and report the Win32 error on failure. Start with adjacent down and up posts. If timing needs investigation, test a brief bounded hold using the same two messages and record the result. [Key down](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-keydown) · [Key up](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-keyup) · [MapVirtualKeyW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-mapvirtualkeyw)

| Check | Pass condition |
| --- | --- |
| Background receiver | The target receiver gets one `F` down/up pair in order while a different window stays foreground. Its text box receives only what the tester types. |
| Physical `F` baseline in Genshin | On comparable lines and choices, record whether physical `F` advances a normal line and selects a highlighted response. Include voiced and unvoiced dialogue when available. |
| Targeted `F` in Genshin | First check with the game focused, then with a different app focused and covering windowed or borderless Genshin. Confirm the line advances and the highlighted choice can be selected using only targeted `F`. The foreground app retains focus, the pointer stays under the user's control, and no synthetic `F` reaches its text box. |
| Access and targeting | A closed, ambiguous, or minimized target produces no key-down. An integrity-level failure is visible and distinguishable from Genshin ignoring messages that Windows queued successfully. |

Record the client build, display mode, elevation, dialogue tested, and result for each check. A passing receiver test confirms Windows routing. A passing live test confirms the game consumes the messages. When plain background `F` fails or the live test is unavailable, continue independent harness and tray work, keep the game-facing repeat loop disabled, and report what remains. The carrier for the requested behavior must preserve foreground focus and accept a pure `F` pair.

## 2. Add the tray app

Once the compatibility check passes, connect the verified sender to the real Genshin resolver. Enumerate top-level windows and match the owning executable. Remember the selected `HWND`, PID, and process start time. Recheck identity immediately before posting. Stop on exit, restart, stale handles, minimization, or send failure. Bind a replacement only on a new start. An access-denied error should leave the app off and explain the integrity mismatch when known. Use an explicitly elevated launch only where required for a known elevated local game instance.

Use one WinForms message loop for tray state, hotkey, and timer. Default to off and register **Ctrl+Alt+F9** with `MOD_NOREPEAT`. Start with the first tap after 500 ms, repeat at 500 ms intervals, and use monotonic elapsed time for the two-minute limit. Allow one active run at a time. Skip missed ticks. Stop schedules no new presses and allows any required release only to the same verified target. Already queued messages may still be processed. Quit stops the timer, unregisters the hotkey, and removes the tray icon.

Use tray text to show **Off**, **Running**, or a specific reason a run stopped or failed to start. Keep the first version tray-only. Document launch and quit, defaults, scope of supported game windows, the timeout, and how to interpret input errors.

## 3. Verify and package

- Exercise startup off, start and stop from each control, held-hotkey behavior, hotkey conflicts, timeout, quit, and repeated toggling. Verify minimized, closed, and restarted windows stop the run and require a fresh start. Close the target during a run to verify that no tap is routed to a replacement window or the active text editor.
- With the real game in supported windowed or borderless mode, validate a complete representative dialogue with Genshin covered by a different app. Check ordinary lines, voiced and unvoiced lines when available, and a highlighted response. Type and use the mouse in the foreground app throughout the run. Record any unresolved current-client behavior.
- Build in Release and publish a Windows x64 GUI executable. Verify the executable launches to the tray, with no console window. Put the build command and test results in the project README. Report any live or packaging checks still pending.

## Commit checkpoints

Use short commits per working change, for example `Add background input probe`, `Add tray controls`, `Connect Genshin input loop`, and `Document build and verification`. Keep test-only targeting out of the production app. Sol reviews and commits each integrated change. The [Sol prompt](sol-prompt.md) assigns delegated work and ownership.

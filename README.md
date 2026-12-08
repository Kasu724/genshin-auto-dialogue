# Genshin Dialogue Tray

A Windows x64 notification-area utility that advances dialogue using the default **F** binding in Genshin Impact.

**Start/Stop is enabled for live dialogue.** On Genshin Impact 7.2.0, a separate editor retained focus and received only the test typing while a background run advanced ordinary lines. The same transport confirmed a highlighted F response.

## Launch and controls

Run `artifacts/win-x64/GenshinDialogue.Tray.exe` after publishing. The self-contained executable includes the .NET desktop runtime. Settings opens by default.

- If Genshin runs as administrator, right-click the executable and choose **Run as administrator** so it can send messages to the game. The game on this PC runs elevated.
- Click **Minimize to tray** or use the window's Minimize button to hide Settings. Right-click **Genshin Dialogue** in the Windows notification area or its overflow menu and choose **Open Settings** to bring it back.
- **Close to tray** is checked by default. **X** hides Settings while it is checked. Uncheck it to make **X** quit the app and stop any active run. The setting saves immediately.
- Enable **Launch directly to the tray** to hide Settings on future launches. The preference saves immediately for your Windows user account.
- Open an ordinary dialogue or a highlighted F response in Genshin, then use **Start/Stop** in Settings, the tray, or the hotkey. The indicator is red when **Off** and green when **Running**. Stop when the dialogue ends.
- Click the current **Hotkey** button and press the new shortcut. **Esc** cancels capture. The default is **Ctrl+Alt+F9**. You can use a function key other than **F12**, or hold **Ctrl** or **Alt** with a key. If Windows rejects the new shortcut, the app shows the error and keeps the previous registration.
- Set **Tap interval (ms)** to change the time before the first tap and between taps on the next run. The default is **500 ms**. The shortcut and interval both save for your Windows user account.
- Use **Quit** in the tray menu to exit and free the shortcut. A second launch in the same Windows session leaves the existing instance in place.

## Build and publish

Build from the repository root with the .NET 10 SDK for Windows. [SDK download](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

To use the per-user SDK installed on this PC, set the following in your PowerShell session.

```powershell
$env:DOTNET_ROOT = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
$env:Path = "$env:DOTNET_ROOT;$env:Path"
```

```powershell
dotnet build .\GenshinDialogue.slnx -c Release

dotnet publish .\src\GenshinDialogue.Tray\GenshinDialogue.Tray.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=embedded `
  -p:RestoreSources=https://api.nuget.org/v3/index.json `
  -o .\artifacts\win-x64
```

## Input and stop behavior

The tray checks for one visible, non-minimized top-level window owned by `GenshinImpact.exe`. Each run resolves the target afresh and pins its window handle, process ID, thread ID, and process start time. The sender checks eligibility before key-down and checks that the same window still belongs to the pinned process before key-up.

A run uses the configured interval before the first tap and between taps. The run stops after two minutes, on manual stop, on an invalid or ambiguous target, on minimization, or on a delivery failure. Restoring or replacing the game window requires a fresh start. Windows can still deliver messages already queued at the time of a stop.

The repeat controller's guarded transport sends `WM_ACTIVATE` to a background target and waits for the handler. It rechecks the foreground and the pinned target before posting F key-down and key-up. It stops if the foreground changes during the tap. All messages address the verified game window. The sender does not post `WM_CHAR`. Queue success and a visible game response are separate checks. Win32 error 5 means Windows refused delivery. On this PC the unelevated sender received error 5 when targeting the elevated game, so the live checks used explicit elevation. [Microsoft documentation on PostMessageW and integrity levels](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-postmessagew)

During a dialogue, F can confirm the highlighted response. The app cannot detect the end of a dialogue, so F can interact with the world if a run continues past it. HoYoverse has warned about automation that affects game fairness. [Genshin Impact terms](https://genshin.hoyoverse.com/en-us/company/terms)

## One-shot verification

The separate probe builds with the solution. For the controlled test, open the receiver and a scratch editor in separate processes.

```powershell
$probe = Resolve-Path .\tools\GenshinDialogue.Probe\bin\Release\net10.0-windows\GenshinDialogue.Probe.exe
Start-Process -FilePath $probe -ArgumentList '--receiver artifacts/receiver.log'
Start-Process -FilePath $probe -ArgumentList '--foreground'
Get-Content .\artifacts\receiver.log
$receiverHwnd = Read-Host 'Enter the receiver HWND from the log'
Start-Process -FilePath $probe -WindowStyle Hidden -ArgumentList `
  "--send-receiver $receiverHwnd --report artifacts/receiver-tap.log --delay-ms 10000"
```

Bring the scratch editor to the foreground before the delay expires. Type a marker before the tap and check its text afterward. The sender report shows the foreground HWND and cursor position around the pair. The receiver log shows message order, scan code, and the foreground HWND at delivery.

With a known dialogue ready, `--game --report artifacts/game-tap.log` attempts one F tap. You can add `--delay-ms 20000 --expect-foreground <HWND>` to require a specific window to have focus at key-down. Both sender commands accept `--hold-ms 120` to space the messages apart during a one-shot timing test. The probe accepts holds from 0 to 250 ms and rechecks the target before key-up. Compare the game UI before and after the tap and record any text or focus changes in the foreground app.

Append `--with-char` to either sender command to post one uppercase F character message (`WM_CHAR`, U+0046) between F down and up. Put it after the optional hold argument. The report lists the character post and the foreground HWND before it. The option uses the same verified window for all three messages and sends no activation message.

Use `--with-activate` in place of `--with-char` to test `WM_ACTIVATE` (`WA_ACTIVE`) followed by F down and up. The probe waits up to 250 ms for the activation handler and rechecks the original foreground window and target before posting F. The report includes the foreground HWND before and after activation. Choose at most one of the two options.

The bounded repeat probe uses the same transport as the tray controller. It pins one game window, checks the expected editor HWND on every tap, and stops on a validation or delivery failure. For a known dialogue, use `--activation-run 3 --interval-ms 4000 --delay-ms 10000 --expect-foreground <editor-HWND> --report artifacts/activation-run.log`. Use a count of one for a visible highlighted response. This command sends activation and F down/up without an explicit character message.

## Related implementations

- **kingsidelee's C++ tool** samples pixels from the desktop to detect dialogue icons, sends an F pair through `SendInput` every 500 ms during dialogue, and moves and clicks the system mouse for choices. Its keyboard events go through the desktop input stream. [C++ detection and input loop](https://github.com/kingsidelee/genshin-auto-dialogue/blob/4e9fb333ed9083931e8e8b6b53e13c2a17f89fa9/genshin-auto-dialogue.cpp#L98-L189)
- **1hubert's Python tool** checks that the active window title is `Genshin Impact`, uses desktop pixels to look for dialogue or choices, and calls PyAutoGUI `press()` with F or a configured confirmation key. PyAutoGUI uses Windows `keybd_event` to synthesize its desktop keystrokes. [Python detection and input loop](https://github.com/1hubert/genshin-dialogue-autoskip/blob/0e2d177ebbc2ef2a63d6d1c9f2d0afddfc3147e6/autoskip_dialogue.py#L267-L360) · [PyAutoGUI Windows backend](https://github.com/asweigart/pyautogui/blob/master/pyautogui/_pyautogui_win.py#L250-L328)

## Observed results

| Check | Result |
| --- | --- |
| Controlled background receiver | One `WM_KEYDOWN` then one `WM_KEYUP` for F, with scan code `0x21`, repeat count 1, and both key-up state bits set. The separate editor stayed foreground. Its text stayed `a` through the tap and became `ab` with the next keystroke. The cursor coordinates matched before and after the pair. The probe rejected the editor HWND when it was supplied as a receiver. |
| Controlled `WM_CHAR` delivery | The receiver logged the explicit uppercase F between key-down and key-up. It also logged a lowercase `f` in the baseline and opt-in runs. The editor stayed foreground through all posts, and the cursor coordinates matched. The probe rejected the editor HWND before key-down and skipped `WM_CHAR` when the editor was supplied as the receiver. |
| Controlled activation test | The receiver logged `WM_ACTIVATE` with `WA_ACTIVE` before the F down/up pair. The scratch editor stayed foreground and the cursor coordinates matched. The probe rejected the editor as an activation target and rejected a command combining both optional messages. |
| Focused live game, unelevated sender | The verified Genshin window was foreground on a Jahoda line. Windows rejected key-down with Win32 error 5. No pair was queued. The game process was elevated. |
| Background live game, elevated sender | Genshin Impact 7.2.0 was visible and non-minimized, partly covered by the editor. The client's fullscreen setting was on. Windows queued both messages. The editor retained focus and still read `ab`, and the cursor was unchanged. Jahoda's line did not advance. |
| Longer background F pair | The controlled receiver logged one pair 128 ms apart for a requested 120 ms hold. The elevated probe then queued a 120 ms pair to Genshin while the editor stayed foreground and blank. The cursor was unchanged and Nefer's line stayed in place. |
| Direct window delivery | A temporary `SendMessageTimeoutW` probe delivered both messages to the controlled receiver. An elevated 120 ms pair returned successfully from both calls to the verified Genshin window. Nefer's line stayed in place, the foreground editor stayed blank, and the cursor was unchanged. |
| Live `WM_CHAR` one-shot | The elevated probe queued F down, uppercase F character, and F up to Genshin with no activation message. Flins's dialogue line stayed in place. The scratch editor stayed foreground at all checks, its text stayed `a` during the tap and became `ab` with the next keystroke, and the cursor was unchanged. |
| Live activation one-shot | The elevated probe sent `WM_ACTIVATE` (`WA_ACTIVE`) via `SendMessageTimeoutW` and waited for the handler. It verified that the scratch editor still had focus and posted F down and up. Genshin advanced from Flins's line to Lauma's reply. The scratch editor stayed foreground at all checks, its text stayed `a` during the tap and became `ab` with the next keystroke, and the cursor coordinates matched. |
| Live activated repeats with typing | Three taps at a configured 4,500 ms interval advanced three ordinary lines in the Marionette and Paimon dialogue. The separate editor retained focus at every check. It contained `a` during the first tap, `ab` during the second, and `abc` during the third after typing between taps. The cursor coordinates matched around every tap. |
| Guarded repeat controller | A message-only receiver verified repeated activation, F down, and F up in order at the default 500 ms interval. A wrong foreground prevented activation and F, target validation after activation prevented key-down, and Stop prevented further taps. The release gate sent zero activation or F messages. |
| Physical F baseline | Physical F advanced that line on the same client. |
| Highlighted response | One activated tap confirmed the highlighted F response “It looks impressive!” The response disappeared and the game advanced to Marionette's reply. The editor retained focus and its text stayed `abc`. |
| Tray controls and stop behavior | A controlled window exercised startup Off, menu and hotkey start and stop, hotkey conflict and cleanup, 500 ms spacing, and a two-minute elapsed timeout. Minimization, ambiguity, and closing and replacing the window stopped the run without sending to a replacement. Restoring or replacing the window required an explicit new start. The app registered with `MOD_NOREPEAT`. A physically held chord remains to be checked. |
| Run and timing settings | A controlled receiver verified the red **Start** and green **Stop** states, synchronization with the tray menu, and the configured timing on each new run. A shortcut conflict left the existing registration working. The custom hotkey and interval survived a relaunch of the settings build. |
| Published live Start/Stop | The elevated Windows x64 executable started Off. The default hotkey switched it to **Running** at the default 500 ms interval, advanced Marionette's dialogue, and returned it to **Off** when pressed again. The scratch editor retained focus and its text stayed `abc`. |
| Windows x64 publish | The Windows GUI executable registered its notification-area icon. It opened Settings on a default launch, kept the icon active when minimized, and launched directly to the tray after the startup preference was changed. A controlled menu test confirmed **Open Settings** restores the window after minimization or closing. |

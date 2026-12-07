# Genshin Dialogue Tray

A Windows x64 notification-area utility for testing dialogue interaction with the default **F** binding in Genshin Impact.

**Game repetition is disabled in this build.** On Genshin Impact 7.2.0, Windows queued an elevated background F down/up pair while a separate editor retained focus. The dialogue line stayed in place. A physical F advanced the same line.

## Launch and controls

Run `artifacts/win-x64/GenshinDialogue.Tray.exe` after publishing. The self-contained executable includes the .NET desktop runtime. Look for **Genshin Dialogue** in the Windows notification area, including its overflow menu.

- The tray starts **Off**. **Ctrl+Alt+F9** and the tray's **Start** item both attempt an explicit start. This build reports **Off — live background F unverified**.
- If Windows rejects shortcut registration, the tray shows the registration error and the menu remains available.
- Use **Quit** in the tray menu to exit and free the shortcut. A second launch in the same Windows session leaves the existing tray instance in place.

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

When enabled in a verified build, a run starts with its first tap after 500 ms and waits 500 ms between taps. The run stops after two minutes, on manual stop, on an invalid or ambiguous target, on minimization, or on a post failure. Restoring or replacing the game window requires a fresh start. Windows can still deliver messages already queued at the time of a stop.

A tap consists of F key-down and F key-up posted to the verified window using `PostMessageW`. Queue success and a visible game response are separate checks. Win32 error 5 means Windows refused the post. On this PC the unelevated sender received error 5 when targeting the elevated game. The one-shot test used explicit elevation to match the game. [Microsoft documentation on PostMessageW and integrity levels](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-postmessagew)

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

With a known dialogue ready, `--game --report artifacts/game-tap.log` attempts one F tap. You can add `--delay-ms 20000 --expect-foreground <HWND>` to require a specific window to have focus at key-down. Compare the game UI before and after the tap and record any text or focus changes in the foreground app.

## Observed results

| Check | Result |
| --- | --- |
| Controlled background receiver | One `WM_KEYDOWN` then one `WM_KEYUP` for F, with scan code `0x21`, repeat count 1, and both key-up state bits set. The separate editor stayed foreground. Its text stayed `a` through the tap and became `ab` with the next keystroke. The cursor coordinates matched before and after the pair. The probe rejected the editor HWND when it was supplied as a receiver. |
| Focused live game, unelevated sender | The verified Genshin window was foreground on a Jahoda line. Windows rejected key-down with Win32 error 5. No pair was queued. The game process was elevated. |
| Background live game, elevated sender | Genshin Impact 7.2.0 was visible and non-minimized, partly covered by the editor. The client's fullscreen setting was on. Windows queued both messages. The editor retained focus and still read `ab`, and the cursor was unchanged. Jahoda's line did not advance. |
| Physical F baseline | Physical F advanced that line on the same client. |
| Highlighted response | Pending. The available dialogue showed ordinary lines. A highlighted response and a complete background dialogue remain unverified. |
| Tray controls and stop behavior | A controlled window exercised startup Off, menu and hotkey start and stop, hotkey conflict and cleanup, 500 ms spacing, and a two-minute elapsed timeout. Minimization, ambiguity, and closing and replacing the window stopped the run without sending to a replacement. Restoring or replacing the window required an explicit new start. The app registered with `MOD_NOREPEAT`. A physically held chord remains to be checked. |
| Windows x64 publish | The Windows GUI executable launched without a console or main window, kept the foreground window unchanged, registered its icon with the Windows Shell, and acquired Ctrl+Alt+F9. A second launch exited cleanly. |

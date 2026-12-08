# Genshin Dialogue Tray

A native Windows x64 tray utility that advances dialogue in Genshin Impact with the default **F** binding. It starts off and runs only after you select **Start** or press the hotkey. The executable uses Windows system libraries and runs without a .NET installation or a separate C++ redistributable.

## Use

1. Run `GenshinDialogue.exe`. If Genshin runs as administrator, launch the utility with **Run as administrator** so Windows permits message delivery. When upgrading from the WinForms release, choose **Quit** from the old tray icon first.
2. Enter a dialogue with a visible, non-minimized Genshin window. Click **Start** or press **Ctrl+Alt+F9**. You can cover Genshin with another window and keep working there.
3. Press the hotkey again or click **Stop** when the dialogue ends. F can confirm a highlighted response and interact with the world after dialogue ends. The utility relies on you to decide when to start and stop.

Settings opens by default. **Launch directly to the tray** changes the next launch. **Close to tray** is checked by default and makes **X** hide Settings. Uncheck it to make **X** quit the app. **Minimize to tray** and the title-bar minimize button always hide Settings. Right-click the tray icon and choose **Open Settings** to restore the window or **Quit** to exit.

Click the current shortcut and press the new chord. **Esc** cancels. Use a function key other than F12, or hold Ctrl or Alt with a key. If Windows rejects the new shortcut, the existing registration remains active. The **Tap interval** defaults to 500 ms and takes effect on the next run. Settings save per Windows user. Existing preferences from the WinForms version carry over.

## Build and test

Use Visual Studio 2022 or its Build Tools with **Desktop development with C++**, a Windows SDK, and CMake 3.22 or later. With `cmake` and `ctest` on PATH, run the following from the repository root.

```powershell
cmake -S . -B artifacts/native-build -G "Visual Studio 17 2022" -A x64
cmake --build artifacts/native-build --config Release --parallel
ctest --test-dir artifacts/native-build -C Release --output-on-failure
cmake --install artifacts/native-build --config Release --prefix artifacts/native-win-x64
```

The install command copies `GenshinDialogue.exe` and `LICENSE`. Configure with `-DBUILD_TESTING=OFF` to build the release executable alone. The CTest checks use an interactive Windows desktop, a controlled receiver, and a separate test registry key. They never target Genshin.

## Input and stop behavior

Each run finds one eligible top-level window owned by `GenshinImpact.exe` and pins its window handle, process ID, thread ID, and process creation time. For a background target, the utility sends `WM_ACTIVATE` with `WA_ACTIVE` and waits up to 250 ms. It verifies the target and the foreground window again, then posts F key-down and key-up to the pinned game window. The transport uses no `WM_CHAR`, `SendInput`, mouse input, hooks, or drivers.

The first tap waits for the configured interval. The run stops after two minutes, on manual stop, when the pinned window becomes ineligible or ambiguous, or when delivery fails. If foreground changes during a tap, the run stops. Switching between other apps between taps is supported. Already queued messages may still be processed. Restoring or replacing a game window requires a new start.

Windows error 5 indicates access denied. When the game runs elevated, run the utility at the same elevation. Windows accepting a post confirms queueing. A visible dialogue change confirms that the client acted on it. [Microsoft’s PostMessageW documentation](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-postmessagew)

## Verification

| Check | Observed result |
| --- | --- |
| Release package | Windows x64 GUI executable, 158 KiB, with only Windows system DLL imports. The prior self-contained WinForms build was 49.3 MiB. |
| Tray memory sample | The controlled native build used about 16 MiB of working set and 2.2 MiB of private memory with Settings hidden. A prior sample of the WinForms build measured 92 MiB and 51 MiB respectively. |
| Controlled receiver | Received activation, F down, and F up in order with the expected scan and state bits. The separate foreground window stayed in place. The transport rejected an expired run and a stale target. |
| Controlled repeat and tray lifecycle | A separate process received repeated taps while foreground stayed fixed. Stop prevented further taps and a minimized receiver was rejected. The test checked startup Off, hotkey registration and release, both X behaviors, tray reopening, and settings persistence. |
| Native live ordinary dialogue | An elevated one-tap probe advanced the ready line. The scratch editor’s window handle matched before and after delivery, and its text contained exactly the tester’s `abc`. |
| Native live highlighted response | The probe skipped its first attempt when the scratch editor was outside the foreground. The retry confirmed the highlighted response. The scratch editor stayed foreground and its text remained `abc`. |
| Genshin Impact 7.2.0 with the WinForms release | Plain background F and the additional `WM_CHAR` experiment queued messages without advancing dialogue. The activated F pair advanced ordinary lines and confirmed a highlighted response while the editor stayed foreground and received only the tester’s typing. |

The original probe and detailed test notes are available in the repository history at `f797166`.

### One live tap

The test build includes `GenshinDialogueProbe.exe` for manual verification. With a dialogue ready, give the probe the HWND of your separate foreground editor in hexadecimal and a delay in milliseconds. For an elevated game, start the probe from an elevated shell or use **Run as administrator**. Return to the editor before the delay expires.

```powershell
$probe = '.\artifacts\native-build\Release\GenshinDialogueProbe.exe'
$editorHwnd = Read-Host 'Enter your scratch editor HWND in hex, including 0x'
& $probe --one-tap $editorHwnd 20000 .\artifacts\native-live-tap.log
```

The probe checks that the editor is foreground at delivery. Check the report and the visible game response separately. The probe and controlled receiver are built for testing and are outside the installed package.

## License

MIT. [License text](LICENSE)

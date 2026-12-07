# Prompt for Sol

Open a new Codex chat in `C:\Users\Kevin\Projects\genshin-auto-dialogue`, select **Sol** as the main model, and paste the prompt below. The [design](design.md) and [implementation plan](implementation.md) are in this repository.

```text
Use Sol as the main orchestrator and implement the Windows Genshin dialogue tray app in C:\Users\Kevin\Projects\genshin-auto-dialogue. Read docs/design.md and docs/implementation.md before making changes.

Build a small Windows tray utility that starts off and toggles with Ctrl+Alt+F9. Its only gameplay input is an F key-down and key-up pair addressed to the verified GenshinImpact.exe window. I need to keep typing, clicking, and switching apps while Genshin stays open in the background. Use the defaults and stop behavior in the design. Keep the utility tray-only and use an explicit user start for each run.

Prove the transport first. Build and run the controlled receiver test, then test one F tap at a time in the live game if a known dialogue is ready. Verify normal dialogue and a highlighted response while a separate app remains foreground. A successful PostMessageW call confirms queueing, so verify the visible game response separately. If the game ignores plain background F or a suitable live test is unavailable, continue the independent work and keep the game-facing repeat loop disabled. Report the exact failure or pending check. Keep the F-only contract. The app must preserve focus and omit activation messages, SendInput, mouse input, hooks, and drivers.

Spawn Luna subagents for focused tasks. Use a Luna agent at high reasoning effort to implement or review the Win32 targeting and one-shot receiver check. Use a Luna agent at medium reasoning effort for tray controls and hotkey lifecycle, with separate file ownership, or for verification and packaging if tray work has already started. Give each Luna agent the relevant requirements, files it owns, and a specific handoff. Keep live desktop checks sequential. As Sol, own integration, the production target checks and repeat loop, final verification, and commits.

Commit frequently after coherent changes. Use simple messages such as "Add background input probe", "Add tray controls", and "Document build and verification". Keep existing user changes intact, stage only the work for this task, and commit locally.

Build and publish the Windows x64 executable when the available checks allow. Update the README with launch instructions, build commands, limitations, and the observed test results. In your handoff, identify the executable if built, the commits, and whether foreground isolation and live background F worked on this client.
```

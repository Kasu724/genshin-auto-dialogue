# Genshin Dialogue Tray

A lightweight Windows x64 tray app that advances Genshin Impact dialogue with the default **F** key while you work in another window. It runs without .NET or a separate C++ redistributable.

**[Download GenshinDialogue.exe (Windows x64)](https://github.com/Kasu724/genshin-auto-dialogue/releases/latest/download/GenshinDialogue.exe)**

## Quick start

1. Run `GenshinDialogue.exe`. If Genshin runs as administrator, launch the app at the same elevation.
2. Enter a dialogue in Genshin, then press **Ctrl+Alt+F9** or click **Start**. You can switch to another window and keep working there.
3. Use the same shortcut or click **Stop** when the dialogue ends. F can select a highlighted response and interact with the world after dialogue.

The app starts off. Each run stops after two minutes or when the game window becomes unavailable, including when minimized. Settings lets you change the shortcut, tap interval, and tray behavior. Right-click the tray icon to reopen Settings or quit.

## Build and test

Use CMake 3.22+, Visual Studio 2022 Build Tools with the C++ desktop workload, and a Windows SDK.

```powershell
cmake -S . -B artifacts/build -G "Visual Studio 17 2022" -A x64
cmake --build artifacts/build --config Release --parallel
ctest --test-dir artifacts/build -C Release --output-on-failure
cmake --install artifacts/build --config Release --prefix artifacts/native-win-x64
```

The install folder contains the app and its license. To build only the app, configure with `-DBUILD_TESTING=OFF`. The controlled tests use an interactive Windows desktop. Live testing confirmed that the native F tap advanced a line and selected a highlighted response while a separate editor kept focus.

## License

[MIT](LICENSE)

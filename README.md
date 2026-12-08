# Genshin Auto Dialogue

A lightweight Windows x64 tray app that advances Genshin dialogue with the default **F** key that works in the background.

**[Download GenshinAutoDialoge.exe (Windows x64)](https://github.com/Kasu724/genshin-auto-dialogue/releases/latest/download/GenshinAutoDialoge.exe)**

## Quick start

1. Run `GenshinAutoDialoge.exe`. If Genshin runs as administrator, launch the app at the same elevation.
2. Enter a dialogue in Genshin, then press **Ctrl+Alt+F9** or click **Start**. The tool will work in the background, so Genshin does not have to be focussed.
3. Use the same shortcut or click **Stop** when the dialogue ends.

The app starts off. Auto-stop defaults to 300 seconds. In Settings, enter a different duration or uncheck **Auto-stop after** to disable the time limit for the next run. The app also stops if the game window becomes unavailable, including when minimized.

Settings also lets you change the shortcut, tap interval, and tray behavior. Right-click the tray icon to reopen Settings or quit.

## Build and test

Use CMake 3.22+, Visual Studio 2022 Build Tools with the C++ desktop workload, and a Windows SDK.

```powershell
cmake -S . -B artifacts/build -G "Visual Studio 17 2022" -A x64
cmake --build artifacts/build --config Release --parallel
ctest --test-dir artifacts/build -C Release --output-on-failure
cmake --install artifacts/build --config Release --prefix artifacts/native-win-x64
```

The install folder contains the app and its license. To build only the app, configure with `-DBUILD_TESTING=OFF`. The controlled tests use an interactive Windows desktop.

## License

[MIT](LICENSE)

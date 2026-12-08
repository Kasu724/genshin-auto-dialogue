# Genshin Auto Dialogue

A lightweight Windows x64 tray app that advances Genshin dialogue with the default **F** key that works in the background.

> **⚠️ DISCLAIMER**:
> Using this tool may violate Genshin's terms. Use this tool at your own risk. [Genshin Impact Terms of Service](https://genshin.hoyoverse.com/en-us/company/terms)

**[Download GenshinAutoDialoge.exe (Windows x64)](https://github.com/Kasu724/genshin-auto-dialogue/releases/latest/download/GenshinAutoDialoge.exe)**

## Quick start

1. Run `GenshinAutoDialoge.exe`. If Genshin runs as administrator, launch the app at the same elevation.
2. Enter a dialogue in Genshin, then press **Ctrl+Alt+F9** or click **Start**. The tool will work in the background, so Genshin does not have to be focused.
3. Use the same shortcut or click **Stop** when the dialogue ends.

The app starts off. Right-click the tray icon to reopen Settings or quit.

In Settings, enter an **Avg. tap interval (ms)** and a **Variation (%)** from 0 to 100. The defaults are 500 ms and 15%, giving waits from 425 to 575 ms. Each wait is drawn from a range centered on the interval you enter. Settings also lets you change the shortcut, stop timer, and tray behavior.

## Build and test

Use CMake 3.22+, Visual Studio 2022 Build Tools with the C++ desktop workload, and a Windows SDK.

```powershell
cmake -S . -B artifacts/build -G "Visual Studio 17 2022" -A x64
cmake --build artifacts/build --config Release --parallel
ctest --test-dir artifacts/build -C Release --output-on-failure
cmake --install artifacts/build --config Release --prefix artifacts/native-win-x64
```

The install folder contains the app and its license. To build only the app, configure with `-DBUILD_TESTING=OFF`. The controlled tests use an interactive Windows desktop.

## Contributing

See the [contribution guide](CONTRIBUTING.md) for local testing and opening a pull request.

## License

[MIT](LICENSE)

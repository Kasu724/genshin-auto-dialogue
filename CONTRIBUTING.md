# Contributing

Bug fixes, documentation updates, and feature pull requests are welcome. If you're reporting a bug, include your Windows version, the app version or commit, and the steps to reproduce it.

## Build and test

Follow the [Windows build instructions](README.md#build-and-test). If PowerShell can't find `cmake`, open **Developer PowerShell for VS 2022** with the Visual Studio CMake tools installed.

GitHub Actions builds the x64 Release app and test targets and checks the install output. Run `ctest --test-dir artifacts/build -C Release --output-on-failure` from an interactive Windows desktop to check background input and tray behavior. The tests use a controlled receiver, so you can run them with the game closed.

## Open a pull request

1. Fork the repository and create a branch from `main`.
2. Commit your changes and push the branch to your fork.
3. Open a pull request against `main`. Describe what changed and how you checked it. Link any related issue and include a screenshot for visible UI changes when it helps review.

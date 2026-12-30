# Privacy Policy for AppNest

Effective date: December 31, 2026

AppNest is an open-source desktop application launcher for Windows. Your privacy is straightforward: **AppNest does not collect, sell, transmit, or share personal information.**

## Information Stored Locally

AppNest saves only your launcher configuration on your own device:

- Collection names, appearance themes, layout sizes, and desktop tile positions.
- Application, shortcut, folder, and file references (names and paths/app IDs) that you choose to pin.

This data is saved locally in `folders.json` (and its `.bak` backup) under `%LOCALAPPDATA%\AppNest` (or inside your Windows package's local app-data folder when installed from the Microsoft Store).

## Local System Access

To function as a desktop app drawer, AppNest reads the following strictly on your device in memory:

- **Installed applications (`shell:AppsFolder`):** Read locally to populate the picker list and render app icons.
- **Desktop wallpaper:** Sampled in memory solely to render the frosted glass background effect. AppNest never captures, screenshots, or records open application windows or screen activity.
- **Launching items:** Selecting an icon launches only the file, folder, or application you pinned via standard Windows shell APIs.

## Network Activity & Telemetry

AppNest has **no accounts, no analytics, no crash-reporting SDKs, no advertising, and no background network connections**.

## Deleting Your Data

- **Microsoft Store / MSIX install:** Uninstalling AppNest from Windows Settings removes the app and its packaged local settings.
- **Portable build:** Quit AppNest and delete `%LOCALAPPDATA%\AppNest` along with the executable.

## Contact

Questions or issues can be reported at the public repository:
https://github.com/ajaysinghpoonia2003-blip/AppNest/issues

# HoyoWidget

[![Latest release](https://img.shields.io/github/v/release/uthyueren/HoyoWidget?label=download)](https://github.com/uthyueren/HoyoWidget/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/uthyueren/HoyoWidget/total)](https://github.com/uthyueren/HoyoWidget/releases)
[![Build](https://github.com/uthyueren/HoyoWidget/actions/workflows/build.yml/badge.svg)](https://github.com/uthyueren/HoyoWidget/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Support on Ko-fi](https://img.shields.io/badge/support-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white)](https://ko-fi.com/uthmannn_)

Desktop widgets for your HoYoLAB stats on Windows. See your stamina, dailies and check-ins for
**Genshin Impact**, **Honkai: Star Rail**, **Zenless Zone Zero** and **Honkai Impact 3rd** at a glance,
right on your desktop.

<p align="center">
  <img src="docs/preview-separate.png" height="300" alt="One card per game" />
  <img src="docs/preview-stack.png" height="300" alt="One card with game tabs" />
  <img src="docs/preview-minimal.png" height="300" alt="Minimal bars with a card opened" />
</p>
<p align="center"><sub>One card per game · One card with tabs · Minimal bars (card art and game icons from your own HoYoLAB account aren't shown here)</sub></p>

> **Unofficial fan-made tool.** Not affiliated with, endorsed by or sponsored by HoYoverse / COGNOSPHERE.
> Game names belong to their owners. HoyoWidget reads HoYoLAB the same way its website does, through
> unofficial endpoints that can change at any time.

## Features
- **Stamina at a glance**: Original Resin, Trailblaze Power, Battery Charge and HI3 Stamina with a live countdown and the time it'll be full
- **Dailies and weeklies**: commissions, Daily Training, engagement, expeditions, weekly bosses and more
- **Daily check-in**: one click on the card, or turn on automatic check-in
- **Endgame progress**: Spiral Abyss, Imaginarium Theater, Stygian Onslaught, Memory of Chaos, Pure Fiction, Apocalyptic Shadow, Shiyu Defense, Deadly Assault, Superstring Dimension, Memorial Arena and Elysian Realm, with stars and a countdown to each reset
- **Reminders**: a notification when stamina is almost full, or when dailies aren't done before the reset
- **Your layout**: one card per game, a single card with game tabs, or **minimal bars**; preview each one in Settings before switching
- **Minimal bars**: a slim stamina bar per game with its icon and number, always on top and stuck to the side of your screen. Click a game to open its full card
- **Sizes**: Small, Medium or Large cards; Small cards expand when you hover
- **Your look**: colour themes, your own HoYoLAB Battle Chronicle art, or any picture; glass effect and animations
- **Stays out of the way**: cards sit on the desktop behind your windows, drag and pin anywhere, lives in the system tray
- **Quick access**: double-click the tray icon or press **Ctrl+Alt+H** (changeable) to bring the cards to the front; hover the tray icon to see every game's stamina
- **Captcha-friendly**: if HoYoLAB asks for a verification, a **Verify** button opens the HoYoLAB page so you can complete it yourself
- **Starts with Windows** and **updates itself** (quietly when you close it, or right away from the tray menu)
- **Light**: near 0% CPU while idle

## Download
Get the latest version from **[Releases](https://github.com/uthyueren/HoyoWidget/releases/latest)**:

| File | What it is |
|---|---|
| `HoyoWidget-win-Setup.exe` | **Recommended.** Installs HoyoWidget, adds it to the Start menu and keeps it up to date |
| `HoyoWidget-x.y.z-portable.exe` | One file, no install. Doesn't update itself |

Windows may show **"Windows protected your PC"** because the app isn't code-signed yet. Click
**More info → Run anyway**.

**Requirements:** Windows 10 (1809 or newer) or Windows 11. The login window uses the Microsoft Edge
WebView2 Runtime, which Windows 11 already has. On Windows 10, install it from
[Microsoft](https://developer.microsoft.com/microsoft-edge/webview2/) if the login window stays blank.

## Getting started
1. Start HoyoWidget. A card appears on your desktop and an icon appears in the system tray.
2. Click **Log in to HoYoLAB** and sign in. Cards for the games linked to your account appear.
3. In HoYoLAB, open **Battle Chronicle → Privacy settings** and turn on **Real-Time Notes**,
   otherwise stamina and dailies show as private.
4. Right-click the tray icon for **Settings** (layout, minimal bars, shortcut, reminders). Use the **⋯** button on a card to customize it.

**Login says "Too many requests"?** HoYoLAB sometimes blocks logins from embedded browsers. Click
**"Login blocked? Use cookies from your browser"** in the login window and follow the steps there.

## Privacy and security
- No telemetry, no accounts, no servers of our own. HoyoWidget only talks to HoYoLAB.
- It keeps only the login cookies needed to read stats and check in, encrypted with Windows DPAPI.
- **Never share your HoYoLAB cookies** with anyone, including in bug reports.

More detail in [SECURITY.md](SECURITY.md).

## FAQ
**Can this get my game account banned?**
HoyoWidget only reads what HoYoLAB's own website and app show you, at a gentle pace (every 15–60
minutes), and never touches the games. Still, it's unofficial: use it at your own risk.

**HoYoLAB keeps asking for a captcha.**
Click **Verify** on the card (or the **!** on a minimal bar, then Verify). The HoYoLAB page opens already signed in; complete the check there and close the window. HoyoWidget never solves captchas for you.

**Why does a card say "private"?**
Turn on Real-Time Notes in HoYoLAB's Battle Chronicle privacy settings (see Getting started).

**Where are my settings?**
`%AppData%\HoyoWidget`. Delete that folder to start fresh.

## Build from source
Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.
```powershell
git clone https://github.com/uthyueren/HoyoWidget.git
cd HoyoWidget
dotnet run --project src/HoyoWidget
```
Or double-click `build-and-run.bat`.

### Making a release
Update `CHANGELOG.md`, then push a version tag. GitHub Actions builds the installer, the portable
files and the update packages, and publishes the release:
```powershell
git tag v0.1.0
git push origin v0.1.0
```
`release.bat` builds the same files locally into `dist\` without publishing anything.

### Project layout
```
src/HoyoWidget/
  Program.cs                Velopack hooks, single instance
  App.xaml(.cs)             Wires cards, tray, settings and data together
  HoyoLab/Endpoints.cs      All HoYoLAB URLs, act ids and salt (fix HoYoLAB changes here)
  HoyoLab/HoyoLabClient.cs  HTTP, DS header, JSON parsing
  Core/                     Settings, encrypted login store, polling, startup, updates, reminders
  UI/                       Cards, tabbed card, minimal bars, Settings, Customize, Login, Verify, styles
docs/                       README images
docs/SPEC.md                Original design decisions
```

## Support
HoyoWidget is free and always will be. If it saves you a few alt-tabs and you'd like to say thanks,
you can buy me a coffee on **[Ko-fi](https://ko-fi.com/uthmannn_)** ☕
Starring the repository and reporting bugs help a lot too.

## Contributing
Bug reports and ideas are welcome in [Issues](https://github.com/uthyueren/HoyoWidget/issues).
Pull requests too: please keep them focused, and test with a real HoYoLAB account.

## License
[MIT](LICENSE). Game names, HoYoLAB and all game art belong to HoYoverse / COGNOSPHERE.
HoyoWidget doesn't include any HoYoverse art: card art is downloaded from your own HoYoLAB account.

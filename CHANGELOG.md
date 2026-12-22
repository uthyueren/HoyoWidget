# Changelog

## 0.1.3
- **Honkai Impact 3rd stamina and endgame**: the HI3 card now shows Stamina with its countdown, Daily Training, and this period's Superstring Dimension score, Memorial Arena rewards and Elysian Realm points with a countdown to each reset. HI3 also gets a minimal bar, a tray tooltip line and stamina reminders
- **Minimal mode**: a slim stamina bar per game, each in its own box with the game's icon and the number under it. Always on top, stuck to the left or right edge of your screen, and it never takes focus from a game. Click a game's box to open its full card; the card's minimize button puts it back.
- Pick each game's bar colour in Settings
- **Layout previews** in Settings: see what each layout looks like before switching
- **Keyboard shortcut** (Ctrl+Alt+H by default, changeable in Settings): brings the cards to the front, or hides/shows the minimal bars
- **Tray icon tooltip**: hover the tray icon to see every game's stamina
- **Captcha help**: when HoYoLAB asks for a verification, the card shows a Verify button that opens the HoYoLAB page so you can complete it yourself
- **Restart to update**: when a new version has downloaded, you get a notification and a "Restart to update" item in the tray menu; it also checks for updates every 12 hours
- Settings, Customize and Login windows now open in front of everything
- Much lighter on CPU (near 0% when idle, even with stamina full) and less memory

## 0.1.2
- Double-click the tray icon to bring your cards in front of every window; click anywhere else and they go back behind your windows. (Settings is in the tray icon's right-click menu.)

## 0.1.1
- New **Endgame** section on Medium and Large cards (and Small cards on hover), with stars, best result and a countdown to the next reset:
  - Genshin Impact: Spiral Abyss, Imaginarium Theater, Stygian Onslaught
  - Honkai: Star Rail: Memory of Chaos, Pure Fiction, Apocalyptic Shadow
  - Zenless Zone Zero: Shiyu Defense, Deadly Assault
- More real-time notes:
  - Genshin Impact: Parametric Transformer cooldown
  - Honkai: Star Rail: Simulated Universe and Divergent Universe weekly points, Reserved Trailblaze Power
  - Zenless Zone Zero: video store revenue, Ridu Weekly points, Bounty Commissions, Investigation Points
- Endgame data refreshes every 3 hours (or on a manual refresh) to keep requests to HoYoLAB low

## 0.1.0 (first release)
- Desktop cards for Genshin Impact, Honkai: Star Rail, Zenless Zone Zero and Honkai Impact 3rd
- Stamina ring with live countdown and "full at" time, dailies, weeklies and profile stats
- Daily check-in button and optional auto check-in
- One card per game, or one card with game tabs
- Themes: colour themes or your HoYoLAB Battle Chronicle art; or your own picture
- Small / Medium / Large sizes, with Small cards expanding on hover
- Glass effect, animations, drag and pin
- Reminders when stamina is nearly full and when dailies aren't done before reset
- In-app HoYoLAB login, with a paste-cookies fallback if HoYoLAB blocks it
- Starts with Windows, lives in the system tray, updates itself

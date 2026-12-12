# HoyoWidget — Product Spec (v1)

> Unofficial fan tool. Not affiliated with, endorsed by, or sponsored by HoYoverse / COGNOSPHERE.

## 1. What it is
A lightweight Windows desktop widget that shows HoYoLAB data for HoYoverse games as small cards
pinned to the desktop. A tray icon signals the app is running. Starts with Windows (optional).

## 2. Decisions (from design interview, 2026-12-10)

| Area | Decision |
|---|---|
| Stack | C# / .NET 8 / WPF, single app, framework-dependent or self-contained via Velopack |
| Audience | Public distribution |
| Data source | HoYoLAB **unofficial** web endpoints (no official public API exists) |
| Games (v1) | Genshin Impact, Honkai: Star Rail, Zenless Zone Zero, Honkai Impact 3rd |
| Content | Real-Time Notes, Daily check-in, Profile stats (Battle Chronicle card) |
| Layout | One card per game; each card shown/hidden individually |
| Z-order | Desktop-level (sits behind normal windows) — *assumed, user did not choose* |
| Pin | Pin = lock position. Position saved and restored at startup; off-screen positions reset |
| Tray | Icon = "app is running". Right-click menu: **Settings**, **Exit** |
| Login | In-app HoYoLAB login via embedded WebView2; read `ltoken_v2`, `ltuid_v2`, `ltmid_v2` cookies |
| Accounts | One HoYoLAB account per install (v1) |
| Cookie storage | Encrypted at rest with Windows DPAPI (CurrentUser scope) |
| Check-in | Manual button on each card + opt-in auto check-in (off by default) |
| Polling | Gentle: default 20 min (range 15–60), manual refresh with 60 s cooldown; stamina counted down locally between fetches |
| Errors | Fail gracefully: keep last good values, show "stale" badge, show "Log in again" when cookies expire |
| Branding | No HoYoverse logos/art. Original icon. Plain game names only. Disclaimer in Settings + README |
| Distribution | GitHub Releases + Velopack (installer + auto-update) |
| Startup | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` value, toggled in Settings |
| Source | Open source on GitHub |

## 3. Card contents

| Game | Notes (real-time) | Check-in | Profile |
|---|---|---|---|
| Genshin Impact | Resin + full-at, commissions, expeditions, realm currency, weekly boss discounts | ✓ | ✓ |
| Honkai: Star Rail | Trailblaze Power + full-at, Daily Training, assignments, Echo of War | ✓ | ✓ |
| Zenless Zone Zero | Battery + full-at, Daily engagement, Scratch card | ✓ | ✓ |
| Honkai Impact 3rd | — (no notes endpoint used in v1) | ✓ | ✓ |

Local stamina regen (between fetches): Genshin 8 min/resin, HSR 6 min/TP, ZZZ 6 min/battery.
Computed from `fullAt = fetchedAt + recoverySeconds`, so it never drifts past max.

## 4. Behaviour
- **Startup:** single instance (named mutex). Velopack hooks run first. If launched with `--startup`, no window steals focus.
- **First run:** no account → cards show "Log in to HoYoLAB" button → login window.
- **Login window:** WebView2 at hoyolab.com with its own profile folder. Polls cookies every second; when `ltoken_v2` + `ltuid_v2` exist, saves them encrypted and closes.
- **Refresh:** every N minutes and on demand. Game accounts discovered via `getGameRecordCard` (gives uid, region, level, profile stats per game).
- **Auto check-in:** if enabled, once per HoYoLAB day (reset 00:00 UTC+8) per game; skipped if already signed. If HoYoLAB asks for a captcha, card says "Verify on HoYoLAB" and stops auto-trying that day.
- **Error codes:** `-100`, `10001`, `10103` → logged-out state. `1034`, `5003`, `10035`, `10041` → verification required. `10102` → "Battle Chronicle is private" hint. Anything else → stale badge + message.
- **Exit:** saves card positions and settings.

## 5. Storage (`%AppData%\HoyoWidget\`)
- `settings.json` — games enabled, card positions & pin state, refresh minutes, auto check-in, start with Windows, last check-in dates.
- `account.bin` — DPAPI-encrypted cookie string.
- `%LocalAppData%\HoyoWidget\WebView2\` — login browser profile (cleared on Log out).

## 6. Out of scope for v1 (backlog)
Multiple accounts · Windows toast notifications ("Resin almost full") · always-on-top option · themes ·
opacity · click-through · snap-to-edge · code redemption · localisation · Microsoft Store (MSIX).

## 7. Risks
- Unofficial endpoints can change without notice → all endpoint URLs/salts live in one file (`HoyoLab/Endpoints.cs`).
- Anti-bot captchas if polled too often → gentle polling, no retries in a loop.
- Trademark: name contains "Hoyo"; keep disclaimer and no official art.
- SmartScreen warnings until releases are code-signed.

# Security

Please report security problems **privately** through
[GitHub's private vulnerability reporting](https://github.com/uthyueren/HoyoWidget/security/advisories/new),
not as a public issue.

## How HoyoWidget handles your login
- It keeps only the HoYoLAB cookies it needs to read your stats and do daily check-ins
  (`ltoken_v2`, `ltuid_v2`, `ltmid_v2`). Account-level tokens are never stored.
- They are encrypted with Windows DPAPI for your Windows account and stored in
  `%AppData%\HoyoWidget\account.bin`.
- They are only ever sent to HoYoLAB's own servers over HTTPS. There is no telemetry.
- The **Verify** window (for HoYoLAB captchas) opens HoYoLAB in the widget's own browser, signed in with these same cookies, so you can complete the check yourself. HoyoWidget never solves or skips captchas.
- Logging out deletes them from the widget and from its login browser. Logging out does not end
  the session on HoYoLAB's servers; log out on hoyolab.com or change your password for that.
- Updates are downloaded only from this repository's GitHub Releases.

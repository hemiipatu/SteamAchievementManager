# Security Policy

## 🛡️ Supported Versions

Only the latest release of Steam Achievement Manager receives security fixes. Please update to it before reporting a problem.

| Version | Supported |
|---------|-----------|
| Latest release | ✅ |
| Older releases | ❌ |

## 📣 Reporting a Vulnerability

**Please do not report security problems in public issues, discussions or pull requests.**

Report them privately through GitHub instead:

1. Go to the [Security tab](https://github.com/hemiipatu/SteamAchievementManager/security) of this repository
2. Choose **Report a vulnerability** ([direct link](https://github.com/hemiipatu/SteamAchievementManager/security/advisories/new))
3. Describe the problem, the affected version, and the steps to reproduce it

Only the maintainer can see the report. You will get a reply as soon as possible, and you will be kept informed while a fix is prepared. Once a fix is released, the advisory is published and you are credited unless you ask not to be.

## 🔒 Scope

Please report anything that lets someone:
- Run code through SAM, its downloads (game list, logos, icons) or its cache and data files
- Change achievements or stats on an account other than the one signed in to Steam
- Make SAM read or write outside its own folder, apart from what the README describes

Not in scope: problems in the Steam client or Steam's services, and leaderboard or game rules about edited unlocks.

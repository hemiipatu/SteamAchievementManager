# Steam Achievement Manager

> Manage Steam achievements and statistics from a portable Windows app. All settings, schedules and caches stored locally in the SAM folder.

![GitHub issues](https://img.shields.io/github/issues/hemiipatu/steamachievementmanager?style=for-the-badge)
![GitHub closed issues](https://img.shields.io/github/issues-closed/hemiipatu/steamachievementmanager?style=for-the-badge)
[![CI](https://img.shields.io/github/actions/workflow/status/hemiipatu/steamachievementmanager/ci.yml?branch=master&label=ci&style=for-the-badge)](https://github.com/hemiipatu/SteamAchievementManager/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/hemiipatu/steamachievementmanager?style=for-the-badge)](https://github.com/hemiipatu/SteamAchievementManager/releases/latest)
![Platform: Windows](https://img.shields.io/badge/platform-windows-0078d4.svg?style=for-the-badge)
![.NET Framework 4.8](https://img.shields.io/badge/.net%20framework-4.8-512bd4.svg?style=for-the-badge)
[![License: zlib](https://img.shields.io/badge/license-zlib-blue.svg?style=for-the-badge)](LICENSE.txt)
![Portable](https://img.shields.io/badge/portable-yes-green.svg?style=for-the-badge)

## 📋 Overview

**Steam Achievement Manager (SAM)** is a lightweight, portable Windows application for managing achievements and statistics on Steam. Originally created by Rick (gibbed), this version adds a Windows 11 style interface and scheduled achievement unlocks. Nothing is installed: everything SAM saves stays inside its own folder.

![The library: game logos with completion badges, letter tiles for games without art, filter chips, Hide completed, Hide no achievements, search and sorting](docs/images/games-list.png)

More screenshots, including dark mode, sorting with completed games hidden, the Schedule tab and a game without achievements, are in the [Gallery](docs/GALLERY.md).

### What It Does

1. **Lists the games you own** from your Steam library, with logos (or a letter tile when Steam has none), filters, achievement completion badges, sorting (by name or by completion) and options to hide completed games and games without achievements
2. **Locks and unlocks achievements** and edits statistics for any of those games
3. **Schedules unlocks** at the same pace as another player's recorded unlock times
4. **Follows the Windows theme** (or a light or dark theme you choose) with a Windows 11 style look and Fluent icons
5. **Runs fully portable**: copy or move the folder and your settings and schedules go with it

## ⚙️ Requirements

### Windows
- **Windows 10 or 11** with **.NET Framework 4.8** (built in to current versions)
- **The [Steam client](https://store.steampowered.com/about/)**, running and logged in
- **Internet connection** for the game list, logos, icons and schedule sources
- **A writable folder** for SAM (not inside `C:\Program Files` and not the Steam folder)

### Building from source
- **.NET 10 SDK** (`dotnet`) on Windows, Linux or WSL, or **Visual Studio 2022**. The .NET Framework 4.8 reference assemblies are downloaded automatically; the tests also need the .NET 10 SDK

## 🚀 Quick Start

For detailed installation, verification, updating and uninstallation steps, see the [Installation Guide](docs/INSTALLATION_GUIDE.md).

### Windows Installation

1. **Download or build** SAM (see [Building](#%EF%B8%8F-building)) and put the folder anywhere writable, for example:
   ```
   C:\Tools\SteamAchievementManager\
   ```

2. **Start Steam** and log in.

3. **Run the picker:**
   ```cmd
   SAM.Picker.exe
   ```

4. **Choose a game.** Its achievements and statistics open in a separate window (`SAM.Game.exe`).

### Usage

![A game's achievements: icons, unlock times, the All, Locked and Unlocked chips, Lock all, Invert and Unlock all, and Commit changes](docs/images/game-achievements.png)

| Task | How |
|------|-----|
| Find a game | Type its name or app ID in **Search by name or app ID**, or use the **Games**, **Demos**, **Mods** and **Other** chips to choose which kinds are shown. A game whose app ID you type is shown even when a chip or a hide option would hide it, and **Enter** opens it |
| Open a game not in the list | Type its app ID in the search box and press **Enter**, or choose **Add game**, enter its app ID and choose **Add** |
| Sort your library | **Sort** button in the picker: Name (A to Z or Z to A), or Completion (highest or lowest first). Completion is known for games you've opened in SAM or viewed in the Steam library; the rest are listed after them |
| Hide finished games | The **Hide completed** chip hides games with every achievement unlocked; the count under **Library** says how many are hidden. Games whose completion isn't known stay visible. SAM remembers the choice |
| Hide games without achievements | The **Hide no achievements** chip (on until you switch it off) hides soundtracks, tools and other apps Steam lists without achievements; the count under **Library** says how many are hidden. Games SAM hasn't seen the achievements of yet stay visible. SAM remembers the choice |
| Reload your library | Refresh button (↻) in the picker |
| Lock or unlock achievements | Tick them, or use the **Lock all**, **Invert** or **Unlock all** buttons (they apply to the achievements shown; the tooltip says how many each would change, and a button with nothing to change is greyed out), then **Commit changes**. The **All**, **Locked** and **Unlocked** chips show how many there are, counting the ticks you haven't committed. Ticks are kept when you change the filter, and **Commit changes** commits them all, shown or not |
| Undo changes before committing | **Discard** puts every tick and statistic back as Steam has them (asks to confirm). Refresh and closing the window also ask before throwing pending changes away |
| Show only some achievements | The **All**, **Locked** and **Unlocked** chips, or type in **Filter achievements** (matches names, API names and descriptions) |
| Group achievements by DLC | The **By DLC** chip (shown for games whose achievements Steam splits into sets) lists the base game first, then each DLC under its own heading with its progress, as the Steam library does. SAM remembers the choice. Achievements in DLC you don't own, and archived ones, show **Can't be unlocked**: Steam refuses them, so SAM leaves them locked and the schedule skips them |
| Edit statistics | Open **Statistics**, tick the confirmation box, edit values, then **Commit changes** |
| Undo everything for a game | **Reset** (achievements and/or statistics; asks to confirm) |
| Reload a game from Steam | Refresh button (↻) in the game window |
| Schedule unlocks | The **Schedule** tab in the game window (see [Scheduling Achievements](#scheduling-achievements)) |
| See all schedules | The **Schedules** button (clock) in the picker lists every schedule, with the queue (see [The Schedules window](#the-schedules-window)) |
| Change the theme | Palette button at the top of either window |

### Scheduling Achievements

Scheduling unlocks a game's achievements at the same pace as another player.

1. Open a game and select the **Schedule** tab, beside **Achievements** and **Statistics**. It opens once the game's achievements have loaded and there are no uncommitted changes.
2. Enter a Steam Community or Steam Hunters profile URL (`/id/...` or `/profiles/...`) and choose **Load player** (or press **Enter**). Check the player's name and Steam ID shown under the list; Steam Hunters vanity URLs are resolved as Steam Community vanity URLs. No Steam Web API key is needed, but Steam must be able to retrieve the player's achievements. To find a player, choose **Find players**: it opens the Steam Hunters list of players who completed the game in your browser.
3. Review the scheduled and skipped achievements, then choose **Start / resume**, or **Save paused** to keep it without starting it (it doesn't resume by itself until you choose **Start / resume**). **Pause** stops it and **Delete schedule** removes it. Under the status line, a bar shows how many of the schedule's achievements are unlocked. To follow another player instead, choose **New schedule**: the saved schedule stays (in its place in the queue too) until you start or save the new one, and **Cancel** goes back to it. If another schedule is already running, a new one waits in the queue by default (see [Queue or run several at once](#queue-or-run-several-at-once)).

![The Schedule tab with a player loaded: five achievements to unlock at that player's pace, long gaps shortened to a 10-minute break, the already unlocked ones skipped, and the player's name and Steam ID](docs/images/schedule-preview.png)

#### Timing

- The first achievement unlocks immediately. Later ones follow the source player's intervals, including time spent on skipped achievements.
- Achievements that are already unlocked, protected, in DLC you don't own, archived, or have no recorded unlock time are skipped. Simultaneous unlocks are ordered by achievement ID.
- Under **Wait adjustment**, gaps longer than a threshold (default 6 hours) can be replaced with a short break (default 10 minutes), and all other waits can be sped up by a multiplier. Adjusted waits show the original in brackets, and a summary line shows the total wait (and the unadjusted total) and the longest single wait.
- While paused, double-click an achievement to edit its wait (at least 5 seconds; the first may be 0). Edited waits override the break and speed settings and are marked "edited". **Reset to automatic** or **Reset edited waits** restores them. Unlocked achievements and the order cannot be edited.
- Click a column header to sort; click again to reverse. Skipped entries stay at the bottom.

#### Running and resuming

A started schedule runs until it is paused, deleted, completed, or stopped by a Steam error. Steam and SAM must be running for it to progress.

- A running schedule keeps going while you use the **Achievements** or **Statistics** tab; achievements it unlocks are ticked there as they happen.
- Closing the game window or SAM saves progress. Starting SAM reopens the game window for every schedule that was still running, and the schedule resumes. Time while SAM is closed does not count towards the wait.
- A schedule stopped by **Pause** or a Steam error must be resumed manually.
- While a schedule waits in the queue, its **Schedule** tab has **Run now**, **Run alongside** and **Take out of queue** in place of **Start / resume** (see [Queue or run several at once](#queue-or-run-several-at-once)).
- Each game has one window: opening a game that is already open brings its window to the front.

#### The Schedules window

The **Schedules** button (clock) in the picker opens a list of every schedule for your Steam account: the game, the
player it follows, its state, how far it has got and when the next achievement unlocks. It refreshes every two seconds.

![The Schedules window: Ashen Orchard running as the queue's schedule, two games queued behind it, one running alongside, one paused and one complete](docs/images/schedules.png)

- **Start / resume**, **Pause** and **Delete** work on the selected schedule, as in its game's **Schedule** tab. A schedule whose game window is open is changed there; otherwise SAM changes its file and opens the game window when it should run.
- **Open game** opens (or brings forward) the game's window. Double-clicking a row, or pressing **Enter** on it, does the same.
- **Next unlock** is worked out from the progress saved every 30 seconds, so it can be up to half a minute out.

#### Queue or run several at once

The chips at the top of the **Schedules** window choose what happens when you start a schedule while another is running:

| Setting | Starting another schedule |
| :--- | :--- |
| **One at a time** (default) | Puts it in the **queue**, so unlocks follow one game like a single player |
| **Several at once** | Runs it alongside the others |
| **Ask each time** | Asks whether to **Queue it** or **Run alongside** |

- The queue runs one schedule at a time (marked **Now**). When it completes or is deleted, the first queued one starts by itself, opening its game window, and its first achievement unlocks right away.
- Schedules run **alongside** sit outside the queue: they don't hold it up, and finishing them doesn't move it on.
- **Pausing** the queue's schedule, or a Steam error, holds the queue until it's resumed. **Pausing** a queued schedule takes it out of the queue.
- Queued games have **Run now**, **Run alongside**, **Move up** and **Move down** in the **Schedules** window; **Run now**, **Run alongside** and **Take out of queue** are also on the game's own **Schedule** tab. **Run now** takes the queue's place and puts the queue's schedule back at number 1, paused where it left off. **Move up** on number 1 does the same, after asking; **Move down** on the queue's schedule swaps it with number 1.
- Switching to **Several at once** starts the whole queue alongside. Switching back to **One at a time** leaves running schedules running; only new starts are queued.
- When a schedule completes, its game window starts the next queued one, even with the library closed. The library and the **Schedules** window also start it if that was missed (for example, the window was closed at that moment).
- The setting and the queue are kept per Steam account in `data\schedules\<account>.queue.xml`.

## 🏗️ Architecture Diagram

```
User runs SAM.Picker.exe
        ↓
Finds the Steam install (registry) and loads steamclient.dll
        ↓
Downloads the game list (cached in cache\games.xml; reused when unchanged or offline)
        ↓
Keeps the games your Steam account owns and loads their logos (cache\logos)
        ↓
Reopens the game window for any schedule left running, and starts the next queued one if its turn has come
        ↓
User picks a game → SAM.Picker starts SAM.Game.exe <app ID>
        ↓
SAM.Game connects to Steam as that game and reads its stats schema from Steam's appcache
        ↓
User changes achievements / statistics, or runs a schedule (data\schedules)
        ↓
Changes are stored through Steam
```

## 📁 Directory Structure

After first run, the SAM folder looks like this:

```
SteamAchievementManager/
├── SAM.Picker.exe                      (Game picker - start here)
├── SAM.Game.exe                        (Achievements and statistics window)
├── SAM.API.dll                         (Steam client wrapper)
├── *.exe.config, *.pdb                 (Runtime settings and debug symbols)
├── data/                               (Your data - keep when updating)
│   ├── theme.txt                       (Theme choice)
│   ├── library-sort.txt                (Library order)
│   ├── hide-completed.txt              (Hide completed games on or off)
│   ├── hide-no-achievements.txt        (Hide games without achievements on or off)
│   ├── group-by-dlc.txt                (Group achievements by DLC on or off)
│   ├── update-check.txt                (Update check: on or off, and when it last asked GitHub)
│   └── schedules/                      (One schedule per Steam account and game, and each account's queue)
└── cache/                              (Downloads - safe to delete)
    ├── games.xml                       (Game list, with games.xml.meta)
    ├── logos/                          (Game logos, and .missing notes for games Steam has none for)
    └── icons/                          (Achievement icons, one folder per game)
```

To update SAM, replace the program files and keep `data/`. Files from older versions (in `%LOCALAPPDATA%\SteamAchievementManager`, or loose in the SAM folder) are moved into place the first time SAM starts.

## 🧩 Components

### 1. **SAM.Picker.exe** - Game Picker
- **Platform:** Windows (.NET Framework 4.8, x86)
- **Features:**
  - Lists owned games as a fast, scrollable wall of logos, with a letter tile for any game whose art can't be loaded
  - Filters by name and type, hides completed games, and adds games by app ID
  - Resumes schedules that were running when SAM closed
  - Says when a newer release is out (see [Update Check](#update-check))
  - Shows every schedule and the queue in the **Schedules** window
- **Best for:** Starting SAM and choosing a game

### 2. **SAM.Game.exe** - Achievements and Statistics
- **Platform:** Windows (.NET Framework 4.8, x86)
- **Features:**
  - Locks, unlocks and filters achievements; edits statistics
  - Commits, refreshes and resets through Steam
  - Hosts the achievement scheduler, and starts the next queued schedule when one finishes
  - One window per game: opening it again brings the open window forward
- **Best for:** Working on one game (started by the picker)

### 3. **SAM.API** - Steam Client Wrapper
- **Platform:** Windows
- **Features:**
  - Loads `steamclient.dll` from the Steam install and wraps its interfaces and callbacks
- **Best for:** Shared by both executables

### 4. **SAM.UI** - Shared Interface
- **Platform:** Windows
- **Features:**
  - Theme and palette, Windows 11 style controls, themed message boxes, slim scroll bars and animation helpers
  - Loads the window icons embedded in each exe (`Embedded.cs`)
  - Portable file locations (`AppPaths.cs`), the shared HTTP client (`Http.cs`) and invariant-culture formatting (`InvariantShorthand.cs`)
- **Best for:** Compiled into both executables

### 5. **SAM.Tests** - Tests
- **Platform:** .NET 10
- **Features:**
  - Covers schedule timing, wait adjustment, auto-resume, sorting, palette, KeyValue parsing, game art cropping and letter tiles, and the messages for games Steam has no stats for
- **Best for:** Checking changes before a build

## ⚙️ Configuration

### Theme

Use the palette button at the top of either window to choose **Use system setting**, **Light** or **Dark**. The choice is stored in `data\theme.txt`; if the SAM folder is read-only, the choice lasts until SAM closes.

### Schedule Wait Adjustment

Open **Wait adjustment** in the **Schedule** tab to set the long-gap threshold, the break that replaces it and the speed multiplier. The settings are saved with each schedule.

### Update Check

Release builds ask GitHub for the latest release when the library starts, at most once a day, and show **Version X is
available** under **Library** when there is a newer one. The link opens the release page; nothing is downloaded or
installed. **Don't check again** turns it off, as does `check-for-updates = false` in `data\update-check.txt`, where SAM
also keeps when it last checked. Local builds (version x.y.0) never check, and a failed check stays silent.

### Clearing Downloads

Delete `cache\` (or any folder inside it) to free space or force fresh downloads. SAM downloads what it needs again.

## 🐛 Troubleshooting

### "Steam is not running"

**Problem:** SAM shows "Steam is not running. Please start Steam then run this tool again."

**Solutions:**
1. **Start Steam and log in**, then run SAM again.
2. **Family Sharing:** a shared game can be locked while the owner's account is playing a game. Try again later.

### "This tool declines to being run from the Steam directory"

**Problem:** SAM refuses to start.

**Solution:** Move the SAM folder out of the Steam install folder.

### Settings or schedules are not saved

**Problem:** The theme resets after closing, or schedules don't resume.

**Solutions:**
1. **Make sure the SAM folder is writable** (avoid `C:\Program Files` and read-only drives).
2. **Check that `data\` exists** next to `SAM.Picker.exe` after a run.

### "You don't own that game"

**Problem:** **Add Game** refuses an app ID.

**Solution:** SAM only works on games owned by (or shared with) the logged-in Steam account.

### Game list or logos are missing

**Problem:** The picker is empty, or cards show a letter instead of the game's logo.

**Solutions:**
1. **Check the internet connection**; the cached list in `cache\games.xml` is used when the download fails.
2. **Choose the refresh button (↻)** in the picker to reload your library.
3. **A letter tile** means no logo could be loaded. SAM tries the game's small logo, then its store header at two addresses. If the download only failed for a moment, the logo is tried again when the card comes back into view a minute later. If Steam has no art for the game, SAM notes that in `cache\logos` and checks again after a day.
4. **Delete `cache\logos`** to download every logo again straight away.

### "This game has no achievements or stats"

**Problem:** A game window opens with no achievements, or says Steam returned no stats for the game.

**Solution:** Your library also lists free licences, tools, soundtracks and other apps, and most of them have no achievements or stats, so there is nothing to change. The message says why Steam gave nothing, with Steam's result code: no stats for the game, not owned by this account, or no answer in time (try **Refresh**). Once SAM or the Steam library has seen a game without achievements, its card in the library shows **No achievements**.

### Schedule confirmation is delayed

**Problem:** A scheduled unlock isn't confirmed by Steam.

**Solution:** Steam can reject or rate-limit updates. Restart SAM and check the achievement state before resuming the schedule.

## 🔒 Security

- **No installation:** SAM writes nothing to the registry, and nothing to `%LOCALAPPDATA%` apart from moving files left there by older versions into its own folder once. It only reads the Steam install path and the Windows light/dark setting from the registry.
- **Local storage:** Settings, schedules and caches stay in the SAM folder.
- **No credentials:** SAM uses the running Steam client; it never asks for a password or a Steam Web API key.
- **Network use:** The game list from `gib.me`, logos and icons from Steam's CDNs, and public profile data from Steam Community for schedules.
- **Leaderboard rules:** Automated or edited unlocks may violate Steam Hunters or other leaderboard rules.

To report a vulnerability privately, see the [Security Policy](SECURITY.md).

### Automated Checks

- CI builds SAM on Windows with warnings treated as errors, runs the tests, and checks that the portable folder holds only SAM's own files.
- CodeQL scans the C# code and the GitHub Actions workflows on pushes, pull requests, and weekly. Alerts appear in the repository's Security tab; code scanning must be enabled for the repository, and CodeQL default setup disabled when using this advanced workflow.
- A weekly health check confirms the services SAM downloads from (game list, Steam CDNs, Steam Community) are reachable, and opens an issue when one fails.
- Each push to `master` that changes the apps builds a versioned release with the portable zip and its SHA-256 checksum.
- Dependabot keeps the GitHub Actions (and any NuGet packages) up to date.

## 🛠️ Building

Open `SAM.sln` in Visual Studio, or build from the repository root:

```
dotnet build SAM.sln -c Release -p:Platform=x86
```

Everything a build makes goes in `dist\`: release builds to `dist\SteamAchievementManager\` (the portable SAM folder) and debug builds to `dist\SteamAchievementManager-Debug\`. Run the tests with the .NET 10 SDK:

```
dotnet run --project SAM.Tests/ScheduleTests.csproj
```

### Screenshots

The screenshots in `docs/images/` come from demo data, not a real account. `tools/Screenshots/` builds SAM's own
library and game windows from their source, with a stand-in for Steam and the network that serves made-up
games, achievements, art and players, so nothing talks to Steam or goes online. It takes the ones in this file and the
[Gallery](docs/GALLERY.md)'s (in `docs/images/gallery/`). After a change to the windows, retake them from WSL (the
windows open briefly on the Windows desktop):

```bash
tools/Screenshots/take.sh
```

On Windows, build `tools\Screenshots\Screenshots.csproj` and run `tools\Screenshots\bin\SamScreenshots.exe`.

## 📚 File Reference

| File | Purpose | Platform |
|------|---------|----------|
| `SAM.sln` | Solution (SAM.Picker, SAM.Game, SAM.API) | Windows |
| `SAM.Picker/` | Game picker (`SAM.Picker.exe`) | Windows |
| `SAM.Game/` | Achievements, statistics and scheduler (`SAM.Game.exe`) | Windows |
| `SAM.API/` | Steam client wrapper (`SAM.API.dll`) | Windows |
| `SAM.UI/` | Shared theme, controls and file locations | Windows |
| `SAM.Tests/` | Tests | .NET 10 |
| `.github/ISSUE_TEMPLATE/config.yml` | Issue chooser settings and support links | All |
| `.github/ISSUE_TEMPLATE/bug_report.yml` | Form for reporting bugs | All |
| `.github/ISSUE_TEMPLATE/feature_request.yml` | Form for feature requests and build issues | All |
| `.github/workflows/ci.yml` | Build, tests and portable-output check | Windows |
| `.github/workflows/codeql.yml` | CodeQL security analysis | Windows |
| `.github/workflows/release.yml` | Versioned releases with the portable zip | Windows |
| `.github/workflows/issue_triage.yml` | Labels and acknowledges new bug reports | All |
| `.github/workflows/source_health.yml` | Weekly check of the services SAM downloads from | All |
| `.github/dependabot.yml` | Weekly dependency updates | All |
| `docs/INSTALLATION_GUIDE.md` | Installation, verification, updating and uninstallation | All |
| `docs/GALLERY.md` | Screenshots of every part of SAM | All |
| `docs/images/` | Screenshots used in the README, guide and gallery | All |
| `tools/Screenshots/` | Retakes the screenshots from demo data (see [Screenshots](#screenshots)) | Windows |
| `dist/` | Build output: `SteamAchievementManager/` (the portable SAM folder) and `SteamAchievementManager-Debug/` | Windows |
| `CONTRIBUTING.md` | Commit message conventions and checks to run | All |
| `SECURITY.md` | How to report a vulnerability privately | All |
| `.editorconfig` | Line endings, indentation and encoding for editors | All |
| `LICENSE.txt` | zlib License | All |
| `README.md` | This file | All |

## 📄 License

This project is licensed under the **zlib License**. See [LICENSE.txt](LICENSE.txt) file for details.

## 🤝 Contributing

To report issues or suggest improvements:

1. **Check existing issues:** [https://github.com/hemiipatu/SteamAchievementManager/issues](https://github.com/hemiipatu/SteamAchievementManager/issues)
2. **Submit a new issue:** [https://github.com/hemiipatu/SteamAchievementManager/issues/new/choose](https://github.com/hemiipatu/SteamAchievementManager/issues/new/choose)
3. **Provide details:**
   - Windows version
   - Which window was open (`SAM.Picker.exe` or `SAM.Game.exe`) and the game's app ID
   - Full error message or description of unexpected behavior
   - Steps to reproduce the issue

## 🔗 Related Resources

- [Original Steam Achievement Manager](https://github.com/gibbed/SteamAchievementManager)
- [Steam Client](https://store.steampowered.com/about/)
- [Steam Hunters](https://steamhunters.com/)
- [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48)

---

**Last Updated:** December 2026

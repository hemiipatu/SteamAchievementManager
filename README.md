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

![The library: search, what to show and the sort order in a column on the left, beside game logos with completion badges and bars, and letter tiles for games without art](docs/images/games-list.png)

More screenshots, including the welcome card, dark mode, sorting with completed games hidden, changes waiting to be committed, the Schedule tab, waiting for Steam and a game without achievements, are in the [Gallery](docs/GALLERY.md).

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
- **.NET 10 SDK** or newer (`dotnet`) on Windows, Linux or WSL, or **Visual Studio 2022**. The .NET Framework 4.8 reference assemblies are downloaded automatically; the tests also need the .NET 10 SDK or newer

## 🚀 Quick Start

For detailed installation, verification, updating and uninstallation steps, see the [Installation Guide](docs/INSTALLATION_GUIDE.md).

### Windows Installation

1. **Download or build** SAM (see [Building](#%EF%B8%8F-building)) and put the folder anywhere writable, for example:
   ```
   C:\Tools\SteamAchievementManager\
   ```

2. **Start Steam** and log in. (If Steam isn't running yet, SAM offers to start it and carries on by itself once Steam is ready.)

3. **Run the library:**
   ```cmd
   SAM.Picker.exe
   ```

4. **Choose a game.** Its achievements and statistics open in a separate window (`SAM.Game.exe`). The first time, a welcome card in the library explains the three steps; choose **Got it** to close it.

### Usage

![A game's achievements: progress, the Show options and Change everything shown in a column on the left, beside the filter and the list](docs/images/game-achievements.png)

Each window has the same layout: tabs under the title, a column on the left with that tab's options and actions, and the list beside it. Things you need now and then (reload, reset, theme, help) are in the **···** menu at the top right.

| Task | How |
|------|-----|
| Find a game | Type its name or app ID in **Search name or app ID**, or tick **Games**, **Demos**, **Mods** and **Other** under **Show** (the number beside each says how many you have). A game whose app ID you type is shown even when a filter would hide it, and **Enter** opens it |
| Open a game not in the list | Type its app ID in the search box and press **Enter** (or choose **Add game by app ID…** in the **···** menu, which takes you there) |
| See your overall progress | The card at the top of the library adds up the achievements you've unlocked across every game whose progress SAM knows (games you've opened in SAM or viewed in the Steam library), with a bar, and says how many of those games are complete |
| Sort your library | **Sort by** in the library: Name (A to Z or Z to A), or Completion (highest or lowest first). Completion is known for games you've opened in SAM or viewed in the Steam library; the rest are listed after them |
| Hide finished games | Tick **Completed games** under **Hide**; the count under **Library** says how many are hidden. Games whose completion isn't known stay visible. SAM remembers the choice |
| Hide games without achievements | Tick **Games without achievements** under **Hide** (on until you switch it off) to leave out soundtracks, tools and other apps Steam lists without achievements. Games SAM hasn't seen the achievements of yet stay visible. SAM remembers the choice. **Reset filters** puts every filter back to the start |
| Reload your library | **Reload library** in the **···** menu, or **F5** |
| Lock or unlock achievements | Tick them, or use **Unlock**, **Lock** or **Invert** under **Change everything shown** (they apply to the achievements shown and leave protected ones alone; the tooltip says how many each would change). A card then lists what will change: choose **Commit** to send it to Steam. SAM asks you to check the list first. Ticks are kept when you change the filter, and **Commit** sends them all, shown or not |
| Undo a commit | For 5 minutes after committing, the card says what changed and offers **Revert**. Achievements you locked unlock again with today's date, not their first unlock date, and statistics Steam only lets go up stay as they are |
| Undo changes before committing | **Discard** on the changes card puts every tick and statistic back as Steam has them (asks to confirm). Reloading and closing the window also ask before throwing pending changes away |
| Show only some achievements | **All**, **Locked** or **Unlocked** under **Show** (the numbers count the ticks you haven't committed), or type in **Filter achievements** (matches names, API names and descriptions) |
| Group achievements by DLC | The **Group by DLC** switch (shown for games whose achievements Steam splits into sets) lists the base game first, then each DLC under its own heading with its progress, as the Steam library does. SAM remembers the choice. Achievements in DLC you don't own, and archived ones, show **Can't be unlocked**: Steam refuses them, so SAM leaves them locked and the schedule skips them |
| Edit statistics | Open **Statistics**, turn on **Edit values**, edit them, then **Commit** on the **Achievements** tab's changes card (or **Ctrl+S**) |
| Undo everything for a game | **Reset game…** in the **···** menu (achievements and/or statistics; asks to confirm) |
| Reload a game from Steam | **Reload from Steam** in the **···** menu, or **F5** |
| Schedule unlocks | The **Schedule** tab in the game window (see [Scheduling Achievements](#scheduling-achievements)) |
| See all schedules | The **Schedules** tab in the library lists every schedule, with the queue (see [The Schedules tab](#the-schedules-tab)). While schedules run, the tab says how many |
| Change the theme | **Theme…** in the **···** menu of either window |
| Get help | **Help** in the **···** menu, or **F1**; **Keyboard shortcuts** (**Ctrl+/**) lists the keys |

#### Keyboard shortcuts

| Key | Library | Game window |
| :--- | :--- | :--- |
| **Ctrl+F** | Search your library | Filter achievements |
| **Enter** | Open the selected game | |
| **Space** | | Tick or untick the selected achievement |
| **Ctrl+S** | | Commit changes |
| **Esc** | Clear the search | Clear the filter |
| **F5** | Reload your library | Reload from Steam |
| **Ctrl+1**, **Ctrl+2**, **Ctrl+3** | Library, Schedules | Achievements, Statistics, Schedule |
| **F1** | Help | Help for the open tab |
| **Ctrl+/** | The list of shortcuts | The list of shortcuts |

#### Accessibility

- Every control has a name screen readers read out, the game and achievement lists read each entry with its state, and SAM announces results such as search counts and commits.
- With Windows high contrast on, SAM uses your contrast theme's colours, and states are always written out, never shown by colour alone.
- Text follows the Windows **Text size** setting, and the keyboard focus is always shown with a ring.
- Each window remembers its size and the tab you had open.

### Scheduling Achievements

Scheduling unlocks a game's achievements at the same pace as another player.

1. Open a game and select the **Schedule** tab, beside **Achievements** and **Statistics**. It opens once the game's achievements have loaded and there are no uncommitted changes.
2. Under **Follow a player**, paste a Steam Community or Steam Hunters profile link (`/id/...` or `/profiles/...`) and choose **Load player** (or press **Enter**). The **Following** card then shows the player's name and Steam ID; Steam Hunters vanity URLs are resolved as Steam Community vanity URLs. No Steam Web API key is needed, but Steam must be able to retrieve the player's achievements. To find a player, choose **Find players**: it opens the Steam Hunters list of players who completed the game in your browser.
3. Check the list (each achievement with their unlock time and the wait before it), then choose **Start** in the status card. The status card always shows the one action that fits (**Start**, **Resume**, **Pause** or **Run now**); the rest (**Save paused**, **Delete schedule**, **New schedule**, **Reset edited waits** and the queue's actions) are in its **···** menu. **Save paused** keeps a schedule without starting it (it doesn't resume by itself until you choose **Resume**). The bar shows how many of the schedule's achievements are unlocked. To follow another player instead, choose **New schedule**: the saved schedule stays (in its place in the queue too) until you start or save the new one, and **Cancel** goes back to it. If another schedule is already running, a new one waits in the queue by default (see [Queue or run several at once](#queue-or-run-several-at-once)).

![The Schedule tab with a player loaded: who it follows, the timing and the status card on the left; five achievements to unlock at that player's pace, long gaps shortened to a 10-minute break, and the skipped ones folded into one row](docs/images/schedule-preview.png)

#### Timing

- The first achievement unlocks immediately. Later ones follow the source player's intervals, including time spent on skipped achievements.
- Achievements that are already unlocked, protected, in DLC you don't own, archived, or have no recorded unlock time are skipped. They are folded into one row at the end of the list; choose it to see them and why each was skipped. Simultaneous unlocks are ordered by achievement ID.
- In the **Timing** card, **Shorten long gaps** replaces gaps longer than a threshold (default 6 hours) with a short break (default 10 minutes), and the other waits can run faster. **Change timing** shows the numbers. Adjusted waits show the original in brackets ("10 min (was 9 h 33 min)"), and the card says how long the whole schedule takes, and how long the player took.
- While paused, double-click an achievement to edit its wait (at least 5 seconds; the first may be 0). Edited waits override the break and speed settings and are marked "edited". **Reset to automatic** or **Reset edited waits** restores them. Unlocked achievements and the order cannot be edited.
- Click a column header to sort; click again to reverse. Skipped entries stay at the bottom.

#### Running and resuming

A started schedule runs until it is paused, deleted, completed, or stopped by a Steam error. Steam and SAM must be running for it to progress.

- A running schedule keeps going while you use the **Achievements** or **Statistics** tab; achievements it unlocks are ticked there as they happen.
- Closing the game window or SAM saves progress. Starting SAM reopens the game window for every schedule that was still running, and the schedule resumes. Time while SAM is closed does not count towards the wait.
- A schedule stopped by **Pause** or a Steam error must be resumed manually.
- While a schedule waits in the queue, its **Schedule** tab has **Run now**, with **Run alongside** and **Take out of queue** in the **···** menu, in place of **Start** (see [Queue or run several at once](#queue-or-run-several-at-once)).
- Each game has one window: opening a game that is already open brings its window to the front.

#### The Schedules tab

The **Schedules** tab beside **Library** lists every schedule for your Steam account: the game and the player it
follows, its state, how far it has got and when the next achievement unlocks. It refreshes every two seconds.

![The Schedules tab: Ashen Orchard running as the queue's schedule, two games queued behind it, one running alongside, one paused and one complete; the selected one's actions on the left](docs/images/schedules.png)

- The **Selected** card on the left acts on the selected schedule: the action that fits it (**Start**, **Resume**, **Pause** or **Run now**), **Open**, and a **···** menu with the rest (**Run alongside**, **Move up**, **Move down**, **Take out of queue**, **Delete schedule…**). A schedule whose game window is open is changed there; otherwise SAM changes its file and opens the game window when it should run.
- **Open** opens (or brings forward) the game's window. Double-clicking a row, or pressing **Enter** on it, does the same.
- **Next unlock** is worked out from the progress saved every 30 seconds, so it can be up to half a minute out.

#### Queue or run several at once

**When one starts while another runs**, on the left of the **Schedules** tab, chooses what happens when you start a schedule while another is running:

| Setting | Starting another schedule |
| :--- | :--- |
| **One at a time (queue it)** (default) | Puts it in the **queue**, so unlocks follow one game like a single player |
| **Several at once** | Runs it alongside the others |
| **Ask each time** | Asks whether to **Queue it** or **Run alongside** |

- The queue runs one schedule at a time (marked **Running**; the queued ones **Queued · 1**, **Queued · 2** and so on). When it completes or is deleted, the first queued one starts by itself, opening its game window, and its first achievement unlocks right away.
- Schedules run **alongside** sit outside the queue: they don't hold it up, and finishing them doesn't move it on.
- **Pausing** the queue's schedule, or a Steam error, holds the queue until it's resumed. **Pausing** a queued schedule takes it out of the queue.
- Queued games have **Run now**, **Run alongside**, **Move up** and **Move down** in the **Schedules** tab; **Run now**, **Run alongside** and **Take out of queue** are also on the game's own **Schedule** tab. **Run now** takes the queue's place and puts the queue's schedule back at number 1, paused where it left off. **Move up** on number 1 does the same, after asking; **Move down** on the queue's schedule swaps it with number 1.
- Switching to **Several at once** starts the whole queue alongside. Switching back to **One at a time** leaves running schedules running; only new starts are queued.
- When a schedule completes, its game window starts the next queued one, even with the library closed. The library and its **Schedules** tab also start it if that was missed (for example, the window was closed at that moment).
- The setting and the queue are kept per Steam account in `data\schedules\<account>.queue.xml`.

## 🏗️ Architecture Diagram

```
User runs SAM.Picker.exe
        ↓
Finds the Steam install (registry) and loads steamclient.dll (waiting for Steam if it isn't running yet)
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
├── *.exe.config                        (Runtime settings)
├── LICENSE.txt, CHANGES.txt            (Licence and recent changes, in release zips)
├── *.pdb                               (Debug symbols, only when you build SAM yourself)
├── data/                               (Your data - keep when updating)
│   ├── theme.txt                       (Theme choice)
│   ├── library-sort.txt                (Library order)
│   ├── hide-completed.txt              (Hide completed games on or off)
│   ├── hide-no-achievements.txt        (Hide games without achievements on or off)
│   ├── group-by-dlc.txt                (Group achievements by DLC on or off)
│   ├── welcome-seen.txt                (The library's welcome card was closed)
│   ├── library-window.txt, game-window.txt  (Window sizes)
│   ├── library-tab.txt, game-tab.txt   (The tab each window last showed)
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
  - Shows every schedule and the queue in the **Schedules** tab
  - Waits for Steam, with the option to start it, when Steam isn't running
- **Best for:** Starting SAM and choosing a game

### 2. **SAM.Game.exe** - Achievements and Statistics
- **Platform:** Windows (.NET Framework 4.8, x86)
- **Features:**
  - Locks, unlocks and filters achievements; edits statistics
  - Checks what will change before committing, and can revert a commit for 5 minutes
  - Commits, reloads and resets through Steam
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
  - Theme and palette (including Windows high contrast), Windows 11 style controls, the left-column cards (`Panes.cs`), themed message boxes, slim scroll bars and animation helpers
  - Screen reader announcements (`Announce.cs`) and small remembered settings such as window sizes (`Settings.cs`)
  - Loads the window icons embedded in each exe (`Embedded.cs`)
  - Downloaded icons and logos kept on disk (`ImageFiles.cs`), portable file locations (`AppPaths.cs`), the shared HTTP client (`Http.cs`) and invariant-culture formatting (`InvariantShorthand.cs`)
- **Best for:** Compiled into both executables

### 5. **SAM.Tests** - Tests
- **Platform:** .NET 10
- **Features:**
  - Covers schedule timing, wait adjustment, auto-resume, the queue, achievement sets, the update check, sorting, palette, KeyValue parsing, game art cropping and letter tiles, and the messages for games Steam has no stats for
- **Best for:** Checking changes before a build

## ⚙️ Configuration

### Theme

Choose **Theme…** in the **···** menu of either window to pick **Use system setting**, **Light** or **Dark**. The choice is stored in `data\theme.txt`; if the SAM folder is read-only, the choice lasts until SAM closes.

### Schedule Wait Adjustment

Choose **Change timing** in the **Timing** card of the **Schedule** tab to set the long-gap threshold, the break that replaces it and how much faster the other waits run. The settings are saved with each schedule.

### Update Check

Release builds ask GitHub for the latest release when the library starts, at most once a day, and show **Version X is
available** under **Library** when there is a newer one. The link opens the release page; nothing is downloaded or
installed. **Don't check again** turns it off, as does `check-for-updates = false` in `data\update-check.txt`, where SAM
also keeps when it last checked. Local builds (version x.y.0) never check, and a failed check stays silent.

### Clearing Downloads

Delete `cache\` (or any folder inside it) to free space or force fresh downloads. SAM downloads what it needs again.

## 🐛 Troubleshooting

### "Steam is not running"

**Problem:** The library shows **Steam isn't running** instead of your games (or a game window says Steam is not running).

**Solutions:**
1. **Choose Start Steam** (or start it yourself) and log in. The library window carries on by itself as soon as Steam is ready; a game window has to be opened again.
2. **Family Sharing:** a shared game can be locked while the owner's account is playing a game. Try again later.

### "SAM can't run from inside the Steam folder"

**Problem:** SAM refuses to start.

**Solution:** Move the SAM folder out of the Steam install folder.

### Settings or schedules are not saved

**Problem:** The theme resets after closing, or schedules don't resume.

**Solutions:**
1. **Make sure the SAM folder is writable** (avoid `C:\Program Files` and read-only drives).
2. **Check that `data\` exists** next to `SAM.Picker.exe` after a run.

### "You don't own that game"

**Problem:** Typing an app ID in the search box and pressing **Enter** says the app isn't in your Steam library.

**Solution:** SAM only works on games owned by (or shared with) the logged-in Steam account.

### Game list or logos are missing

**Problem:** The picker is empty, or cards show a letter instead of the game's logo.

**Solutions:**
1. **Check the internet connection**; the cached list in `cache\games.xml` is used when the download fails.
2. **Choose Reload library** in the library's **···** menu (or press **F5**) to reload your library.
3. **A letter tile** means no logo could be loaded. SAM tries the game's small logo, then its store header at two addresses. If the download only failed for a moment, the logo is tried again when the card comes back into view a minute later. If Steam has no art for the game, SAM notes that in `cache\logos` and checks again after a day.
4. **Delete `cache\logos`** to download every logo again straight away.

### "This game has no achievements or stats"

**Problem:** A game window opens with no achievements, or says Steam returned no stats for the game.

**Solution:** Your library also lists free licences, tools, soundtracks and other apps, and most of them have no achievements or stats, so there is nothing to change. The message says why Steam gave nothing, with Steam's result code: no stats for the game, not owned by this account, or no answer in time (try **Reload from Steam** in the **···** menu). Once SAM or the Steam library has seen a game without achievements, its card in the library shows **No achievements**.

### Schedule confirmation is delayed

**Problem:** A scheduled unlock isn't confirmed by Steam.

**Solution:** Steam can reject or rate-limit updates. Restart SAM and check the achievement state before resuming the schedule.

## 🔒 Security

- **No installation:** SAM writes nothing to the registry, and nothing to `%LOCALAPPDATA%` apart from moving files left there by older versions into its own folder once. It only reads the Steam install path and the Windows light/dark and text size settings from the registry.
- **Local storage:** Settings, schedules and caches stay in the SAM folder.
- **No credentials:** SAM uses the running Steam client; it never asks for a password or a Steam Web API key.
- **Network use:** The game list from `gib.me`, logos and icons from Steam's CDNs, and public profile data from Steam Community for schedules. Release builds also ask GitHub for the latest release (see [Update Check](#update-check)).
- **Leaderboard rules:** Automated or edited unlocks may violate Steam Hunters or other leaderboard rules.

To report a vulnerability privately, see the [Security Policy](SECURITY.md).

### Automated Checks

- CI builds SAM on Windows with warnings treated as errors, runs the tests, and checks that the portable folder holds only SAM's own files.
- CodeQL scans the C# code and the GitHub Actions workflows on pushes, pull requests, and weekly. Alerts appear in the repository's Security tab; code scanning must be enabled for the repository, and CodeQL default setup disabled when using this advanced workflow.
- A weekly health check confirms the services SAM downloads from (game list, Steam CDNs, Steam Community) are reachable, and opens an issue when one fails. While that issue is open it checks daily, and closes it once they all answer.
- Each push to `master` that changes the apps builds a versioned release with the portable zip and its SHA-256 checksum.
- Dependabot keeps the GitHub Actions (and any NuGet packages) up to date.

## 🛠️ Building

Open `SAM.sln` in Visual Studio, or build from the repository root:

```
dotnet build SAM.sln -c Release -p:Platform=x86
```

Everything a build makes goes in `dist\`: release builds to `dist\SteamAchievementManager\` (the portable SAM folder) and debug builds to `dist\SteamAchievementManager-Debug\`. Run the tests with the .NET 10 SDK or newer:

```
dotnet run --project SAM.Tests/ScheduleTests.csproj
```

### Screenshots

`docs/images/dark/` holds the same pictures in dark mode, for the website. `THEMES=dark` or `THEMES=light` in front of the command below takes only one set.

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
| `docs/site/` | Text for the project's [website](https://hemiipatu.github.io/) | All |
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
   - Full error message or description of unexpected behaviour
   - Steps to reproduce the issue

## 🔗 Related Resources

- [Original Steam Achievement Manager](https://github.com/gibbed/SteamAchievementManager)
- [Steam Client](https://store.steampowered.com/about/)
- [Steam Hunters](https://steamhunters.com/)
- [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48)

---

**Last Updated:** January 2027

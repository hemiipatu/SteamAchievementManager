# 📘 Installation Guide - Steam Achievement Manager

A step-by-step guide to install, verify, update and troubleshoot the portable Steam Achievement Manager (SAM).

## 📋 Table of Contents

1. [Requirements](#️-requirements)
2. [Installation](#-installation)
3. [Building from Source](#️-building-from-source)
4. [Verification Steps](#-verification-steps)
5. [Updating](#-updating)
6. [Troubleshooting](#-troubleshooting)
7. [Uninstallation](#️-uninstallation)
8. [Security Notes](#-security-notes)
9. [Support and Related Resources](#-support-and-related-resources)

---

## ⚙️ Requirements

### Prerequisites Checklist

- [ ] **Windows 10 or 11** with **.NET Framework 4.8** (built in to current versions)
- [ ] **The [Steam client](https://store.steampowered.com/about/)**, installed, running and logged in
- [ ] **Internet connection** for the game list, logos, icons and schedule sources
- [ ] **A writable folder** for SAM, not inside `C:\Program Files` and not inside the Steam folder

### What Gets Installed

This installation will:
- ✅ Put SAM's program files in a folder you choose
- ✅ Store settings, schedules and downloads in that same folder (`data\` and `cache\`)
- ✅ **NOT** write to the registry or to `%LOCALAPPDATA%` (files left there by older versions are moved into the SAM folder once)
- ✅ **NOT** change any achievement or statistic until you commit a change or start a schedule

---

## 🚀 Installation

### Step 1: Download SAM

Download `SteamAchievementManager-<version>.zip` from the
[latest release](https://github.com/hemiipatu/SteamAchievementManager/releases/latest), or build it yourself (see
[Building from Source](#️-building-from-source)).

### Step 2: Extract the Folder

Extract the zip anywhere writable, for example:

```
C:\Tools\SteamAchievementManager\
```

### Step 3: Start Steam

Start the Steam client and log in.

### Step 4: Run the Picker

```cmd
SAM.Picker.exe
```

### Step 5: Choose a Game

Pick a game from the list. Its achievements and statistics open in a separate window (`SAM.Game.exe`).

---

## 🛠️ Building from Source

### Requirements

- **.NET 10 SDK** or newer (`dotnet`) on Windows, Linux or WSL, or **Visual Studio 2022**
- The .NET Framework 4.8 reference assemblies are downloaded automatically

### Build

```
dotnet build SAM.sln -c Release -p:Platform=x86
```

Release builds go to `dist\SteamAchievementManager\` (the portable SAM folder). Run the tests with:

```
dotnet run --project SAM.Tests/ScheduleTests.csproj
```

---

## ✅ Verification Steps

### Check 1: The Picker Lists Your Games

`SAM.Picker.exe` shows the games your Steam account owns, with logos.

![The library window listing games with their logos and completion badges](images/games-list.png)

### Check 2: A Game Window Opens

Choosing a game opens `SAM.Game.exe` with its achievements and statistics.

### Check 3: Settings Are Saved

After closing SAM, a `data\` folder exists next to `SAM.Picker.exe`, and your theme choice is kept.

### Check 4: Live Test

Tick one locked achievement, choose **Commit 1 change** in the card on the left, confirm, and check it on your Steam profile. **Revert** in the same card puts it back within 5 minutes.

---

## 🔄 Updating

Release builds say **Version X is available** under **Library** when a newer release is out (checked at most once a
day); its link opens the release page.

1. Close SAM (a running schedule resumes when SAM starts again)
2. Replace the program files (`*.exe`, `*.dll`, `*.exe.config`) with the new version
3. **Keep the `data\` folder**: it holds your theme and schedules
4. `cache\` can be kept or deleted; SAM downloads what it needs again

---

## 🐛 Troubleshooting

### Issue 1: "Steam isn't running"

**Cause:** The Steam client isn't running or isn't logged in.

**Solution:** Choose **Start Steam** (or start it yourself) and log in. The library carries on by itself once Steam is ready.

---

### Issue 2: "SAM can't run from inside the Steam folder"

**Cause:** SAM is inside the Steam install folder.

**Solution:** Move the SAM folder somewhere else.

---

### Issue 3: Settings or Schedules Are Not Saved

**Cause:** The SAM folder is read-only (for example inside `C:\Program Files`).

**Solution:** Move SAM to a writable folder and check that `data\` appears after a run.

---

### Issue 4: Game List or Logos Are Missing

**Solutions:**
1. Check the internet connection; the cached list in `cache\games.xml` is used when the download fails
2. Choose **Reload library** in the library's **···** menu, or press **F5**
3. A card with a letter instead of a logo means no art could be loaded: SAM tries again a minute later if it failed for a moment, and after a day if Steam has none
4. Delete `cache\logos` to download the logos again straight away

More problems and answers: [README Troubleshooting](../README.md#-troubleshooting).

---

## 🗑️ Uninstallation

1. Close SAM and pause or delete any running schedule you no longer want
2. Delete the SAM folder, for example:
   ```
   C:\Tools\SteamAchievementManager\
   ```
3. If you used a version older than the portable layout, also delete `%LOCALAPPDATA%\SteamAchievementManager` if it still
   exists

Achievements and statistics already changed on Steam stay as they are.

---

## 🔒 Security Notes

- **No installation:** SAM writes nothing to the registry; it only reads the Steam install path and the Windows light/dark and text size settings.
- **No credentials:** SAM uses the running Steam client and never asks for a password or a Steam Web API key.
- **Network use:** The game list from `gib.me`, logos and icons from Steam's CDNs, public profile data from Steam Community for schedules, and, at most once a day, the latest release's number from GitHub (turn it off with **Don't check again**).
- **Leaderboard rules:** Automated or edited unlocks may violate Steam Hunters or other leaderboard rules.

---

## 📚 Support and Related Resources

If you encounter issues not covered here:

1. **Check the main [README.md](../README.md)** for usage and troubleshooting
2. **Search GitHub issues:** https://github.com/hemiipatu/SteamAchievementManager/issues
3. **Create a new issue** with:
   - Windows version and SAM version
   - Which window was open (`SAM.Picker.exe` or `SAM.Game.exe`) and the game's app ID
   - Full error message
   - Steps to reproduce the issue

- [Original Steam Achievement Manager](https://github.com/gibbed/SteamAchievementManager)
- [Steam Client](https://store.steampowered.com/about/)
- [Steam Hunters](https://steamhunters.com/)
- [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48)

---

**Last Updated:** January 2027

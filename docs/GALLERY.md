# 🖼️ Gallery - Steam Achievement Manager

A portable Windows app for Steam achievements and statistics: browse the games you own, lock and unlock achievements,
edit stats, and replay another player's unlocks on a schedule.

Every screenshot uses demo data: the games, achievements, statistics and players are made up, and the game art and
icons are generated. See [Screenshots](../README.md#screenshots) to retake them.

## 📋 Table of Contents

1. [Your Library](#-your-library)
2. [Achievements and Statistics](#-achievements-and-statistics)
3. [Unlocks on a Schedule](#️-unlocks-on-a-schedule)
4. [Light and Dark](#-light-and-dark)

---

## 📚 Your Library

### Every game at a glance

`SAM.Picker.exe` lists the games your Steam account owns. Each card shows how much of the game you've completed, as
far as SAM or the Steam library has seen it. Games Steam has no art for get a tile with their initial, and games without
achievements say so (**Hide no achievements**, on until you switch it off, leaves them out; it's off here).

![The library: game logos with completion badges, letter tiles for games without art, and No achievements on two games](images/games-list.png)

### Sorted by completion, finished games and games without achievements hidden

**Sort** orders the library by name or by completion. **Hide completed** leaves out the games with every achievement
unlocked, **Hide no achievements** the games without any, and the count under **Library** says how many are hidden.

![The library sorted by completion with Hide completed and Hide no achievements on: 14 of 22 games shown, 4 completed and 2 without achievements hidden, and the Sort menu open](images/gallery/sort-and-hide.png)

---

## 🏆 Achievements and Statistics

### A game's achievements

Choosing a game opens its achievements in their own window, with their icons and unlock times. Tick or untick them, or
use **Lock all**, **Invert** and **Unlock all** on the ones shown, then **Commit changes**.

![A game's achievements: icons, unlock times, the All, Locked and Unlocked chips and Commit changes](images/game-achievements.png)

### Statistics

The **Statistics** tab lists the game's stats. Tick the confirmation box to edit them.

![The Statistics tab: five stats with their values, and the confirmation box for editing them](images/gallery/game-statistics.png)

### Games without achievements

Free licences, tools and other apps in your library often have no achievements or stats. SAM says so instead of
showing an error, and the game's card in the library shows **No achievements** from then on.

![A game window for an app with no achievements: This game has no achievements, and Steam has no stats for it](images/gallery/no-achievements.png)

---

## ⏱️ Unlocks on a Schedule

### Choosing a player

The **Schedule** tab sits in a game's window beside **Achievements** and **Statistics**. Enter a Steam Community or
Steam Hunters profile URL and choose **Load player**.

![The Schedule tab before a player is loaded](images/gallery/schedule.png)

### The preview

SAM lists the achievements it will unlock, in the order and at the pace that player unlocked them, and the ones it
skips (here, the ones already unlocked). Long gaps are shortened to a break, with the original wait in brackets.
The line under it names the player and their Steam ID. **Start / resume** runs the schedule; **Save paused** keeps it
for later without starting it.

![The Schedule tab with a player loaded: five achievements to unlock, long gaps shortened to 10 minutes, the already unlocked ones skipped, and the player's name and Steam ID](images/schedule-preview.png)

### Every schedule, and the queue

The **Schedules** button (clock) in the library lists every schedule for the account. With **One at a time**, a
schedule started while another runs waits in the queue; here Ashen Orchard runs as the queue's schedule, two games wait
behind it, Velvet Circuit runs alongside, and the next unlock for each running one is counted down.

![The Schedules window: Ashen Orchard running as the queue's schedule, Rook & Raven and Zephyr Drift queued, Velvet Circuit running alongside, Hollow Bell paused and Signal Garden complete](images/schedules.png)

---

## 🌓 Light and Dark

SAM follows the Windows light or dark setting, or the one you choose with the palette button in either window.

![The library in the dark theme](images/gallery/dark-games.png)

![A game's achievements in the dark theme](images/gallery/dark-game.png)

---

**Last Updated:** December 2026

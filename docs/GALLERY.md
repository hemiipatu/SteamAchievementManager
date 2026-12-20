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

### The first time

The first time SAM opens, a welcome card above the filters explains it in three steps. **Got it** closes it for good.

![The library on first launch: the Welcome to SAM card with three steps, Got it and Open help, above the search box and filters](images/gallery/welcome.png)

### Every game at a glance

`SAM.Picker.exe` lists the games your Steam account owns. Each card shows how much of the game you've completed, as
far as SAM or the Steam library has seen it, with a bar along the foot of its logo. Games Steam has no art for get a
tile with their initial, and games without achievements say so. The column on the left starts with your progress
across the whole account, then holds the search, what to show (with how many of each you have) and the sort order.

![The library: 210 of 449 achievements unlocked across the account, then search, Show and Hide options with counts, and Sort by on the left; game logos with completion badges and bars, letter tiles, and No achievements on two games](images/games-list.png)

### Sorted by completion, finished games and games without achievements hidden

**Sort by** orders the library by name or by completion. Under **Hide**, **Completed games** leaves out the games with
every achievement unlocked and **Games without achievements** the games without any; the count under **Library** says
how many are hidden, and **Reset filters** puts them back.

![The library sorted by completion with completed games and games without achievements hidden: 14 of 22 games shown, and the Sort by menu open](images/gallery/sort-and-hide.png)

### Waiting for Steam

SAM works through the Steam app, so if Steam isn't running it says so, offers to start it, and carries on by itself as
soon as Steam is ready.

![Steam isn't running: Start Steam, Waiting for Steam, and Why does SAM need Steam?](images/gallery/steam-waiting.png)

---

## 🏆 Achievements and Statistics

### A game's achievements

Choosing a game opens its achievements in their own window, with their icons and unlock times. The column on the left
shows your progress, which achievements to show, and **Unlock**, **Lock** and **Invert** for everything shown.

![A game's achievements: 9 of 14 unlocked, the Show options with counts, and Change everything shown, beside the filter and the list](images/game-achievements.png)

### Changes waiting to be committed

Tick or untick achievements and a card says what will change. **Commit** checks the list with you first, then sends it
to Steam; for 5 minutes afterwards the card offers **Revert**. **Discard** throws the changes away.

![Two changes not committed: Hearth Keeper will lock and Three Hundred Flames will unlock, with Commit 2 changes and Discard](images/gallery/pending-changes.png)

### Statistics

The **Statistics** tab lists the game's stats. Turn on **Edit values** to change them; **About these** explains the
labels beside some of them.

![The Statistics tab: the Edit values switch and About these on the left, five stats with their values on the right](images/gallery/game-statistics.png)

### Games without achievements

Free licences, tools and other apps in your library often have no achievements or stats. SAM says so instead of
showing an error, and the game's card in the library shows **No achievements** from then on.

![A game window for an app with no achievements: This game has no achievements, and Steam has no stats for it](images/gallery/no-achievements.png)

---

## ⏱️ Unlocks on a Schedule

### Choosing a player

The **Schedule** tab sits in a game's window beside **Achievements** and **Statistics**. Paste a Steam Community or
Steam Hunters profile link under **Follow a player** and choose **Load player**; **What's a schedule?** explains the
idea.

![The Schedule tab before a player is loaded: Follow a player and What's a schedule? on the left, No player yet on the right](images/gallery/schedule.png)

### The preview

SAM lists the achievements it will unlock, in the order and at the pace that player unlocked them, with their unlock
time and the wait before each. Long gaps are shortened to a break, with the original wait in brackets, and the ones it
skips (here, the ones already unlocked) are folded into one row. On the left: who it follows, the **Timing**, and the
status card with **Start**; **Save paused** and the rest are in its **···** menu.

![The Schedule tab with a player loaded: Following Moth Lantern, Timing and Not started on the left; five achievements to unlock, long gaps shortened to 10 minutes, and 9 skipped](images/schedule-preview.png)

### Every schedule, and the queue

The **Schedules** tab in the library lists every schedule for the account. With **One at a time (queue it)**, a
schedule started while another runs waits in the queue; here Ashen Orchard runs as the queue's schedule, two games wait
behind it, Velvet Circuit runs alongside, and the next unlock for each running one is counted down. The selected one's
action is on the left.

![The Schedules tab: Ashen Orchard running as the queue's schedule, Rook & Raven and Zephyr Drift queued, Velvet Circuit running alongside, Hollow Bell paused and Signal Garden complete](images/schedules.png)

---

## 🌓 Light and Dark

SAM follows the Windows light or dark setting, or the one you choose with **Theme…** in either window's **···** menu.
With Windows high contrast on, it uses your contrast theme's colours.

![The library in the dark theme](images/gallery/dark-games.png)

![A game's achievements in the dark theme](images/gallery/dark-game.png)

---

**Last Updated:** December 2026

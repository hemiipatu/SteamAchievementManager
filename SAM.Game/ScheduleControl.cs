using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Xml;
using System.Xml.Serialization;

namespace SAM.Game
{
    // Schedule files, and the names of the locks that go with them. Shared by the game window
    // (SAM.Game) and the library (SAM.Picker), which both compile this file.
    internal static class ScheduleFiles
    {
        public static string Directory => SAM.UI.AppPaths.Schedules;

        public static string PathOf(ulong accountId, long gameId) =>
            Path.Combine(Directory, Invariant($"{accountId}_{gameId}.xml"));

        public static string QueuePath(ulong accountId) =>
            Path.Combine(Directory, Invariant($"{accountId}.queue.xml"));

        // A request for the game window holding a schedule: start, pause or delete.
        public static string CommandPath(ulong accountId, long gameId) =>
            Path.Combine(Directory, Invariant($"{accountId}_{gameId}.command"));

        // Held by the game window while it has the schedule open (its Schedule tab).
        public static string ScheduleMutexName(ulong accountId, long gameId) =>
            Invariant($"Local\\SAM_Schedule_{accountId}_{gameId}");

        // Exists while a game window for this account and game is open, schedule or not.
        public static string WindowSignalName(ulong accountId, long gameId) =>
            Invariant($"Local\\SAM_GameWindow_{accountId}_{gameId}");

        public static string QueueMutexName(ulong accountId) =>
            Invariant($"Local\\SAM_ScheduleQueue_{accountId}");

        private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

        // The account's schedules: game ID and file, for files named <account>_<game>.xml.
        public static IEnumerable<(long GameId, string Path)> List(ulong accountId)
        {
            if (System.IO.Directory.Exists(Directory) == false)
            {
                yield break;
            }
            string prefix = accountId.ToString(CultureInfo.InvariantCulture) + "_";
            foreach (var path in System.IO.Directory.GetFiles(Directory, prefix + "*.xml"))
            {
                string suffix = Path.GetFileNameWithoutExtension(path).Substring(prefix.Length);
                if (long.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out long gameId) && gameId > 0)
                {
                    yield return (gameId, path);
                }
            }
        }

        public static AchievementSchedule Load(string path) => Read<AchievementSchedule>(path);

        // Writes through a temporary file, so a crash never leaves half a schedule.
        public static void Write(string path, AchievementSchedule schedule) => WriteXml(path, schedule);

        public static T Read<T>(string path) where T : class
        {
            if (File.Exists(path) == false)
            {
                return null;
            }
            using var stream = File.OpenRead(path);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return (T)new XmlSerializer(typeof(T)).Deserialize(reader);
        }

        public static void WriteXml<T>(string path, T value)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                new XmlSerializer(typeof(T)).Serialize(stream, value);
                stream.Flush(true);
            }
            if (File.Exists(path))
            {
                File.Replace(temporary, path, null);
            }
            else
            {
                File.Move(temporary, path);
            }
        }

        public static bool IsFileProblem(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is XmlException;
    }

    // Starts, pauses and deletes schedules from any SAM window, and keeps each account's queue
    // moving. A schedule open in a game window is asked through a command file the window checks
    // every second; one that isn't open is changed in its file, under its lock, and its game
    // window opened when it should run (the window resumes it by itself).
    internal static class ScheduleControl
    {
        public const string StartCommand = "start";
        public const string PauseCommand = "pause";
        public const string DeleteCommand = "delete";

        private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(5);

        public static bool IsWindowOpen(ulong accountId, long gameId)
        {
            if (EventWaitHandle.TryOpenExisting(ScheduleFiles.WindowSignalName(accountId, gameId), out var handle))
            {
                handle.Dispose();
                return true;
            }
            return false;
        }

        public static bool IsScheduleOpen(ulong accountId, long gameId)
        {
            if (Mutex.TryOpenExisting(ScheduleFiles.ScheduleMutexName(accountId, gameId), out var mutex))
            {
                mutex.Dispose();
                return true;
            }
            return false;
        }

        // The queue as saved, without locking: for showing it. A missing or unreadable file is an
        // empty queue in the default mode.
        public static ScheduleQueueState ReadQueue(ulong accountId)
        {
            try
            {
                var state = ScheduleFiles.Read<ScheduleQueueState>(ScheduleFiles.QueuePath(accountId)) ?? new ScheduleQueueState();
                state.Normalize();
                return state;
            }
            catch (Exception e) when (ScheduleFiles.IsFileProblem(e))
            {
                return new ScheduleQueueState();
            }
        }

        // Runs change on the account's queue under its lock and saves the result. Throws
        // TimeoutException when another SAM window keeps the queue locked.
        public static T UpdateQueue<T>(ulong accountId, Func<ScheduleQueueState, T> change)
        {
            using var mutex = new Mutex(false, ScheduleFiles.QueueMutexName(accountId));
            bool owned;
            try
            {
                owned = mutex.WaitOne(LockWait);
            }
            catch (AbandonedMutexException)
            {
                owned = true;
            }
            if (owned == false)
            {
                throw new TimeoutException("Another SAM window is changing the schedule queue. Try again.");
            }
            try
            {
                var state = ReadQueue(accountId);
                var result = change(state);
                state.Normalize();
                ScheduleFiles.WriteXml(ScheduleFiles.QueuePath(accountId), state);
                return result;
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }

        // True while the game's schedule exists and has achievements left to unlock.
        public static bool HasWorkLeft(ulong accountId, long gameId)
        {
            if (gameId == 0)
            {
                return false;
            }
            try
            {
                var schedule = ScheduleFiles.Load(ScheduleFiles.PathOf(accountId, gameId));
                return schedule?.Items != null && schedule.Position < schedule.Items.Count;
            }
            catch (Exception e) when (ScheduleFiles.IsFileProblem(e))
            {
                return false;
            }
        }

        // True when the game's schedule was running when its window or SAM was last closed.
        public static bool ShouldResume(ulong accountId, long gameId)
        {
            try
            {
                return ScheduleFiles.Load(ScheduleFiles.PathOf(accountId, gameId))?.ShouldAutoResume() == true;
            }
            catch (Exception e) when (ScheduleFiles.IsFileProblem(e))
            {
                return false; // unusable; its game window says why
            }
        }

        // Decides what starting a schedule does, asking the user (through ask) when the mode says
        // to, before the queue is locked so no other window waits on the question.
        public static StartDecision DecideStart(ulong accountId, long gameId, Func<StartChoice> ask)
        {
            var current = ReadQueue(accountId);
            StartChoice? choice = current.WouldAsk(gameId, HasWorkLeft(accountId, current.Running))
                ? ask()
                : null;
            if (choice == StartChoice.Cancel)
            {
                return StartDecision.Cancelled;
            }
            return UpdateQueue(accountId, queue =>
                queue.DecideStart(gameId, HasWorkLeft(accountId, queue.Running), () => choice ?? StartChoice.Queue));
        }

        // Runs (or resumes) a schedule: asks its game window when that's open, otherwise marks it
        // to run and opens the game window, which resumes it.
        public static void Activate(ulong accountId, long gameId)
        {
            if (IsWindowOpen(accountId, gameId) == false &&
                EditClosed(accountId, gameId, schedule => schedule.Active = true))
            {
                LaunchGame(gameId);
                return;
            }
            SendToWindow(accountId, gameId, StartCommand);
        }

        public static void Pause(ulong accountId, long gameId)
        {
            if (IsWindowOpen(accountId, gameId) == false &&
                EditClosed(accountId, gameId, schedule => schedule.Active = false))
            {
                return;
            }
            SendToWindow(accountId, gameId, PauseCommand);
        }

        // Only a window that is open gets a command: one left for a closed game would otherwise
        // run the next time that game is opened.
        private static void SendToWindow(ulong accountId, long gameId, string command)
        {
            if (IsWindowOpen(accountId, gameId) || IsScheduleOpen(accountId, gameId))
            {
                SendCommand(accountId, gameId, command);
            }
        }

        public static void Delete(ulong accountId, long gameId)
        {
            UpdateQueue(accountId, queue =>
            {
                queue.Forget(gameId);
                return 0;
            });
            if (IsWindowOpen(accountId, gameId) == false &&
                WithScheduleLock(accountId, gameId, () => File.Delete(ScheduleFiles.PathOf(accountId, gameId))))
            {
                KeepQueueMoving(accountId);
                return;
            }
            // The window deletes it and then moves the queue on.
            SendToWindow(accountId, gameId, DeleteCommand);
        }

        // A schedule completed or was deleted: take it out of the queue and start the next one.
        public static void Finished(ulong accountId, long gameId)
        {
            UpdateQueue(accountId, queue =>
            {
                queue.Forget(gameId);
                return 0;
            });
            KeepQueueMoving(accountId);
        }

        // Starts the first queued schedule when the queue's own schedule is done (or gone).
        // Safe to call any time; it does nothing while the queue is held or empty.
        public static void KeepQueueMoving(ulong accountId)
        {
            var current = ReadQueue(accountId);
            if (current.Queued.Count == 0 || HasWorkLeft(accountId, current.Running))
            {
                return;
            }
            long next = UpdateQueue(accountId, queue =>
                queue.Advance(HasWorkLeft(accountId, queue.Running), game => HasWorkLeft(accountId, game)));
            if (next != 0)
            {
                Activate(accountId, next);
            }
        }

        // Runs a queued schedule now in place of the queue's own one, which is paused and put back
        // at the front of the queue, where it left off.
        public static void RunNow(ulong accountId, long gameId)
        {
            long previous = UpdateQueue(accountId, queue =>
                queue.RunNow(gameId, HasWorkLeft(accountId, queue.Running)));
            if (previous != 0)
            {
                Pause(accountId, previous);
            }
            Activate(accountId, gameId);
        }

        public static void RunAlongside(ulong accountId, long gameId)
        {
            UpdateQueue(accountId, queue => queue.Queued.Remove(gameId));
            Activate(accountId, gameId);
        }

        public static void SetMode(ulong accountId, QueueMode mode)
        {
            var started = UpdateQueue(accountId, queue =>
            {
                queue.Mode = mode;
                // Several at once: the whole queue starts alongside.
                return mode == QueueMode.Several ? queue.TakeQueued() : new List<long>();
            });
            foreach (long gameId in started)
            {
                Activate(accountId, gameId);
            }
            if (mode != QueueMode.Several)
            {
                KeepQueueMoving(accountId);
            }
        }

        public static void LaunchGame(long gameId)
        {
            string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SAM.Game.exe");
            try
            {
                using (Process.Start(exe, gameId.ToString(CultureInfo.InvariantCulture)))
                {
                }
            }
            catch (Exception e) when (e is Win32Exception || e is FileNotFoundException)
            {
                throw new InvalidOperationException("Could not open the game window: " + e.Message, e);
            }
        }

        public static void SendCommand(ulong accountId, long gameId, string command)
        {
            System.IO.Directory.CreateDirectory(ScheduleFiles.Directory);
            File.WriteAllText(ScheduleFiles.CommandPath(accountId, gameId), command);
        }

        // Commands older than this are dropped unread: the window they were for has gone.
        private static readonly TimeSpan CommandLifetime = TimeSpan.FromSeconds(30);

        // The waiting command for this game window, removed once read; null when there is none.
        public static string TakeCommand(ulong accountId, long gameId)
        {
            string path = ScheduleFiles.CommandPath(accountId, gameId);
            try
            {
                if (File.Exists(path) == false)
                {
                    return null;
                }
                bool stale = DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > CommandLifetime;
                string command = stale ? null : File.ReadAllText(path).Trim();
                File.Delete(path);
                return command;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null; // being written; read it next time
            }
        }

        // Changes a schedule no window has open. False when a window has it open (the caller then
        // asks that window instead) or there is no such schedule.
        private static bool EditClosed(ulong accountId, long gameId, Action<AchievementSchedule> edit)
        {
            string path = ScheduleFiles.PathOf(accountId, gameId);
            bool changed = false;
            bool locked = WithScheduleLock(accountId, gameId, () =>
            {
                var schedule = ScheduleFiles.Load(path);
                if (schedule != null)
                {
                    edit(schedule);
                    ScheduleFiles.Write(path, schedule);
                    changed = true;
                }
            });
            return locked && changed;
        }

        // Runs action holding the game's schedule lock; false when a window holds it.
        private static bool WithScheduleLock(ulong accountId, long gameId, Action action)
        {
            using var mutex = new Mutex(false, ScheduleFiles.ScheduleMutexName(accountId, gameId));
            bool owned;
            try
            {
                owned = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                owned = true;
            }
            if (owned == false)
            {
                return false;
            }
            try
            {
                action();
                return true;
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
    }
}

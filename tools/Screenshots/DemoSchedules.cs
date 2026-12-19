using System;
using System.Linq;
using System.Threading;
using SAM.Game;

namespace SAM.Screenshots
{
    // Made-up schedules for the Schedules window: the queue's running schedule, two queued
    // behind it, one running alongside, one paused and one complete. The running ones are held
    // open, as their game windows would hold them.
    internal static class DemoSchedules
    {
        private static readonly ManualResetEvent Release = new(false);

        public static void Write()
        {
            ulong account = DemoData.SteamId;
            Add(account, 9000101, "Quill Fox", total: 9, position: 3, active: true, elapsedMinutes: 48);    // the queue's
            Add(account, 9000109, "Tin Heron", total: 12, position: 0, active: false, elapsedMinutes: 0);   // queued 1
            Add(account, 9000117, "Moth Lantern", total: 23, position: 0, active: false, elapsedMinutes: 0); // queued 2
            Add(account, 9000114, "Copper Wren", total: 58, position: 12, active: true, elapsedMinutes: 95); // alongside
            Add(account, 9000120, "Quill Fox", total: 17, position: 5, active: false, elapsedMinutes: 30);   // paused
            Add(account, 9000111, "Tin Heron", total: 14, position: 14, active: false, elapsedMinutes: 0);   // complete

            ScheduleFiles.WriteXml(ScheduleFiles.QueuePath(account), new ScheduleQueueState
            {
                Mode = QueueMode.OneAtATime,
                Running = 9000101,
                Queued = new() { 9000109, 9000117 },
            });

            HoldOpen(account, 9000101);
            HoldOpen(account, 9000114);
        }

        private static void Add(ulong account, long game, string player, int total, int position, bool active, int elapsedMinutes)
        {
            // Unlocks two hours apart, so the next one is due two hours after the last.
            var items = ScheduleTiming.Order(Enumerable.Range(0, total).Select(i => new ScheduledAchievement
            {
                Id = "ACH_" + i,
                Name = "Achievement " + (i + 1),
                SourceTime = 1_780_000_000u + (uint)(i * 7200),
            }));
            ScheduleFiles.Write(ScheduleFiles.PathOf(account, game), new AchievementSchedule
            {
                GameId = game,
                AccountId = account,
                SourceId = DemoData.SourcePlayer,
                SourceName = player,
                Position = position,
                Active = active,
                ElapsedTicks = TimeSpan.FromMinutes(elapsedMinutes).Ticks,
                Items = items,
            });
        }

        // Holds the schedule's lock on a background thread for the rest of the run.
        private static void HoldOpen(ulong account, long game)
        {
            var held = new ManualResetEvent(false);
            var thread = new Thread(() =>
            {
                using var mutex = new Mutex(false, ScheduleFiles.ScheduleMutexName(account, game));
                mutex.WaitOne();
                held.Set();
                Release.WaitOne();
            })
            { IsBackground = true };
            thread.Start();
            held.WaitOne();
        }
    }
}

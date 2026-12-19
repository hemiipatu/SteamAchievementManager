using System;
using System.Collections.Generic;
using System.Linq;

namespace SAM.Game
{
    public class ScheduledAchievement
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public uint SourceTime { get; set; }
        public long WaitTicks { get; set; }

        // Manual edit of this entry's wait. WaitTicks always stays the exact source gap; when
        // HasOverride is set, OverrideWaitTicks is used instead of any automatic adjustment.
        public bool HasOverride { get; set; }
        public long OverrideWaitTicks { get; set; }
    }

    public class AchievementSchedule
    {
        public long GameId { get; set; }
        public ulong AccountId { get; set; }
        public ulong SourceId { get; set; }

        // The source player's profile name when the schedule was made, for display only.
        // Files saved before it existed, or when the name couldn't be read, have none.
        public string SourceName { get; set; }
        public int Position { get; set; }
        public long ElapsedTicks { get; set; }

        // True while the user wants the schedule to run: set by Start, cleared by Pause,
        // completion, delete or a Steam error. Closing the window or SAM leaves it set, so the
        // schedule resumes automatically next time. Files without it load as false (paused).
        public bool Active { get; set; }

        // Wait adjustment, applied on top of the stored source gaps (ScheduledAchievement.WaitTicks
        // always stays the exact gap). A source gap longer than BreakThresholdTicks (0 = off) means
        // the player stopped playing; it becomes a fixed BreakTicks instead. Every other gap is
        // divided by SpeedFactor. Files saved before these existed load with no adjustment.
        public long BreakThresholdTicks { get; set; }
        public long BreakTicks { get; set; }
        public double SpeedFactor { get; set; } = 1.0;

        public List<ScheduledAchievement> Items { get; set; } = new();

        // Limits for manually edited waits. The first entry (the wait after pressing Start) may be
        // 0; others have a minimum so a schedule cannot hammer Steam with back-to-back unlocks.
        public static readonly long MinEditedWaitTicks = TimeSpan.FromSeconds(5).Ticks;
        public static readonly long MaxEditedWaitTicks = TimeSpan.FromDays(3650).Ticks;

        public bool HasValidOverrides()
        {
            for (int i = 0; i < this.Items.Count; i++)
            {
                var item = this.Items[i];
                if (item != null && item.HasOverride &&
                    (item.OverrideWaitTicks < (i == 0 ? 0 : MinEditedWaitTicks) || item.OverrideWaitTicks > MaxEditedWaitTicks))
                {
                    return false;
                }
            }
            return true;
        }

        public bool HasAnyOverride() => this.Items.Any(item => item != null && item.HasOverride);

        public long EffectiveWaitTicks(int index)
        {
            if (this.Items[index].HasOverride)
            {
                return this.Items[index].OverrideWaitTicks;
            }

            long gap = this.Items[index].WaitTicks;
            if (this.BreakThresholdTicks > 0 && gap > this.BreakThresholdTicks)
            {
                return Math.Min(gap, this.BreakTicks);
            }
            return this.SpeedFactor > 1.0 ? (long)(gap / this.SpeedFactor) : gap;
        }

        public bool HasValidSettings() =>
            this.BreakThresholdTicks >= 0 && this.BreakTicks >= 0 &&
            (this.BreakThresholdTicks == 0 || this.BreakTicks <= this.BreakThresholdTicks) &&
            this.SpeedFactor >= 1.0 && this.SpeedFactor <= 1000.0;

        public ScheduleSummary Summarize()
        {
            var summary = new ScheduleSummary();
            for (int i = 0; i < this.Items.Count; i++)
            {
                long original = this.Items[i].WaitTicks;
                long effective = this.EffectiveWaitTicks(i);
                summary.OriginalTicks += original;
                summary.TotalTicks += effective;
                summary.LongestTicks = Math.Max(summary.LongestTicks, effective);
                if (this.Items[i].HasOverride)
                {
                    summary.EditedCount++;
                }
                else if (effective < original)
                {
                    summary.ShortenedCount++;
                }
            }
            return summary;
        }

        public bool ShouldAutoResume() => this.Active && this.Items != null && this.Position < this.Items.Count;
    }

    // How the source player is shown: their profile name with the Steam ID, or the Steam ID alone.
    internal static class ScheduleSource
    {
        public const int MaxNameLength = 64;

        // A profile name fit to show: control characters removed, spaces trimmed, cut to
        // MaxNameLength. Null when nothing is left.
        public static string CleanName(string name)
        {
            if (name == null)
            {
                return null;
            }
            var cleaned = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (cleaned.Length > MaxNameLength)
            {
                int length = MaxNameLength;
                if (char.IsHighSurrogate(cleaned[length - 1]))
                {
                    length--;
                }
                cleaned = cleaned.Substring(0, length).TrimEnd();
            }
            return cleaned.Length == 0 ? null : cleaned;
        }

        public static string Describe(string name, ulong steamId)
        {
            string cleaned = CleanName(name);
            return cleaned == null ? $"Steam ID {steamId}" : $"{cleaned} (Steam ID {steamId})";
        }
    }

    public sealed class ScheduleSummary
    {
        public long TotalTicks;
        public long OriginalTicks;
        public long LongestTicks;
        public int ShortenedCount;
        public int EditedCount;
    }

    // Sort key for one row of the schedule list. Skipped rows always stay below scheduled ones.
    internal sealed class ScheduleRowKey
    {
        public string Id { get; set; }
        public int Order { get; set; }
        public bool IsSkipped { get; set; }
        public string Name { get; set; }
        public uint SourceTime { get; set; }
        public long WaitTicks { get; set; }
    }

    internal enum ScheduleColumn
    {
        Achievement = 0,
        SourceTime = 1,
        Wait = 2,
    }

    internal static class ScheduleSorting
    {
        public static int Compare(ScheduleRowKey a, ScheduleRowKey b, ScheduleColumn column, bool descending)
        {
            if (a.IsSkipped != b.IsSkipped)
            {
                return a.IsSkipped ? 1 : -1;
            }

            int result = a.IsSkipped ? 0 : column switch
            {
                ScheduleColumn.Achievement => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name ?? "", b.Name ?? ""),
                ScheduleColumn.SourceTime => a.SourceTime.CompareTo(b.SourceTime),
                ScheduleColumn.Wait => a.WaitTicks.CompareTo(b.WaitTicks),
                _ => 0,
            };

            if (descending)
            {
                result = -result;
            }

            // Ties (and skipped rows) keep schedule order so the sort is stable.
            return result != 0 ? result : a.Order.CompareTo(b.Order);
        }
    }

    internal static class ScheduleTiming
    {
        public static List<ScheduledAchievement> Order(IEnumerable<ScheduledAchievement> entries)
        {
            var items = entries.OrderBy(item => item.SourceTime).ThenBy(item => item.Id, StringComparer.Ordinal).ToList();
            for (int i = 0; i < items.Count; i++)
            {
                items[i].WaitTicks = i == 0 ? 0 :
                    TimeSpan.FromSeconds((long)items[i].SourceTime - items[i - 1].SourceTime).Ticks;
            }
            return items;
        }

        public static bool HasValidTiming(IReadOnlyList<ScheduledAchievement> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null || item.SourceTime == 0 || (i > 0 && item.SourceTime < items[i - 1].SourceTime))
                {
                    return false;
                }
                long expected = i == 0 ? 0 : TimeSpan.FromSeconds((long)item.SourceTime - items[i - 1].SourceTime).Ticks;
                if (item.WaitTicks != expected) return false;
            }
            return true;
        }
    }
}

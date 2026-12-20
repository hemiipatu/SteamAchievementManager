using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Game
{
    // Committing to Steam: a check of what will change first, then for five minutes the option to
    // put it back.
    internal partial class Manager
    {
        private static readonly TimeSpan RevertWindow = TimeSpan.FromMinutes(5);

        // One pending (or just committed) change.
        private sealed class Change
        {
            public string Id;
            public string Name;
            public bool IsAchievement;
            public bool Unlock;          // an achievement: unlocked (true) or locked (false)
            public bool IsFloat;         // a statistic: its old and new values
            public double OldValue;
            public double NewValue;
            public bool IncrementOnly;

            private string Value(double value) => this.IsFloat
                ? value.ToString("#,0.###", CultureInfo.CurrentCulture)
                : value.ToString("N0", CultureInfo.CurrentCulture);

            // "Den Mother: Unlock" / "Lanterns lit: 1,284 → 1,300", for the commit check.
            public string Line => this.IsAchievement
                ? $"{this.Name}: {(this.Unlock ? "Unlock" : "Lock")}"
                : $"{this.Name}: {this.Value(this.OldValue)} → {this.Value(this.NewValue)}";

            // "Den Mother will unlock" / "Den Mother unlocked".
            public string Phrase(bool done) => this.IsAchievement
                ? $"{this.Name} {(done ? (this.Unlock ? "unlocked" : "locked") : (this.Unlock ? "will unlock" : "will lock"))}"
                : $"{this.Name} {(done ? "set to" : "goes to")} {this.Value(this.NewValue)}";

            // An increment-only statistic that went up can't be put back down.
            public bool CanRevert => this.IsAchievement || this.IncrementOnly == false || this.NewValue <= this.OldValue;
        }

        private List<Change> _LastCommit;
        private DateTime _CommittedAt;

        private List<Change> PendingChanges()
        {
            var changes = new List<Change>();
            foreach (var info in this._Achievements.Where(info => info.Wanted != info.IsAchieved))
            {
                changes.Add(new Change
                {
                    Id = info.Id,
                    Name = string.IsNullOrEmpty(info.Name) ? info.Id : info.Name,
                    IsAchievement = true,
                    Unlock = info.Wanted,
                });
            }
            foreach (var stat in this._Statistics.Where(stat => stat.IsModified))
            {
                var change = new Change
                {
                    Id = stat.Id,
                    Name = string.IsNullOrEmpty(stat.DisplayName) ? stat.Id : stat.DisplayName,
                    IncrementOnly = stat.IsIncrementOnly,
                };
                if (stat is Stats.IntStatInfo intStat)
                {
                    change.OldValue = intStat.OriginalValue;
                    change.NewValue = intStat.IntValue;
                }
                else if (stat is Stats.FloatStatInfo floatStat)
                {
                    change.IsFloat = true;
                    change.OldValue = floatStat.OriginalValue;
                    change.NewValue = floatStat.FloatValue;
                }
                changes.Add(change);
            }
            return changes;
        }

        private static string Plural(int count, string one) =>
            count == 1 ? $"1 {one}" : $"{count.ToString("N0", CultureInfo.CurrentCulture)} {one}s";

        // "Den Mother will unlock; Fireflies will lock." with at most three named.
        private static string Summarize(IReadOnlyList<Change> changes, bool done)
        {
            const int named = 3;
            string text = string.Join("; ", changes.Take(named).Select(change => change.Phrase(done)));
            if (changes.Count > named)
            {
                text += $"; and {(changes.Count - named).ToString("N0", CultureInfo.CurrentCulture)} more";
            }
            return text + ".";
        }

        private bool ConfirmCommit(IReadOnlyList<Change> changes)
        {
            const int listed = 12;
            var text = new StringBuilder();
            foreach (var change in changes.Take(listed))
            {
                text.AppendLine(change.Line);
            }
            if (changes.Count > listed)
            {
                text.AppendLine($"and {(changes.Count - listed).ToString("N0", CultureInfo.CurrentCulture)} more");
            }
            text.AppendLine();
            text.Append("These show on your Steam profile straight away. You can revert them for 5 minutes afterwards.");
            string commit = "Commit " + Plural(changes.Count, "change");
            return ThemedMessageBox.Show(this, text.ToString(), commit + " to Steam?",
                new[] { (commit, DialogResult.Yes), ("Cancel", DialogResult.Cancel) },
                DialogResult.Cancel, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        // Commit: check, store, then offer Revert.
        private void OnStore(object sender, EventArgs e)
        {
            if (this._StoreButton.Enabled == false)
            {
                return;
            }
            if (this._StatisticsDataGridView.IsCurrentCellInEditMode == true)
            {
                this._StatisticsDataGridView.EndEdit();
            }
            var changes = this.PendingChanges();
            if (changes.Count == 0)
            {
                this.ShowStatus("Nothing to commit.");
                return;
            }
            if (this.ConfirmCommit(changes) == false)
            {
                return;
            }

            if (this.StoreAchievements() < 0 || this.StoreStatistics() < 0 || this.Store() == false)
            {
                this.RefreshStats();
                return;
            }

            this._LastCommit = changes;
            this._CommittedAt = DateTime.UtcNow;
            this.RefreshStats();
            this.UpdateCommitCards();
            Announce.Important(this, Plural(changes.Count, "change") + " committed. " + Summarize(changes, done: true));
        }

        private TimeSpan RevertTimeLeft =>
            this._LastCommit == null ? TimeSpan.Zero : RevertWindow - (DateTime.UtcNow - this._CommittedAt);

        private void OnRevert()
        {
            var commit = this._LastCommit;
            if (commit == null || this.RevertTimeLeft <= TimeSpan.Zero || this._StoreButton.Enabled == false)
            {
                return;
            }
            if (this.ConfirmDiscard("Revert and discard") == false)
            {
                return;
            }

            var text = new StringBuilder($"Put back the {Plural(commit.Count, "change")} you committed?");
            int relocked = commit.Count(change => change.IsAchievement && change.Unlock == false);
            if (relocked > 0)
            {
                text.Append(relocked == 1
                    ? "\n\nThe achievement you locked unlocks again with today's date, not its first unlock date."
                    : $"\n\nThe {relocked} achievements you locked unlock again with today's date, not their first unlock dates.");
            }
            var stuck = commit.Where(change => change.CanRevert == false).ToList();
            if (stuck.Count > 0)
            {
                text.Append("\n\nSteam only lets these go up, so they stay as they are: " +
                    string.Join(", ", stuck.Select(change => change.Name)) + ".");
            }
            if (ThemedMessageBox.Show(this, text.ToString(), "Revert",
                    new[] { ("Revert", DialogResult.Yes), ("Cancel", DialogResult.Cancel) },
                    DialogResult.Cancel, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            var stats = this._SteamClient.SteamUserStats;
            foreach (var change in commit.Where(change => change.CanRevert))
            {
                bool done = change.IsAchievement
                    ? stats.SetAchievement(change.Id, change.Unlock == false)
                    : change.IsFloat
                        ? stats.SetStatValue(change.Id, (float)change.OldValue)
                        : stats.SetStatValue(change.Id, (int)change.OldValue);
                if (done == false)
                {
                    ThemedMessageBox.Show(this, $"Steam didn't accept the change to {change.Name}, so nothing was reverted.",
                        "Revert", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    this.RefreshStats();
                    return;
                }
            }
            if (this.Store() == false)
            {
                this.RefreshStats();
                return;
            }

            this._LastCommit = null;
            this.RefreshStats();
            this.UpdateCommitCards();
            Announce.Important(this, "Reverted. Steam has what it had before your commit.");
        }

        // A short message in the subtitle.
        private void ShowStatus(string text) => this._GameStatusLabel.Text = text;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SAM.Game.Stats
{
    // One of Steam's achievement sets: the base game, or a group of achievements that belongs to
    // a DLC. The Steam library shows each set under its own heading, base game first.
    internal sealed class AchievementSet
    {
        public const int BaseGameId = 0;

        public int Id;
        public string Name;
        public uint DlcAppId;
        public int Order;
        public bool IsArchived;

        public bool IsBaseGame => this.Id == BaseGameId;

        public bool IsDlc => this.DlcAppId != 0;
    }

    // Reads achievement sets from the stats schema (UserGameStatsSchema_<appid>.bin):
    //
    //   "<appid>" { "stats" {...}  "groups" { "<id>" { "name" {...} "dlcappid" "<appid>" "order" "<n>" } } }
    //
    // Each achievement bit has a "groupid". No groupid, or one missing from "groups", means the
    // base game set. Games without sets have no "groups" node. "archived" can be set on a group
    // or on a single bit.
    internal static class AchievementSets
    {
        // The sets in the schema's app node, in Steam's display order. Empty when the game has no
        // sets; otherwise the base game set comes first (named baseGameName).
        public static List<AchievementSet> Parse(KeyValue app, Func<KeyValue, string, string> localize, string baseGameName)
        {
            var result = new List<AchievementSet>();
            var groups = app?["groups"];
            if (groups == null || groups.Valid == false || groups.Children == null || groups.Children.Count == 0)
            {
                return result;
            }

            foreach (var group in groups.Children)
            {
                if (group.Valid == false ||
                    int.TryParse(group.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) == false ||
                    id == AchievementSet.BaseGameId ||
                    result.Any(set => set.Id == id))
                {
                    continue;
                }

                int dlc = group["dlcappid"].AsInteger(0);
                result.Add(new AchievementSet
                {
                    Id = id,
                    Name = localize(group["name"], "Set " + id.ToString(CultureInfo.InvariantCulture)),
                    DlcAppId = dlc > 0 ? (uint)dlc : 0,
                    Order = group["order"].AsInteger(int.MaxValue),
                    IsArchived = group["archived"].AsBoolean(false),
                });
            }

            if (result.Count == 0)
            {
                return result;
            }

            result.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Id.CompareTo(b.Id));
            result.Insert(0, new AchievementSet { Id = AchievementSet.BaseGameId, Name = baseGameName, Order = int.MinValue });
            return result;
        }

        // The set an achievement's groupid points at: the base game when it names no known set.
        public static int Resolve(int groupId, IReadOnlyList<AchievementSet> sets)
        {
            if (groupId == AchievementSet.BaseGameId || sets == null)
            {
                return AchievementSet.BaseGameId;
            }

            foreach (var set in sets)
            {
                if (set.Id == groupId)
                {
                    return groupId;
                }
            }

            return AchievementSet.BaseGameId;
        }

        // Position of a set in display order (unknown sets count as the base game).
        public static int Position(int groupId, IReadOnlyList<AchievementSet> sets)
        {
            if (sets == null)
            {
                return 0;
            }

            int resolved = Resolve(groupId, sets);
            for (int index = 0; index < sets.Count; index++)
            {
                if (sets[index].Id == resolved)
                {
                    return index;
                }
            }

            return 0;
        }

        // Orders items by set (display order), then by name, and returns the index in the
        // ordered list where each non-empty set starts.
        public static List<T> GroupBySet<T>(
            IEnumerable<T> items,
            Func<T, int> groupOf,
            Func<T, string> nameOf,
            IReadOnlyList<AchievementSet> sets,
            out List<(int Index, AchievementSet Set)> starts)
        {
            var ordered = items
                .Select(item => (Item: item, Position: Position(groupOf(item), sets)))
                .OrderBy(entry => entry.Position)
                .ThenBy(entry => nameOf(entry.Item) ?? "", StringComparer.CurrentCulture)
                .ToList();

            starts = new List<(int Index, AchievementSet Set)>();
            int last = -1;
            for (int index = 0; index < ordered.Count; index++)
            {
                if (ordered[index].Position != last && sets != null && sets.Count > 0)
                {
                    last = ordered[index].Position;
                    starts.Add((index, sets[last]));
                }
            }

            return ordered.Select(entry => entry.Item).ToList();
        }

        // Steam will not unlock an achievement in an archived set, or one marked archived itself,
        // nor one in a DLC set the account can't play. isOwned is asked once per DLC app id.
        public static bool CanUnlock(int groupId, bool isArchived, IReadOnlyList<AchievementSet> sets, Func<uint, bool> isOwned)
        {
            if (isArchived == true)
            {
                return false;
            }

            int resolved = Resolve(groupId, sets);
            var set = sets?.FirstOrDefault(candidate => candidate.Id == resolved);
            if (set == null)
            {
                return true;
            }

            if (set.IsArchived == true)
            {
                return false;
            }

            return set.IsDlc == false || isOwned(set.DlcAppId);
        }
    }
}

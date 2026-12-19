using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Serialization;
using SAM.Game;

internal static class Program
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Main()
    {
        var items = ScheduleTiming.Order(new[] {
            new ScheduledAchievement { Id = "last", SourceTime = 8200 },
            new ScheduledAchievement { Id = "b", SourceTime = 1000 },
            new ScheduledAchievement { Id = "a", SourceTime = 1000 },
            new ScheduledAchievement { Id = "middle", SourceTime = 4600 }
        });
        Check(items[0].Id == "a" && items[1].Id == "b" && items[2].Id == "middle" && items[3].Id == "last", "order and ties");
        Check(items[0].WaitTicks == 0 && items[1].WaitTicks == 0, "immediate and simultaneous unlocks");
        Check(items[2].WaitTicks == TimeSpan.FromHours(1).Ticks && items[3].WaitTicks == TimeSpan.FromHours(1).Ticks, "exact gaps");
        Check(ScheduleTiming.HasValidTiming(items), "valid timing");
        items[2].WaitTicks++;
        Check(!ScheduleTiming.HasValidTiming(items), "reject changed gap");
        items[2].WaitTicks--;

        var plan = new AchievementSchedule { GameId = 123, AccountId = 456, SourceId = 789, Position = 2,
            ElapsedTicks = TimeSpan.FromMinutes(10).Ticks, Items = items };
        var serializer = new XmlSerializer(typeof(AchievementSchedule));
        using var buffer = new MemoryStream();
        serializer.Serialize(buffer, plan);
        buffer.Position = 0;
        var restored = (AchievementSchedule)serializer.Deserialize(buffer);
        Check(restored.Position == 2 && restored.ElapsedTicks == TimeSpan.FromMinutes(10).Ticks &&
            ScheduleTiming.HasValidTiming(restored.Items), "paused schedule round trip");
        restored.Items[0].SourceTime = 0;
        Check(!ScheduleTiming.HasValidTiming(restored.Items), "reject missing time");

        var large = ScheduleTiming.Order(new[] {
            new ScheduledAchievement { Id = "earlier", SourceTime = 1 },
            new ScheduledAchievement { Id = "later", SourceTime = uint.MaxValue }
        });
        Check(large[1].WaitTicks == TimeSpan.FromSeconds((long)uint.MaxValue - 1).Ticks, "long interval");
        Console.WriteLine("Schedule tests passed.");

        PaletteTests();
        Console.WriteLine("Palette tests passed.");

        WaitAdjustmentTests();
        Console.WriteLine("Wait adjustment tests passed.");

        AutoResumeTests();
        Console.WriteLine("Auto-resume tests passed.");

        SortingTests();
        Console.WriteLine("Sorting tests passed.");

        KeyValueTests();
        Console.WriteLine("KeyValue tests passed.");
        LibraryTests();
        Console.WriteLine("Library sort tests passed.");

        GameArtTests();
        Console.WriteLine("Game art tests passed.");

        StatsMessageTests();
        Console.WriteLine("Stats message tests passed.");

        ScheduleSourceTests();
        Console.WriteLine("Schedule source tests passed.");

        QueueTests();
        Console.WriteLine("Queue tests passed.");
        AchievementSetTests();
        Console.WriteLine("Achievement set tests passed.");

        UpdateTests();
        Console.WriteLine("Update check tests passed.");
    }

    private static void UpdateTests()
    {
        Check(SAM.Picker.UpdateRelease.ParseTag("v7.2.8") == new Version(7, 2, 8), "tag with v");
        Check(SAM.Picker.UpdateRelease.ParseTag("7.10.0") == new Version(7, 10, 0), "tag without v");
        Check(SAM.Picker.UpdateRelease.ParseTag("v7.2") == null && SAM.Picker.UpdateRelease.ParseTag("nightly") == null &&
            SAM.Picker.UpdateRelease.ParseTag("v7.2.8-beta") == null && SAM.Picker.UpdateRelease.ParseTag(null) == null, "not release tags");
        Check(SAM.Picker.UpdateRelease.ParseRunning("7.2.8+abc123") == new Version(7, 2, 8), "running version with commit");

        var running = new Version(7, 2, 8);
        Check(SAM.Picker.UpdateRelease.IsNewer(new Version(7, 2, 9), running), "newer patch");
        Check(SAM.Picker.UpdateRelease.IsNewer(new Version(7, 3, 0), running), "newer minor");
        Check(!SAM.Picker.UpdateRelease.IsNewer(new Version(7, 2, 8), running), "same");
        Check(!SAM.Picker.UpdateRelease.IsNewer(new Version(7, 2, 7), running), "older");
        Check(!SAM.Picker.UpdateRelease.IsNewer(null, running), "none known");
        Check(!SAM.Picker.UpdateRelease.IsNewer(new Version(7, 2, 9), new Version(7, 2, 0)), "local build never");
        Check(SAM.Picker.UpdateRelease.ReleasePage(new Version(7, 2, 9)) ==
            "https://github.com/hemiipatu/SteamAchievementManager/releases/tag/v7.2.9", "release page");

        string json = "{\"url\":\"x\",\"html_url\":\"y\",\"tag_name\" : \"v7.2.9\",\"name\":\"Release v7.2.9\"}";
        Check(SAM.Picker.UpdateRelease.TagFromJson(json) == "v7.2.9", "tag from JSON");
        Check(SAM.Picker.UpdateRelease.TagFromJson("{\"message\":\"Not Found\"}") == null, "no tag in an error");

        var state = new SAM.Picker.UpdateRelease.State
        {
            LastCheckUtc = new DateTime(2026, 12, 19, 18, 30, 0, DateTimeKind.Utc),
            Latest = new Version(7, 2, 9),
        };
        var back = SAM.Picker.UpdateRelease.State.Parse(state.Format());
        Check(back.LastCheckUtc == state.LastCheckUtc && back.Latest == state.Latest && !back.Off, "state round trip");
        Check(!back.IsDue(state.LastCheckUtc.AddHours(23)) && back.IsDue(state.LastCheckUtc.AddHours(24)), "once a day");
        Check(new SAM.Picker.UpdateRelease.State().IsDue(DateTime.UtcNow), "never checked: due");
        var off = SAM.Picker.UpdateRelease.State.Parse("Check-For-Updates = False\r\nlatest = soon\nlast-check = yesterday");
        Check(off.Off && off.Latest == null && off.LastCheckUtc == DateTime.MinValue && !off.IsDue(DateTime.UtcNow), "turned off, bad lines ignored");
    }

    // Steam achievement sets (DLC groups) as the schema stores them: a "groups" node beside "stats".
    private static void AchievementSetTests()
    {
        var s = new MemoryStream();
        void Str(string v) { var b = Encoding.UTF8.GetBytes(v); s.Write(b, 0, b.Length); s.WriteByte(0); }
        void Key(KeyValueType t, string name) { s.WriteByte((byte)t); Str(name); }
        void Int(string name, int value) { Key(KeyValueType.Int32, name); s.Write(BitConverter.GetBytes(value), 0, 4); }
        void End() => s.WriteByte((byte)KeyValueType.End);
        Key(KeyValueType.None, "1938090");
        Key(KeyValueType.None, "stats"); End();
        Key(KeyValueType.None, "groups");
        Key(KeyValueType.None, "3");
        Key(KeyValueType.None, "name"); Key(KeyValueType.String, "english"); Str("Black Ops 7"); Key(KeyValueType.String, "german"); Str("BO7 (de)"); End();
        Int("dlcappid", 3606480); Int("order", 1); End();
        Key(KeyValueType.None, "1");
        Key(KeyValueType.None, "name"); Key(KeyValueType.String, "english"); Str("MW4 Campaign"); End();
        Int("dlcappid", 4435490); Int("order", 0); End();
        Key(KeyValueType.None, "7");
        Key(KeyValueType.None, "name"); Key(KeyValueType.String, "english"); Str("Retired"); End();
        Int("order", 2); Key(KeyValueType.String, "archived"); Str("1"); End();
        Key(KeyValueType.None, "junk"); End(); // not a number: ignored
        End(); // groups
        End(); // app
        End(); // root
        var kv = new KeyValue();
        Check(kv.ReadAsBinary(s.ToArray()), "parse set schema");

        string Localize(KeyValue node, string fallback) => node["english"].AsString(fallback);
        var sets = SAM.Game.Stats.AchievementSets.Parse(kv["1938090"], Localize, "Base game");
        Check(sets.Count == 4, "base game plus three sets: " + sets.Count);
        Check(sets[0].IsBaseGame && sets[0].Name == "Base game" && !sets[0].IsDlc, "base game first");
        Check(sets[1].Id == 1 && sets[2].Id == 3 && sets[3].Id == 7, "sets in Steam's order, not id order");
        Check(sets[2].Name == "Black Ops 7" && sets[2].DlcAppId == 3606480 && sets[2].IsDlc, "name and DLC app id");
        Check(sets[3].IsArchived && !sets[3].IsDlc && !sets[2].IsArchived, "archived flag");

        var none = new KeyValue();
        Check(none.ReadAsBinary(new byte[] { 0, (byte)'1', 0, 0, (byte)'s', (byte)'t', (byte)'a', (byte)'t', (byte)'s', 0, 8, 8, 8 }), "parse plain schema");
        Check(SAM.Game.Stats.AchievementSets.Parse(none["1"], Localize, "Base game").Count == 0, "no groups node: no sets");
        Check(SAM.Game.Stats.AchievementSets.Parse(null, Localize, "Base game").Count == 0, "no app node: no sets");

        Check(SAM.Game.Stats.AchievementSets.Resolve(3, sets) == 3, "known group");
        Check(SAM.Game.Stats.AchievementSets.Resolve(99, sets) == 0 && SAM.Game.Stats.AchievementSets.Resolve(0, sets) == 0, "unknown or no group is the base game");
        Check(SAM.Game.Stats.AchievementSets.Position(3, sets) == 2 && SAM.Game.Stats.AchievementSets.Position(99, sets) == 0, "position in display order");
        Check(SAM.Game.Stats.AchievementSets.Position(3, null) == 0 && SAM.Game.Stats.AchievementSets.Resolve(3, null) == 0, "no sets: everything is the base game");
        var ungrouped = SAM.Game.Stats.AchievementSets.GroupBySet(new[] { "b", "a" }, item => 3, item => item, null, out var noStarts);
        Check(string.Join(",", ungrouped) == "a,b" && noStarts.Count == 0, "no sets: alphabetical, no headings");

        var items = new[] { ("zeta", 0), ("alpha", 3), ("beta", 99), ("mw", 1), ("gamma", 3) };
        var ordered = SAM.Game.Stats.AchievementSets.GroupBySet(items, item => item.Item2, item => item.Item1, sets, out var starts);
        Check(string.Join(",", ordered.Select(item => item.Item1)) == "beta,zeta,mw,alpha,gamma", "grouped then alphabetical: " + string.Join(",", ordered.Select(item => item.Item1)));
        Check(starts.Count == 3 && starts[0] == (0, sets[0]) && starts[1] == (2, sets[1]) && starts[2] == (3, sets[2]), "a heading where each non-empty set starts");

        bool Owns(uint app) => app == 4435490;
        Check(SAM.Game.Stats.AchievementSets.CanUnlock(0, false, sets, Owns), "base game unlocks");
        Check(SAM.Game.Stats.AchievementSets.CanUnlock(1, false, sets, Owns), "owned DLC unlocks");
        Check(!SAM.Game.Stats.AchievementSets.CanUnlock(3, false, sets, Owns), "unowned DLC doesn't");
        Check(!SAM.Game.Stats.AchievementSets.CanUnlock(7, false, sets, Owns), "archived set doesn't");
        Check(!SAM.Game.Stats.AchievementSets.CanUnlock(0, true, sets, Owns), "archived achievement doesn't");
        Check(SAM.Game.Stats.AchievementSets.CanUnlock(5, false, new System.Collections.Generic.List<SAM.Game.Stats.AchievementSet>(), Owns), "game without sets unlocks");
    }

    private static void GameArtTests()
    {
        Check(SAM.Picker.GameArt.Initial("portal 2") == "P", "initial is the first letter, upper case");
        Check(SAM.Picker.GameArt.Initial("  ...7 Days to Die") == "7", "initial skips punctuation and allows digits");
        Check(SAM.Picker.GameArt.Initial("!!!") == "?" && SAM.Picker.GameArt.Initial("") == "?" && SAM.Picker.GameArt.Initial(null) == "?", "no letter gives ?");
        Check(SAM.Picker.GameArt.Initial("\U0001F600 Smile") == "S", "initial skips emoji");

        var logo = new System.Drawing.Size(184, 69);
        Check(SAM.Picker.GameArt.CoverCrop(new System.Drawing.Size(184, 69), logo) == new System.Drawing.Rectangle(0, 0, 184, 69), "same size is used whole");
        Check(SAM.Picker.GameArt.CoverCrop(new System.Drawing.Size(368, 138), logo) == new System.Drawing.Rectangle(0, 0, 368, 138), "same shape is used whole");
        // A store header (460x215) is taller than a capsule: its middle band is used.
        Check(SAM.Picker.GameArt.CoverCrop(new System.Drawing.Size(460, 215), logo) == new System.Drawing.Rectangle(0, 21, 460, 172), "header cropped top and bottom");
        Check(SAM.Picker.GameArt.CoverCrop(new System.Drawing.Size(1000, 100), logo) == new System.Drawing.Rectangle(366, 0, 267, 100), "wide image cropped at the sides");
        Check(SAM.Picker.GameArt.CoverCrop(System.Drawing.Size.Empty, logo) == System.Drawing.Rectangle.Empty, "empty image left alone");

        Check(new SAM.UI.GameProgress(5, 5, 0).IsComplete && new SAM.UI.GameProgress(6, 5, 0).IsComplete, "all unlocked is complete");
        Check(!new SAM.UI.GameProgress(4, 5, 0).IsComplete && !new SAM.UI.GameProgress(0, 0, 0).IsComplete, "partial or no achievements is not complete");
    }

    private static void StatsMessageTests()
    {
        string fail = SAM.Game.StatsMessages.Refusal(2);
        Check(fail.Contains("no achievements or stats") && fail.EndsWith("(result 2, Fail)."), "fail explains no stats: " + fail);
        Check(SAM.Game.StatsMessages.Refusal(15).Contains("may not own the game"), "access denied explains ownership");
        Check(SAM.Game.StatsMessages.Refusal(16).Contains("try again") && SAM.Game.StatsMessages.Refusal(48).Contains("(result 48, TryAnotherCM)"), "timeouts say try again");
        Check(SAM.Game.StatsMessages.Refusal(999) == "Steam couldn't read this game's stats (result 999).", "unknown result keeps its number");
    }

    private static void PaletteTests()
    {
        foreach (var (name, p) in new[] { ("light", SAM.UI.Palette.Light), ("dark", SAM.UI.Palette.Dark) })
        {
            void AtLeast(string what, System.Drawing.Color a, System.Drawing.Color b, double min) =>
                Check(SAM.UI.Contrast.Ratio(a, b) >= min, $"{name}: {what} contrast {SAM.UI.Contrast.Ratio(a, b):F2} < {min}");

            foreach (var (label, back) in new[] {
                ("background", p.Background), ("surface", p.Surface), ("surface hover", p.SurfaceHover),
                ("hover", p.Hover), ("pressed", p.Pressed), ("selected", p.Selected), ("protected row", p.ProtectedRow) })
            {
                AtLeast("text on " + label, p.Text, back, 7.0);
            }
            AtLeast("muted text on background", p.TextMuted, p.Background, 4.5);
            AtLeast("muted text on surface", p.TextMuted, p.Surface, 4.5);
            AtLeast("accent text on accent", p.AccentText, p.Accent, 4.5);
            AtLeast("accent text on accent hover", p.AccentText, p.AccentHover, 4.5);
            AtLeast("accent text on accent pressed", p.AccentText, p.AccentPressed, 4.5);
            AtLeast("accent on background", p.Accent, p.Background, 3.0);
            AtLeast("accent on surface", p.Accent, p.Surface, 3.0);
            AtLeast("error text on surface", p.Danger, p.Surface, 4.5);
            AtLeast("error text on background", p.Danger, p.Background, 4.5);
        }

        Check(SAM.UI.Palette.Dark.IsDark && !SAM.UI.Palette.Light.IsDark, "palette flags");
        Check(SAM.UI.ThemeModeText.Parse("DARK ") == SAM.UI.ThemeMode.Dark && SAM.UI.ThemeModeText.Parse("light") == SAM.UI.ThemeMode.Light, "parse theme");
        Check(SAM.UI.ThemeModeText.Parse("system") == SAM.UI.ThemeMode.System && SAM.UI.ThemeModeText.Parse(null) == SAM.UI.ThemeMode.System && SAM.UI.ThemeModeText.Parse("junk") == SAM.UI.ThemeMode.System, "unknown theme falls back to system");
        foreach (SAM.UI.ThemeMode m in Enum.GetValues(typeof(SAM.UI.ThemeMode)))
        {
            Check(SAM.UI.ThemeModeText.Parse(SAM.UI.ThemeModeText.ToText(m)) == m, "theme text round trip");
        }
        var mixed = SAM.UI.Palette.Mix(System.Drawing.Color.Black, System.Drawing.Color.White, 0.5);
        Check(mixed.R == 128 && SAM.UI.Palette.Mix(System.Drawing.Color.Black, System.Drawing.Color.White, 0).R == 0, "mix");
    }

    private static void WaitAdjustmentTests()
    {
        const long Hour = 3600;
        // Gaps: 0, 10 min, 2 h, 90 days (player away), 30 min.
        uint t = 1_000_000;
        var items = ScheduleTiming.Order(new[] {
            new ScheduledAchievement { Id = "a", SourceTime = t },
            new ScheduledAchievement { Id = "b", SourceTime = t += 600 },
            new ScheduledAchievement { Id = "c", SourceTime = t += (uint)(2 * Hour) },
            new ScheduledAchievement { Id = "d", SourceTime = t += (uint)(90 * 24 * Hour) },
            new ScheduledAchievement { Id = "e", SourceTime = t += 1800 },
        });
        var plan = new AchievementSchedule { Items = items };
        long Wait(int i) => plan.EffectiveWaitTicks(i);

        // Unadjusted (also how files saved before this feature behave): exact source gaps.
        Check(plan.HasValidSettings() && Wait(3) == TimeSpan.FromDays(90).Ticks && Wait(1) == TimeSpan.FromMinutes(10).Ticks, "default is exact gaps");

        plan.BreakThresholdTicks = TimeSpan.FromHours(6).Ticks;
        plan.BreakTicks = TimeSpan.FromMinutes(10).Ticks;
        Check(Wait(3) == TimeSpan.FromMinutes(10).Ticks, "long gap becomes the break");
        Check(Wait(2) == TimeSpan.FromHours(2).Ticks && Wait(4) == TimeSpan.FromMinutes(30).Ticks, "gaps under threshold unchanged");
        Check(Wait(0) == 0, "first wait stays zero");

        plan.SpeedFactor = 2;
        Check(Wait(2) == TimeSpan.FromHours(1).Ticks && Wait(4) == TimeSpan.FromMinutes(15).Ticks, "speed divides normal gaps");
        Check(Wait(3) == TimeSpan.FromMinutes(10).Ticks, "speed does not change the break");

        plan.BreakThresholdTicks = TimeSpan.FromHours(2).Ticks; // gap of exactly 2 h is not "longer than"
        Check(Wait(2) == TimeSpan.FromHours(1).Ticks, "threshold is exclusive");

        var s = plan.Summarize();
        Check(s.OriginalTicks == items.Sum(i => i.WaitTicks) && s.TotalTicks == Enumerable.Range(0, 5).Sum(i => Wait(i)), "summary totals");
        Check(s.LongestTicks == TimeSpan.FromHours(1).Ticks && s.ShortenedCount == 4, "summary longest and shortened");

        plan.BreakThresholdTicks = 0;
        plan.SpeedFactor = 1;
        Check(plan.Summarize().ShortenedCount == 0, "no adjustment shortens nothing");

        Check(new AchievementSchedule { BreakThresholdTicks = 100, BreakTicks = 100 }.HasValidSettings(), "break equal to threshold ok");
        Check(!new AchievementSchedule { BreakThresholdTicks = 100, BreakTicks = 101 }.HasValidSettings(), "reject break above threshold");
        Check(!new AchievementSchedule { BreakThresholdTicks = -1 }.HasValidSettings(), "reject negative threshold");
        Check(!new AchievementSchedule { SpeedFactor = 0.5 }.HasValidSettings(), "reject speed below 1");
        Check(!new AchievementSchedule { SpeedFactor = double.NaN }.HasValidSettings(), "reject NaN speed");
        Check(!new AchievementSchedule { SpeedFactor = 5000 }.HasValidSettings(), "reject huge speed");

        // Manual edits: win over break/speed, leave the stored source gap untouched, count separately.
        plan.BreakThresholdTicks = TimeSpan.FromHours(6).Ticks;
        plan.BreakTicks = TimeSpan.FromMinutes(10).Ticks;
        plan.SpeedFactor = 2;
        long sourceGap = items[3].WaitTicks;
        items[3].HasOverride = true;
        items[3].OverrideWaitTicks = TimeSpan.FromMinutes(45).Ticks;
        items[2].HasOverride = true;
        items[2].OverrideWaitTicks = TimeSpan.FromDays(3).Ticks; // edits may lengthen too
        Check(Wait(3) == TimeSpan.FromMinutes(45).Ticks && Wait(2) == TimeSpan.FromDays(3).Ticks, "override wins over break and speed");
        Check(items[3].WaitTicks == sourceGap && ScheduleTiming.HasValidTiming(items), "source gap untouched by edits");
        Check(Wait(1) == TimeSpan.FromMinutes(5).Ticks, "unedited rows still use the adjustment");
        var edited = plan.Summarize();
        Check(edited.EditedCount == 2 && edited.ShortenedCount == 2, "edited rows counted separately from shortened");
        Check(plan.HasAnyOverride() && plan.HasValidOverrides(), "valid overrides");

        items[3].OverrideWaitTicks = AchievementSchedule.MinEditedWaitTicks;
        Check(plan.HasValidOverrides(), "minimum edited wait is allowed");
        items[3].OverrideWaitTicks = AchievementSchedule.MinEditedWaitTicks - 1;
        Check(!plan.HasValidOverrides(), "reject edited wait below the minimum");
        items[3].OverrideWaitTicks = AchievementSchedule.MaxEditedWaitTicks + 1;
        Check(!plan.HasValidOverrides(), "reject edited wait above the maximum");
        items[3].OverrideWaitTicks = TimeSpan.FromMinutes(45).Ticks;
        items[0].HasOverride = true;
        items[0].OverrideWaitTicks = 0;
        Check(plan.HasValidOverrides() && Wait(0) == 0, "first entry may be edited to 0");
        items[0].HasOverride = false;

        var editedWriter = new StringWriter();
        new XmlSerializer(typeof(AchievementSchedule)).Serialize(editedWriter, plan);
        var editedBack = (AchievementSchedule)new XmlSerializer(typeof(AchievementSchedule)).Deserialize(new StringReader(editedWriter.ToString()));
        Check(editedBack.Items[3].HasOverride && editedBack.EffectiveWaitTicks(3) == TimeSpan.FromMinutes(45).Ticks && !editedBack.Items[1].HasOverride, "edits round trip");
        var noEdits = System.Text.RegularExpressions.Regex.Replace(editedWriter.ToString(), "<(HasOverride|OverrideWaitTicks)>[^<]*</\\1>", "");
        var legacyEdits = (AchievementSchedule)new XmlSerializer(typeof(AchievementSchedule)).Deserialize(new StringReader(noEdits));
        Check(!legacyEdits.HasAnyOverride() && legacyEdits.HasValidOverrides(), "file without edits loads with none");

        foreach (var item in items)
        {
            item.HasOverride = false;
            item.OverrideWaitTicks = 0;
        }
        plan.BreakThresholdTicks = 0;
        plan.SpeedFactor = 1;

        // Settings survive saving and loading; a file without them loads unadjusted.
        var serializer = new XmlSerializer(typeof(AchievementSchedule));
        plan.BreakThresholdTicks = TimeSpan.FromHours(6).Ticks;
        plan.BreakTicks = TimeSpan.FromMinutes(10).Ticks;
        plan.SpeedFactor = 2.5;
        var writer = new StringWriter();
        serializer.Serialize(writer, plan);
        var back = (AchievementSchedule)serializer.Deserialize(new StringReader(writer.ToString()));
        Check(back.BreakThresholdTicks == plan.BreakThresholdTicks && back.BreakTicks == plan.BreakTicks && back.SpeedFactor == 2.5, "settings round trip");
        Check(ScheduleTiming.HasValidTiming(back.Items), "stored source gaps still exact");

        var legacyXml = System.Text.RegularExpressions.Regex.Replace(writer.ToString(), "<(BreakThresholdTicks|BreakTicks|SpeedFactor)>[^<]*</\\1>", "");
        var legacy = (AchievementSchedule)serializer.Deserialize(new StringReader(legacyXml));
        Check(legacy.HasValidSettings() && legacy.SpeedFactor == 1.0 && legacy.EffectiveWaitTicks(3) == legacy.Items[3].WaitTicks, "legacy file loads unadjusted");
    }

    private static void AutoResumeTests()
    {
        var serializer = new XmlSerializer(typeof(AchievementSchedule));
        var items = ScheduleTiming.Order(new[] {
            new ScheduledAchievement { Id = "a", SourceTime = 100 },
            new ScheduledAchievement { Id = "b", SourceTime = 200 },
        });

        AchievementSchedule RoundTrip(AchievementSchedule s, out string xml)
        {
            using var w = new StringWriter();
            serializer.Serialize(w, s);
            xml = w.ToString();
            return (AchievementSchedule)serializer.Deserialize(new StringReader(xml));
        }

        var active = RoundTrip(new AchievementSchedule { Position = 1, Active = true, Items = items }, out string xml);
        Check(active.Active && active.ShouldAutoResume(), "active schedule round trip resumes");

        // The picker reads these exact XPaths (SAM.Picker GamePicker.IsScheduleActive).
        var nav = new System.Xml.XPath.XPathDocument(new StringReader(xml)).CreateNavigator();
        Check(nav.SelectSingleNode("/AchievementSchedule/Active")?.ValueAsBoolean == true, "picker xpath: Active");
        Check(nav.SelectSingleNode("/AchievementSchedule/Position")?.ValueAsInt == 1, "picker xpath: Position");
        Check(Convert.ToInt32(nav.Evaluate("count(/AchievementSchedule/Items/ScheduledAchievement)")) == 2, "picker xpath: Items");

        Check(!new AchievementSchedule { Position = 2, Active = true, Items = items }.ShouldAutoResume(), "completed schedule does not resume");
        Check(!new AchievementSchedule { Position = 0, Active = false, Items = items }.ShouldAutoResume(), "paused schedule does not resume");

        // Files saved before the Active flag existed load as paused.
        string legacy = xml.Replace("<Active>true</Active>", "");
        Check(!legacy.Contains("<Active>"), "legacy fixture has no Active element");
        var old = (AchievementSchedule)serializer.Deserialize(new StringReader(legacy));
        Check(!old.Active && !old.ShouldAutoResume() && old.Position == 1, "legacy file loads paused");

        // Saved paused: kept, but not resumed when SAM starts.
        var savedPaused = RoundTrip(new AchievementSchedule { Position = 0, Active = false, Items = items }, out _);
        Check(!savedPaused.Active && !savedPaused.ShouldAutoResume() && savedPaused.Position == 0, "saved paused schedule does not resume");

        // The source player's name is kept; files without one load with none.
        var named = RoundTrip(new AchievementSchedule { SourceId = 76561197960287930, SourceName = "Rabscuttle", Items = items }, out string namedXml);
        Check(named.SourceName == "Rabscuttle", "source name round trip");
        Check(!xml.Contains("<SourceName"), "no source name element when there is none");
        Check(RoundTrip(new AchievementSchedule { Items = items }, out _).SourceName == null, "file without a source name loads without one");
        Check(namedXml.Contains("<SourceName>Rabscuttle</SourceName>"), "source name saved");
    }

    private static void QueueTests()
    {
        StartChoice Never() => throw new InvalidOperationException("asked when it shouldn't");

        // One at a time: the first start runs as the queue's schedule, later ones wait in order.
        var q = new ScheduleQueueState();
        Check(q.Mode == QueueMode.OneAtATime, "one at a time by default");
        Check(q.DecideStart(10, queueHeld: false, Never) == StartDecision.RunInQueue && q.Running == 10, "free queue runs it");
        Check(q.DecideStart(20, queueHeld: true, Never) == StartDecision.Queued && q.PositionOf(20) == 1, "held queue queues it");
        Check(q.DecideStart(30, queueHeld: true, Never) == StartDecision.Queued && q.PositionOf(30) == 2, "queued in order");
        Check(q.DecideStart(20, queueHeld: true, Never) == StartDecision.Queued && q.Queued.Count == 2, "starting a queued one keeps its place");
        Check(q.DecideStart(10, queueHeld: true, Never) == StartDecision.RunInQueue && q.Running == 10, "resuming the queue's own schedule");

        // Held while its schedule has work left: nothing moves on.
        Check(q.Advance(queueHeld: true, _ => true) == 0 && q.Running == 10, "held queue doesn't move");
        // Done: the first queued that can still run takes over; ones that can't are dropped.
        Check(q.Advance(queueHeld: false, game => game != 20) == 30 && q.Running == 30 && q.Queued.Count == 0, "advance skips what can't run");
        Check(q.Advance(queueHeld: false, _ => true) == 0 && q.Running == 0, "empty queue stops");

        // Run now puts the queue's schedule back at the front, where it left off.
        q = new ScheduleQueueState { Running = 1, Queued = new() { 2, 3, 4 } };
        Check(q.RunNow(3, queueHeld: true) == 1 && q.Running == 3 && q.Queued.SequenceEqual(new long[] { 1, 2, 4 }), "run now swaps with the queue's schedule");
        Check(q.RunNow(2, queueHeld: false) == 0 && q.Running == 2 && q.Queued.SequenceEqual(new long[] { 1, 4 }), "run now on a free queue pauses nothing");

        // Reordering stays inside the queue.
        q = new ScheduleQueueState { Queued = new() { 5, 6, 7 } };
        Check(q.MoveUp(6) && q.Queued.SequenceEqual(new long[] { 6, 5, 7 }), "move up");
        Check(!q.MoveUp(6) && !q.MoveDown(7) && !q.MoveUp(99), "ends and strangers don't move");
        Check(q.MoveDown(6) && q.Queued.SequenceEqual(new long[] { 5, 6, 7 }), "move down");

        // Forgetting: deleted, completed, or paused while queued.
        q = new ScheduleQueueState { Running = 5, Queued = new() { 6, 7 } };
        q.Forget(6);
        q.Forget(5);
        Check(q.Running == 0 && q.Queued.SequenceEqual(new long[] { 7 }), "forget");

        // Several at once: always alongside, and the queue isn't touched.
        q = new ScheduleQueueState { Mode = QueueMode.Several, Running = 1, Queued = new() { 2 } };
        Check(q.DecideStart(2, queueHeld: true, Never) == StartDecision.RunAlongside && q.Queued.Count == 0 && q.Running == 1, "several runs alongside");
        q = new ScheduleQueueState { Queued = new() { 2, 3 } };
        Check(q.TakeQueued().SequenceEqual(new long[] { 2, 3 }) && q.Queued.Count == 0, "switching to several empties the queue");

        // Ask each time: only asked when the queue is held by another schedule.
        q = new ScheduleQueueState { Mode = QueueMode.Ask, Running = 1 };
        Check(!q.WouldAsk(1, queueHeld: true) && !q.WouldAsk(2, queueHeld: false) && q.WouldAsk(2, queueHeld: true), "when to ask");
        Check(q.DecideStart(2, queueHeld: true, () => StartChoice.Queue) == StartDecision.Queued && q.PositionOf(2) == 1, "ask: queue it");
        Check(q.DecideStart(3, queueHeld: true, () => StartChoice.RunAlongside) == StartDecision.RunAlongside && q.PositionOf(3) == 0, "ask: alongside");
        Check(q.DecideStart(4, queueHeld: true, () => StartChoice.Cancel) == StartDecision.Cancelled && q.PositionOf(4) == 0, "ask: cancel");

        // Saved and loaded; a hand-edited file is tidied.
        var serializer = new XmlSerializer(typeof(ScheduleQueueState));
        using var writer = new StringWriter();
        serializer.Serialize(writer, new ScheduleQueueState { Mode = QueueMode.Ask, Running = 9, Queued = new() { 8, 7 } });
        var loaded = (ScheduleQueueState)serializer.Deserialize(new StringReader(writer.ToString()));
        Check(loaded.Mode == QueueMode.Ask && loaded.Running == 9 && loaded.Queued.SequenceEqual(new long[] { 8, 7 }), "queue round trip");
        var messy = new ScheduleQueueState { Running = 3, Queued = new() { 3, 4, 4, 0, -1, 5 }, Mode = (QueueMode)42 };
        messy.Normalize();
        Check(messy.Queued.SequenceEqual(new long[] { 4, 5 }) && messy.Mode == QueueMode.OneAtATime, "normalize");
        var empty = (ScheduleQueueState)serializer.Deserialize(new StringReader("<ScheduleQueueState />"));
        empty.Normalize();
        Check(empty.Mode == QueueMode.OneAtATime && empty.Running == 0 && empty.Queued.Count == 0, "empty file is the default queue");
    }

    private static void ScheduleSourceTests()
    {
        Check(ScheduleSource.Describe("Rabscuttle", 76561197960287930) == "Rabscuttle (Steam ID 76561197960287930)", "name and Steam ID");
        Check(ScheduleSource.Describe(null, 76561197960287930) == "Steam ID 76561197960287930", "Steam ID alone without a name");
        Check(ScheduleSource.Describe("   ", 1) == "Steam ID 1", "blank name is no name");
        Check(ScheduleSource.CleanName("  Ab\u0007c\r\n ") == "Abc", "control characters and spaces removed");
        Check(ScheduleSource.CleanName(new string('x', 100)).Length == ScheduleSource.MaxNameLength, "long names cut");
        string emoji = new string('x', ScheduleSource.MaxNameLength - 1) + "\U0001F600";
        string cut = ScheduleSource.CleanName(emoji);
        Check(cut.Length == ScheduleSource.MaxNameLength - 1 && !char.IsHighSurrogate(cut[cut.Length - 1]), "a cut never splits an emoji");
        Check(ScheduleSource.CleanName(null) == null && ScheduleSource.CleanName("") == null, "no name stays none");
    }

    private static void SortingTests()
    {
        var rows = new[] {
            new ScheduleRowKey { Order = 0, Name = "Zeta", SourceTime = 100, WaitTicks = 0 },
            new ScheduleRowKey { Order = 1, Name = "alpha", SourceTime = 300, WaitTicks = 50 },
            new ScheduleRowKey { Order = 2, Name = "Mid", SourceTime = 300, WaitTicks = 0 },
            new ScheduleRowKey { Order = 3, IsSkipped = true, Name = "Aardvark" },
            new ScheduleRowKey { Order = 4, IsSkipped = true, Name = "Already" },
        };

        string Sorted(ScheduleColumn column, bool descending)
        {
            var copy = (ScheduleRowKey[])rows.Clone();
            Array.Sort(copy, (a, b) => ScheduleSorting.Compare(a, b, column, descending));
            return string.Join(",", Array.ConvertAll(copy, r => r.Order.ToString()));
        }

        Check(Sorted(ScheduleColumn.Achievement, false) == "1,2,0,3,4", "name ascending, case-insensitive, skipped last");
        Check(Sorted(ScheduleColumn.Achievement, true) == "0,2,1,3,4", "name descending keeps skipped last in order");
        Check(Sorted(ScheduleColumn.SourceTime, false) == "0,1,2,3,4", "time ascending, ties by schedule order");
        Check(Sorted(ScheduleColumn.SourceTime, true) == "1,2,0,3,4", "time descending, ties by schedule order");
        Check(Sorted(ScheduleColumn.Wait, false) == "0,2,1,3,4", "wait ascending");
        Check(Sorted(ScheduleColumn.Wait, true) == "1,0,2,3,4", "wait descending");
    }

    private static void LibraryTests()
    {
        // Steam's library cache (shape as written by the Steam client).
        var steam = SAM.UI.AchievementProgress.ParseSteamCache(
            "{\"nVersion\":1,\"mapCache\":[[2840770,{\"appid\":2840770,\"unlocked\":32,\"total\":52,\"percentage\":61.53845977783203,\"all_unlocked\":false,\"cache_time\":1795962061}]," +
            "[1481400,{\"appid\":1481400,\"unlocked\":7,\"total\":7,\"percentage\":100,\"all_unlocked\":true,\"cache_time\":1795554125}]," +
            "[10,{\"appid\":10,\"unlocked\":0,\"total\":0,\"cache_time\":5}]]}");
        Check(steam.Count == 3, "steam cache entries");
        Check(steam[2840770].Unlocked == 32 && steam[2840770].Total == 52 && steam[2840770].Time == 1795962061, "steam cache values");
        Check(Math.Abs(steam[2840770].Percent - 61.538) < 0.01 && steam[1481400].Percent == 100, "percent");
        Check(SAM.UI.AchievementProgress.ParseSteamCache("not json").Count == 0, "garbage cache");

        // SAM's cache: replaces the game's line, keeps other accounts and games.
        string path = Path.Combine(Path.GetTempPath(), "sam-progress-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            SAM.UI.AchievementProgress.Record(path, 1, 480, 1, 10, 100);
            SAM.UI.AchievementProgress.Record(path, 2, 480, 9, 10, 100);
            SAM.UI.AchievementProgress.Record(path, 1, 480, 5, 10, 200);
            SAM.UI.AchievementProgress.Record(path, 1, 220, 2, 4, 200);
            var mine = SAM.UI.AchievementProgress.ReadSamCache(path, 1);
            Check(mine.Count == 2 && mine[480].Unlocked == 5 && mine[220].Total == 4, "sam cache per account");
            Check(SAM.UI.AchievementProgress.ReadSamCache(path, 2)[480].Unlocked == 9, "other account kept");
            Check(File.ReadAllLines(path).Length == 3, "line replaced, not appended");
        }
        finally
        {
            File.Delete(path);
        }

        // Library order.
        var games = new (string Name, SAM.UI.GameProgress? Progress)[]
        {
            ("beta", new SAM.UI.GameProgress(5, 10, 0)),    // 50%
            ("Alpha", null),                                // unknown
            ("delta", new SAM.UI.GameProgress(10, 10, 0)),  // 100%
            ("Charlie", new SAM.UI.GameProgress(0, 0, 0)),  // no achievements
            ("echo", new SAM.UI.GameProgress(1, 10, 0)),    // 10%
            ("Foxtrot", new SAM.UI.GameProgress(1, 2, 0)),  // 50%, ties with beta
        };
        string Order(SAM.UI.LibrarySort sort)
        {
            var copy = (ValueTuple<string, SAM.UI.GameProgress?>[])games.Clone();
            Array.Sort(copy, (a, b) => SAM.UI.LibrarySorting.Compare(a.Item1, a.Item2, b.Item1, b.Item2, sort));
            return string.Join(",", Array.ConvertAll(copy, g => g.Item1));
        }
        Check(Order(SAM.UI.LibrarySort.NameAscending) == "Alpha,beta,Charlie,delta,echo,Foxtrot", "name A to Z, case-insensitive");
        Check(Order(SAM.UI.LibrarySort.NameDescending) == "Foxtrot,echo,delta,Charlie,beta,Alpha", "name Z to A");
        Check(Order(SAM.UI.LibrarySort.ProgressDescending) == "delta,beta,Foxtrot,echo,Alpha,Charlie", "most complete, unknown last by name");
        Check(Order(SAM.UI.LibrarySort.ProgressAscending) == "echo,beta,Foxtrot,delta,Alpha,Charlie", "least complete, unknown last by name");
        Check(SAM.UI.LibrarySorting.Parse("ProgressAscending") == SAM.UI.LibrarySort.ProgressAscending, "parse setting");
        Check(SAM.UI.LibrarySorting.Parse("bogus") == SAM.UI.LibrarySort.NameAscending && SAM.UI.LibrarySorting.Parse(null) == SAM.UI.LibrarySort.NameAscending, "bad setting falls back");
    }

    private static void KeyValueTests()
    {
        byte[] Schema()
        {
            var s = new MemoryStream();
            void Str(string v) { var b = Encoding.UTF8.GetBytes(v); s.Write(b, 0, b.Length); s.WriteByte(0); }
            void Key(KeyValueType t, string name) { s.WriteByte((byte)t); Str(name); }
            Key(KeyValueType.None, "480");
            Key(KeyValueType.None, "stats");
            Key(KeyValueType.String, "Name"); Str("välue");
            Key(KeyValueType.Int32, "int"); s.Write(BitConverter.GetBytes(-42), 0, 4);
            Key(KeyValueType.UInt64, "big"); s.Write(BitConverter.GetBytes(0x1_0000_0007UL), 0, 8);
            Key(KeyValueType.Float32, "f"); s.Write(BitConverter.GetBytes(1.5f), 0, 4);
            Key(KeyValueType.String, "empty"); Str("");
            Key(KeyValueType.String, "dup"); Str("first");
            Key(KeyValueType.String, "DUP"); Str("second");
            s.WriteByte((byte)KeyValueType.End);
            s.WriteByte((byte)KeyValueType.End);
            s.WriteByte((byte)KeyValueType.End);
            return s.ToArray();
        }

        var data = Schema();
        var kv = new KeyValue();
        Check(kv.ReadAsBinary(data), "parse schema");
        var stats = kv["480"]["STATS"];
        Check(stats.Valid && stats.Children.Count == 7, "nested lookup is case-insensitive");
        Check(stats["name"].AsString("") == "välue", "utf-8 string");
        Check(stats["int"].AsInteger(0) == -42, "int32");
        Check((ulong)stats["big"].Value == 0x1_0000_0007UL && stats["big"].AsInteger(0) == 7, "uint64");
        Check(stats["f"].AsFloat(0) == 1.5f, "float32");
        Check(stats["empty"].Valid && stats["empty"].AsString("x") == "", "empty string");
        Check(stats["dup"].AsString("") == "first", "duplicate keys: first wins, no throw");
        Check(!stats["missing"].Valid && !stats["missing"]["deeper"].Valid, "missing keys are invalid");

        var stream = new KeyValue();
        Check(stream.ReadAsBinary(new MemoryStream(data)) && stream["480"]["stats"]["int"].AsInteger(0) == -42, "stream overload");

        Check(!new KeyValue().ReadAsBinary(data.AsSpan(0, data.Length - 1).ToArray()), "reject truncated data");
        Check(!new KeyValue().ReadAsBinary(new byte[] { (byte)KeyValueType.String, (byte)'a' }), "reject unterminated string");
        Check(!new KeyValue().ReadAsBinary(new byte[] { (byte)KeyValueType.Int32, (byte)'a', 0, 1, 2 }), "reject short int32");
        Check(!new KeyValue().ReadAsBinary(new byte[] { (byte)KeyValueType.WideString, (byte)'a', 0, 0, 8 }), "reject wstring");
        Check(!new KeyValue().ReadAsBinary(new byte[] { 0x42, 0 }), "reject unknown type");
        Check(!new KeyValue().ReadAsBinary(Array.Empty<byte>()), "reject empty");
    }
}

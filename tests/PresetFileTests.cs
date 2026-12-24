// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;
using BepInEx.Configuration;
using Devour.Enhancements;
using Devour.ModSettingsMenu;

internal static class PresetFileTests
{
    internal static void Run(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("devour-presets-");
        try { Exercise(folder.FullName, check); }
        finally { folder.Delete(true); }
    }

    private static void Exercise(string directory, Action<bool, string> check)
    {
        string path = Path.Combine(directory, "练习.json");
        string earlier = Path.Combine(directory, "A.json");
        string bad = Path.Combine(directory, "bad.json");
        var file = new ConfigFile(Path.Combine(directory, "test.cfg"), false);
        var picks = new Queue<Task<string>>();
        using var source = new Settings(file, directory: directory, chooseFile: (folder, _) =>
        {
            check(folder == directory, "export opens preset directory");
            return picks.Dequeue();
        });
        using var registration = source.Register("file.tests");
        var mod = SettingsMenu.Mods.Single(m => m.Id == "file.tests");
        var page = mod.Pages.First();
        var selector = page.Items.OfType<ChoiceSetting>().Single();
        ActionSetting Action(string name) => page.Items.OfType<ActionSetting>().Single(i => i.Label.Key == "preset." + name);
        var refresh = Action("refresh");
        var export = Action("export");
        var custom = source.ExportValues();
        for (int i = 0; i < 7; i++)
        {
            var bytes = source.ExportValues();
            using var json = JsonDocument.Parse(bytes);
            var fields = json.RootElement.EnumerateObject().ToArray();
            check(fields.Length == 135 && json.RootElement.TryGetProperty("AllowFlight", out _) &&
                json.RootElement.TryGetProperty("AllowNoClip", out _) && fields.All(f => f.Value.ValueKind is JsonValueKind.String or
                JsonValueKind.Number or JsonValueKind.False or JsonValueKind.True) &&
                fields.All(f => !f.Name.StartsWith("Host") && f.Name is not ("Flight" or "NoClip")),
                "only persistent values " + selector.Display());
            Settings.WriteValues(path, bytes);
            using var target = new Settings(new ConfigFile(), directory: directory);
            using var targetMenu = target.Register("file.target");
            var choice = SettingsMenu.Mods.Single(m => m.Id == "file.target").Pages.First().Items.OfType<ChoiceSetting>().Single();
            for (int j = 0; j < 7; j++) choice.Advance();
            check(choice.Display() == "练习" && bytes.SequenceEqual(target.ExportValues()), "round trip " + selector.Display());
            selector.Advance();
        }
        check(selector.Label.Value == "预设选择" && selector.Display() == "自定义", "selector before scan");
        const string first = """
            {"Danger.BloodRange":{"value":7,"locked":true},"Jump":{"value":2,"max":3},"Radar.MapRadius":{"value":40,"min":25},"Radar.Dots":true,
             "IndicatorColors.Bosses":{"value":"#00CAFE","locked":true},"InstantImmunity":{"value":true,"locked":true},
             "StandingWalk":1.2,"Radar.Position":"BottomLeft","Bosses":{"value":1,"max":1}}
            """;
        File.WriteAllText(path, first);
        File.WriteAllText(earlier, """{"Jump":4}""");
        File.WriteAllText(bad, """{"Jump":5,"Jump":4}""");
        refresh.Run();
        check(source.Profiles.Count == 8 && source.ExportValues().SequenceEqual(custom), "scan skips duplicate keys");
        for (int j = 0; j < 7; j++) selector.Advance();
        check(selector.Display() == "A" && source[Key.Jump] == 4, "sort by filename");
        selector.Advance();
        check(Action("reset").ResetTarget() == "练习", "reset confirmation names external preset");
        check(selector.Display() == "练习" && source.RadarDots && source.MapRadius == 40 &&
            source.Position == Settings.Corner.BottomLeft && source[Key.Jump] == 2, "named profile");
        check(mod.Pages.Single(p => p.Title.Key == "rule.title").Items.OfType<ChoiceSetting>().Single(c => c.Visible).Editable, "independent room policy");
        var palette = mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(p => p.Label.Key == "page.colors").Child;
        check(palette.Items.Count(i => i.Visible && i is ReadoutSetting) == 1 &&
            palette.Items.Count(i => i.Visible && i is ColorSetting) == 6, "individual palette locks");
        var danger = mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(p => p.Label.Key == "page.compass")
            .Child.Items.OfType<SubpageSetting>().Single(p => p.Label.Key == "page.danger").Child;
        danger.Items.OfType<SliderSetting>().Single(s => s.Visible && s.Label.Key == "view.warningRange").Change(0);
        check(source.WarningRange == 7 && source.BloodRange == 7, "linked slider respects locked threshold");
        var jump = mod.Pages.Single(p => p.Title.Key == "page.movement").Items.OfType<SliderSetting>().Single(t => t.Visible && t.Label.Key == "option.Jump");
        jump.Change(jump.Count);
        check(source[Key.Jump] == 3, "dynamic upper limit");
        jump.Reset();
        check(source[Key.Jump] == 2, "single reset uses file default");
        source.Flip(Key.InstantImmunity);
        check(source.Flag(Key.InstantImmunity), "file lock");
        source.Set(Option.All[(int)Key.Jump], 2.5f);
        check(File.ReadAllText(path) == first, "changes never rewrite the source");
        File.Delete(earlier);
        File.WriteAllText(path, first.Replace("1.2", "1.5").Replace("\"value\":2", "\"value\":1"));
        refresh.Run();
        check(selector.Display() == "练习" && source[Key.Jump] == 2.5f && source[Key.StandingWalk] == 1.5f,
            "reorder, retained overrides, updated defaults");
        using (var loaded = new Settings(new ConfigFile(file.ConfigFilePath, false), directory: directory))
            check(loaded[Key.Jump] == 2.5f && loaded[Key.StandingWalk] == 1.5f, "persistence");
        Action("reset").Run();
        check(source[Key.Jump] == 1, "reset to changed source");
        foreach (string invalid in new[] { "{}", "{", """{"Jump":1,"HostRules.All":1}""",
            """{"Radar.Opacity":72}""", """{"IndicatorColors.Keys":"bad"}""", """{"Flight":true}""",
            """{"Jump":1.25}""", """{"Jump":{"value":2,"min":3}}""", """{"Jump":{"value":2,"locked":true,"max":4}}""",
            """{"Jump":{"value":10,"min":10}}""", """{"Danger.BloodRange":20}""", """{"Slots":11}""" })
        {
            File.WriteAllText(bad, invalid);
            refresh.Run();
            check(source.Profiles.Count == 7 && source[Key.Jump] == 1, "skip bad file " + invalid);
        }
        File.WriteAllBytes(bad, new byte[65537]);
        File.Delete(path);
        refresh.Run();
        check(selector.Display() == "自定义" && source.Profiles.Count == 6 && source.ExportValues().SequenceEqual(custom),
            "removed file returns to custom");
        picks.Enqueue(Task.FromResult<string>(null));
        export.Run();
        source.PollPresetFile();
        check(export.Status == "" && !File.Exists(path), "cancel export");
        picks.Enqueue(Task.FromResult(path));
        export.Run();
        check(!refresh.Enabled && !export.Enabled, "one dialog at a time");
        source.PollPresetFile();
        source.Set(Option.All[(int)Key.Jump], 3);
        selector.Select(1);
        mod.Reset();
        check(mod.Pages.First().Title.Key == "preset.title" && selector.Selected == 0 && source[Key.Jump] == 3,
            "reset all switches profiles last and preserves personal settings after a refresh");
        check(export.Status == "已导出" && File.ReadAllBytes(path).SequenceEqual(custom), "export to disk");
    }
}

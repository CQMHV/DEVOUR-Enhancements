// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.Enhancements;
using Devour.ModSettingsMenu;
using Photon.Bolt;
using static Devour.Enhancements.Settings.PresetValue;

internal static class PresetTests
{
    internal static void Run(Action<bool, string> check)
    {
        var network = (BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, BoltNetwork.IsServer);
        try
        {
            BoltNetwork.IsRunning = false;
            VerifyCatalog(check);
            PresetFileTests.Run(check);
            var config = new ConfigFile();
            using var settings = new Settings(config);
            using var registration = settings.Register("preset.tests");
            var page = SettingsMenu.Mods.Single(m => m.Id == "preset.tests").Pages.Single(p => p.Title.Key == "preset.title");
            T Row<T>(string name) where T : Setting => (T)page.Items.Single(i => i.Label.Key == "preset." + name);
            var selector = Row<ChoiceSetting>("selection");
            foreach (string label in new[] { "自定义", "无害", "简单", "普通", "困难", "梦魇", "终末" })
            {
                check(selector.Display() == label, "built-in preset order " + label);
                check(Row<ActionSetting>("reset").ResetTarget() == label, "confirm the displayed profile " + label);
                selector.Advance();
            }
            check(selector.Display() == "自定义", "built-in preset cycle returns to custom");
            selector.Advance();
            var pages = SettingsMenu.Mods.Single(m => m.Id == "preset.tests").Pages;
            check(settings[Key.ShadowLift] == 100 && settings[Key.Range] == 4 && settings[Key.StandingSprint] == 2.5f &&
                settings[Key.Radar] == 1 && settings[Key.RadarBosses] == 2 && settings[Key.RadarItems] == 1 && settings[Key.CompassItems] == 1 &&
                settings[Key.SceneMode] == 1 && settings[Key.CalmHint] == 2 && settings[Key.Rescue] == 1,
                "Harmless defaults");
            foreach (var opt in Option.All.Where(o => o.Travel || o.Progress || o.Key is Key.CalmHint or
                Key.NonInstantImmunity or Key.InstantImmunity or Key.SlowImmunity or Key.Stack or Key.Slots))
            {
                var before = settings[opt.Key];
                settings.Set(opt, before == opt.Min ? opt.Max : opt.Min);
                check(settings[opt.Key] == before, "Harmless locked " + opt.Key);
            }
            check(pages.Single(p => p.Title.Key == "page.progress").Items.Where(r => r.Visible).All(r => !r.Editable && r.Locked.Value == "被预设锁定"),
                "Harmless progress reset disabled");
            foreach (var (key, low, initial, high) in new[] { (Key.Drain, .1f, .5f, 2f), (Key.Recharge, .5f, 2f, 3f),
                (Key.CompassDistance, 20f, 60f, 100f), (Key.SceneDistance, 20f, 100f, 100f),
                (Key.HighlightDistance, 20f, 100f, 100f), (Key.RadarDistance, 20f, 100f, 100f) })
            {
                var option = Option.All[(int)key];
                check(settings[key] == initial, "initial " + key);
                settings.Set(option, -1);
                check(settings[key] == low, "minimum " + key);
                settings.Set(option, 500);
                check(settings[key] == high, "maximum " + key);
            }
            Page Sub(Page parent, string name) => parent.Items.OfType<SubpageSetting>().Single(r => r.Visible && r.Label.Key == "page." + name).Child;
            var radarPage = Sub(pages.Single(p => p.Title.Key == "page.indicators"), "radar");
            var compassPage = Sub(pages.Single(p => p.Title.Key == "page.indicators"), "compass");
            var routes = Sub(pages.Single(p => p.Title.Key == "page.indicators"), "routes");
            foreach (var (parent, key, ticks) in new[] { (radarPage, "radar.mapRadius", 16),
                (Sub(radarPage, "basic"), "view.opacity", 10), (Sub(radarPage, "basic"), "view.height", 24),
                (Sub(compassPage, "basic"), "view.height", 24), (Sub(compassPage, "danger"), "view.warningRange", 20),
                (Sub(radarPage, "danger"), "view.bloodRange", 10), (routes, "route.opacity", 12),
                (routes, "route.wanderOpacity", 12) })
            {
                var slider = (SliderSetting)parent.Items.Single(r => r.Visible && r.Label.Key == key);
                check(slider.Editable && slider.Count == ticks, "Harmless slider range " + key);
                slider.Change(0);
                slider.Reset();
            }
            check(settings.MapRadius == 60 && settings.Opacity == .85f && settings.WarningRange == 10 &&
                settings.BloodRange == 5 && settings.RouteOpacity == .7f && settings.WanderOpacity == .4f, "Harmless resets");
            ActiveSlider(pages.Single(p => p.Title.Key == "page.environment"), "match.boss").Change(17);
            check(settings.BossSpeed == 1.7f, "editable environment");
            using (var reload = new Settings(new ConfigFile { Persisted = config.Entries.ToDictionary(e => e.Key, e => e.Value.BoxedValue) }))
                check(reload.MapRadius == 60 && reload.BossSpeed == 1.7f && reload[Key.Recharge] == 3, "Harmless reload");
            selector.Advance();
            SliderSetting ActiveSlider(Page parent, string key) =>
                parent.Items.OfType<SliderSetting>().Single(r => r.Visible && r.Label.Key == key);
            void EasyDefaults()
            {
                foreach (var (key, value) in new (Key, float)[] {
                    (Key.Brightness, .9f), (Key.Range, 10), (Key.Angle, 6), (Key.UV, 2.5f), (Key.Drain, .25f),
                    (Key.Recharge, 3), (Key.StandingWalk, 1.2f), (Key.Crouch, 1.2f), (Key.VentSpeed, 1.2f),
                    (Key.CrawlSpeed, 2), (Key.StandingSprint, 4), (Key.CrouchSprint, 4), (Key.VentSprint, 4),
                    (Key.CrawlSprint, 4), (Key.Air, 2.5f), (Key.Jump, 2.5f), (Key.HighlightDistance, 40),
                    (Key.CompassDistance, 60), (Key.RadarDistance, 100), (Key.SceneDistance, 100), (Key.SceneMode, 2),
                    (Key.NonInstantImmunity, 1), (Key.InstantImmunity, 0), (Key.SlowImmunity, 1),
                    (Key.Stack, 9), (Key.Slots, 9), (Key.KeepInventory, 1), (Key.Rescue, 1),
                    (Key.AllUnlockedPerks, 1), (Key.DropOnSwitch, 0), (Key.Radar, 1), (Key.Compass, 1) })
                    check(Math.Abs(settings[key] - value) < .00001f, "Easy initial " + key);
                foreach (var option in Option.All.Where(o => o.Highlight || o.HudMode))
                    check(settings[option.Key] == (option.Key is Key.Collectables or Key.RadarCollectables or Key.CompassCollectables
                        ? 0 : option.Max), "Easy entity mode " + option.Key);
                check(settings.UnlockDoors && settings.PreventOfferingEscape && !settings.FreeOfferingPickup &&
                    settings.BossSpeed == .4f && settings.MinionSpeed == .6f && settings.MapRadius == 60, "Easy extras");
            }
            EasyDefaults();
            check(pages.Single(p => p.Title.Key == "page.progress").Items.Where(i => i.Visible).All(i => i.Editable), "Easy progress editable");
            foreach (var o in Option.All)
            {
                var initial = settings[o.Key];
                bool locked = o.Travel || o.Key is Key.Drain or Key.Recharge or Key.InstantImmunity;
                settings.Set(o, o.Min);
                check(settings[o.Key] == (locked ? initial : o.Min), "Easy minimum " + o.Key);
                settings.Set(o, o.Max);
                check(settings[o.Key] == (locked ? initial : o.Key is Key.Stack or Key.Slots ? 9 : o.Max),
                    "Easy maximum " + o.Key);
            }
            foreach (var (parent, label, count) in new[] {
                (radarPage, "radar.mapRadius", 19), (Sub(radarPage, "basic"), "view.opacity", 14),
                (Sub(compassPage, "basic"), "view.height", 45), (Sub(radarPage, "basic"), "view.height", 45),
                (Sub(compassPage, "danger"), "view.warningRange", 99), (Sub(radarPage, "danger"), "view.bloodRange", 99),
                (routes, "route.opacity", 18), (routes, "route.wanderOpacity", 18),
                (pages.Single(p => p.Title.Key == "page.environment"), "match.boss", 4), (pages.Single(p => p.Title.Key == "page.environment"), "match.minion", 6), (pages.Single(p => p.Title.Key == "page.survival"), "option.Stack", 8),
                (pages.Single(p => p.Title.Key == "page.survival"), "option.Slots", 9) })
            {
                var slider = ActiveSlider(parent, label);
                check(slider.Editable && slider.Count == count, "Easy slider " + label);
                slider.Change(count);
            }
            check(settings.BossSpeed == .8f && settings.MinionSpeed == 1 && settings.MapRadius == 100, "Easy upper limits");
            foreach (var row in pages.Single(p => p.Title.Key == "page.survival").Items.Concat(pages.Single(p => p.Title.Key == "page.environment").Items).Where(r => r.Visible &&
                r.Label.Key is "match.doors" or "match.preventOfferingEscape").Cast<ToggleSetting>())
            {
                row.Advance();
                row.Reset();
            }
            check(settings.UnlockDoors && settings.PreventOfferingEscape, "Easy individual toggle resets");
            ActiveSlider(radarPage, "radar.mapRadius").Reset();
            check(settings.MapRadius == 60, "Easy map reset");
            Row<ActionSetting>("reset").Run();
            EasyDefaults();
            Devour.LocalizationAPI.LocalizationApi.Publish("english");
            check(selector.Display() == "Easy", "language switch retains the selected difficulty");
            Devour.LocalizationAPI.LocalizationApi.Publish("chinese");
            selector.Reset();
            check(selector.Display() == "自定义", "reset selects custom");
            var reset = Row<ActionSetting>("reset");
            check(page.Items.Count == 5 && reset.Enabled && Row<ActionSetting>("folder").Enabled && Row<ActionSetting>("refresh").Enabled && Row<ActionSetting>("export").Enabled, "selector, reset and file actions");
            var policy = pages.Single(p => p.Title.Key == "rule.title").Items.OfType<ChoiceSetting>().First();
            var flashlightRules = Sub(pages.Single(p => p.Title.Key == "rule.title"), "flashlight");
            var brightnessRule = flashlightRules.Items.OfType<ChoiceSetting>().First();
            var brightnessValue = flashlightRules.Items.OfType<SliderSetting>().First();
            void FixedBrightness(int tick)
            {
                for (int i = 0; i < 3; i++) brightnessRule.Advance();
                brightnessValue.Change(tick);
            }
            FixedBrightness(19);
            check(settings.Allowed(Key.Brightness, 4) == 2, "custom fixed policy");
            var speed = (SliderSetting)pages.Single(p => p.Title.Key == "page.environment").Items.First();
            var map = (SliderSetting)radarPage.Items.Single(r => r.Visible && r.Label.Key == "radar.mapRadius");
            void Jump(float value) => settings.Set(Option.All[(int)Key.Jump], value);
            Jump(7);
            speed.Change(23);
            map.Change(8);
            policy.Advance();
            settings.Flip(Key.AllowFlight);
            selector.Advance();
            check(!settings.Flag(Key.AllowFlight) && settings.BossSpeed == 1.7f && settings[Key.Recharge] == 3,
                "switch clears temporary movement and recalls the entire profile");
            reset.Run();
            check(selector.Display() == "无害" && settings[Key.Recharge] == 2 && settings.BossSpeed == 1 &&
                settings.MapRadius == 60 && settings[Key.Jump] == 1.1f && settings[Key.Stack] == 3,
                "reset uses preset values and keeps current selection");
            selector.Advance();
            ActiveSlider(pages.Single(p => p.Title.Key == "page.environment"), "match.boss").Change(3);
            Jump(6);
            var defaults = new (float jump, float max, float boss, float map, float recharge, float ping, float height)[]
            {
                (2, 2.2f, .8f, 60, 1.5f, 121, 2.4f),
                (1.6f, 1.8f, 1, 60, 1, 120, 2.4f),
                (1, 1.2f, 1.1f, 40, .8f, 40, 3),
                (1, 1, 1.3f, 25, .6f, 15, 3.6f)
            };
            foreach (var d in defaults)
            {
                selector.Advance();
                string name = selector.Display();
                check(settings[Key.Jump] == d.jump && settings.BossSpeed == d.boss && settings.MapRadius == d.map &&
                    settings[Key.Recharge] == d.recharge && settings.RadarDots && settings.CompassStyle.Height == d.height,
                    "full profile defaults " + name);
                var all = pages.Single(p => p.Title.Key == "rule.title").Items.OfType<ChoiceSetting>().Single(r => r.Visible);
                check(!all.Editable && all.Display() == "跟随房主" &&
                    settings.Allowed(Key.Brightness, 4) == settings[Key.Brightness], "forced follow " + name);
                var duration = ActiveSlider(Sub(pages.Single(p => p.Title.Key == "page.indicators"), "pings"), "ping.duration");
                duration.Change(duration.Count);
                check(settings.PingDuration == d.ping, "ping maximum " + name);
                var height = ActiveSlider(Sub(compassPage, "basic"), "view.height");
                if (name == "梦魇")
                {
                    height.Change(0);
                    check(settings.CompassStyle.Height == 3, "one-sided lower limit");
                    height.Change(height.Count);
                    check(settings.CompassStyle.Height == 5, "original upper limit");
                }
                if (name == "困难")
                {
                    settings.Set(Option.All[(int)Key.CalmHint], 2);
                    check(settings[Key.CalmHint] == 1, "limited calm hint");
                }
                if (name == "终末")
                {
                    check(Sub(pages.Single(p => p.Title.Key == "page.indicators"), "colors").Items.Where(i => i.Visible).All(item => item is ReadoutSetting), "locked palette");
                    check(!height.Editable && !duration.Editable && !ActiveSlider(pages.Single(p => p.Title.Key == "page.environment"), "match.boss").Editable, "locked extras");
                    foreach (var o in Option.All)
                    {
                        var value = settings[o.Key];
                        settings.Set(o, value == o.Min ? o.Max : o.Min);
                        check(settings[o.Key] == value, "locked final " + o.Key);
                    }
                }
                reset.Run();
                check(settings.PingDuration == 15 && settings.CompassStyle.Height == d.height, "reset extras " + name);
                Jump(10);
                check(settings[Key.Jump] == d.max, "jump upper bound " + name);
            }
            selector.Advance();
            check(settings[Key.Jump] == 7 && settings.BossSpeed == 2.3f && settings.MapRadius == 45 &&
                policy.Display() == "房客自定", "custom values preserved across all profiles");
            policy.Reset();
            check(settings.Allowed(Key.Brightness, 4) == 2, "custom item policy survives switches");
            reset.Run();
            check(settings.Allowed(Key.Brightness, 4) == 4 && brightnessValue.Tick == 9, "reset item policy and value");
            check(selector.Display() == "自定义" && settings[Key.Jump] == 1 && settings.MapRadius == 20 &&
                settings.BossSpeed == 1 && policy.Display() == "逐项设置", "custom reset");
            using var restored = new Settings(new ConfigFile { Persisted = config.Entries.ToDictionary(e => e.Key, e => e.Value.BoxedValue) });
            using var handle = restored.Register("profile.reload");
            var restoredPages = SettingsMenu.Mods.Single(m => m.Id == "profile.reload").Pages;
            var select = restoredPages.First().Items.OfType<ChoiceSetting>().Single();
            select.Advance();
            check(restored[Key.Recharge] == 2, "reset persisted");
            select.Advance();
            check(restored[Key.Jump] == 6 && restored.BossSpeed == .7f && restored[Key.Drain] == .25f, "Easy saved values");
            foreach (var d in defaults)
            {
                select.Advance();
                check(restored[Key.Jump] == d.max && restored.BossSpeed == d.boss && restored.MapRadius == d.map &&
                    restoredPages.Single(p => p.Title.Key == "rule.title").Items.OfType<ChoiceSetting>().Single(r => r.Visible).Display() == "跟随房主",
                    "reload independent profile " + select.Display());
            }
            EditableTests(check);
        }
        finally
        {
            (BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, BoltNetwork.IsServer) = network;
        }
        try
        {
            using var invalid = new Settings(new ConfigFile(),
                [new("bad", "page.effects", new Dictionary<Key, Settings.PresetValue> { [Key.Jump] = Fixed(.115f) })]);
            check(false, "preset outside slider grid accepted");
        }
        catch (ArgumentException) { check(true, "invalid preset rejected"); }
    }

    private static void VerifyCatalog(Action<bool, string> check)
    {

        int[] locks = [17, 9, 14, 26, 63, 135];
        int[] clamps = [14, 4, 37, 46, 36, 0];
        var config = new ConfigFile();
        using var settings = new Settings(config);
        var profiles = settings.Profiles.ToArray();
        using var handle = settings.Register("catalog.tests");
        var pages = SettingsMenu.Mods.Single(m => m.Id == "catalog.tests").Pages;
        var select = pages.First().Items.OfType<ChoiceSetting>().Single();
        var reset = pages.First().Items.OfType<ActionSetting>().Single(i => i.Label.Key == "preset.reset");
        check(profiles.Length == 6, "six built-in profiles");
        for (int i = 0; i < profiles.Length; i++)
        {
            select.Advance();
            var profile = profiles[i];
            var rules = profile.Values.Values.Concat(profile.Extras.Values).ToArray();
            check(rules.Length == 135 && rules.Count(r => r.Locked) == locks[i] &&
                rules.Count(r => r.Min.HasValue || r.Max.HasValue) == clamps[i], "rule counts " + profile.Id);
            foreach (var option in Option.All)
            {
                var rule = profile.Values[option.Key];
                bool Near(float expected) => Math.Abs(settings[option.Key] - expected) < .00001f;
                check(Near(rule.Initial), "catalog initial " + option.Key);
                settings.Set(option, option.Min);
                check(Near(rule.Locked ? rule.Initial : rule.Min ?? option.Min), "catalog minimum " + option.Key);
                settings.Set(option, option.Max);
                check(Near(rule.Locked ? rule.Initial : rule.Max ?? option.Max), "catalog maximum " + option.Key);
            }
            reset.Run();
            foreach (var (key, rule) in profile.Values)
                check(Math.Abs(settings[key] - rule.Initial) < .00001f, "reset " + key);
            foreach (var ((section, key), rule) in profile.Extras)
            {
                var entry = config.Entries[("Preset." + profile.Id + "." + section, key)];
                float actual = entry.BoxedValue is string hex ? Convert.ToInt32(hex[1..], 16) : Convert.ToSingle(entry.BoxedValue);
                check(actual == rule.Initial, "local default " + section + "." + key);
            }
        }
    }

    private static void EditableTests(Action<bool, string> check)
    {
        Settings.BuiltIn[] profiles =
        [
            new("First", "page.movement", new Dictionary<Key, Settings.PresetValue>
            {
                [Key.Jump] = Clamped(2, 1.5f, 3),
                [Key.StandingWalk] = Adjustable(2),
                [Key.Radar] = Adjustable(1),
                [Key.Items] = Clamped(2, 1, 2)
            }),
            new("Second", "page.flashlight", new Dictionary<Key, Settings.PresetValue>
            {
                [Key.Jump] = Clamped(4, 3, 6),
                [Key.StandingWalk] = Adjustable(1)
            })
        ];
        var file = new ConfigFile();
        using var settings = new Settings(file, profiles);
        using var handle = settings.Register("editable.tests");
        var mod = SettingsMenu.Mods.Single(m => m.Id == "editable.tests");
        var page = mod.Pages.First();
        var choice = page.Items.OfType<ChoiceSetting>().Single();
        SliderSetting Slider(Key key) => mod.Pages.Single(p => p.Title.Key == "page.movement").Items.OfType<SliderSetting>()
            .Single(s => s.Visible && s.Label.Key == "option." + key);
        void Set(Key key, float value) => settings.Set(Option.All[(int)key], value);
        Set(Key.Jump, 8);
        Set(Key.StandingWalk, 4);
        Set(Key.Items, 0);
        choice.Advance();
        var jump = Slider(Key.Jump);
        var walk = Slider(Key.StandingWalk);
        check(jump.Editable && jump.Count == 15 && jump.Tick == 5 && jump.Display(jump.Tick) == "2×" &&
            walk.Editable && walk.Count == 49 && settings[Key.StandingWalk] == 2, "editable preset ranges and actual display");
        jump.Change(0);
        check(settings[Key.Jump] == 1.5f, "slider lower limit");
        jump.Change(jump.Count);
        check(settings[Key.Jump] == 3, "slider upper limit");
        jump.Reset();
        walk.Reset();
        check(settings[Key.Jump] == 2 && settings[Key.StandingWalk] == 2, "row reset uses preset default");
        var highlights = mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.highlights").Child;
        var mode = highlights.Items.OfType<ChoiceSetting>().Single(s => s.Visible && s.Label.Key == "option.Items");
        mode.Advance();
        check(settings.Mode(Key.Items) == HighlightMode.VisibleOnly, "limited choices wrap within range");
        mode.Reset();
        settings.Flip(Key.Radar);
        check(!settings.Flag(Key.Radar) && settings.Mode(Key.Items) == HighlightMode.ThroughWalls, "editable toggle and choice reset");
        choice.Advance();
        check(settings[Key.Jump] == 4 && Slider(Key.Jump).Count == 30, "second profile range");
        Set(Key.Jump, 5);
        choice.Reset();
        choice.Advance();
        check(settings[Key.Jump] == 2 && settings[Key.StandingWalk] == 2, "profile values retained");
        Set(Key.Jump, .1f);
        Set(Key.StandingWalk, 4.5f);
        check(settings[Key.Jump] == 1.5f && settings[Key.StandingWalk] == 4.5f, "direct edits clamped independently");
        var replay = new ConfigFile {
            Persisted = file.Entries.ToDictionary(pair => pair.Key, pair => pair.Value.BoxedValue) };
        using var loaded = new Settings(replay, profiles);
        using var loadedHandle = loaded.Register("loaded.tests");
        var loadedChoice = SettingsMenu.Mods.Single(m => m.Id == "loaded.tests").Pages.First().Items.OfType<ChoiceSetting>().Single();
        check(loaded[Key.Jump] == 1.5f && loaded[Key.StandingWalk] == 4.5f, "reload selected preset values");
        loadedChoice.Advance();
        check(loaded[Key.Jump] == 5 && loaded[Key.StandingWalk] == 1, "reload independent second preset");
        loadedChoice.Reset();
        check(loaded[Key.Jump] == 8 && loaded[Key.StandingWalk] == 4 && loaded.Mode(Key.Items) == HighlightMode.GameDefault,
            "custom values survive preset edits and reload");
    }
}

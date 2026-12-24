// SPDX-License-Identifier: AGPL-3.0-only
using Devour.LocalizationAPI;
using Devour.ModSettingsMenu;
using Devour.Enhancements;
using BepInEx.Configuration;
using Photon.Bolt;
using Photon.Realtime;
using UdpKit.Platform.Photon;

internal static class RuleTests
{
    internal static void Run(Settings host, Mod mod, Action<bool, string> check)
    {
        mod.Reset();
        var personal = new ConfigFile();
        using var guest = new Settings(personal);
        var room = new Room(15) { Players = { [1] = new(1), [2] = new(2) } };
        var client = new LoadBalancingClient { CurrentRoom = room };
        PhotonPoller._instance = new PhotonPoller { LoadBalancerClient = client };
        BoltNetwork.IsRunning = true;
        BoltNetwork.IsSinglePlayer = false;
        float time = 1;
        void Poll(bool server)
        {
            client.LocalPlayer = room.Players[server ? 1 : 2];
            BoltNetwork.IsServer = server;
            (server ? host : guest).PollRules(time++);
        }
        void Sync() { Poll(true); Poll(false); }
        foreach (var o in Option.All) guest.Set(o, o.Max);
        host.SupplyChannel = 5;
        guest.SupplyChannel = 6;
        Sync();
        check(!guest.HasHostRules, "no supplies on mismatched channel");
        guest.SupplyChannel = 5;
        check(guest.HasHostRules, "confirmed supply channel");
        var environment = mod.Pages.Single(page => page.Title.Key == "page.environment");
        var pickup = (ToggleSetting)environment.Items.Single(item => item.Visible && item.Label.Key == "match.freeOfferingPickup");
        Poll(true);
        pickup.Advance();
        Sync();
        check(guest.FreeOfferingPickup, "host allows unfed pickup on guest");
        room.Players[1].IsInactive = true;
        Poll(false);
        check(!guest.FreeOfferingPickup, "lost host removes pickup permission");
        room.Players[1].IsInactive = false;
        Poll(true);
        pickup.Reset();
        Sync();
        check(!guest.FreeOfferingPickup, "host restores normal pickup conditions");
        var rules = mod.Pages.Single(page => page.Title.Key == "rule.title");
        var rows = rules.Items;
        var all = (ChoiceSetting)rows[0];
        LocalizationApi.Publish("chinese");
        check(environment.Title.Value == "环境设置" && rules.Title.Value == "联机规则" && all.Display() == "逐项设置", "rules page default");
        var groups = rows.OfType<SubpageSetting>().ToArray();
        check(groups.Length == 6 && groups.All(g => g.Visible) &&
            groups.Select(g => g.Label.Key).SequenceEqual(mod.Pages.Skip(1).SkipLast(2).Select(p => p.Title.Key)),
            "rule links mirror the six governed home pages in order");
        var governed = Option.All.Where(o => o.HasRule).ToArray();
        static Page Sub(Page page, string name) =>
            page.Items.OfType<SubpageSetting>().Single(it => it.Label.Key == name).Child;
        var effects = groups[0].Child;
        check(effects.Items.Select(s => s.Label.Key).SequenceEqual(mod.Pages.Single(p => p.Title.Key == "page.effects").Items.Take(2).Select(s => s.Label.Key)),
            "visual rules follow personal groups without scene-only switches");
        var indicators = groups[2].Child;
        check(indicators.Items.Select(s => s.Label.Key).SequenceEqual(
            mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.Where(s => s.Label.Key is not ("page.colors" or "page.pings")).Select(s => s.Label.Key)),
            "indicator subpages preserve home order without colors");
        var compass = Sub(indicators, "page.compass");
        var radar = Sub(indicators, "page.radar");
        check(compass.Items.OfType<SubpageSetting>().Select(it => it.Label.Key).SequenceEqual(["page.entities"]) &&
            radar.Items.OfType<SubpageSetting>().Select(it => it.Label.Key).SequenceEqual(["page.entities", "page.pursuit"]),
            "only governed compass and radar branches are shown");
        Page RulePage(Option o)
        {
            if (o.Travel) return Sub(groups[4].Child, "page.flight");
            if (o.Page == 2) return Sub(effects, o.Toggle ? "page.individualEffects" : "page.tone");
            if (!o.Indicator) return o.Page == 3 ? Sub(indicators, "page.highlights") : Sub(rules, TestCategory.Title(o));
            var view = Sub(indicators, o.ViewPage);
            return o.HudMode ? Sub(view, "page.entities") : o.Pursuit ? Sub(view, "page.pursuit") : view;
        }
        foreach (var o in governed)
        {
            var child = RulePage(o);
            var mode = child.Items.OfType<ChoiceSetting>().Single(it => it.Label.Key == o.Label);
            var fixedRow = child.Items.SkipWhile(it => it != mode).Skip(1).First();
            check(host.Allowed(o.Key, o.Max) == o.Normalize(o.Max), "free host accepts guest max " + o.Key);
            check(mode.Visible && mode.Display() == "房客自定", "category " + o.Key);
            check(!fixedRow.Visible && guest[o.Key] == o.Max, "guest default " + o.Key);
            mode.Advance();
            Sync();
            guest.Set(o, o.Min);
            check(guest[o.Key] == (o.Highlight || o.Progress || o.Key == Key.CalmHint || o.Indicator && !o.Distance ? 0 : o.Default), "disable " + o.Key);
            mode.Advance();
            host.Set(o, o.Min);
            Sync();
            check(guest[o.Key] == o.Min && !fixedRow.Visible, "follow min " + o.Key);
            host.Set(o, o.Max);
            Sync();
            check(guest[o.Key] == o.Max, "live follow max " + o.Key);
            mode.Advance();
            check(fixedRow.Visible, "fixed visible " + o.Key);
            if (fixedRow is SliderSetting slider)
            {
                if (o.Key == Key.StandingSprint) check(slider.Display(10) == "2×（原版）", "fixed sprint marker");
                slider.Change(0);
            }
            else ((ButtonSetting)fixedRow).Advance();
            Sync();
            check(guest[o.Key] == (fixedRow is SliderSetting ? o.Min : (o.Default + 1) % (o.Max + 1)),
                "fixed value " + o.Key);
            mode.Advance();
            if (o.Cappable)
            {
                var cap = child.Items.SkipWhile(it => it != mode).Skip(2).First();
                check(mode.Display() == "限制上限" && !fixedRow.Visible && cap.Visible, "exclusive cap row " + o.Key);
                if (cap is SliderSetting distance)
                {
                    if (o.Key == Key.Slots) check(distance.Display(0) == "0（原版）", "backpack limit marker");
                    distance.Change(3);
                }
                else
                {
                    var choice = (ChoiceSetting)cap;
                    string expected = o.Highlight ? "可见时高亮" : o.Key == Key.SceneMode ? "可见时显示" : "全向无遮挡";
                    for (int step = 0; step < 4 && choice.Display() != expected; step++) choice.Advance();
                }
                Sync();
                float max = o.Travel ? o.Normalize(o.Min + 3 * o.Step) : o.Distance ? 20 : o.Key == Key.Slots ? 3 : o.Highlight || o.Key == Key.SceneMode ? 1 : 2;
                check(guest[o.Key] == max && host.Allowed(o.Key, o.Max) == max, "cap applied " + o.Key);
                guest.Set(o, o.Min);
                check(guest[o.Key] == o.Min, "can lower " + o.Key);
                guest.Set(o, o.Max);
                check(guest[o.Key] == max, "cap after editing " + o.Key);
                mode.Advance();
            }
            Sync();
            check(guest[o.Key] == o.Max, "release restores " + o.Key);
        }
        using (guest.Register("guest.profile"))
        {
            var guestMod = SettingsMenu.Mods.Single(m => m.Id == "guest.profile");
            var guestTop = guestMod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.compass").Child;
            var guestModes = guestTop.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.entities").Child;
            var distance = (SliderSetting)guestTop.Items.Single(s => s.Visible && s.Label.Key == "option.CompassDistance");
            var distanceLimit = guestTop.Items.OfType<ReadoutSetting>().Single();
            var bossRow = (ChoiceSetting)guestModes.Items[0];
            var bossLimit = (ReadoutSetting)guestModes.Items.OfType<ReadoutSetting>().First();
            var distanceSetting = (ConfigEntry<float>)personal.Entries[("Compass", "CompassDistance")];
            var bossSetting = (ConfigEntry<IndicatorMode>)personal.Entries[("Compass", "CompassBosses")];
            void SetRule(Key ruleKey, Policy desired)
            {
                var option = Option.All[(int)ruleKey];
                var choice = RulePage(option).Items.OfType<ChoiceSetting>().Single(c => c.Visible && c.Label.Key == option.Label);
                for (int step = 0; step < (int)desired; step++) choice.Advance();
            }
            distance.Change(9);
            SetRule(Key.CompassDistance, Policy.Cap);
            SetRule(Key.CompassBosses, Policy.Cap);
            var policies = room.Players[1].CustomProperties;
            string property = policies.Keys.Single();
            Sync();
            check(bossLimit.Visible && distanceLimit.Visible && distance.Editable && bossRow.Editable &&
                bossRow.Display() == "穿墙显示" && distance.Display(distance.Tick) == "50 米" &&
                bossLimit.Display == "全向无遮挡 · 生效 全向无遮挡" && distanceLimit.Display == "20 米 · 生效 20 米",
                "personal value, current cap and effective value are all visible");
            check(guest.CompassView.Range == 20 && guest.CompassView.Mode(Key.Bosses) == IndicatorMode.Unobstructed &&
                distanceSetting.Value == 50 && bossSetting.Value == IndicatorMode.ThroughWalls,
                "room cap leaves configuration alone");
            using (var limited = new Settings(new ConfigFile(),
                [new("Test", "page.compass", new Dictionary<Key, Settings.PresetValue>
                {
                    [Key.CompassBosses] = Settings.PresetValue.Clamped(3, 1, 3),
                    [Key.CompassDistance] = Settings.PresetValue.Clamped(50, 30, 60)
                })]))
            using (limited.Register("guest.cap"))
            {
                var menu = SettingsMenu.Mods.Single(m => m.Id == "guest.cap");
                menu.Pages.First().Items.OfType<ChoiceSetting>().Single().Advance();
                limited.PollRules(time++);
                var view = Sub(Sub(menu.Pages.Single(p => p.Title.Key == "page.indicators"), "page.compass"), "page.entities");
                var mode = view.Items.OfType<ChoiceSetting>().Single(s => s.Visible && s.Label.Key == "option.Bosses");
                check(mode.Editable && mode.Display() == "全向无遮挡", "preset choice displays effective host cap");
                mode.Advance();
                check(mode.Display() == "视野内可见", "preset choice wraps at host cap");
                mode.Advance();
                check(mode.Display() == "全向无遮挡", "preset choice retains its lower limit");
                var range = Sub(menu.Pages.Single(p => p.Title.Key == "page.indicators"), "page.compass").Items.OfType<SliderSetting>().Single(s =>
                    s.Visible && s.Label.Key == "option.CompassDistance");
                check(!range.Editable && range.Display(range.Tick) == "20 米" && range.Locked.Value == "被房主锁定",
                    "host cap below preset minimum displays the true value");
            }
            bossRow.Advance();
            check(guest.CompassView.Mode(Key.Bosses) == IndicatorMode.Off, "off is allowed");
            bossRow.Advance();
            distance.Change(1);
            check(guest.CompassView.Range == 10 && guest.CompassView.Mode(Key.Bosses) == IndicatorMode.InView &&
                bossLimit.Display == "全向无遮挡 · 生效 视野内可见" && distanceLimit.Display == "20 米 · 生效 10 米",
                "guest may use a lower value");
            distance.Change(9);
            bossRow.Advance();
            bossRow.Advance();
            string snapshot = policies[property];
            var colorPage = mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(s => s.Visible && s.Label.Key == "page.colors").Child;
            var color = (ColorSetting)colorPage.Items[0];
            color.Save(new(10, 20, 30));
            host.RadarStyle.Threshold.Value = .8f;
            var routes = mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.routes").Child;
            ((SliderSetting)routes.Items.Single(s => s.Visible && s.Label.Key == "route.width")).Change(17);
            ((SliderSetting)routes.Items.Single(s => s.Visible && s.Label.Key == "route.opacity")).Change(0);
            ((SliderSetting)routes.Items.Single(s => s.Visible && s.Label.Key == "route.wanderOpacity")).Change(18);
            Sync();
            check(policies[property] == snapshot && guest.Tint(Key.Bosses) != host.Tint(Key.Bosses) &&
                guest.RadarStyle.Height == 2.4f && client.Sent.Count == 0 && host.RouteWidth == .2f &&
                host.WanderOpacity == 1 && guest.WanderOpacity == .4f &&
                host.RouteOpacity == .1f && guest.RouteWidth == .08f && guest.RouteOpacity == .7f,
                "appearance is local and no extra events");
            var capRange = compass.Items.OfType<SliderSetting>().Single(s => s.Label.Key == "rule.limit");
            capRange.Change(0);
            Sync();
            check(guest.CompassView.Range == 5 && distanceSetting.Value == 50, "live reduction applied");
            room.Players[1].IsInactive = true;
            Poll(false);
            check(!guest.HasHostRules && !distanceLimit.Visible && guest.CompassView.Range == 50, "inactive host releases limits");
            room.Players[1].IsInactive = false;
            Poll(false);
            check(guest.CompassView.Range == 5, "reconnect reapplies limits");
            room.Players[3] = new(3);
            room.MasterClientId = 3;
            room.Players[3].CustomProperties[property] = policies[property];
            Poll(false);
            check(!guest.HasHostRules && !bossLimit.Visible && guest.CompassView.Range == 50, "new host rejects former host data");
            room.MasterClientId = 1;
            Sync();
            check(guest.CompassView.Range == 5, "host restored");
            string valid = policies[property];
            string prefix = valid[..(valid.LastIndexOf('-') + 1)];
            byte[] payload = Convert.FromBase64String(valid[prefix.Length..]);
            check(payload.Length == 6 + 2 * governed.Length && prefix.StartsWith("24-"), "current rule schema");
            foreach (var invalid in new[] { "invalid-" + valid[(valid.IndexOf('-') + 1)..], valid + "!", valid[..^4], prefix + "%%%" })
            {
                policies[property] = invalid;
                Poll(false);
                check(!guest.HasHostRules && guest.CompassView.Range == 50 && !distanceLimit.Visible, "invalid schema or payload");
                policies[property] = valid;
                Poll(false);
            }
            int Index(Key key) => Array.FindIndex(governed, o => o.Key == key);
            foreach (var (slot, value) in new[] { (1 + 2 * Index(Key.StandingWalk), (byte)Policy.Cap),
                (1 + 2 * Index(Key.CompassBosses), (byte)99), (2 + 2 * Index(Key.CompassBosses), (byte)4),
                (2 + 2 * Index(Key.CompassDistance), (byte)20) })
            {
                var corrupt = payload.ToArray();
                corrupt[slot] = value;
                policies[property] = prefix + Convert.ToBase64String(corrupt);
                Poll(false);
                check(!guest.HasHostRules && guest.CompassView.Range == 50, "malformed or inapplicable cap rejected");
                policies[property] = valid;
                Poll(false);
            }
            BoltNetwork.IsSinglePlayer = true;
            Poll(false);
            check(!guest.HasHostRules && !bossLimit.Visible && distanceSetting.Value == 50 && guest.CompassView.Range == 50,
                "solo clears host limits");
            BoltNetwork.IsSinglePlayer = false;
            capRange.Change(3);
            foreach (var keyToRelease in new[] { Key.CompassDistance, Key.CompassBosses })
                RulePage(Option.All[(int)keyToRelease]).Items.OfType<ChoiceSetting>().Single(s => s.Label.Key == Option.All[(int)keyToRelease].Label).Reset();
            Sync();
            check(!distanceLimit.Visible && !bossLimit.Visible && guest.CompassView.Range == 50, "released live");
            distance.Change(distance.Count);
        }
        all.Advance();
        check(groups.All(g => !g.Visible) && all.Display() == "房客自定", "all free");
        all.Advance();
        check(all.Display() == "跟随房主", "follow label");
        Sync();
        check(governed.All(o => host[o.Key] == guest[o.Key]), "all follow");
        foreach (var width in Option.All.Where(o => o.OutlineWidth))
        {
            host.Set(width, width.Min);
            guest.Set(width, width.Max);
            Sync();
            check(guest[width.Key] == width.Max && host.Allowed(width.Key, width.Max) == width.Max,
                "follow host cannot override local outline width");
        }
        all.Advance();
        check(all.Display() == "全部禁用", "disable all label");
        Sync();
        using (var overlay = new Settings(new ConfigFile(),
            [new("Test", "page.movement", new Dictionary<Key, Settings.PresetValue>
            {
                [Key.StandingWalk] = Settings.PresetValue.Fixed(2),
                [Key.Jump] = Settings.PresetValue.Clamped(3, 2, 4)
            })]))
        using (overlay.Register("guest.overlay"))
        {
            var menu = SettingsMenu.Mods.Single(m => m.Id == "guest.overlay");
            var selection = menu.Pages.First().Items.OfType<ChoiceSetting>().Single();
            selection.Advance();
            SliderSetting Active(Key k) => menu.Pages.Single(p => p.Title.Key == "page.movement").Items.OfType<SliderSetting>().Single(s =>
                s.Visible && s.Label.Key == "option." + k);
            overlay.PollRules(time++);
            foreach (var k in new[] { Key.StandingWalk, Key.Jump })
            {
                var effective = Active(k);
                check(!effective.Editable && effective.Locked.Value == "被房主锁定" &&
                    effective.Display(effective.Tick) == "1×（原版）", "host overrides preset value, limits and lock reason");
                effective.Change(4);
            }
            BoltNetwork.IsRunning = false;
            overlay.PollRules(time++);
            check(Active(Key.StandingWalk).Locked.Value == "被预设锁定" && !Active(Key.StandingWalk).Editable &&
                Active(Key.Jump).Editable && overlay[Key.Jump] == 3 && overlay[Key.StandingWalk] == 2,
                "leaving room restores preset-specific controls");
            BoltNetwork.IsRunning = true;
        }
        check(host.Allowed(Key.Stack, 21) == 1 && host.Allowed(Key.Rescue, 1) == 0, "server enforces disabled");
        check(rows.Count(r => r.Visible) == 1 && !guest.AnyProgress && !guest.AnyItems && !guest.AnyActors &&
            !guest.CompassView.Enabled && !guest.RadarView.Enabled && !guest.SceneEnabled &&
            !guest.AnyEffects && !guest.AnyLight && guest[Key.StandingSprint] == 2 && guest[Key.StandingWalk] == 1 && guest[Key.VentSpeed] == 1 && guest[Key.CrawlSpeed] == 1, "all disabled");
        check(Option.All.Where(o => o.OutlineWidth).All(o => guest[o.Key] == o.Max), "disable all preserves local widths");
        var profile = mod.Pages.First().Items.OfType<ChoiceSetting>().Single();
        profile.Advance();
        Sync();
        var forced = rows.Single(r => r.Visible);
        check(!forced.Editable && forced.Locked.Value == "被预设锁定" &&
            ((ChoiceSetting)forced).Display() == "跟随房主" && guest[Key.Slots] == 2 && guest[Key.Recharge] == 2 &&
            host.Allowed(Key.Stack, 12) == 3, "Harmless enforces host values on the server and guest");
        profile.Advance();
        Sync();
        check(!rows.Single(r => r.Visible).Editable && guest[Key.Stack] == 9 && guest[Key.Slots] == 9 &&
            guest[Key.Drain] == .25f && guest[Key.Recharge] == 3 && guest[Key.InstantImmunity] == 0 &&
            host.Allowed(Key.Stack, 12) == 9, "Easy host enforces follow and transmits effective values");
        for (int i = 0; i < 4; i++)
        {
            profile.Advance();
            Sync();
            check(!rows.Single(r => r.Visible).Editable && guest[Key.Recharge] == host[Key.Recharge] &&
                guest[Key.Jump] == host[Key.Jump] && guest[Key.Slots] == host[Key.Slots] &&
                host.Allowed(Key.Stack, 12) == host[Key.Stack], "follow host " + profile.Display());
        }
        profile.Reset();
        Sync();
        check(all.Display() == "全部禁用" && guest[Key.Slots] == 0, "profile leaves custom rules untouched");
        var props = room.Players[1].CustomProperties;
        string key = props.Keys.Single();
        string raw = props[key];
        props[key] = raw[..^3];
        Poll(false);
        check(Option.All.All(o => guest[o.Key] == o.Max), "invalid snapshot leaves custom values untouched");
        props[key] = raw;
        Poll(false);
        client.CurrentRoom = new Room(22) { Players = { [1] = room.Players[1], [2] = room.Players[2] } };
        Poll(false);
        check(Option.All.All(o => guest[o.Key] == o.Max), "previous room ignored");
        client.CurrentRoom = room;
        Poll(false);
        BoltNetwork.IsRunning = false;
        Poll(false);
        check(Option.All.All(o => guest[o.Key] == o.Max), "leave restores");
        PhotonPoller._instance = null;
        mod.Reset();
        foreach (var o in governed)
        {
            var row = RulePage(o).Items.OfType<ChoiceSetting>().Single(it => it.Label.Key == o.Label);
            check(row.Display() == "房客自定", "reset policy " + o.Key);
        }
    }
}

internal static class TestCategory
{
    internal static string Title(Option option) => option.Page switch
    {
        0 => "page.flashlight",
        1 => "page.movement",
        4 => "page.progress",
        5 => "page.survival",
        _ => throw new ArgumentOutOfRangeException(nameof(option))
    };
}

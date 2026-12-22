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
        var rules = mod.Pages.Single(page => page.Title.Key == "rule.title");
        var rows = rules.Items;
        var all = (ChoiceSetting)rows[0];
        LocalizationApi.Publish("chinese");
        check(environment.Title.Value == "环境设置" && rules.Title.Value == "联机规则" && all.Display() == "逐项设置", "rules page default");
        var groups = rows.Skip(1).Cast<SubpageSetting>().ToArray();
        check(groups.Length == 9 && groups.All(g => g.Visible), "nine rule links");
        foreach (var o in Option.All)
        {
            var child = groups[o.Page].Child;
            check(child.Title.Key == (o.Indicator ? o.ViewPage : o.Page == 3 ? "page.highlights" : mod.Pages[o.Page].Title.Key), "category title " + o.Key);
            var mode = child.Items.OfType<ChoiceSetting>().Single(it => it.Label.Key == o.Label);
            var fixedRow = child.Items.SkipWhile(it => it != mode).Skip(1).First();
            if (o.Key is Key.Immunity or Key.Rescue)
            {
                check(mode.Display() == "跟随房主" && guest[o.Key] == 0 && host.Allowed(o.Key, 1) == 0,
                    "default follows disabled host " + o.Key);
                host.Set(o, 1);
                Sync();
                check(guest[o.Key] == 1 && host.Allowed(o.Key, 0) == 1, "follow enabled host " + o.Key);
                host.Set(o, 0);
                mode.Advance();
                mode.Advance();
                Sync();
            }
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
            if (fixedRow is SliderSetting slider) slider.Change(0);
            else ((ButtonSetting)fixedRow).Advance();
            Sync();
            check(guest[o.Key] == (fixedRow is SliderSetting ? o.Min : (o.Default + 1) % (o.Max + 1)),
                "fixed value " + o.Key);
            mode.Advance();
            if (o.Cappable)
            {
                var cap = child.Items.SkipWhile(it => it != mode).Skip(2).First();
                check(mode.Display() == "限制上限" && !fixedRow.Visible && cap.Visible, "exclusive cap row " + o.Key);
                if (cap is SliderSetting distance) distance.Change(3);
                else
                {
                    var choice = (ChoiceSetting)cap;
                    string expected = o.Highlight ? "可见时高亮" : o.Key == Key.SceneMode ? "可见时显示" : "全向无遮挡";
                    for (int step = 0; step < 4 && choice.Display() != expected; step++) choice.Advance();
                }
                Sync();
                float max = o.Distance ? 20 : o.Key == Key.Slots ? 4 : o.Highlight || o.Key == Key.SceneMode ? 1 : 2;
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
            var guestTop = guestMod.Pages[3].Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.compass").Child;
            var guestModes = guestTop.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.entities").Child;
            var distance = (SliderSetting)guestTop.Items.Single(s => s.Label.Key == "option.CompassDistance");
            var distanceLimit = guestTop.Items.OfType<ReadoutSetting>().Single();
            var bossRow = (ChoiceSetting)guestModes.Items[0];
            var bossLimit = (ReadoutSetting)guestModes.Items[1];
            var distanceSetting = (ConfigEntry<float>)personal.Entries[("Compass", "CompassDistance")];
            var bossSetting = (ConfigEntry<IndicatorMode>)personal.Entries[("Compass", "CompassBosses")];
            void SetRule(Key ruleKey, Policy desired)
            {
                var option = Option.All[(int)ruleKey];
                var choice = groups[option.Page].Child.Items.OfType<ChoiceSetting>().Single(c => c.Label.Key == option.Label);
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
            var colorPage = mod.Pages[3].Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.colors").Child;
            var color = (ColorSetting)colorPage.Items[0];
            color.Save(new(10, 20, 30));
            host.RadarStyle.Threshold.Value = .8f;
            var routes = mod.Pages[3].Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.routes").Child;
            ((SliderSetting)routes.Items.Single(s => s.Label.Key == "route.width")).Change(17);
            ((SliderSetting)routes.Items.Single(s => s.Label.Key == "view.opacity")).Change(0);
            Sync();
            check(policies[property] == snapshot && guest.Tint(Key.Bosses) != host.Tint(Key.Bosses) &&
                guest.RadarStyle.Height == 2.4f && client.Sent.Count == 0 && host.RouteWidth == .2f &&
                host.RouteOpacity == .1f && guest.RouteWidth == .08f && guest.RouteOpacity == .7f,
                "appearance is local and no extra events");
            var capRange = groups[6].Child.Items.OfType<SliderSetting>().Single(s => s.Label.Key == "rule.limit");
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
            check(payload.Length == 5 + 2 * Option.All.Length && prefix.StartsWith("6-"), "current rule schema");
            foreach (var invalid in new[] { "5-" + valid[2..], valid + "!", valid[..^4], prefix + "%%%" })
            {
                policies[property] = invalid;
                Poll(false);
                check(!guest.HasHostRules && guest.CompassView.Range == 50 && !distanceLimit.Visible, "invalid schema or payload");
                policies[property] = valid;
                Poll(false);
            }
            foreach (var (slot, value) in new[] { (1 + 2 * (int)Key.Walk, (byte)Policy.Cap),
                (1 + 2 * (int)Key.CompassBosses, (byte)99), (2 + 2 * (int)Key.CompassBosses, (byte)4),
                (2 + 2 * (int)Key.CompassDistance, (byte)20) })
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
                groups[6].Child.Items.OfType<ChoiceSetting>().Single(s => s.Label.Key == Option.All[(int)keyToRelease].Label).Reset();
            Sync();
            check(!distanceLimit.Visible && !bossLimit.Visible && guest.CompassView.Range == 50, "released live");
            distance.Change(distance.Count);
        }
        all.Advance();
        check(groups.All(g => !g.Visible) && all.Display() == "房客自定", "all free");
        all.Advance();
        check(all.Display() == "跟随房主", "follow label");
        Sync();
        check(Option.All.All(o => host[o.Key] == guest[o.Key]), "all follow");
        all.Advance();
        check(all.Display() == "全部禁用", "disable all label");
        Sync();
        check(host.Allowed(Key.Stack, 21) == 1 && host.Allowed(Key.Rescue, 1) == 0, "server enforces disabled");
        check(rows.Count(r => r.Visible) == 1 && !guest.AnyProgress && !guest.AnyItems && !guest.AnyActors &&
            !guest.CompassView.Enabled && !guest.RadarView.Enabled && !guest.SceneEnabled &&
            !guest.AnyEffects && !guest.AnyLight && guest[Key.Sprint] == 1, "all disabled");
        var props = room.Players[1].CustomProperties;
        string key = props.Keys.Single();
        string raw = props[key];
        props[key] = raw[..^3];
        Poll(false);
        check(Option.All.All(o => guest[o.Key] == o.Max), "invalid ignored");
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
        foreach (var o in Option.All)
        {
            var row = groups[o.Page].Child.Items.OfType<ChoiceSetting>().Single(it => it.Label.Key == o.Label);
            check(row.Display() == (o.Key is Key.Immunity or Key.Rescue ? "跟随房主" : "房客自定"), "reset policy " + o.Key);
        }
    }
}

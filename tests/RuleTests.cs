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
        var rows = mod.Pages[6].Items;
        var all = (ChoiceSetting)rows[0];
        LocalizationApi.Publish("chinese");
        check(mod.Pages[6].Title.Value == "联机规则" && all.Display() == "逐项设置", "rules page default");
        var groups = rows.Skip(1).Cast<SubpageSetting>().ToArray();
        check(groups.Length == 8 && groups.All(g => g.Visible), "eight rule links");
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
            Sync();
            check(guest[o.Key] == o.Max, "release restores " + o.Key);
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
            !guest.CompassView.Enabled && !guest.RadarView.Enabled &&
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

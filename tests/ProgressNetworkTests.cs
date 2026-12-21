// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using Devour.Enhancements;
using ExitGames.Client.Photon;
using Photon.Bolt;
using Photon.Realtime;
using UdpKit.Platform.Photon;
using UnityEngine;
using Actor = Photon.Realtime.Player;
using Object = UnityEngine.Object;
using static ProgressTests;

internal static class ProgressNetworkTests
{
    internal static void Run(NolanBehaviour owner, Settings settings, Action<bool, string> check)
    {
        Frames(check);
        var master = new Actor(1);
        var watcher = new Actor(2);
        var vanilla = new Actor(3);
        var vrm = new Actor(4);
        vrm.CustomProperties["devour.vrm.channel"] = "independent";
        var room = new Room(41) { Players = { [1] = master, [2] = watcher, [3] = vanilla, [4] = vrm } };
        var server = new LoadBalancingClient { CurrentRoom = room, LocalPlayer = master };
        var client = new LoadBalancingClient { CurrentRoom = room, LocalPlayer = watcher };
        var poller = PhotonPoller._instance = new PhotonPoller();
        BoltNetwork.IsRunning = true;
        BoltNetwork.IsSinglePlayer = false;
        void Switch(bool host, float now)
        {
            BoltNetwork.IsServer = host;
            poller.LoadBalancerClient = host ? server : client;
            Time.time = Time.unscaledTime = now;
        }
        using (var publisher = new ProgressChannel())
        using (var receiver = new ProgressChannel())
        {
            Switch(false, 1);
            receiver.Poll(1, true);
            check(watcher.CustomProperties.Count == 0 && client.Sent.Count == 0, "vanilla server receives no request");
            Switch(true, 1);
            publisher.Poll(1, true);
            publisher.Send([], 1);
            check(!publisher.Publishing && server.Sent.Count == 0, "no subscribers and no broadcast");
            Switch(false, 2);
            receiver.Poll(2, true);
            check(watcher.CustomProperties.Count == 1, "request after server beacon");
            Switch(true, 2);
            publisher.Poll(2, false);
            check(publisher.Publishing, "server without local HUD still serves clients");
            var values = new ProgressEntry[] { new(40, new(ProgressKind.Burn, .25f)) };
            publisher.Send(values, 2);
            publisher.Send(values, 2.04f);
            var sent = server.Sent.Single();
            check(sent.Targets.SequenceEqual(new[] { 2 }) && vanilla.CustomProperties.Count == 0 &&
                vrm.CustomProperties.Single().Value == "independent", "only subscribers, no changes to other mods");
            Switch(false, 2.05f);
            ProgressChannel.OnEvent(poller, sent.Event with { Sender = 3 });
            ProgressChannel.OnEvent(poller, sent.Event with { Code = 150 });
            check(receiver.Remote(2.05f) == null, "wrong sender or game event ignored");
            ProgressChannel.OnEvent(poller, sent.Event);
            check(receiver.Remote(2.05f)?.Current.Single().Entity == 40, "delivered explicitly");
            Switch(true, 2.2f);
            watcher.IsInactive = true;
            publisher.Send(values, 2.2f);
            check(server.Sent.Count == 1, "inactive peer removed even between polls");
            watcher.IsInactive = false;
            publisher.Send([], 2.4f);
            Switch(false, 2.45f);
            ProgressChannel.OnEvent(poller, server.Sent.Last().Event);
            check(receiver.Remote(2.45f)?.Current.Count == 0, "empty snapshot clears immediately");
            receiver.Poll(2.5f, false);
            Switch(true, 2.95f);
            publisher.Poll(2.95f, true);
            check(!publisher.Publishing, "disabling all remote settings withdraws");
            Switch(false, 3);
            receiver.Poll(3, true);
            room.MasterClientId = 4;
            receiver.Poll(4, true);
            ProgressChannel.OnEvent(poller, sent.Event);
            check(receiver.Remote(4) == null, "former master rejected");
            room.MasterClientId = 1;
        }
        server.Sent.Clear();
        master.CustomProperties.Clear();
        watcher.CustomProperties.Clear();
        Guest(owner, settings, client, server, poller, Switch, check);
        PhotonPoller._instance = null;
        BoltNetwork.IsRunning = false;
        BoltNetwork.IsServer = false;
        GlobalVariables.Instance = null;
        BehaviorManager.instance = null;
    }

    private static void Frames(Action<bool, string> check)
    {
        var send = new ProgressProtocol(1, Guid.NewGuid(), "garden");
        var receive = ProgressProtocol.Join(null, 1, send.Offer, "garden");
        check(receive != null && receive.Session == send.Session &&
            ProgressProtocol.Join(receive, 1, send.Offer, "garden") == receive &&
            ProgressProtocol.Join(receive, 2, send.Offer, "garden") == null &&
            ProgressProtocol.Join(receive, 1, send.Offer, "asylum") == null &&
            ProgressProtocol.Join(null, 1, "unexpected", "garden") == null &&
            ProgressProtocol.Join(null, 1, new string('0', 300), "garden") == null, "scoped discovery");
        var values = new ProgressEntry[]
        {
            new(1, new(ProgressKind.Burn, .25f)),
            new(2, new(ProgressKind.Restraint, .93f)),
            new(3, new(ProgressKind.Calm, .5f, 1, 3))
        };
        var bytes = send.Encode(values);
        for (int size = 0; size < bytes.Length; size++)
            check(!receive.Receive(1, bytes.AsSpan(0, size), 0), "all truncated sizes rejected");
        check(!receive.Receive(3, bytes, 0) && !receive.Receive(1, new byte[ProgressProtocol.MaxBytes + 1], 0) &&
            !new ProgressProtocol(1, Guid.NewGuid(), "garden").Receive(1, bytes, 0), "sender, length and session checks");
        check(receive.Receive(1, bytes, 1) && receive.Current.Count == 3 && !receive.Receive(1, bytes, 1.2f),
            "round trip and replay");
        for (int i = 0; i < values.Length; i++)
        {
            var v = receive.Current[i];
            check(v.Entity == values[i].Entity && v.Value.Kind == values[i].Value.Kind &&
                Near(v.Value.Fraction, values[i].Value.Fraction) && v.Value.Required == values[i].Value.Required &&
                v.Value.Staggers == values[i].Value.Staggers && !v.Value.Estimated, "precise entry " + i);
        }
        var next = send.Encode(values);
        var prior = receive.Current.ToArray();
        foreach (int offset in new[] { 0, 7, 24, 25, 33, 36, 37, 38, 59, 62, 63 })
        {
            byte[] invalid = (byte[])next.Clone();
            invalid[offset] = offset == 7 ? (byte)(invalid[offset] ^ 1) : offset == 38 ? (byte)1 : offset == 25 ? (byte)0 : (byte)255;
            check(!receive.Receive(1, invalid, 1.2f) && receive.Current.SequenceEqual(prior) &&
                receive.Current.Count == 3, "atomic invalid snapshot " + offset);
        }
        check(receive.Fresh(1.49f) && !receive.Fresh(1.51f), "only valid frames renew freshness");
        var empty = send.Encode([]);
        check(receive.Receive(1, empty, 2) && receive.Current.Count == 0 && !receive.Receive(1, next, 2.1f) &&
            receive.Fresh(3) && !receive.Fresh(3.5f), "empty heartbeat, lost and reordered frames");
        bool rejected = false;
        try { send.Encode([new(20, new(ProgressKind.Burn, .5f, Estimated: true))]); }
        catch (ArgumentException) { rejected = true; }
        check(rejected, "never relay estimates");
    }

    private static void Guest(NolanBehaviour owner, Settings settings, LoadBalancingClient client,
        LoadBalancingClient server, PhotonPoller poller, Action<bool, float> change, Action<bool, string> check)
    {
        var globals = GlobalVariables.Instance = new GlobalVariables();
        void SetNumber(string key, float value) => globals.Values[key] = new SharedFloat { Value = value };
        SetNumber("FryingDistance", 6);
        SetNumber("DemonKnockoutDelay", 5);
        SetNumber("DemonStaggerFocusTime", 2);
        SetNumber("SpiderStaggerFocusTime", 1.5f);
        SetNumber("AnnaStaggerFocusTime", 3);
        SetNumber("DemonFocusTolerance", .5f);
        SetNumber("AnnaFocusTolerance", .5f);
        SetNumber("AnnaFocusMaxBonusPercentage", 50);
        globals.Values["ZaraStaggersToCalm"] = new SharedIntList { Value = [1, 2, 5] };
        globals.Values["StaggersToCalm"] = new SharedIntList { Value = [1, 1, 4] };
        globals.Values["DisableCalmDown"] = new SharedBool();
        var boss = new AzazelZaraBehaviour { entity = Entity(101) };
        boss.mapController.Progress = 1;
        var demon = new SurvivalDemonBehaviour { entity = Entity(102), victim = owner.entity };
        var spider = new SpiderBehaviour { entity = Entity(103) };
        Object.Scene = [boss, demon, spider, owner.entity, new CharacterLoader(), new CharacterLoader()];
        owner.Hits = [boss.transform, demon.transform, spider.transform];
        owner.UV = true;
        owner.poisonAttribute.Value = 42;
        using var guest = new ProgressSource(settings);
        void Sample(float now) { change(false, now); guest.Read(owner); }
        ProgressValue At(MonoBehaviour actor) => guest.Targets.Single(v => v.Root == actor.transform).Value;
        Sample(10);
        Sample(10.3f);
        check(guest.Targets.Count == 3 && guest.Targets.All(t => t.Value.Estimated) &&
            Near(At(demon).Fraction, .15f) && Near(At(spider).Fraction, .2f) &&
            At(boss).Required == 2 && Near(At(boss).Fraction, .05f), "guest, Zara and simultaneous UV estimates");
        check(guest.Self.Count == 2 && !guest.Self[0].Estimated && guest.Self[1].Estimated &&
            Near(guest.Self[1].Fraction, .06f), "direct injury and estimated grip");
        boss.state.AbilityIntData = 911;
        Sample(10.4f);
        Sample(10.5f);
        check(guest.Targets.Count == 2, "stagger in progress");
        boss.state.AbilityIntData = 201;
        Sample(10.6f);
        Sample(10.8f);
        check(At(boss).Staggers == 1, "same observed stagger counted once");
        boss.state.AbilityIntData = 912;
        demon.victim = null;
        owner.UV = false;
        Sample(11);
        check(guest.Targets.Count == 0 && guest.Self.Count == 1, "stopped shining or released");
        owner.UV = true;
        boss.state.AbilityIntData = 201;
        Sample(12);
        Sample(12.2f);
        check(At(boss).Staggers == 0 && Near(At(spider).Fraction, .2f / 1.5f), "reset after calm and interrupted focus");
        using var publisher = new ProgressSource(settings);
        var manager = BehaviorManager.instance = new BehaviorManager();
        var focus = new PlayersFocusingMeWait { waitDuration = .5f };
        focus.players.Value = [new GameObject("one"), new GameObject("two")];
        focus.numPlayersFocusingMe.Value = 1;
        focus.waitTime.Value = 2;
        var tree = new BehaviorManager.BehaviorTree { activeStack = [new Stack<int>([0])], taskList = [focus] };
        tree.behavior.Component = demon.entity;
        manager.BehaviorTrees.Add(tree);
        change(true, 12.3f);
        publisher.Read(owner);
        Sample(12.7f);
        change(true, 13.1f);
        foreach (var option in Option.All.Where(o => o.Progress)) settings.Set(option, 0);
        publisher.Read(null);
        check(server.Sent.Count == 1 && publisher.Targets.Count == 0, "host local display choices not forced on subscribers");
        foreach (var option in Option.All.Where(o => o.Progress)) settings.Set(option, 1);
        change(false, 13.11f);
        ProgressChannel.OnEvent(poller, server.Sent.Single().Event);
        Sample(13.12f);
        check(guest.Targets.Count == 1 && !At(demon).Estimated && Near(At(demon).Fraction, .75f) &&
            guest.Self.Single().Percent == 42, "authoritative values supersede estimates and don't replace direct injury");
        Sample(13.4f);
        Sample(13.65f);
        check(At(demon).Estimated && At(demon).Fraction >= .75f && At(demon).Percent <= 99 &&
            guest.Targets.Count == 3, "timeout resumes from last confirmed sample");
        change(true, 13.7f);
        tree.activeStack.Clear();
        publisher.Read(owner);
        change(false, 13.71f);
        ProgressChannel.OnEvent(poller, server.Sent.Last().Event);
        Sample(13.72f);
        check(guest.Targets.Count == 0 && client.Sent.Count == 0, "fresh empty list wins, no client rebroadcast");
        owner.UV = false;
        owner.Hits.Clear();
        owner.poisonAttribute.Value = 0;
        Object.Scene = [];
    }
}

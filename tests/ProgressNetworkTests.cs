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
        check(RoomClock.TryAge(int.MaxValue - 79, int.MinValue + 20, out var age) && Near(age, .1f),
            "room timestamp wraps across signed boundary");
        check(!RoomClock.TryAge(100, 600, out _) && !RoomClock.TryAge(1000, 400, out _) &&
            RoomClock.TryAge(1000, 948, out age) && age == 0, "late and future samples, bounded clock skew");
        uint serial = uint.MaxValue;
        check(RoomClock.Next(ref serial) == 1 && RoomClock.Newer(serial, uint.MaxValue) &&
            !RoomClock.Newer(uint.MaxValue, serial) && !RoomClock.Newer(0, uint.MaxValue), "sequence rollover");

        var blend = default(ProgressBlend).Next(new(ProgressKind.Calm, .25f, 0, 2), 1);
        blend = blend.Next(new(ProgressKind.Calm, .45f, 0, 2), 1.1f);
        check(Near(blend.Display(1.15f).Fraction, .35f), "smooth calm progress");
        check(blend.Next(new(ProgressKind.Calm, .55f, 1, 2), 1.2f).Display(1.2f).Percent == 55,
            "new stagger switches immediately");
        var transition = new ProgressHandoff();
        var estimate = new ProgressValue(ProgressKind.Burn, .8f, Estimated: true);
        var actual = new ProgressValue(ProgressKind.Burn, .2f);
        transition.Show(estimate, 0);
        transition.Show(actual, .01f);
        var middle = transition.Show(actual, .06f);
        var interrupted = transition.Show(estimate, .07f);
        check(Near(middle.Fraction, .5f) && interrupted.Estimated && Near(interrupted.Fraction, middle.Fraction),
            "a second source switch starts at the last displayed fraction");
        check(Near(transition.Show(estimate, .18f).Fraction, .8f),
            "an interrupted transition converges to the actual estimate");
        transition.Show(actual, .19f);
        check(transition.Show(actual with { Fraction = .05f }, .2f).Percent == 5,
            "a confirmed timer reset still breaks a transition immediately");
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
        void Injury(bool receiveAsHost)
        {
            var sender = receiveAsHost ? client : server;
            sender.Sent.Clear();
            using var source = new ProgressInjury();
            using var receiver = new ProgressInjury();
            Switch(receiveAsHost, 20);
            receiver.Tick(11, 0, true, 20);
            check(receiver.Read(12, 30, 20).Fraction == 0, "ignore old poison on join");
            check(receiver.Read(12, 55, 20.1f) is { Estimated: true, Percent: 55 } &&
                receiver.Read(12, 55, 20.61f).Fraction == 0, "short vanilla injury indication expires");
            EventData Send(float now, float damage)
            {
                Switch(!receiveAsHost, now);
                source.Tick(12, damage, false, now);
                var packet = sender.Sent.Last();
                check(packet.Targets.SequenceEqual(new[] { receiveAsHost ? 1 : 2 }), "injury sent only to subscribers");
                Switch(receiveAsHost, now);
                SnapshotEvents.OnEvent(poller, packet.Event);
                return packet.Event;
            }
            var first = Send(21, 53);
            check(receiver.Read(12, 55, 21) is { Percent: 53, Estimated: false }, "live teammate damage");
            Send(21.2f, 14);
            SnapshotEvents.OnEvent(poller, first);
            check(receiver.Read(12, 55, 21.265f).Percent == 34 && receiver.Read(12, 55, 21.34f).Percent == 14, "recovery with stale poison and reordered event");
            Send(21.4f, 0);
            check(receiver.Read(12, 55, 21.4f).Fraction == 0, "zero clears immediately");
            Send(22, 38);
            check(receiver.Read(12, 55, 22).Percent == 38 && receiver.Read(12, 55, 22.51f).Fraction == 0,
                "lost recovery packet cannot freeze ring");
            receiver.Tick(11, 0, false, 23);
            Switch(!receiveAsHost, 23);
            source.Tick(12, 23, false, 23);
            check(sender.Sent.Count == 4, "unsubscribe stops teammate injury events");
        }
        Injury(true);
        Injury(false);
        BehaviorManager.instance = new BehaviorManager();
        var loader = new CharacterLoader { entity = Entity(77), behaviour = new NolanBehaviour(), hipsTransform = new Transform() };
        loader.state.Poison = 65;
        Object.Scene = [loader];
        using (var viewer = new ProgressSource(settings))
        using (var peer = new ProgressSource(settings))
        {
            var other = new NolanBehaviour { entity = loader.entity };
            Switch(true, 30);
            viewer.Read(owner);
            void Live(float now, float damage)
            {
                Switch(false, now);
                other.poisonAttribute.Value = damage;
                settings.Set(Option.All[(int)Key.TeammateProgress], 0);
                peer.Read(other);
                settings.Set(Option.All[(int)Key.TeammateProgress], 1);
                Switch(true, now);
                SnapshotEvents.OnEvent(poller, client.Sent.Last().Event);
                viewer.Read(owner);
            }
            Live(30.2f, 65);
            check(viewer.Targets.Single().Value is { Percent: 65, Estimated: false }, "live teammate ring");
            Live(30.4f, 25);
            Switch(true, 30.55f);
            viewer.Read(owner);
            check(viewer.Targets.Single().Value.Percent == 25, "teammate ring recovers despite unchanged network field");
            Live(30.6f, 0);
            check(viewer.Targets.Count == 0, "recovered teammate ring disappears");
        }
        Object.Scene = [];
        server.Sent.Clear();
        var web = new InnWebController { entity = Entity(88), timeToFry = 4, fryDuration = 3 };
        var lump = new ManorLumpController { entity = Entity(89), timeToFry = 4, fryDuration = 1, TIME_TO_KNOCKOUT = 4 };
        lump.state.HoldingPlayer = owner.entity;
        var timer = new ManorLumpController._WaitToKnockout_d__68
            { __4__this = lump, player = owner.entity, _duration_5__2 = 3 };
        Object.Scene = [web, lump, owner.entity];
        using (var host = new ProgressSource(settings))
        using (var guest = new ProgressSource(settings))
        {
            void Host(float now)
            {
                Switch(true, now);
                web.entity.IsOwner = lump.entity.IsOwner = true;
                settings.Set(Option.All[(int)Key.ObstacleProgress], 0);
                host.Read(null);
                settings.Set(Option.All[(int)Key.ObstacleProgress], 1);
            }
            void GuestRead(float now, bool receive = false)
            {
                Switch(false, now);
                web.entity.IsOwner = lump.entity.IsOwner = false;
                if (receive) SnapshotEvents.OnEvent(poller, server.Sent.Last().Event);
                guest.Read(owner);
            }
            foreach (var option in Option.All.Where(o => o.Progress && o.Key != Key.ObstacleProgress))
                settings.Set(option, 0);
            Host(40);
            GuestRead(40.1f);
            check(!guest.Targets.Any(), "static guest obstacle values are not evidence");
            web.fryDuration = 2;
            GuestRead(40.2f);
            check(guest.Targets.Single().Value is { Estimated: true, Percent: 50 }, "local obstacle change without packets");
            web.fryDuration = 3;
            Host(40.6f);
            check(server.Sent.Count == 1, "obstacle-only subscription starts publishing");
            foreach (var option in Option.All.Where(o => o.Progress)) settings.Set(option, 1);
            ProgressSource.AfterLumpTick(timer, true);
            Host(40.8f);
            web.fryDuration = 4;
            GuestRead(40.81f, true);
            check(host.Targets.Count == 0 && guest.Targets.Select(t => t.Value.Percent).SequenceEqual(new[] { 25, 75 }) &&
                guest.Self.Single().Percent == 25, "host publishes both obstacles and restraint with obstacle HUD off");
            web.fryDuration = lump.fryDuration = timer._duration_5__2 = 2;
            Host(40.92f);
            GuestRead(40.93f, true);
            GuestRead(40.99f);
            check(Near(guest.Targets[0].Value.Fraction, .375f) && Near(guest.Targets[1].Value.Fraction, .625f) &&
                Near(guest.Self.Single().Fraction, .375f), "independent burn, recovery and restraint interpolation");
            GuestRead(41.5f);
            check(guest.Targets.Count == 0 && guest.Self.Single().Estimated, "stale break hidden, active grip estimated");
            web.fryDuration = 1;
            GuestRead(41.6f);
            check(guest.Targets.Single().Value is { Estimated: true, Percent: 75 }, "local break resumes on new evidence");
            GuestRead(42.2f);
            check(guest.Targets.Count == 0, "unchanged local break expires");
            web.fryDuration = lump.fryDuration = 4;
            lump.state.HoldingPlayer = null;
            Host(42.3f);
            GuestRead(42.31f, true);
            check(!guest.Targets.Any() && !guest.Self.Any(), "empty frame clears grip and break");
            client.CurrentRoom = new Room(42) { Players = { [2] = watcher } };
            web.fryDuration = 2;
            GuestRead(43);
            check(!guest.Targets.Any(), "room transition cannot reuse old obstacle baseline");
            web.fryDuration = 1;
            GuestRead(43.1f);
            check(guest.Targets.Single().Value.Estimated, "no host mod uses local changes");
            BoltNetwork.IsRunning = false;
            GuestRead(43.7f);
            check(!guest.Targets.Any(), "disconnect does not promote stale local state to authority");
            client.CurrentRoom = room;
        }
        Object.Scene = [];
        PhotonPoller._instance = null;
        BoltNetwork.IsRunning = false;
        BoltNetwork.IsServer = false;
        GlobalVariables.Instance = null;
        BehaviorManager.instance = null;
    }

    private static void Frames(Action<bool, string> check)
    {
        using var channel = new ProgressChannel();
        var send = new ProgressProtocol(1, Guid.NewGuid(), "garden");
        var receive = channel.Join(null, 1, send.Offer, "garden");
        check(receive != null && receive.Session == send.Session &&
            channel.Join(receive, 1, send.Offer, "garden") == receive &&
            channel.Join(receive, 2, send.Offer, "garden") == null &&
            channel.Join(receive, 1, send.Offer, "asylum") == null &&
            channel.Join(null, 1, "unexpected", "garden") == null &&
            channel.Join(null, 1, new string('0', 300), "garden") == null, "scoped discovery");
        var redSend = new ProgressProtocol(1, Guid.NewGuid(), "garden");
        var redReceive = new ProgressProtocol(1, redSend.Session, "garden");
        check(redReceive.Receive(1, redSend.Encode([new(3, new(ProgressKind.StaggerImmune, 1, 2, 3))]), 0) &&
            redReceive.Display(3, 0) == new ProgressValue(ProgressKind.StaggerImmune, 1, 2, 3), "red eyes sync count");
        check(redReceive.Receive(1, redSend.Encode([new(3, new(ProgressKind.CalmDisabled, 1))]), .1f) &&
            redReceive.Display(3, .1f) == new ProgressValue(ProgressKind.CalmDisabled, 1),
            "disabled calming replaces the previous red-eye count on guest");
        var invalidDisabled = redSend.Encode([new(3, new(ProgressKind.CalmDisabled, 1))]);
        invalidDisabled[^1] = 3;
        check(!redReceive.Receive(1, invalidDisabled, .2f), "disabled calming never carries a count");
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
        boss.m_CapsuleCollider = new Collider();
        boss.Immune = true;
        globals.Values["DisableCalmDown"] = new SharedBool { Value = true };
        Sample(10.85f);
        check(At(boss) == new ProgressValue(ProgressKind.CalmDisabled, 1), "guest uses local disable flag before red eyes without host data");
        globals.Values["DisableCalmDown"] = new SharedBool();
        boss.Immune = false;
        boss.m_CapsuleCollider = null;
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
        tree.activeStack.Add(new Stack<int>([0]));
        void Confirm(float now, float remaining)
        {
            focus.waitDuration = remaining;
            change(true, now);
            publisher.Read(null);
            change(false, now + .01f);
            ProgressChannel.OnEvent(poller, server.Sent.Last().Event);
            Sample(now + .02f);
        }
        Confirm(14, 1.6f);
        check(Near(At(demon).Fraction, .2f), "first confirmed burn after release");
        Confirm(14.12f, 1.2f);
        Sample(14.19f);
        check(Near(At(demon).Fraction, .3f) && !At(demon).Estimated, "interpolate confirmed UV between packets");
        Sample(14.27f);
        check(Near(At(demon).Fraction, .4f), "never extrapolate confirmed progress");
        Confirm(14.3f, 1.9f);
        check(Near(At(demon).Fraction, .05f), "UV reset is immediate");
        owner.UV = false;
        owner.Hits.Clear();
        owner.poisonAttribute.Value = 0;
        Object.Scene = [];
    }
}

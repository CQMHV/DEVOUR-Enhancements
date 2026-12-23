// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using BepInEx.Configuration;
using Devour.Enhancements;
using Photon.Bolt;
using Photon.Realtime;
using UdpKit.Platform.Photon;
using UnityEngine;

internal static class PursuitNetworkTests
{
    internal static void Run(Action<bool, string> check)
    {
        var session = Guid.NewGuid();
        var server = new NavigationProtocol(1, session, "farm");
        using var channel = new NavigationChannel();
        var guest = channel.Join(null, 1, server.Offer, "farm");
        check(guest != null && channel.Join(guest, 2, server.Offer, "farm") == null &&
            channel.Join(guest, 1, server.Offer, "asylum") == null, "discovery is per host and room");
        var frame = new BossFrame();
        var expanded = new BossFrame();
        for (ulong boss = 21; boss < 24; boss++)
            for (ulong player = 100; player < 108; player++) expanded.Seen.Add((boss, player));
        var sightings = server.Encode(expanded, PursuitInfo.Target, 0);
        check(guest.Receive(1, sightings, 0, 0) && guest.Current.Seen.SequenceEqual(expanded.Seen),
            "three bosses can simultaneously see all eight players");
        var chase = frame.Add(21, Intent.Chase, 33);
        chase.Points[chase.Count++] = new Vector3(1.5f, -3, 3);
        chase.Points[chase.Count++] = new Vector3(-1, 2.625f, 5);
        var search = frame.Add(25, Intent.Search, 0);
        search.Points[search.Count++] = new Vector3(11, 5, 24);
        var wander = frame.Add(31, Intent.Wander, 0);
        wander.Points[wander.Count++] = new Vector3(8, 0, -4);
        for (byte flags = 1; flags <= (byte)PursuitInfo.All; flags++)
        {
            var wanted = (PursuitInfo)flags;
            var filtered = server.Encode(frame, wanted, 0);
            check(server.Interest(guest.Watch(flags)) == flags && guest.Receive(1, filtered, 0, 0), "subscription " + flags);
            var current = guest.Current;
            bool target = (wanted & (PursuitInfo.Target | PursuitInfo.ChasePath)) != 0;
            check((current.Find(21)?.Target == 33) == target &&
                (current.Find(21)?.Count == 2) == wanted.HasFlag(PursuitInfo.ChasePath) &&
                (current.Find(25)?.Count == 1) == wanted.HasFlag(PursuitInfo.SearchPoint) &&
                (current.Find(31)?.Count == 1) == wanted.HasFlag(PursuitInfo.WanderPath), "only subscribed details " + flags);
        }
        check(server.Interest(null) == 0 && server.Interest(guest.Watch(16)) == 0 &&
            server.Interest(guest.Request) == 0 && server.Interest(guest.Watch(1) + "extra") == 0,
            "invalid subscription ignored");

        byte[] all = server.Encode(frame, PursuitInfo.All, 0);
        for (int length = 0; length < all.Length; length++)
            check(!guest.Receive(1, all.AsSpan(0, length), .1f, 0), "truncated pursuit frame " + length);
        check(!guest.Receive(2, all, 0, 0) && !new NavigationProtocol(1, Guid.NewGuid(), "farm").Receive(1, all, .1f, 0) &&
            !guest.Receive(1, [.. all, 0], .1f, 0) && !guest.Receive(1, new byte[NavigationProtocol.MaxBytes + 1], .1f, 0),
            "wrong master, stale session, extra data and oversized payload");
        check(guest.Receive(1, all, 1, 0) && !guest.Receive(1, all, 1.1f, 0) && guest.Current.Find(21).Points[1] == new Vector3(-1, 2.625f, 5),
            "whole pursuit frame accepted once");
        var next = server.Encode(frame, PursuitInfo.All, 0);
        var previous = guest.Current;
        foreach (int offset in new[] { 0, 4, 24, 25, 33, 41, 42, 67, 75, 83, 84, 97 })
        {
            var bad = next.ToArray();
            bad[offset] = offset switch { 25 or 33 => 0, 67 or 97 => 21, _ => 255 };
            if (offset == 4) bad[offset] = (byte)(next[offset] ^ 4);
            check(!guest.Receive(1, bad, 1.4f, 0) && previous == guest.Current && guest.Current.Count == 3,
                "reject untrusted fields atomically " + offset);
        }
        foreach (int axis in new[] { 43, 47, 51 })
        foreach (float value in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, -100001f, 100001f })
        {
            var bad = next.ToArray();
            BinaryPrimitives.WriteSingleLittleEndian(bad.AsSpan(axis), value);
            check(!guest.Receive(1, bad, 1.4f, 0) && guest.Current == previous, "invalid world position " + value);
        }
        check(guest.Fresh(1.49f) && !guest.Fresh(1.51f), "bad packets cannot prolong an old pursuit");
        check(guest.Receive(1, server.Encode(frame, 0, 0), 2, 0) && guest.Current.Count == 0 && !guest.Receive(1, next, 2.1f, 0),
            "withdrawal clears immediately and reordered chase data cannot bring it back");
        Directed(frame, check);
        frame.Clear();
        frame.Seen.Add((21, 33));
        check(guest.Receive(1, server.Encode(frame, PursuitInfo.Target, 0), 3, 0) &&
            guest.Current.Seen.Contains((21, 33)) && guest.Current.Count == 0, "sighting without chase");
        check(guest.Receive(1, server.Encode(frame, PursuitInfo.ChasePath, 0), 3.1f, 0) &&
            guest.Current.Seen.Count == 0, "path subscription alone gets no sightings");
        frame.Seen.Add((21, 33));
        check(!guest.Receive(1, server.Encode(frame, PursuitInfo.Target, 0), 3.2f, 0), "reject duplicate sighting");
    }

    private static void Directed(BossFrame frame, Action<bool, string> check)
    {
        var config = new ConfigFile();
        using var options = new Settings(config);
        using var feed = new NavigationPursuit(options);
        check(feed.Interests(false) == PursuitInfo.Target && feed.Interests(true) == PursuitInfo.All,
            "a compass-only host still allows independent guest radar");
        void PolicyFor(Key key, Policy policy) =>
            ((ConfigEntry<Policy>)config.Entries[("HostRules", key.ToString())]).Value = policy;
        PolicyFor(Key.RadarPursuitRoute, Policy.Disabled);
        PolicyFor(Key.RadarSearchPoint, Policy.Disabled);
        check(feed.Interests(true) == PursuitInfo.All, "independent scene rights still permit paths without radar");
        PolicyFor(Key.SceneMode, Policy.Disabled);
        check(feed.Interests(true) == (PursuitInfo.Target | PursuitInfo.WanderPath),
            "disabled routes removed from the publish mask");
        PolicyFor(Key.RadarBosses, Policy.Disabled);
        PolicyFor(Key.Compass, Policy.Disabled);
        check(feed.Interests(true) == 0 && feed.Interests(false) == PursuitInfo.Target,
            "disabling both boss views also forbids targeted data, local HUD unaffected");
        var prior = (BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer,
            PhotonPoller._instance, Time.unscaledTime);
        var room = new Room(26) { Players = { [1] = new(1), [2] = new(2), [3] = new(3), [4] = new(4) } };
        var poller = PhotonPoller._instance = new PhotonPoller();
        var host = new LoadBalancingClient { CurrentRoom = room, LocalPlayer = room.Players[1] };
        var guest = new LoadBalancingClient { CurrentRoom = room, LocalPlayer = room.Players[2] };
        BoltNetwork.IsRunning = true;
        BoltNetwork.IsSinglePlayer = false;
        void Select(int id, float now)
        {
            BoltNetwork.IsServer = id == 1;
            if (id > 1) guest.LocalPlayer = room.Players[id];
            poller.LoadBalancerClient = id == 1 ? host : guest;
            Time.unscaledTime = now;
        }
        using (var publish = new NavigationChannel())
        using (var radar = new NavigationChannel())
        using (var compass = new NavigationChannel())
        using (var bars = new ProgressChannel())
        using (var barsSubscriber = new ProgressChannel())
        {
            Select(2, .1f);
            compass.Poll(.1f, (byte)PursuitInfo.Target);
            check(room.Players[2].CustomProperties.Count == 0 && guest.Sent.Count == 0,
                "no requests to an unmodded host");
            Select(1, .2f);
            publish.Poll(.2f, 0);
            bars.Poll(.2f, 0);
            publish.Send(frame, PursuitInfo.All, .2f);
            check(!publish.Publishing && host.Sent.Count == 0, "no pursuit broadcast");
            Select(3, 1);
            radar.Poll(1, (byte)PursuitInfo.All);
            Select(2, 1);
            compass.Poll(1, (byte)PursuitInfo.Target);
            barsSubscriber.Poll(1, (byte)ProgressInterest.All);
            Select(1, 1);
            publish.Poll(1, 0);
            bars.Poll(1, 0);
            publish.Send(frame, PursuitInfo.All, 1);
            publish.Send(frame, PursuitInfo.All, 1.03f);
            bars.Send([new ProgressEntry(1, new(ProgressKind.Calm, .4f, 1, 3))], 1);
            check(host.Sent.Count == 3 && publish.Demand == (byte)PursuitInfo.All &&
                host.Sent.All(s => s.Targets.Length == 1 && s.Targets[0] != 4) && room.Players[4].CustomProperties.Count == 0,
                "only matching recipients, no duplicate sends or changes to unmodded peer");
            var compact = host.Sent.Single(s => s.Targets[0] == 2 && s.Event.Code == 179).Event;
            var detail = host.Sent.Single(s => s.Targets[0] == 3).Event;
            var progress = host.Sent.Single(s => s.Event.Code == 178).Event;
            check(compact.Data.Length == 48 && detail.Data.Length > compact.Data.Length, "compass sends no path coordinates");
            Select(2, 1.1f);
            SnapshotEvents.OnEvent(poller, progress);
            SnapshotEvents.OnEvent(poller, compact with { Sender = 3 });
            check(compass.Remote(1.1f) == null && barsSubscriber.Remote(1.1f)?.Current.Count == 1,
                "shared Harmony dispatch keeps progress and pursuit separate");
            SnapshotEvents.OnEvent(poller, compact);
            check(compass.Remote(1.1f)?.Current.Find(21) is { Count: 0, Target: 33 } &&
                compass.Remote(1.61f) == null, "target-only delivery and expiry");
            Select(3, 1.35f);
            radar.Poll(1.35f, (byte)PursuitInfo.All);
            SnapshotEvents.OnEvent(poller, detail);
            check(radar.Remote(1.35f)?.Current.Count == 3 && radar.Remote(1.35f)?.Current.Find(21).Count == 2,
                "radar subscriber receives corners");
            check(radar.Remote(1.51f) == null, "pursuit expiry includes transit time");
            Select(1, 1.6f);
            publish.Send(frame, PursuitInfo.Target, 1.6f);
            Select(3, 1.61f);
            SnapshotEvents.OnEvent(poller, host.Sent.Last(s => s.Targets[0] == 3).Event);
            check(radar.Remote(1.61f)?.Current.Count == 1 && radar.Remote(1.61f)?.Current.Find(21).Count == 0,
                "live restriction removes active routes, never leaks host-only points");
            radar.Poll(1.7f, 0);
            Select(1, 1.8f);
            int sent = host.Sent.Count;
            publish.Send(frame, PursuitInfo.None, 1.8f);
            check(host.Sent.Count == sent + 1 && host.Sent[^1].Targets.SequenceEqual([2]) &&
                host.Sent[^1].Event.Data.Length == 30, "withdrawal rechecked just before send, full restriction clears locks");
            Select(2, 1.9f);
            compass.Poll(1.9f, (byte)PursuitInfo.Target);
            SnapshotEvents.OnEvent(poller, host.Sent[^1].Event);
            check(compass.Remote(1.9f)?.Current.Count == 0, "empty server frame clears retained target");
            room.MasterClientId = 4;
            compass.Poll(1.91f, (byte)PursuitInfo.Target);
            SnapshotEvents.OnEvent(poller, compact);
            check(compass.Remote(1.91f) == null, "former master and session rejected immediately");
        }
        (BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer,
            PhotonPoller._instance, Time.unscaledTime) = prior;
    }
}

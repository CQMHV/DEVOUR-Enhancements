// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using Photon.Bolt;
using Photon.Realtime;
using UdpKit.Platform.Photon;
using UnityEngine;
using Actor = Photon.Realtime.Player;

internal static class PingTests
{
    internal static void Run(Action<bool, string> check)
    {
        var saved = (BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, PhotonPoller._instance,
            Time.unscaledTime, Time.frameCount, Physics.Rays, Input.Digit);
        var room = new Room(78);
        var one = new Actor(1);
        var two = new Actor(2);
        room.Players[1] = one;
        room.Players[2] = two;
        room.Players[3] = new Actor(3);
        var first = new LoadBalancingClient { CurrentRoom = room, LocalPlayer = one };
        var second = new LoadBalancingClient { CurrentRoom = room, LocalPlayer = two };
        var poller = PhotonPoller._instance = new PhotonPoller();
        var owner = new NolanBehaviour();
        var camera = new Camera();
        var wall = new Collider();
        using var a = new NavigationPings();
        using var b = new NavigationPings();
        BoltNetwork.IsRunning = true;
        BoltNetwork.IsSinglePlayer = false;
        void Frame(NavigationPings p, float now, float aim = 0, bool share = true, bool walls = true, float duration = 15)
        {
            poller.LoadBalancerClient = p == a ? first : second;
            Time.frameCount++;
            Time.unscaledTime = now;
            Physics.Rays = _ => [new() { collider = wall, point = new(0, 0, aim), distance = aim }];
            Input.Digit = aim > 0 ? KeyCode.Mouse2 : KeyCode.None;
            p.Tick(true, share, true, owner);
            p.Read(camera, owner, walls, duration);
            Input.Digit = KeyCode.None;
        }
        Frame(a, 1, 8);
        Frame(a, 1.1f);
        check(first.Sent.Count == 0 && a.Visible.Count == 1, "never broadcast to vanilla players");
        Frame(b, 1.2f);
        Frame(a, 2);
        var packet = first.Sent.Single();
        check(packet.Targets.SequenceEqual(new[] { 2 }), "only subscribed teammate receives ping");
        Frame(b, 2.1f);
        SnapshotEvents.OnEvent(poller, packet.Event with { Sender = 3 });
        SnapshotEvents.OnEvent(poller, packet.Event with { Data = packet.Event.Data[..^1] });
        Frame(b, 2.2f);
        check(b.Visible.Count == 0, "unknown peer and truncated packets rejected");
        SnapshotEvents.OnEvent(poller, packet.Event);
        Frame(b, 2.3f);
        check(b.Visible.Single().Point.z == 8, "received teammate ping");
        Frame(b, 2.4f, 3, walls: false);
        check(b.Visible.Single().Point.z == 3, "recipient controls own occlusion");
        Frame(b, 2.5f);
        check(b.Visible.Count == 2, "independent player points coexist");
        Frame(a, 2.6f, 15);
        Frame(a, 2.7f);
        Frame(b, 2.8f);
        SnapshotEvents.OnEvent(poller, first.Sent.Last().Event);
        SnapshotEvents.OnEvent(poller, packet.Event);
        Frame(b, 2.9f);
        check(b.Visible.Count == 2 && b.Visible.Any(m => m.Point.z == 15), "reordered packet cannot replace newer ping");
        Frame(a, 3, 15);
        Frame(a, 3.2f);
        Frame(b, 3.3f);
        SnapshotEvents.OnEvent(poller, first.Sent.Last().Event);
        Frame(b, 3.4f);
        check(b.Visible.Single().Point.z == 3 && a.Visible.Count == 0, "cancel only sender mark");
        Frame(a, 4, 5);
        Frame(a, 4.2f);
        Frame(b, 4.75f);
        SnapshotEvents.OnEvent(poller, first.Sent.Last().Event);
        Frame(b, 4.8f);
        check(b.Visible.Single().Point.z == 3, "a late mark cannot replace a cancelled one");
        Frame(a, 5);
        Frame(b, 5.1f);
        SnapshotEvents.OnEvent(poller, first.Sent.Last().Event);
        Frame(b, 5.15f);
        check(b.Visible.Count == 2, "a timely heartbeat restores a shared mark");
        Frame(b, 7.1f);
        check(b.Visible.Count == 1, "packet loss drops stale remote mark");
        Frame(b, 17.5f);
        check(b.Visible.Count == 0, "local ping expires after 15 seconds");
        var scene = UnityEngine.Object.Scene;
        var body = new GameObject("monster");
        var monster = body.AddComponent<SurvivalDemonBehaviour>();
        var link = monster.entity = body.AddComponent<BoltEntity>();
        link.IsAttached = true;
        link.NetworkId = new(107);
        UnityEngine.Object.Scene = [link];
        wall.transform.Parent = body.transform;
        body.transform.position = new(0, 0, 5);
        Frame(a, 17.6f, 5, duration: 1);
        Frame(a, 17.8f);
        Frame(b, 18.1f);
        SnapshotEvents.OnEvent(poller, first.Sent.Last().Event);
        body.transform.position = new(3, 0, 8);
        Frame(a, 18.15f, walls: false);
        Frame(b, 18.16f);
        check(a.Visible.Single().Point == body.transform.position && b.Visible.Single().Point == body.transform.position,
            "both peers follow the moving monster without a new position packet");
        Frame(b, 18.7f);
        Frame(a, 18.7f);
        check(a.Visible.Count == 0 && b.Visible.Count == 0, "300 ms of delivery delay does not extend the one-second mark");
        Frame(a, 18.9f, 8);
        Frame(a, 19.1f);
        Frame(b, 19.11f);
        SnapshotEvents.OnEvent(poller, first.Sent.Last().Event);
        EntityLife.End(monster);
        Frame(a, 19.2f);
        Frame(b, 19.21f);
        check(!a.Visible.Any() && !b.Visible.Any(), "death clears marker on both peers");
        EntityLife.Begin(monster);
        var teammate = new GameObject("player");
        teammate.AddComponent<CharacterLoader>();
        wall.transform.Parent = teammate.transform;
        Frame(a, 19.4f, 4);
        teammate.transform.position = new(0, 0, 10);
        Frame(a, 19.6f);
        check(a.Visible.Single().Point.z == 10, "player movement updates pin");
        Frame(a, 19.8f, 11);
        check(!a.Visible.Any(), "clicking the same player cancels after moving");
        wall.transform.Parent = null;
        Frame(a, 20, 9, duration: 120);
        wall.transform.position = new(0, 0, 33);
        Frame(a, 36);
        check(a.Visible.Single().Point.z == 9, "ordinary moving prop leaves fixed mark past default lifetime");
        UnityEngine.Object.Scene = scene;
        Frame(a, 141);
        check(a.Visible.Count == 0, "120 seconds remains finite");
        Frame(a, 142, 6, duration: NavigationPings.Unlimited);
        Frame(a, 3600);
        Frame(b, 3600.01f);
        SnapshotEvents.OnEvent(poller, first.Sent.Last().Event);
        Frame(b, 3600.02f);
        check(a.Visible.Count == 1 && b.Visible.Count == 1, "unlimited ping still shared after an hour");
        Frame(a, 3601, 6);
        Frame(a, 3601.2f);
        Frame(b, 3601.3f);
        SnapshotEvents.OnEvent(poller, first.Sent.Last().Event);
        Frame(b, 3601.4f);
        check(!a.Visible.Any() && !b.Visible.Any(), "cancel unlimited ping on both peers");
        Frame(a, 3602, 7, duration: NavigationPings.Unlimited);
        Frame(b, 3602.1f, 2, false);
        check(b.Visible.Count == 1 && two.CustomProperties.Values.All(string.IsNullOrEmpty),
            "local pings survive without sharing");
        var privateCount = second.Sent.Count;
        Frame(b, 3602.15f);
        check(b.Visible.Single().Point.z == 2 && second.Sent.Count == privateCount,
            "joining the channel cannot publish a private point");
        var connected = first.CurrentRoom;
        first.CurrentRoom = null;
        Frame(a, 3602.16f);
        check(a.Visible.Single().Point.z == 7, "local point survives an interrupted Photon channel");
        first.CurrentRoom = connected;
        Frame(a, 3602.18f);
        check(a.Visible.Single().Point.z == 7, "local point survives reconnecting to the same room");
        first.CurrentRoom = new Room(79);
        Frame(a, 3602.2f);
        check(a.Visible.Count == 0, "room transition removes old pings");
        (BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, PhotonPoller._instance,
            Time.unscaledTime, Time.frameCount, Physics.Rays, Input.Digit) = saved;
    }
}

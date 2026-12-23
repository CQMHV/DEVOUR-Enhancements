// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using ExitGames.Client.Photon;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using Photon.Realtime;
using UdpKit.Platform.Photon;
using UnityEngine;
using Properties = ExitGames.Client.Photon.Hashtable;

namespace Devour.Enhancements;

// Photon measures the game server's offset against its connection stopwatch.
// Unity uptime is process-local and cannot be compared across players.
internal static class RoomClock
{
    internal const int MaxAgeMs = 500;
    internal const float MaxAge = MaxAgeMs * .001f;

    internal static bool TryNow(LoadBalancingClient client, out int stamp)
    {
        var peer = client?.LoadBalancingPeer?.peerBase;
        if (peer == null || !peer.serverTimeOffsetIsAvailable)
        {
            stamp = 0;
            return false;
        }
        stamp = unchecked(peer.timeInt + peer.serverTimeOffset);
        return true;
    }

    internal static bool TryNow(out int stamp)
    {
        var poller = PhotonPoller._instance;
        return TryNow(poller ? poller.LoadBalancerClient : null, out stamp);
    }

    internal static bool TryAge(int stamp, int now, out float seconds, int windowMs = MaxAgeMs)
    {
        // Signed subtraction handles the millisecond counter wrapping.
        // Tolerate small clock skew but never extend a sample's lifetime.
        int elapsed = unchecked(now - stamp);
        seconds = Math.Max(0, elapsed) * .001f;
        return elapsed >= -100 && elapsed < windowMs;
    }

    internal static bool Newer(uint incoming, uint previous) =>
        incoming != 0 && (previous == 0 || unchecked((int)(incoming - previous)) > 0);

    internal static uint Next(ref uint sequence)
    {
        sequence = unchecked(sequence + 1);
        if (sequence == 0) sequence = 1;
        return sequence;
    }
}

internal static class SnapshotEvents
{
    internal static void OnEvent(PhotonPoller __instance, EventData __0)
    {
        ProgressChannel.OnEvent(__instance, __0);
        ProgressInjury.OnEvent(__instance, __0);
        NavigationChannel.OnEvent(__instance, __0);
        NavigationPings.OnEvent(__instance, __0);
    }
}

// These markers are specific to one room and master. A feature with multiple
// subscriptions can restrict each recipient to its own selection.
internal abstract class SnapshotSession(int master, Guid session, string scope, int version, byte supported)
{
    internal int Master => master;
    internal string Scope => scope;
    internal Guid Session => session;
    internal string Offer { get; } = $"host-{version}-{master}-{scope}-{session:N}";
    internal string Request { get; } = $"watch-{version}-{master}-{scope}-{session:N}";

    internal string Watch(byte mask) => Request + (char)('A' + mask);
    internal byte Interest(string marker)
    {
        if (marker == null || marker.Length != Request.Length + 1 ||
            !marker.StartsWith(Request, StringComparison.Ordinal)) return 0;
        int mask = marker[^1] - 'A';
        return mask > 0 && (mask & ~supported) == 0 ? (byte)mask : (byte)0;
    }

    internal float SampledAt { get; private set; } = float.NegativeInfinity;
    internal bool Fresh(float now) => now - SampledAt is >= 0 and < RoomClock.MaxAge;

    internal bool Receive(int sender, ReadOnlySpan<byte> bytes, float now, int serverNow)
    {
        if (sender != Master || bytes.Length < sizeof(int) ||
            !RoomClock.TryAge(BinaryPrimitives.ReadInt32LittleEndian(bytes[^4..]), serverNow, out float age) ||
            !Decode(bytes[..^4], now)) return false;
        SampledAt = now - age;
        return true;
    }

    protected abstract bool Decode(ReadOnlySpan<byte> bytes, float now);
}

// Room-local discovery uses a session marker only. Directed Photon events
// leave Bolt's stream registration order (including other mods) untouched.
internal abstract class SnapshotChannel<T>(string key, byte eventCode, int maxBytes,
    Func<int, Guid, string, T> create) : IDisposable where T : SnapshotSession
{
    private static SnapshotChannel<T> listening;
    private readonly List<(int Actor, byte Mask)> watchers = new();
    private readonly List<int> destinations = new();
    private T protocol;
    private readonly byte code = eventCode;
    private readonly int capacity = maxBytes;
    private LoadBalancingClient client;
    private Room room;
    private string scope;
    private bool host, warned;
    private string requested;
    private float nextPoll, nextAnnouncement, nextSend;
    private int actor;
    private readonly Dictionary<byte, float> nextEmpty = new();

    internal int RoomGeneration { get; private set; }
    internal byte Demand { get; private set; }
    internal bool Publishing => host && Demand != 0;
    internal T Remote(float now) => !host && protocol?.Fresh(now) == true ? protocol : null;

    internal static void OnEvent(PhotonPoller __instance, EventData __0)
    {
        var link = listening;
        if (link == null || __0 == null || __0.Code != link.code || __instance != PhotonPoller._instance) return;
        try
        {
            var current = __instance.LoadBalancerClient?.CurrentRoom;
            if (link.protocol == null || __0.Sender != link.protocol.Master ||
                current == null || current.Pointer != link.room.Pointer || current.MasterClientId != __0.Sender) return;
            var raw = __0[ParameterCode.Data]?.TryCast<Il2CppStructArray<byte>>();
            if (raw == null || raw.Length > link.capacity ||
                !RoomClock.TryNow(__instance.LoadBalancerClient, out int stamp)) return;
            var bytes = new byte[raw.Length];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = raw[i];
            link.protocol.Receive(__0.Sender, bytes, Time.unscaledTime, stamp);
        }
        catch (Exception ex) { link.Report(ex); }
    }

    internal T Join(T previous, int master, string marker, string scope)
    {
        if (master <= 0 || string.IsNullOrEmpty(scope) || marker is not { Length: >= 32 and <= 96 }) return null;
        if (previous != null && previous.Master == master && previous.Scope == scope && previous.Offer == marker) return previous;
        if (!Guid.TryParseExact(marker[^32..], "N", out var id) || id == Guid.Empty) return null;
        var candidate = create(master, id, scope);
        return marker == candidate.Offer ? candidate : null;
    }

    private byte Subscription(Photon.Realtime.Player peer) =>
        peer == null || peer.IsInactive || peer.ActorNumber <= 0 || peer.ActorNumber == actor
            ? (byte)0 : protocol.Interest(Marker(peer));

    internal void Poll(float now, byte requestedMask)
    {
        try
        {
            bool server = BoltNetwork.IsServer;
            var poller = PhotonPoller._instance;
            var current = poller ? poller.LoadBalancerClient : null;
            var here = current?.InRoom == true ? current.CurrentRoom : null;
            var local = current?.LocalPlayer;
            if (here == null || local == null || string.IsNullOrEmpty(here.Name) || here.MasterClientId <= 0 || (here.MasterClientId == local.ActorNumber) != server)
            {
                Clear();
                return;
            }
            if (room?.Pointer != here.Pointer || actor != local.ActorNumber || host != server ||
                (protocol != null && protocol.Master != here.MasterClientId))
            {
                Clear();
                client = current;
                room = here;
                RoomGeneration++;
                // Photon can retain player properties between rooms. A marker
                // from the same actor in another room cannot be a request here.
                scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(here.Name)).AsSpan(0, 8));
                host = server;
                actor = local.ActorNumber;
            }
            if (!host && requestedMask == 0)
            {
                Withdraw();
                return;
            }
            if (now < nextPoll) return;
            nextPoll = now + .35f;
            if (host)
            {
                protocol ??= create(actor, Guid.NewGuid(), scope);
                Announce(local, protocol.Offer, now);
                watchers.Clear();
                Demand = 0;
                foreach (var peer in here.Players.Values)
                {
                    byte mask = Subscription(peer);
                    if (mask == 0) continue;
                    watchers.Add((peer.ActorNumber, mask));
                    Demand |= mask;
                }
                return;
            }
            var master = here.GetPlayer(here.MasterClientId, false);
            var next = Join(protocol, here.MasterClientId,
                master == null || master.IsInactive ? null : Marker(master), scope);
            if (next != protocol)
            {
                Withdraw();
                protocol = next;
                nextAnnouncement = 0;
            }
            if (protocol == null) return;
            string watch = protocol.Watch(requestedMask);
            if (requested != watch) nextAnnouncement = 0;
            requested = watch;
            listening = this;
            Announce(local, requested, now);
        }
        catch (Exception ex)
        {
            Clear();
            Report(ex);
            nextPoll = now + 1;
        }
    }

    private string Marker(Photon.Realtime.Player player) => player.CustomProperties?[key]?.ToString();

    private void Announce(Photon.Realtime.Player local, string marker, float now)
    {
        if (now < nextAnnouncement || Marker(local) == marker) return;
        nextAnnouncement = now + 3;
        var props = new Properties();
        props[key] = marker;
        local.SetCustomProperties(props, null, null);
    }

    protected void Send<TFrame>(TFrame frame, byte activity, float now, Func<T, TFrame, byte, int, byte[]> encode)
    {
        if (!Publishing || now < nextSend) return;
        nextSend = now + .1f;
        try
        {
            if (client.CurrentRoom?.Pointer != room.Pointer || room.MasterClientId != actor || !BoltNetwork.IsServer ||
                !RoomClock.TryNow(client, out int stamp)) return;
            // Group only identical requests. Recheck membership immediately
            // before each send and never dispatch an empty Photon target list.
            for (int i = 0; i < watchers.Count; i++)
            {
                byte mask = watchers[i].Mask;
                // Activity in one category must not drive another subscriber's
                // empty heartbeats at the full sample rate.
                bool empty = (activity & mask) == 0;
                if (empty && now < nextEmpty.GetValueOrDefault(mask)) continue;
                bool sent = false;
                for (int j = 0; j < i; j++)
                    if (watchers[j].Mask == mask) { sent = true; break; }
                if (sent) continue;
                destinations.Clear();
                foreach (var peer in watchers)
                    if (peer.Mask == mask && Subscription(room.GetPlayer(peer.Actor, false)) == mask)
                        destinations.Add(peer.Actor);
                if (destinations.Count == 0) continue;
                var options = new RaiseEventOptions { TargetActors = new Il2CppStructArray<int>(destinations.ToArray()) };
                var bytes = new Il2CppStructArray<byte>(encode(protocol, frame, mask, stamp));
                if (client.OpRaiseEvent(code, bytes.Cast<Il2CppSystem.Object>(), options, SendOptions.SendUnreliable))
                {
                    nextEmpty[mask] = empty ? now + RoomClock.MaxAge : 0;
                }
            }
        }
        catch (Exception ex) { Report(ex); }
    }

    private void Withdraw()
    {
        if (listening == this) listening = null;
        var owned = host ? protocol?.Offer : requested;
        protocol = null;
        requested = null;
        if (owned == null || client?.InRoom != true || client.CurrentRoom?.Pointer != room?.Pointer ||
            Marker(client.LocalPlayer) != owned) return;
        var props = new Properties();
        props[key] = string.Empty;
        client.LocalPlayer.SetCustomProperties(props, null, null);
    }

    private void Clear()
    {
        if (listening == this) listening = null;
        watchers.Clear();
        room = null;
        scope = null;
        client = null;
        protocol = null;
        requested = null;
        host = false;
        nextEmpty.Clear();
        Demand = 0;
        nextPoll = nextAnnouncement = nextSend = 0;
    }

    private void Report(Exception error)
    {
        if (warned) return;
        warned = true;
        Plugin.LogError(error);
    }

    public void Dispose()
    {
        try { Withdraw(); }
        catch (Exception ex) { Report(ex); }
        Clear();
    }
}

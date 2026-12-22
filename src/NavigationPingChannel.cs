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
using Actor = Photon.Realtime.Player;
using Properties = ExitGames.Client.Photon.Hashtable;

namespace Devour.Enhancements;

// Each sender owns one position. Only peers advertising the feature in this
// room receive it. Repeated packets carry remaining lifetime, never a new TTL.
internal sealed partial class NavigationPings
{
    private const byte Code = 181;
    private const int Size = 44;
    private const string Property = "devour.enhancements.pings";
    private static NavigationPings listener;
    private static readonly Color[] PeerColors =
        [new(.15f, .95f, 1, 1), new(.76f, .58f, 1, 1), new(.45f, 1, .43f, 1), new(1, .48f, .72f, 1)];
    private readonly Dictionary<int, (Guid Session, uint Sequence, Pin Point, float Until)> peers = new();
    private readonly List<int> recipients = new();
    private Room room;
    private Actor me;
    private string prefix, marker;
    private Guid session;
    private uint sequence;
    private bool changed, warned;
    private float retry, nextSend, heartbeat;

    private static string Marker(Actor actor) => actor?.CustomProperties?[Property]?.ToString();

    private Guid Peer(Actor actor)
    {
        if (actor == null || actor.IsInactive || actor.ActorNumber <= 0 || actor.ActorNumber == me.ActorNumber)
            return default;
        var value = Marker(actor);
        return value != null && value.Length == prefix.Length + 32 &&
            value.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(value[^32..], "N", out var token)
            ? token : default;
    }

    private void Exchange(bool share, float now)
    {
        try
        {
            var poller = PhotonPoller._instance;
            var client = share && BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer && poller
                ? poller.LoadBalancerClient : null;
            var current = client?.InRoom == true ? client.CurrentRoom : null;
            var local = client?.LocalPlayer;
            if (current == null || local == null || string.IsNullOrEmpty(current.Name))
            {
                if (room != null) Leave();
                return;
            }
            if (room?.Pointer != current.Pointer || me?.ActorNumber != local.ActorNumber)
            {
                Leave();
                room = current;
                me = local;
                prefix = "2-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(room.Name)).AsSpan(0, 8));
                session = Guid.NewGuid();
                marker = prefix + session.ToString("N");
                listener = this;
            }
            if (now >= retry)
            {
                retry = now + 2;
                if (Marker(me) != marker) me.SetCustomProperties(new Properties { [Property] = marker }, null, null);
            }
            if (now < nextSend || !changed && (point == null || now >= expires || now < heartbeat)) return;
            nextSend = now + .12f;
            heartbeat = now + (point is { Moving: true, Id: 0 } ? .12f : .8f);
            changed = false;
            recipients.Clear();
            foreach (var actor in room.Players.Values)
                if (Peer(actor) != Guid.Empty) recipients.Add(actor.ActorNumber);
            if (recipients.Count == 0) return;
            var data = new byte[Size];
            session.TryWriteBytes(data);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), ++sequence);
            if (point is { } pin)
            {
                var p = pin.Id == 0 ? pin.World : pin.Position;
                BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(36), pin.Id);
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(20), p.x);
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(24), p.y);
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(28), p.z);
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(32), Math.Clamp(expires - now, 0, MaxDuration));
            }
            var options = new RaiseEventOptions { TargetActors = new Il2CppStructArray<int>(recipients.ToArray()) };
            client.OpRaiseEvent(Code, new Il2CppStructArray<byte>(data).Cast<Il2CppSystem.Object>(),
                options, SendOptions.SendUnreliable);
        }
        catch (Exception ex) { Report(ex); }
    }

    internal static void OnEvent(PhotonPoller poller, EventData message)
    {
        var link = listener;
        if (link == null || message == null || message.Code != Code || poller != PhotonPoller._instance) return;
        try
        {
            var current = poller.LoadBalancerClient?.CurrentRoom;
            if (current == null || current.Pointer != link.room.Pointer) return;
            int sender = message.Sender;
            var token = link.Peer(current.GetPlayer(sender, false));
            if (token == Guid.Empty) return;
            var raw = message[ParameterCode.Data]?.TryCast<Il2CppStructArray<byte>>();
            if (raw == null || raw.Length != Size) return;
            Span<byte> bytes = stackalloc byte[Size];
            for (int i = 0; i < Size; i++) bytes[i] = raw[i];
            if (new Guid(bytes[..16]) != token) return;
            uint seq = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);
            if (seq == 0 || link.peers.TryGetValue(sender, out var old) && old.Session == token && seq <= old.Sequence) return;
            var p = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(bytes[20..]),
                BinaryPrimitives.ReadSingleLittleEndian(bytes[24..]), BinaryPrimitives.ReadSingleLittleEndian(bytes[28..]));
            float remaining = BinaryPrimitives.ReadSingleLittleEndian(bytes[32..]);
            if (!(remaining >= 0 && remaining <= MaxDuration) || !(p.sqrMagnitude <= 1e10f)) return;
            ulong id = BinaryPrimitives.ReadUInt64LittleEndian(bytes[36..]);
            Pin pin = new(p);
            if (id != 0)
            {
                if (p.x != 0 || p.z != 0 || p.y is < -2 or > 6) return;
                var entity = BoltNetwork.FindEntity(new NetworkId(id));
                var actor = entity && entity.IsAttached ? ActorRoot(entity.gameObject) : null;
                if (!actor)
                {
                    // A despawned entity must not leave the sender's previous pin visible.
                    link.peers[sender] = (token, seq, default, 0);
                    return;
                }
                pin = new(p, actor, entity, id);
            }
            // Bound a dropped cancellation to a little over two heartbeats.
            link.peers[sender] = (token, seq, pin, Time.unscaledTime + Math.Min(remaining, 2));
        }
        catch (Exception ex) { link.Report(ex); }
    }

    private void Leave()
    {
        if (listener == this) listener = null;
        peers.Clear();
        try
        {
            if (room != null && PhotonPoller._instance &&
                PhotonPoller._instance.LoadBalancerClient?.CurrentRoom?.Pointer == room.Pointer && Marker(me) == marker)
                me.SetCustomProperties(new Properties { [Property] = string.Empty }, null, null);
        }
        catch (Exception ex) { Report(ex); }
        room = null;
        me = null;
        point = null;
        changed = false;
        nextSend = retry = heartbeat = 0;
    }

    private void Report(Exception ex)
    {
        if (!warned) Plugin.LogError(ex);
        warned = true;
    }
}

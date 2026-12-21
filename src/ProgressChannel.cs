// SPDX-License-Identifier: AGPL-3.0-only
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

// Room-local discovery uses a session marker only. Directed Photon events
// leave Bolt's stream registration order (including other mods) untouched.
internal sealed class ProgressChannel : IDisposable
{
    private const string Key = "devour.enhancements.progress";
    private const byte EventCode = 178;
    private static ProgressChannel listening;
    private readonly List<int> watchers = new();
    private ProgressProtocol protocol;
    private LoadBalancingClient client;
    private Room room;
    private string scope;
    private bool host, requested, warned;
    private float nextPoll, nextAnnouncement, nextSend, nextEmpty;
    private int actor;
    private bool sentEmpty;

    internal bool Publishing => host && watchers.Count != 0;
    internal ProgressProtocol Remote(float now) => !host && protocol?.Fresh(now) == true ? protocol : null;

    internal static void OnEvent(PhotonPoller __instance, EventData __0)
    {
        var link = listening;
        if (link == null || __0 == null || __0.Code != EventCode || __instance != PhotonPoller._instance) return;
        try
        {
            var current = __instance.LoadBalancerClient?.CurrentRoom;
            if (link.protocol == null || __0.Sender != link.protocol.Master ||
                current == null || current.Pointer != link.room.Pointer || current.MasterClientId != __0.Sender) return;
            var raw = __0[ParameterCode.Data]?.TryCast<Il2CppStructArray<byte>>();
            if (raw == null || raw.Length > ProgressProtocol.MaxBytes) return;
            var bytes = new byte[raw.Length];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = raw[i];
            link.protocol.Receive(__0.Sender, bytes, Time.unscaledTime);
        }
        catch (Exception ex) { link.Report(ex); }
    }

    internal void Poll(float now, bool wantsRemote)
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
                // Photon can retain player properties between rooms. A marker
                // from the same actor in another room cannot be a request here.
                scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(here.Name)).AsSpan(0, 8));
                host = server;
                actor = local.ActorNumber;
            }
            if (!host && !wantsRemote)
            {
                Withdraw();
                return;
            }
            if (now < nextPoll) return;
            nextPoll = now + .35f;
            if (host)
            {
                protocol ??= new ProgressProtocol(actor, Guid.NewGuid(), scope);
                Announce(local, protocol.Offer, now);
                watchers.Clear();
                foreach (var peer in here.Players.Values)
                    if (peer != null && protocol.Subscriber(peer.ActorNumber, peer.IsInactive, Marker(peer)))
                        watchers.Add(peer.ActorNumber);
                return;
            }
            var master = here.GetPlayer(here.MasterClientId, false);
            var next = ProgressProtocol.Join(protocol, here.MasterClientId,
                master == null || master.IsInactive ? null : Marker(master), scope);
            if (next != protocol)
            {
                Withdraw();
                protocol = next;
                nextAnnouncement = 0;
            }
            if (protocol == null) return;
            requested = true;
            listening = this;
            Announce(local, protocol.Request, now);
        }
        catch (Exception ex)
        {
            Clear();
            Report(ex);
            nextPoll = now + 1;
        }
    }

    private static string Marker(Photon.Realtime.Player player) => player.CustomProperties?[Key]?.ToString();

    private void Announce(Photon.Realtime.Player local, string marker, float now)
    {
        if (now < nextAnnouncement || Marker(local) == marker) return;
        nextAnnouncement = now + 3;
        var props = new Properties();
        props[Key] = marker;
        local.SetCustomProperties(props, null, null);
    }

    internal void Send(IReadOnlyList<ProgressEntry> entries, float now)
    {
        if (!Publishing || now < nextSend) return;
        nextSend = now + .1f;
        try
        {
            if (entries.Count == 0 && sentEmpty && now < nextEmpty) return;
            // Recheck membership before sending. Never use Photon broadcast.
            var destinations = new List<int>(watchers.Count);
            foreach (int id in watchers)
            {
                var peer = room.GetPlayer(id, false);
                if (peer != null && protocol.Subscriber(id, peer.IsInactive, Marker(peer))) destinations.Add(id);
            }
            if (destinations.Count == 0) return;
            var options = new RaiseEventOptions { TargetActors = new Il2CppStructArray<int>(destinations.ToArray()) };
            var bytes = new Il2CppStructArray<byte>(protocol.Encode(entries));
            if (client.OpRaiseEvent(EventCode, bytes.Cast<Il2CppSystem.Object>(), options, SendOptions.SendUnreliable))
            {
                sentEmpty = entries.Count == 0;
                nextEmpty = now + .5f;
            }
        }
        catch (Exception ex) { Report(ex); }
    }

    private void Withdraw()
    {
        if (listening == this) listening = null;
        var owned = host ? protocol?.Offer : requested ? protocol?.Request : null;
        protocol = null;
        requested = false;
        if (owned == null || client?.InRoom != true || client.CurrentRoom?.Pointer != room?.Pointer ||
            Marker(client.LocalPlayer) != owned) return;
        var props = new Properties();
        props[Key] = string.Empty;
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
        requested = host = sentEmpty = false;
        nextPoll = nextAnnouncement = nextSend = nextEmpty = 0;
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

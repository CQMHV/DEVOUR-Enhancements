// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using ExitGames.Client.Photon;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Realtime;
using UdpKit.Platform.Photon;
using UnityEngine;
using Properties = ExitGames.Client.Photon.Hashtable;
using Actor = Photon.Realtime.Player;

namespace Devour.Enhancements;

// Each player's own attribute tracks recovery. Publish only the percentage,
// and only to peers that have requested teammate rings in this room.
internal sealed class ProgressInjury : IDisposable
{
    private const string Key = "devour.enhancements.injury";
    private const byte Code = 180;
    private const int Size = 25;
    private static ProgressInjury listener;
    private readonly Dictionary<int, (Guid Session, uint Sequence, float SampledAt, ProgressBlend Blend)> samples = new();
    private readonly List<int> recipients = new();
    private readonly Dictionary<ulong, (float Damage, float Changed, ProgressHandoff Handoff)> observed = new();
    private Room room;
    private Actor local;
    private string prefix, marker;
    private ulong entity;
    private Guid session;
    private uint sequence;
    private float nextSend, retry;
    private bool watching, warned;
    private byte last;

    private static string Marker(Actor actor) => actor?.CustomProperties?[Key]?.ToString();

    private bool Peer(Actor actor, out ulong id, out Guid token, out bool watch)
    {
        id = 0;
        token = default;
        watch = false;
        if (actor == null || actor.IsInactive || actor.ActorNumber == local.ActorNumber) return false;
        string value = Marker(actor);
        if (value == null || value.Length != prefix.Length + 49 ||
            !value.StartsWith(prefix, StringComparison.Ordinal) || value[^1] is not ('0' or '1')) return false;
        watch = value[^1] == '1';
        return ulong.TryParse(value.AsSpan(prefix.Length, 16), System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture, out id) && id != 0 && id != entity &&
            Guid.TryParseExact(value.AsSpan(prefix.Length + 16, 32), "N", out token) && token != Guid.Empty;
    }

    internal void Tick(ulong player, float damage, bool watch, float now)
    {
        try
        {
            var poller = PhotonPoller._instance;
            var client = poller ? poller.LoadBalancerClient : null;
            var current = client?.InRoom == true ? client.CurrentRoom : null;
            var me = client?.LocalPlayer;
            if (player == 0 || current == null || me == null || string.IsNullOrEmpty(current.Name))
            {
                Disconnect();
                return;
            }
            if (room?.Pointer != current.Pointer || local?.ActorNumber != me.ActorNumber || player != entity)
            {
                Dispose();
                room = current;
                local = me;
                entity = player;
                session = Guid.NewGuid();
                prefix = "2-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(room.Name)).AsSpan(0, 8));
            }
            if (marker == null || watching != watch)
            {
                watching = watch;
                if (watch) listener = this;
                else if (listener == this) listener = null;
                samples.Clear();
                observed.Clear();
                marker = $"{prefix}{entity:X16}{session:N}{(watch ? 1 : 0)}";
                retry = 0;
            }
            if (now >= retry && Marker(local) != marker)
            {
                retry = now + 2;
                local.SetCustomProperties(new Properties { [Key] = marker }, null, null);
            }
            byte percent = (byte)new ProgressValue(ProgressKind.Injury, Progress.Injury(damage)).Percent;
            if (now < nextSend || percent == 0 && last == 0) return;
            nextSend = now + .1f;
            recipients.Clear();
            foreach (var actor in room.Players.Values)
                if (Peer(actor, out _, out _, out bool wants) && wants) recipients.Add(actor.ActorNumber);
            if (recipients.Count == 0 || !RoomClock.TryNow(client, out int stamp)) return;
            var data = new byte[Size];
            session.TryWriteBytes(data);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), RoomClock.Next(ref sequence));
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(21), stamp);
            data[20] = percent;
            var options = new RaiseEventOptions { TargetActors = new Il2CppStructArray<int>(recipients.ToArray()) };
            if (client.OpRaiseEvent(Code, new Il2CppStructArray<byte>(data).Cast<Il2CppSystem.Object>(),
                options, SendOptions.SendUnreliable)) last = percent;
        }
        catch (Exception ex) { Report(ex); }
    }

    internal static void OnEvent(PhotonPoller poller, EventData message)
    {
        var link = listener;
        if (link == null || message == null || message.Code != Code || poller != PhotonPoller._instance) return;
        try
        {
            var here = poller.LoadBalancerClient?.CurrentRoom;
            if (here == null || here.Pointer != link.room.Pointer ||
                !link.Peer(here.GetPlayer(message.Sender, false), out _, out var token, out _)) return;
            var raw = message[ParameterCode.Data]?.TryCast<Il2CppStructArray<byte>>();
            if (raw == null || raw.Length != Size || raw[20] > 100) return;
            Span<byte> bytes = stackalloc byte[Size];
            for (int i = 0; i < Size; i++) bytes[i] = raw[i];
            if (new Guid(bytes[..16]) != token || !RoomClock.TryNow(poller.LoadBalancerClient, out int stamp) ||
                !RoomClock.TryAge(BinaryPrimitives.ReadInt32LittleEndian(bytes[21..]), stamp, out float age)) return;
            uint seq = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);
            link.samples.TryGetValue(message.Sender, out var old);
            if (!RoomClock.Newer(seq, old.Session == token ? old.Sequence : 0)) return;
            float now = Time.unscaledTime;
            var blend = old.Session == token && now - old.SampledAt is >= 0 and < RoomClock.MaxAge ? old.Blend : default;
            link.samples[message.Sender] = (token, seq, now - age, blend.Next(
                new(ProgressKind.Injury, Progress.Injury(bytes[20])), now));
        }
        catch (Exception ex) { link.Report(ex); }
    }

    internal ProgressValue Read(ulong player, float poison, float now)
    {
        float damage = Progress.Injury(poison);
        bool known = observed.TryGetValue(player, out var prior);
        float changed = !known ? float.NegativeInfinity : prior.Damage != damage ? now : prior.Changed;
        foreach (var (actor, sample) in samples)
            if (now - sample.SampledAt is >= 0 and < RoomClock.MaxAge && Peer(room.GetPlayer(actor, false), out var id,
                out var token, out _) && id == player && token == sample.Session)
            {
                var active = prior.Handoff.Show(sample.Blend.Display(now), now);
                observed[player] = (damage, float.NegativeInfinity, prior.Handoff);
                return active;
            }
        var estimate = prior.Handoff.Show(now - changed is >= 0 and < RoomClock.MaxAge
            ? new(ProgressKind.Injury, damage, Estimated: true) : default, now);
        observed[player] = (damage, changed, prior.Handoff);
        return estimate;
    }

    private void Report(Exception ex)
    {
        if (!warned) Plugin.LogError(ex);
        warned = true;
    }

    internal void Disconnect()
    {
        if (room != null) Dispose();
    }

    public void Dispose()
    {
        if (listener == this) listener = null;
        samples.Clear();
        observed.Clear();
        try
        {
            if (room != null && PhotonPoller._instance &&
                PhotonPoller._instance.LoadBalancerClient?.CurrentRoom?.Pointer == room.Pointer &&
                marker != null && Marker(local) == marker)
                local.SetCustomProperties(new Properties { [Key] = string.Empty }, null, null);
        }
        catch (Exception ex) { Report(ex); }
        room = null;
        local = null;
        marker = null;
        last = 0;
        nextSend = 0;
    }
}

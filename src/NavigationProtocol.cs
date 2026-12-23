// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using UnityEngine;

namespace Devour.Enhancements;

[Flags]
internal enum PursuitInfo : byte
{
    None = 0, Target = 1, ChasePath = 2, WanderPath = 4, SearchPoint = 8,
    All = Target | ChasePath | WanderPath | SearchPoint
}

internal enum Intent : byte { Wander = 1, Search, Chase }

// Keep the navigation height for stacked floors. The first position is
// supplied separately by the replicated actor on each client.
internal sealed class BossPlan
{
    internal const int Capacity = 32;
    internal readonly Vector3[] Points = new Vector3[Capacity];
    internal ulong Boss, Target;
    internal Intent Kind;
    internal int Count;

    internal static PursuitInfo RouteInfo(Intent kind) => kind switch
    {
        Intent.Chase => PursuitInfo.ChasePath,
        Intent.Search => PursuitInfo.SearchPoint,
        Intent.Wander => PursuitInfo.WanderPath,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    internal static bool Valid(Vector3 point) => Math.Abs(point.x) <= 100000 &&
        Math.Abs(point.y) <= 100000 && Math.Abs(point.z) <= 100000;
}

internal sealed class BossFrame
{
    internal const int Capacity = 3;
    private readonly BossPlan[] plans = Enumerable.Range(0, Capacity).Select(_ => new BossPlan()).ToArray();
    internal int Count { get; private set; }
    internal BossPlan this[int index] => plans[index];
    internal readonly List<(ulong Boss, ulong Player)> Seen = new();
    internal const int MaxSeen = Capacity * 8;
    internal void Clear() { Count = 0; Seen.Clear(); }

    internal BossPlan Find(ulong boss)
    {
        for (int i = 0; i < Count; i++)
            if (plans[i].Boss == boss) return plans[i];
        return null;
    }

    internal BossPlan Add(ulong boss, Intent kind, ulong target)
    {
        var plan = Find(boss);
        if (plan != null && plan.Kind >= kind) return null;
        if (plan == null)
        {
            if (Count == Capacity) return null;
            plan = plans[Count++];
        }
        plan.Boss = boss;
        plan.Kind = kind;
        plan.Target = target;
        plan.Count = 0;
        return plan;
    }
}

internal sealed class NavigationProtocol(int master, Guid session, string scope) : SnapshotSession(master, session, scope, 4, (byte)PursuitInfo.All)
{
    private const uint Magic = 0x34525044; // DPR4
    private const int Header = 25, Entry = 18, PointBytes = 12;
    internal const int MaxBytes = Header + 1 + BossFrame.MaxSeen * 16 + BossFrame.Capacity * (Entry + PointBytes * BossPlan.Capacity) + sizeof(int);
    internal BossFrame Current { get; private set; } = new();
    private BossFrame incoming = new();
    private uint sent, received;
    internal byte[] Encode(BossFrame frame, PursuitInfo wanted, int stamp)
    {
        Span<byte> bytes = stackalloc byte[MaxBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, Magic);
        Session.TryWriteBytes(bytes[4..20]);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[20..], RoomClock.Next(ref sent));
        bytes[24] = 0;
        int pos = Header;
        for (int i = 0; i < frame.Count; i++)
        {
            var plan = frame[i];
            int count = (wanted & BossPlan.RouteInfo(plan.Kind)) != 0 ? plan.Count : 0;
            if (count == 0 && !(plan.Kind == Intent.Chase && (wanted & PursuitInfo.Target) != 0)) continue;

            bytes[24]++;
            BinaryPrimitives.WriteUInt64LittleEndian(bytes[pos..], plan.Boss);
            BinaryPrimitives.WriteUInt64LittleEndian(bytes[(pos + 8)..], plan.Target);
            bytes[pos + 16] = (byte)plan.Kind;
            bytes[pos + 17] = (byte)count;
            pos += Entry;
            for (int j = 0; j < count; j++, pos += PointBytes)
            {
                BinaryPrimitives.WriteSingleLittleEndian(bytes[pos..], plan.Points[j].x);
                BinaryPrimitives.WriteSingleLittleEndian(bytes[(pos + 4)..], plan.Points[j].y);
                BinaryPrimitives.WriteSingleLittleEndian(bytes[(pos + 8)..], plan.Points[j].z);
            }
        }
        int sightings = (wanted & PursuitInfo.Target) != 0 ? frame.Seen.Count : 0;
        bytes[pos++] = checked((byte)sightings);
        for (int i = 0; i < sightings; i++, pos += 16)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes[pos..], frame.Seen[i].Boss);
            BinaryPrimitives.WriteUInt64LittleEndian(bytes[(pos + 8)..], frame.Seen[i].Player);
        }
        BinaryPrimitives.WriteInt32LittleEndian(bytes[pos..], stamp);
        return bytes[..(pos + sizeof(int))].ToArray();
    }

    protected override bool Decode(ReadOnlySpan<byte> bytes, float now)
    {
        if (bytes.Length is < Header or > MaxBytes - sizeof(int) ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Magic || new Guid(bytes[4..20]) != Session ||
            bytes[24] > BossFrame.Capacity) return false;
        uint sequence = BinaryPrimitives.ReadUInt32LittleEndian(bytes[20..]);
        if (!RoomClock.Newer(sequence, received)) return false;
        incoming.Clear();
        int pos = Header;
        for (int i = 0; i < bytes[24]; i++)
        {
            if (pos + Entry > bytes.Length) return false;
            ulong boss = BinaryPrimitives.ReadUInt64LittleEndian(bytes[pos..]);
            ulong target = BinaryPrimitives.ReadUInt64LittleEndian(bytes[(pos + 8)..]);
            var kind = (Intent)bytes[pos + 16];
            int count = bytes[pos + 17];
            pos += Entry;
            if (boss == 0 || boss == target || incoming.Find(boss) != null ||
                kind is < Intent.Wander or > Intent.Chase || (kind == Intent.Chase) != (target != 0) ||
                kind == Intent.Search && count != 1 || kind == Intent.Wander && count == 0 ||
                count > BossPlan.Capacity || pos + count * PointBytes > bytes.Length) return false;

            var plan = incoming.Add(boss, kind, target);
            for (int j = 0; j < count; j++, pos += PointBytes)
            {
                float x = BinaryPrimitives.ReadSingleLittleEndian(bytes[pos..]);
                float y = BinaryPrimitives.ReadSingleLittleEndian(bytes[(pos + 4)..]);
                float z = BinaryPrimitives.ReadSingleLittleEndian(bytes[(pos + 8)..]);
                var point = new Vector3(x, y, z);
                if (!BossPlan.Valid(point)) return false;
                plan.Points[plan.Count++] = point;
            }
        }
        if (pos >= bytes.Length) return false;
        int sightings = bytes[pos++];
        if (sightings > BossFrame.MaxSeen || pos + sightings * 16 != bytes.Length) return false;
        for (int i = 0; i < sightings; i++, pos += 16)
        {
            ulong boss = BinaryPrimitives.ReadUInt64LittleEndian(bytes[pos..]);
            ulong player = BinaryPrimitives.ReadUInt64LittleEndian(bytes[(pos + 8)..]);
            if (boss == 0 || player == 0 || boss == player || incoming.Seen.Contains((boss, player))) return false;
            incoming.Seen.Add((boss, player));
        }
        (Current, incoming) = (incoming, Current);
        received = sequence;
        return true;
    }
}

internal sealed class NavigationChannel() : SnapshotChannel<NavigationProtocol>("devour.enhancements.pursuit",
    179, NavigationProtocol.MaxBytes, static (actor, session, scope) => new(actor, session, scope))
{
    internal void Send(BossFrame frame, PursuitInfo permitted, float now)
    {
        if (!Publishing) return;
        var active = frame.Seen.Count > 0 ? PursuitInfo.Target : PursuitInfo.None;
        for (int i = 0; i < frame.Count; i++)
        {
            var plan = frame[i];
            if (plan.Kind == Intent.Chase) active |= PursuitInfo.Target;
            if (plan.Count > 0) active |= BossPlan.RouteInfo(plan.Kind);
        }
        Send((frame, permitted), (byte)(active & permitted), now,
            static (protocol, data, mask, stamp) => protocol.Encode(data.frame, (PursuitInfo)mask & data.permitted, stamp));
    }
}

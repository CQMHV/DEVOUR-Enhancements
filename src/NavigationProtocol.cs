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
    internal const int MaxSeen = Capacity * 4;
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

internal sealed class NavigationProtocol(int master, Guid session, string scope) : SnapshotSession(master, session, scope, 3)
{
    private const uint Magic = 0x33525044; // DPR3
    private const int Header = 25, Entry = 18, PointBytes = 12;
    internal const int MaxBytes = Header + 1 + BossFrame.MaxSeen * 16 + BossFrame.Capacity * (Entry + PointBytes * BossPlan.Capacity);
    internal BossFrame Current { get; private set; } = new();
    private BossFrame incoming = new();
    private uint sent, received;
    private float updated;
    private bool hasFrame;

    internal override bool Fresh(float now) => hasFrame && now >= updated && now - updated <= .5f;
    internal override string Watch(byte mask) => Request + (char)('A' + mask);
    internal override byte Interest(string marker)
    {
        if (marker == null || marker.Length != Request.Length + 1 ||
            !marker.StartsWith(Request, StringComparison.Ordinal)) return 0;
        int mask = marker[^1] - 'A';
        return mask is > 0 and <= (int)PursuitInfo.All ? (byte)mask : (byte)0;
    }

    internal byte[] Encode(BossFrame frame, PursuitInfo wanted)
    {
        Span<byte> bytes = stackalloc byte[MaxBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, Magic);
        Session.TryWriteBytes(bytes[4..20]);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[20..], unchecked(++sent));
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
        return bytes[..pos].ToArray();
    }

    internal override bool Receive(int sender, ReadOnlySpan<byte> bytes, float now)
    {
        if (sender != Master || bytes.Length is < Header or > MaxBytes ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Magic || new Guid(bytes[4..20]) != Session ||
            bytes[24] > BossFrame.Capacity) return false;
        uint sequence = BinaryPrimitives.ReadUInt32LittleEndian(bytes[20..]);
        if (hasFrame && unchecked((int)(sequence - received)) <= 0) return false;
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
        updated = now;
        hasFrame = true;
        return true;
    }
}

internal sealed class NavigationChannel() : SnapshotChannel<NavigationProtocol>("devour.enhancements.pursuit",
    179, NavigationProtocol.MaxBytes, static (actor, session, scope) => new(actor, session, scope))
{
    internal void Send(BossFrame frame, PursuitInfo permitted, float now) =>
        Send((frame, permitted), frame.Count == 0 && frame.Seen.Count == 0 || permitted == 0, now,
            static (protocol, data, mask) => protocol.Encode(data.frame, (PursuitInfo)mask & data.permitted));
}

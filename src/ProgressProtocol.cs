// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;

namespace Devour.Enhancements;

// Arrival time belongs to the packet, not the first HUD frame that reads it.
// Keep the confirmed sample separate from the displayed value for estimates.
internal readonly record struct ProgressBlend(ProgressValue Value, float At, float From, float Duration)
{
    internal ProgressValue Display(float now)
    {
        if (Duration <= 0 || now >= At + Duration) return Value;
        float amount = From + (Value.Fraction - From) * Math.Clamp((now - At) / Duration, 0, 1);
        return Value with { Fraction = amount };
    }

    internal ProgressBlend Next(ProgressValue next, float now)
    {
        float gap = now - At;
        bool continuous = gap is > 0 and < RoomClock.MaxAge && Value.Kind == next.Kind &&
            Value.Fraction is > 0 and < 1 && next.Fraction is > 0 and < 1 &&
            next.Staggers == Value.Staggers && next.Required == Value.Required &&
            (next.Fraction >= Value.Fraction || next.Kind is ProgressKind.Injury or ProgressKind.Break);
        return continuous ? new(next, now, Display(now).Fraction, Math.Min(.13f, gap)) :
            new(next, now, next.Fraction, 0);
    }
}

// A live estimate can differ from a returning source. Ease that correction
// once, without ever feeding the displayed value back into the actual timer.
internal struct ProgressHandoff
{
    private ProgressValue prior;
    private float at, from, switched, shown;

    internal ProgressValue Show(ProgressValue value, float now)
    {
        if (now - at is < 0 or >= RoomClock.MaxAge || prior.Kind != value.Kind || prior.Required != value.Required ||
            prior.Staggers != value.Staggers || value.Fraction is <= 0 or >= 1 || prior.Fraction <= 0)
            from = 0;
        else if (prior.Estimated != value.Estimated)
        {
            switched = now;
            // A second source change can interrupt the first transition.
            // Begin at the rendered position, without changing either timer.
            from = shown;
        }
        else if (!value.Estimated && value.Fraction < prior.Fraction &&
            value.Kind is ProgressKind.Burn or ProgressKind.Calm or ProgressKind.Restraint)
            from = 0;
        at = now;
        prior = value;
        shown = value.Fraction;
        if (from == 0) return value;
        float weight = 1 - (now - switched) / .1f;
        if (weight <= 0) { from = 0; return value; }
        shown += (from - shown) * weight;
        return value with { Fraction = shown };
    }
}

[Flags]
internal enum ProgressInterest : byte
{
    None = 0, Boss = 1, Minion = 2, Restraint = 4, Obstacle = 8,
    All = Boss | Minion | Restraint | Obstacle
}

internal readonly record struct ProgressEntry(ulong Entity, ProgressValue Value, ulong Source = 0)
{
    internal ProgressInterest Category => Value.Kind switch
    {
        ProgressKind.Calm or ProgressKind.CalmStopped or ProgressKind.CalmDisabled or
            ProgressKind.StaggerImmune => ProgressInterest.Boss,
        ProgressKind.Burn or ProgressKind.BurnStopped => ProgressInterest.Minion,
        ProgressKind.Restraint => ProgressInterest.Restraint,
        ProgressKind.Break => ProgressInterest.Obstacle,
        _ => ProgressInterest.None
    };
    internal bool ValidSource => Value.Kind == ProgressKind.Restraint ? Source != 0 && Source != Entity : Source == 0;
}

// One self-contained, replaceable snapshot. The sender never publishes an
// estimate, player attributes, positions, names, or a game's own ability data.
internal sealed class ProgressProtocol(int master, Guid session, string scope) : SnapshotSession(master, session, scope, 4, (byte)ProgressInterest.All)
{
    private const int Header = 25, Entry = 21;
    internal const int MaxTargets = 32;
    internal const int MaxBytes = Header + Entry * MaxTargets + sizeof(int);
    private const uint Magic = 0x04504744;
    private readonly List<ProgressEntry> pending = new();
    private readonly HashSet<ulong> ids = new();
    private Dictionary<ulong, ProgressBlend> visible = new(), staging = new();
    internal ProgressValue Display(ulong entity, float now) =>
        Fresh(now) && visible.TryGetValue(entity, out var blend) ? blend.Display(now) : default;

    internal ProgressValue Confirmed(ulong entity) => visible.GetValueOrDefault(entity).Value;

    private uint sequence;

    internal uint Sequence => sequence;
    internal List<ProgressEntry> Current { get; } = new();

    internal byte[] Encode(IReadOnlyList<ProgressEntry> values, int stamp, ProgressInterest wanted)
    {
        if (values.Count > MaxTargets) throw new ArgumentOutOfRangeException(nameof(values));
        Span<byte> span = stackalloc byte[MaxBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        Session.TryWriteBytes(span[4..20]);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], RoomClock.Next(ref sequence));
        int count = 0;
        ids.Clear();
        for (int i = 0; i < values.Count; i++)
        {
            var (entity, value, source) = values[i];
            if (entity == 0 || !ids.Add(entity) || !values[i].ValidSource || !Valid(value)) throw new ArgumentException("Invalid progress entry");
            if ((values[i].Category & wanted) == 0) continue;
            var dest = span[(Header + count++ * Entry)..];
            BinaryPrimitives.WriteUInt64LittleEndian(dest, entity);
            dest[8] = (byte)value.Kind;
            int amount = (int)MathF.Round(value.Fraction * ushort.MaxValue);
            BinaryPrimitives.WriteUInt16LittleEndian(dest[9..], (ushort)Math.Clamp(amount, value.Fraction == 0 ? 0 : 1, ushort.MaxValue));
            dest[11] = (byte)value.Staggers;
            dest[12] = (byte)value.Required;
            BinaryPrimitives.WriteUInt64LittleEndian(dest[13..], source);
        }
        span[24] = (byte)count;
        int pos = Header + count * Entry;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], stamp);
        return span[..(pos + sizeof(int))].ToArray();
    }

    private static bool Valid(ProgressValue value)
    {
        if (value.Stopped) return value == new ProgressValue(value.Kind, 0);
        if (value.Estimated || !(value.Fraction > 0 && value.Fraction <= 1)) return false;
        if (value.Kind == ProgressKind.CalmDisabled)
            return value.Fraction == 1 && value.Required == 0 && value.Staggers == 0;
        if (value.Kind == ProgressKind.StaggerImmune)
            return value.Fraction == 1 && value.Required is > 0 and <= byte.MaxValue &&
                value.Staggers >= 0 && value.Staggers < value.Required;
        if (value.Kind == ProgressKind.Calm)
            return value.Required is > 0 and <= byte.MaxValue && value.Staggers >= 0 && value.Staggers < value.Required &&
                value.Fraction * value.Required >= value.Staggers - .005f &&
                value.Fraction * value.Required <= value.Staggers + 1.005f;
        return value.Kind is ProgressKind.Restraint or ProgressKind.Burn or ProgressKind.Break && value.Staggers == 0 && value.Required == 0;
    }

    private bool SameSource(ulong victim, ulong source)
    {
        foreach (var item in Current)
            if (item.Entity == victim) return item.Source == source;
        return false;
    }

    protected override bool Decode(ReadOnlySpan<byte> bytes, float now)
    {
        if (bytes.Length < Header || bytes.Length > MaxBytes - sizeof(int) ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Magic || new Guid(bytes[4..20]) != Session) return false;
        uint next = BinaryPrimitives.ReadUInt32LittleEndian(bytes[20..]);
        int count = bytes[24];
        if (!RoomClock.Newer(next, sequence) || bytes.Length != Header + count * Entry) return false;
        pending.Clear();
        ids.Clear();
        for (int i = 0; i < count; i++)
        {
            var src = bytes[(Header + i * Entry)..];
            ulong entity = BinaryPrimitives.ReadUInt64LittleEndian(src);
            var value = new ProgressValue((ProgressKind)src[8],
                BinaryPrimitives.ReadUInt16LittleEndian(src[9..]) / (float)ushort.MaxValue, src[11], src[12]);
            var entry = new ProgressEntry(entity, value, BinaryPrimitives.ReadUInt64LittleEndian(src[13..]));
            if (entity == 0 || !ids.Add(entity) || !entry.ValidSource || !Valid(value)) return false;
            pending.Add(entry);
        }
        staging.Clear();
        foreach (var entry in pending)
        {
            var previous = Fresh(now) ? visible.GetValueOrDefault(entry.Entity) : default;
            if (entry.Source != 0 && !SameSource(entry.Entity, entry.Source)) previous = default;
            staging.Add(entry.Entity, previous.Next(entry.Value, now));
        }
        (visible, staging) = (staging, visible);
        sequence = next;
        Current.Clear();
        Current.AddRange(pending);
        return true;
    }
}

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

internal readonly record struct ProgressEntry(ulong Entity, ProgressValue Value);

// One self-contained, replaceable snapshot. The sender never publishes an
// estimate, player attributes, positions, names, or a game's own ability data.
internal sealed class ProgressProtocol(int master, Guid session, string scope) : SnapshotSession(master, session, scope, 3)
{
    private const int Header = 25, Entry = 13;
    internal const int MaxTargets = 32;
    internal const int MaxBytes = Header + Entry * MaxTargets;
    private const uint Magic = 0x03504744;
    private readonly List<ProgressEntry> pending = new();
    private readonly HashSet<ulong> ids = new();
    private Dictionary<ulong, ProgressBlend> visible = new(), staging = new();
    internal ProgressValue Display(ulong entity, float now) =>
        Fresh(now) && visible.TryGetValue(entity, out var blend) ? blend.Display(now) : default;

    private uint sequence;
    private float lastSeen = float.NegativeInfinity;

    internal uint Sequence => sequence;
    internal List<ProgressEntry> Current { get; } = new();
    internal override bool Fresh(float now) => now >= lastSeen && now - lastSeen < (Current.Count == 0 ? 1.4f : .5f);

    internal byte[] Encode(IReadOnlyList<ProgressEntry> values)
    {
        if (values.Count > MaxTargets) throw new ArgumentOutOfRangeException(nameof(values));
        byte[] bytes = new byte[Header + values.Count * Entry];
        var span = bytes.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        Session.TryWriteBytes(span[4..20]);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], ++sequence);
        span[24] = (byte)values.Count;
        ids.Clear();
        for (int i = 0; i < values.Count; i++)
        {
            var (entity, value) = values[i];
            if (entity == 0 || !ids.Add(entity) || !Valid(value)) throw new ArgumentException("Invalid progress entry");
            var dest = span[(Header + i * Entry)..];
            BinaryPrimitives.WriteUInt64LittleEndian(dest, entity);
            dest[8] = (byte)value.Kind;
            int amount = (int)MathF.Round(value.Fraction * ushort.MaxValue);
            BinaryPrimitives.WriteUInt16LittleEndian(dest[9..], (ushort)Math.Clamp(amount, 1, ushort.MaxValue));
            dest[11] = (byte)value.Staggers;
            dest[12] = (byte)value.Required;
        }
        return bytes;
    }

    private static bool Valid(ProgressValue value)
    {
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

    internal override bool Receive(int sender, ReadOnlySpan<byte> bytes, float now)
    {
        if (sender != Master || bytes.Length < Header || bytes.Length > MaxBytes ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Magic || new Guid(bytes[4..20]) != Session) return false;
        uint next = BinaryPrimitives.ReadUInt32LittleEndian(bytes[20..]);
        int count = bytes[24];
        if (next <= sequence || bytes.Length != Header + count * Entry) return false;
        pending.Clear();
        ids.Clear();
        for (int i = 0; i < count; i++)
        {
            var src = bytes[(Header + i * Entry)..];
            ulong entity = BinaryPrimitives.ReadUInt64LittleEndian(src);
            var value = new ProgressValue((ProgressKind)src[8],
                BinaryPrimitives.ReadUInt16LittleEndian(src[9..]) / (float)ushort.MaxValue, src[11], src[12]);
            if (entity == 0 || !ids.Add(entity) || !Valid(value)) return false;
            pending.Add(new ProgressEntry(entity, value));
        }
        staging.Clear();
        foreach (var entry in pending)
            staging.Add(entry.Entity, visible.GetValueOrDefault(entry.Entity).Next(entry.Value, now));
        (visible, staging) = (staging, visible);
        sequence = next;
        lastSeen = now;
        Current.Clear();
        Current.AddRange(pending);
        return true;
    }
}

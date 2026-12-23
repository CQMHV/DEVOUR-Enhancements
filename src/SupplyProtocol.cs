// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Text;

namespace Devour.Enhancements;

[Flags]
internal enum ProtectionFlags : ulong
{
    Instant = 1,
    Gradual = 2,
    Slow = 4,
    Keep = 8,
    All = Instant | Gradual | Slow | Keep
}

// Only evidence of the owner's existing Bolt hand, never an instruction
// to spawn an object or write another player's state.
internal enum HandObservation : byte { Unknown, Empty, MatchesSnapshot }

internal readonly record struct SupplyRequest(byte Action, ulong Player, ulong Item, SupplyLimits Limits,
    uint Revision, uint Sequence, int SentAt, HandObservation Hand, bool DropOnSwitch = false)
{
    internal const byte Pickup = 1, Sync = 2, Select = 3, Protection = 4, Applied = 5;
    internal const int Size = 36;
    internal const int WindowMs = 5000;
    internal const float Window = WindowMs * .001f;
    private const uint Magic = 0x06505553; // SUP6

    internal byte[] Encode()
    {
        var data = new byte[Size];
        BinaryPrimitives.WriteUInt32LittleEndian(data, Magic);
        data[4] = Action;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(5), Player);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(13), Item);
        data[21] = checked((byte)Limits.Stack);
        data[22] = checked((byte)Limits.Slots);
        data[23] = (byte)(((byte)Hand << 1) | (DropOnSwitch ? 1 : 0));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24), Revision);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(28), Sequence);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(32), SentAt);
        return data;
    }

    internal static bool TryRead(ReadOnlySpan<byte> data, out SupplyRequest request)
    {
        request = default;
        if (data.Length != Size || BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic || (data[23] >> 1) > (int)HandObservation.MatchesSnapshot) return false;
        var limits = new SupplyLimits(data[21], data[22]);
        ulong player = BinaryPrimitives.ReadUInt64LittleEndian(data[5..]);
        ulong item = BinaryPrimitives.ReadUInt64LittleEndian(data[13..]);
        uint revision = BinaryPrimitives.ReadUInt32LittleEndian(data[24..]);
        uint sequence = BinaryPrimitives.ReadUInt32LittleEndian(data[28..]);
        int sentAt = BinaryPrimitives.ReadInt32LittleEndian(data[32..]);
        byte action = data[4];
        if (!limits.Valid || sequence == 0 || player == 0 || action is < Pickup or > Applied ||
            action == Protection && (item & ~(ulong)ProtectionFlags.All) != 0 ||
            action == Pickup && item == 0 || action == Sync && item != 0 ||
            action == Select && item >= (ulong)limits.Slots) return false;
        request = new(action, player, item, limits, revision, sequence, sentAt,
            (HandObservation)(data[23] >> 1), (data[23] & 1) != 0);
        return true;
    }
}

// Only the host can send contents. A guest requests a slot in a particular
// revision, never an item name, a prefab, or a quantity to spawn.
internal static class SupplySnapshot
{
    private const uint Magic = 0x05474142; // BAG5
    internal const int Header = 24;
    private const int Row = 6, MaxName = 96;
    internal const int MaxSize = Header + MaxName + Supplies.MaxSlots * (Row + MaxName);
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static byte[] Encode(ulong player, SupplyInventory pack, uint settled, SupplyLimits requested)
    {
        int handSize = Utf8.GetByteCount(pack.Hand ?? "");
        if (handSize > MaxName) throw new InvalidDataException("Carry metadata exceeds the hand limit.");
        int length = Header + handSize;
        for (int i = 0; i < Supplies.MaxSlots; i++)
        {
            if (pack[i].Count == 0) continue;
            int bytes = Utf8.GetByteCount(pack[i].Name);
            if (bytes > MaxName) throw new InvalidDataException("Carry metadata exceeds the slot limit.");
            length += Row + bytes;
        }
        var data = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, Magic);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(4), player);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), pack.Revision);
        data[16] = (byte)(pack.Cursor + 1);
        data[17] = (byte)handSize;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(18), settled);
        // A settings-only change can leave both the revision and the hand
        // unchanged. Echo the request before applying the host's limits.
        data[22] = checked((byte)requested.Stack);
        data[23] = checked((byte)requested.Slots);
        int pos = Header + Utf8.GetBytes(pack.Hand ?? "", data.AsSpan(Header));
        for (int i = 0; i < Supplies.MaxSlots; i++)
        {
            var item = pack[i];
            if (item.Count == 0) continue;
            data[pos] = (byte)i;
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 1), item.Count);
            int bytes = Utf8.GetBytes(item.Name, data.AsSpan(pos + Row));
            data[pos + 5] = (byte)bytes;
            pos += Row + bytes;
        }
        return data;
    }

    internal static bool TryRead(ReadOnlySpan<byte> data, ulong player, uint last,
        out SupplyInventory inventory, out (uint Settled, SupplyLimits Limits) receipt)
    {
        inventory = null;
        receipt = default;
        if (player == 0 || data.Length is < Header or > MaxSize || BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic ||
            BinaryPrimitives.ReadUInt64LittleEndian(data[4..]) != player || data[16] > Supplies.MaxSlots) return false;
        var limits = new SupplyLimits(data[22], data[23]);
        if (!limits.Valid) return false;
        var revision = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        if (unchecked((int)(revision - last)) < 0) return false;
        if (data[17] > MaxName || Header + data[17] > data.Length) return false;
        string hand = null;
        if (data[17] > 0)
        {
            try { hand = Utf8.GetString(data.Slice(Header, data[17])); }
            catch (DecoderFallbackException) { return false; }
            if (hand.Any(char.IsControl) || SupplyItem.Identify(hand) == SupplyKind.None) return false;
        }
        var result = new SupplyInventory();
        int pos = Header + data[17];
        while (pos < data.Length)
        {
            if (pos + Row > data.Length) return false;
            int slot = data[pos], size = data[pos + 5];
            if (slot >= Supplies.MaxSlots || size is 0 or > MaxName || pos + Row + size > data.Length) return false;
            int count = BinaryPrimitives.ReadInt32LittleEndian(data[(pos + 1)..]);
            string name;
            try { name = Utf8.GetString(data.Slice(pos + Row, size)); }
            catch (DecoderFallbackException) { return false; }
            if (name.Any(char.IsControl) || !result.Load(slot, new SupplyItem(name, count))) return false;
            pos += Row + size;
        }
        result.Finish(hand, data[16] - 1, revision);
        inventory = result;
        receipt = (BinaryPrimitives.ReadUInt32LittleEndian(data[18..]), limits);
        return true;
    }
}

internal enum RescueAction : byte { Begin = 1, Cancel, Finish, Started, Cancelled, Completed, Rejected }

internal readonly record struct RescueFrame(RescueAction Action, ulong Player, ulong Kit, uint Attempt, int BeganAt)
{
    internal const int Size = 29;
    private const uint Magic = 0x02565352;

    internal byte[] Encode()
    {
        var data = new byte[Size];
        BinaryPrimitives.WriteUInt32LittleEndian(data, Magic);
        data[4] = (byte)Action;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(5), Player);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(13), Kit);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(21), Attempt);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(25), BeganAt);
        return data;
    }

    internal static bool TryRead(ReadOnlySpan<byte> data, out RescueFrame frame)
    {
        frame = default;
        if (data.Length != Size || BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic) return false;
        frame = new((RescueAction)data[4], BinaryPrimitives.ReadUInt64LittleEndian(data[5..]),
            BinaryPrimitives.ReadUInt64LittleEndian(data[13..]), BinaryPrimitives.ReadUInt32LittleEndian(data[21..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[25..]));
        return frame.Action is >= RescueAction.Begin and <= RescueAction.Rejected &&
            frame.Player != 0 && frame.Kit != 0 && frame.Attempt != 0;
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Text;

namespace Devour.Enhancements;

internal readonly record struct SupplyRequest(byte Action, ulong Player, ulong Item, SupplyLimits Limits,
    bool Rescue, uint Revision)
{
    internal const byte Pickup = 1, Hold = 2, Sync = 3, Select = 4;
    internal const int Size = 28;
    private const uint Magic = 0x02505553; // SUP2

    internal byte[] Encode()
    {
        var data = new byte[Size];
        BinaryPrimitives.WriteUInt32LittleEndian(data, Magic);
        data[4] = Action;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(5), Player);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(13), Item);
        data[21] = checked((byte)Limits.Stack);
        data[22] = checked((byte)Limits.Slots);
        data[23] = (byte)(Rescue ? 1 : 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24), Revision);
        return data;
    }

    internal static bool TryRead(ReadOnlySpan<byte> data, out SupplyRequest request)
    {
        request = default;
        if (data.Length != Size || BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic || data[23] > 1) return false;
        var limits = new SupplyLimits(data[21], data[22]);
        ulong player = BinaryPrimitives.ReadUInt64LittleEndian(data[5..]);
        ulong item = BinaryPrimitives.ReadUInt64LittleEndian(data[13..]);
        uint revision = BinaryPrimitives.ReadUInt32LittleEndian(data[24..]);
        byte action = data[4];
        if (!limits.Valid || player == 0 || action is < Pickup or > Select ||
            action == Pickup && item == 0 || action == Sync && item != 0 ||
            action == Select && (item >= (ulong)limits.Slots || limits.Slots < 2)) return false;
        request = new(action, player, item, limits, data[23] == 1, revision);
        return true;
    }
}

// Only the host can send contents. A guest requests a slot in a particular
// revision, never an item name, a prefab, or a quantity to spawn.
internal static class SupplySnapshot
{
    private const uint Magic = 0x02474142; // BAG2
    private const int Header = 17, Row = 6, MaxName = 96;
    internal const int MaxSize = Header + Supplies.MaxSlots * (Row + MaxName);
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static byte[] Encode(ulong player, SupplyInventory pack)
    {
        int length = Header;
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
        data[16] = (byte)(pack.Active + 1);
        int pos = Header;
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

    internal static bool TryRead(ReadOnlySpan<byte> data, ulong player, uint last, out SupplyInventory inventory)
    {
        inventory = null;
        if (player == 0 || data.Length is < Header or > MaxSize || BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic ||
            BinaryPrimitives.ReadUInt64LittleEndian(data[4..]) != player || data[16] > Supplies.MaxSlots) return false;
        var revision = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        if (unchecked((int)(revision - last)) < 0) return false;
        int selected = data[16] - 1;
        var result = new SupplyInventory();
        int pos = Header;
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
        if (selected >= 0 && result[selected].Count == 0) return false;
        result.Finish(selected, revision);
        inventory = result;
        return true;
    }
}

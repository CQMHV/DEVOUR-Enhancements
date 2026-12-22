// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal static class Supplies
{
    internal const int Unlimited = 21;
    internal const int MaxSlots = 10;
    internal const float Duration = 4f;
    internal static bool CanStack(string prefab, string held, int extra, int limit) =>
        prefab is "SurvivalFirstAid" or "SurvivalGasoline" or "SurvivalBleach" or "SurvivalBattery"
            or "SurvivalHay" or "SurvivalRottenFood" or "SurvivalCake" or "SurvivalFuse" or "SurvivalBone"
        && held == prefab && extra >= 0 && (limit == Unlimited || extra + 1 < limit);

    internal static float Battery(float current, float next, float rate, bool firing) =>
        firing && next < current && rate != 1 ? current - (current - next) * rate : next;

    internal static bool ReturnExtra(int extra, int max, string held, string stored, bool ready) =>
        extra > 0 && (!ready || max != Unlimited && extra >= max ||
            !string.IsNullOrEmpty(held) && held != stored);

    internal sealed class Hold
    {
        private ulong target;
        private float start, last;
        public float Progress { get; private set; }
        internal bool Advance(ulong id, float now)
        {
            if (id == 0 || id != target || now < last || now - last > .6f)
            {
                target = id;
                start = now;
            }
            last = now;
            Progress = Math.Clamp((now - start) / Duration, 0, 1);
            if (Progress < 1 || id == 0) return false;
            target = 0;
            return true;
        }
    }
}

internal readonly record struct SupplyFrame(byte Action, ulong Player, ulong Item, int Limit, bool Rescue)
{
    internal const byte Pickup = 1, Hold = 2, Count = 3, Size = 23;

    internal byte[] Encode()
    {
        var data = new byte[Size];
        BitConverter.TryWriteBytes(data.AsSpan(), 0x01505553);
        data[4] = Action;
        BitConverter.TryWriteBytes(data.AsSpan(5), Player);
        BitConverter.TryWriteBytes(data.AsSpan(13), Item);
        data[21] = checked((byte)Limit);
        data[22] = (byte)(Rescue ? 1 : 0);
        return data;
    }

    internal static bool TryRead(ReadOnlySpan<byte> data, out SupplyFrame frame)
    {
        frame = default;
        if (data.Length != Size || BitConverter.ToInt32(data) != 0x01505553 ||
            data[4] is < Pickup or > Count || data[21] is < 1 or > Supplies.Unlimited || data[22] > 1) return false;
        ulong player = BitConverter.ToUInt64(data[5..]), item = BitConverter.ToUInt64(data[13..]);
        if (player == 0 || data[4] == Pickup && item == 0 || data[4] == Count && item >= int.MaxValue) return false;
        frame = new(data[4], player, item, data[21], data[22] != 0);
        return true;
    }
}

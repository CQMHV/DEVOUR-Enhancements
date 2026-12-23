// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal enum SupplyKind : byte
{
    None, FirstAid, Gasoline, Bleach, Battery, Hay, RottenFood, Cake, Fuse, Bone,
    Matchbox, Spade, Coin, MusicBox,
    Goat, Rat, Egg, Book, Pig, Head, DollHead
}

internal readonly record struct SupplyLimits(int Stack, int Slots)
{
    internal bool Enabled => Slots > 0;
    internal bool Valid => Stack is >= 1 and <= Supplies.Unlimited && Slots is >= 0 and <= Supplies.MaxSlots;
    internal int Capacity(SupplyKind kind) => SupplyItem.Stackable(kind)
        ? Stack == Supplies.Unlimited ? int.MaxValue : Stack : 1;
}

internal readonly record struct SupplyItem(string Name, int Count)
{
    internal SupplyKind Kind => Identify(Name);
    internal static bool Stackable(SupplyKind kind) => kind is >= SupplyKind.FirstAid and <= SupplyKind.Bone;

    // The full CarryObjectName, including all of the game's metadata, stays
    // with the item. Only capacity and icon selection use the category.
    internal static SupplyKind Identify(string name) => name switch
    {
        "SurvivalFirstAid" => SupplyKind.FirstAid,
        "SurvivalGasoline" => SupplyKind.Gasoline,
        "SurvivalBleach" => SupplyKind.Bleach,
        "SurvivalBattery" => SupplyKind.Battery,
        "SurvivalHay" => SupplyKind.Hay,
        "SurvivalRottenFood" => SupplyKind.RottenFood,
        "SurvivalCake" => SupplyKind.Cake,
        "SurvivalFuse" => SupplyKind.Fuse,
        "SurvivalBone" => SupplyKind.Bone,
        "SurvivalSpade" => SupplyKind.Spade,
        "SurvivalCoin" => SupplyKind.Coin,
        "SurvivalGoat" => SupplyKind.Goat,
        "SurvivalRat" => SupplyKind.Rat,
        "SurvivalPig" => SupplyKind.Pig,
        "SurvivalDollHead" => SupplyKind.DollHead,
        null or "" => SupplyKind.None,
        _ when name.StartsWith("Egg-", StringComparison.Ordinal) => SupplyKind.Egg,
        _ when name.StartsWith("RitualBook-", StringComparison.Ordinal) => SupplyKind.Book,
        _ when name.StartsWith("Head-", StringComparison.Ordinal) => SupplyKind.Head,
        _ when name.StartsWith("Matchbox-", StringComparison.Ordinal) => SupplyKind.Matchbox,
        _ when name.StartsWith("MusicBox-", StringComparison.Ordinal) => SupplyKind.MusicBox,
        _ => SupplyKind.None
    };
}

// The game owns the single hand. Only stored copies belong to the backpack.
internal sealed class SupplyInventory
{
    private readonly SupplyItem[] items = new SupplyItem[Supplies.MaxSlots];
    internal uint Revision { get; private set; } = 1;
    internal SupplyItem this[int index] => items[index];
    internal string Hand { get; private set; }
    internal int Cursor { get; private set; } = -1;
    internal int Used { get; private set; }
    internal bool MatchesHand(string name) => Hand == (string.IsNullOrEmpty(name) ? null : name);

    internal void Observe(string name)
    {
        if (SupplyItem.Identify(name) == SupplyKind.None) name = null;
        if (Hand == name) return;
        Hand = name;
        Revision++;
    }

    // Plan the whole exchange before changing the Bolt hand. A single item
    // frees its own slot. A split stack still needs room for the old hand.
    internal int Destination(SupplyLimits limits, int take = -1)
    {
        if (!limits.Enabled || Used > limits.Slots) return -1;
        if (Hand == null) return take >= 0 ? take : 0;
        int free = take >= 0 && items[take].Count == 1 ? take : -1;
        var kind = SupplyItem.Identify(Hand);
        for (int i = 0; i < limits.Slots; i++)
        {
            var item = items[i];
            if (item.Count == 0 && free < 0) free = i;
            if (item.Name == Hand && SupplyItem.Stackable(kind) &&
                item.Count < limits.Capacity(kind)) return i;
        }
        return free;
    }

    internal bool CanStack(string name, SupplyLimits limits) =>
        SupplyItem.Stackable(SupplyItem.Identify(name)) &&
        (Hand == name || Array.Exists(items, item => item.Name == name)) && Destination(limits) >= 0;

    internal void Exchange(string incoming, int destination, int take = -1)
    {
        if (take >= 0) RemoveCopy(take);
        if (Hand != null)
        {
            var old = items[destination];
            if (old.Count == 0) Used++;
            items[destination] = new(Hand, checked(old.Count + 1));
        }
        Cursor = take;
        Observe(incoming);
        Revision++;
    }

    internal void RemoveCopy(int slot)
    {
        int left = items[slot].Count - 1;
        if (left == 0) Used--;
        items[slot] = left > 0 ? new(items[slot].Name, left) : default;
        Revision++;
    }

    internal int Next(int direction, SupplyLimits limits, bool allowDrop = false)
    {
        if (Used == 0 || direction == 0) return -1;
        int i = Cursor < 0 && direction < 0 ? 0 : Cursor;
        for (int n = 0; n < limits.Slots; n++)
        {
            i = (i + (direction > 0 ? 1 : -1) + limits.Slots) % limits.Slots;
            if (items[i].Count > 0 && items[i].Name != Hand && (allowDrop || Destination(limits, i) >= 0)) return i;
        }
        return -1;
    }

    // Keep copies in the pack when a live rule change leaves enough space.
    // Do not rearrange a legal layout or merge items with individual state.
    internal void Repack(SupplyLimits limits)
    {
        if (!limits.Enabled || Excess(limits, true) < 0) return;
        // Consolidate first. Several partial stacks can free a slot needed
        // by a different item when both limits change in the same frame.
        for (int source = items.Length - 1; source >= 0; source--)
        {
            var item = items[source];
            if (!SupplyItem.Stackable(item.Kind)) continue;
            int cap = limits.Capacity(item.Kind);
            for (int i = 0; i < source && items[source].Count > 0; i++)
                if (items[i].Name == item.Name && items[i].Count < cap)
                    Transfer(source, i, Math.Min(items[source].Count, cap - items[i].Count));
        }
        for (int source = 0; source < items.Length; source++)
        {
            var item = items[source];
            int cap = limits.Capacity(item.Kind);
            if (item.Count <= cap) continue;
            for (int i = source + 1; i < items.Length && items[source].Count > cap; i++)
                if (items[i].Name == item.Name && items[i].Count < cap)
                    Transfer(source, i, Math.Min(items[source].Count - cap, cap - items[i].Count));
            for (int i = 0; i < limits.Slots && Used < limits.Slots && items[source].Count > cap; i++)
                if (items[i].Count == 0)
                    Transfer(source, i, Math.Min(items[source].Count - cap, cap));
        }
        Compact(limits.Slots);
    }

    private void Transfer(int source, int destination, int count)
    {
        var item = items[source];
        if (items[destination].Count == 0) Used++;
        items[destination] = new(item.Name, items[destination].Count + count);
        items[source] = item.Count == count ? default : new(item.Name, item.Count - count);
        if (items[source].Count == 0)
        {
            Used--;
            if (Cursor == source) Cursor = destination;
        }
        Revision++;
    }

    internal int Excess(SupplyLimits limits, bool ready)
    {
        for (int i = items.Length - 1; i >= 0; i--)
            if (items[i].Count > 0 && (!ready || items[i].Count > limits.Capacity(items[i].Kind) ||
                Used > limits.Slots)) return i;
        return -1;
    }

    internal void Compact(int limit)
    {
        if (Used > limit) return;
        for (int i = limit; i < items.Length; i++)
        {
            if (items[i].Count == 0) continue;
            int slot = Array.FindIndex(items, item => item.Count == 0);
            (items[i], items[slot]) = (items[slot], items[i]);
            if (Cursor == i) Cursor = slot;
            Revision++;
        }
    }

    internal bool Load(int slot, SupplyItem item)
    {
        if (item.Count < 1 || item.Kind == SupplyKind.None || !SupplyItem.Stackable(item.Kind) && item.Count != 1 ||
            items[slot].Count != 0) return false;
        items[slot] = item;
        Used++;
        return true;
    }

    internal void Finish(string hand, int cursor, uint revision)
    {
        Hand = hand;
        Cursor = cursor;
        Revision = revision;
    }
}

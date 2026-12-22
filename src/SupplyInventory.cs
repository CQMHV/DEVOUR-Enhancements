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
    internal bool Enabled => Stack > 1 || Slots > 1;
    internal bool Valid => Stack is >= 1 and <= Supplies.Unlimited && Slots is >= 1 and <= Supplies.MaxSlots;
    internal int Capacity(SupplyKind kind) => SupplyItem.Stackable(kind)
        ? Stack == Supplies.Unlimited ? int.MaxValue : Stack : 1;
}

internal readonly record struct SupplyItem(string Name, int Count)
{
    internal SupplyKind Kind => Identify(Name);
    internal static bool Stackable(SupplyKind kind) => kind is >= SupplyKind.FirstAid and <= SupplyKind.Bone;
    internal static bool Offering(SupplyKind kind) => kind >= SupplyKind.Goat;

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

// Count includes the native hand. Only Count - 1 of the selected slot
// belongs to the mod, even during a knockout or a limit change.
internal sealed class SupplyInventory
{
    private readonly SupplyItem[] items = new SupplyItem[Supplies.MaxSlots];
    internal int Active { get; private set; } = -1;
    internal uint Revision { get; private set; } = 1;
    internal SupplyItem this[int index] => items[index];
    internal string Hand => Active < 0 ? null : items[Active].Name;
    internal bool MatchesHand(string name) => Active < 0 ? string.IsNullOrEmpty(name) : Hand == name;
    internal int Used { get; private set; }
    internal int Spare(int i) => items[i].Count - (i == Active ? 1 : 0);
    private int refill = -1;

    internal int Find(SupplyKind kind)
    {
        for (int i = 0; i < items.Length; i++)
            if (items[i].Kind == kind || SupplyItem.Offering(kind) && SupplyItem.Offering(items[i].Kind))
                return i;
        return -1;
    }

    internal bool CanStack(string name, SupplyLimits limits)
    {
        var kind = SupplyItem.Identify(name);
        if (!SupplyItem.Stackable(kind)) return false;
        int slot = Find(kind);
        return Used <= limits.Slots && slot >= 0 && slot < limits.Slots && items[slot].Count < limits.Capacity(kind);
    }

    internal int AddCopy(string name)
    {
        int i = Find(SupplyItem.Identify(name));
        items[i] = new(name, checked(items[i].Count + 1));
        Revision++;
        return i;
    }

    internal bool CanAdd(SupplyKind kind, SupplyLimits limits) =>
        kind != SupplyKind.None && Used < limits.Slots && Find(kind) < 0;

    // The accepted exchange has now changed the native hand.
    internal void Stow()
    {
        Active = refill = -1;
        Revision++;
    }

    // Observe a genuine native consumption, simple drop, transformation or pickup.
    // Selecting a stored item goes through Select instead, never through Observe.
    internal void Observe(string name)
    {
        var kind = SupplyItem.Identify(name);
        if (kind == SupplyKind.None) name = null;
        if (name == Hand) return;
        if (Active >= 0)
        {
            if (kind == items[Active].Kind)
            {
                // Cleaning, charging or activating an item keeps its key.
                items[Active] = new(name, items[Active].Count);
                Revision++;
                return;
            }
            int old = Active;
            Active = -1;
            RemoveCopy(old);
            refill = items[old].Count == 0 ? -1 : old;
        }
        if (name == null) return;
        int slot = Find(kind);
        if (slot < 0) slot = Find(SupplyKind.None);
        if (slot < 0) return;
        if (items[slot].Count == 0) Used++;
        items[slot] = new(name, checked(items[slot].Count + 1));
        Select(slot);
    }

    // An externally forced native hand can bypass the pickup UI. Never merge
    // two unique items or overwrite the metadata of a stored offering.
    internal int Displaced(string name)
    {
        var kind = SupplyItem.Identify(name);
        if (kind == SupplyKind.None || name == Hand) return -1;
        int existing = Find(kind);
        if (existing >= 0) return existing != Active && !SupplyItem.Stackable(kind) ? existing : -1;
        if (Used < items.Length || Active >= 0 && items[Active].Count == 1) return -1;
        return Active == items.Length - 1 ? items.Length - 2 : items.Length - 1;
    }

    internal void Select(int slot)
    {
        Active = slot;
        refill = -1;
        Revision++;
    }

    internal void RemoveCopy(int slot)
    {
        int left = items[slot].Count - 1;
        if (left == 0) Used--;
        items[slot] = left > 0 ? new(items[slot].Name, left) : default;
        Revision++;
    }

    internal int Next(int direction)
    {
        if (Used == 0 || direction == 0) return -1;
        int i = Active;
        for (int n = 0; n < items.Length; n++)
        {
            i = (i + (direction > 0 ? 1 : -1) + items.Length) % items.Length;
            if (i != Active && items[i].Count > 0) return i;
        }
        return -1;
    }

    internal int Refill => refill >= 0 && items[refill].Count > 0 ? refill : Next(1);

    // Never remove the native hand. Releasing a copy commits only after the
    // game's drop operation succeeded. Pack surviving slots into a lower cap.
    internal int Excess(SupplyLimits limits, bool ready)
    {
        for (int i = items.Length - 1; i >= 0; i--)
            if (Spare(i) > 0 && (!ready || items[i].Count > limits.Capacity(items[i].Kind) ||
                Used > limits.Slots && i != Active)) return i;
        return -1;
    }

    internal void Compact(int limit)
    {
        if (Used > limit) return;
        for (int i = limit; i < items.Length; i++)
        {
            if (items[i].Count == 0) continue;
            int slot = Find(SupplyKind.None);
            (items[i], items[slot]) = (items[slot], items[i]);
            if (Active == i) Active = slot;
            if (refill == i) refill = slot;
            Revision++;
        }
    }

    internal bool Load(int slot, SupplyItem item)
    {
        if (item.Count < 1 || item.Kind == SupplyKind.None || !SupplyItem.Stackable(item.Kind) && item.Count != 1 ||
            items[slot].Count != 0 || Find(item.Kind) >= 0) return false;
        items[slot] = item;
        Used++;
        return true;
    }

    internal void Finish(int active, uint revision)
    {
        Active = active;
        Revision = revision;
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;

internal static partial class SupplyTests
{
    private const string Pig = "SurvivalPig", Oil = "SurvivalGasoline", Bone = "SurvivalBone", Kit = "SurvivalFirstAid";
    private static readonly SupplyLimits Three = new(5, 3);

    internal static void Run(Action<bool, string> check)
    {
        Gameplay(check);
        var pack = new SupplyInventory();
        void Take(string item)
        {
            int dest = pack.Destination(Three);
            check(dest >= 0, "room for old hand");
            pack.Exchange(item, dest);
        }
        Take(Pig);
        Take(Pig);
        Take("Egg-Dirty-2");
        Take("Egg-Clean-1");
        check(pack.Used == 3 && pack.Hand == "Egg-Clean-1" && pack[0] == new SupplyItem(Pig, 1) &&
            pack[1] == pack[0] && pack[2].Name == "Egg-Dirty-2", "independent offerings plus one hand");
        check(pack.Destination(Three) < 0 && pack.Destination(Three, 2) == 2, "single slot swap even when full");
        pack.Exchange(pack[2].Name, 2, 2);
        pack.Observe("Egg-Clean-2");
        check(pack[2].Name == "Egg-Clean-1" && pack.Hand == "Egg-Clean-2", "clean only the held egg");
        var snapshot = SupplySnapshot.Encode(7, pack, 17, Three);
        check(SupplySnapshot.TryRead(snapshot, 7, 0, out var restored, out var receipt) && receipt == (17u, Three) &&
            restored[0] == restored[1] &&
            restored.Hand == pack.Hand && restored.Cursor == 2, "duplicate animals survive network roundtrip");
        check(pack.Next(1, Three) == 0 && pack.Next(-1, Three) == 1, "skip hand, wrap both ways");
        pack.Observe("");
        pack.Exchange(Pig, 0, 0);
        pack.Compact(2);
        check(pack.Used == 2 && pack[0].Name == "Egg-Clean-1" && pack.Hand == Pig, "compact without displacing hand");
        while (pack.Excess(Three, false) is int index && index >= 0) pack.RemoveCopy(index);
        check(pack.Used == 0 && pack.Hand == Pig, "release only stored copies");
        Take(Oil);
        for (int i = 0; i < 5; i++) Take(Oil);
        Take(Bone);
        check(pack[1] == new SupplyItem(Oil, 5) && pack.Hand == Bone && pack.Used == 3, "stack cap excludes hand");
        check(pack.Excess(new(4, 3), true) == 1 && pack.Excess(new(5, 2), true) == 2, "reduce stack and slots independently");
        check(!new SupplyLimits(21, 0).Enabled && new SupplyLimits(1, 1).Enabled, "zero slots means vanilla");
        var changed = new SupplyInventory();
        changed.Load(0, new(Oil, 9));
        changed.Load(1, new(Pig, 1));
        changed.Observe(Bone);
        changed.Repack(Three);
        check(changed[0] == new SupplyItem(Oil, 5) && changed[2] == new SupplyItem(Oil, 4) &&
            changed.Hand == Bone && changed.Excess(Three, true) < 0, "lower stack cap splits into an available slot");
        uint split = changed.Revision;
        changed.Repack(Three);
        check(changed.Revision == split, "valid layout does not churn revisions");
        changed.Repack(new(9, 2));
        check(changed.Used == 2 && changed[0].Count == 9 && changed[1].Name == Pig &&
            changed.Revision > split, "slot reduction merges ordinary supplies before dropping items");
        changed.Repack(new(4, 2));
        check(changed.Excess(new(4, 2), true) == 0 && changed[0].Count == 9 &&
            changed[1].Count == 1, "true overflow stays recorded until a world drop succeeds");
        var mixed = new SupplyInventory();
        mixed.Load(0, new(Bone, 1));
        mixed.Load(1, new(Bone, 2));
        mixed.Load(2, new(Bone, 1));
        mixed.Load(8, new(Oil, 8));
        mixed.Repack(Three);
        check(mixed.Used == 3 && mixed[0] == new SupplyItem(Bone, 4) &&
            mixed[1].Count + mixed[2].Count == 8 && mixed.Excess(Three, true) < 0,
            "simultaneous slot and stack limits free space before splitting");
        foreach (string name in new[] { "SurvivalGoat", "SurvivalRat", Pig, "Egg-Clean-1", "Egg-Dirty-2",
            "Head-Dirty-Jane", "Head-Clean-Jane", "RitualBook-Inactive-2", "RitualBook-Active-1", "SurvivalDollHead",
            "MusicBox-Armed", "MusicBox-Idle", "Matchbox-3", "SurvivalSpade", "SurvivalCoin" })
        {
            var inventory = new SupplyInventory();
            inventory.Observe(name);
            check(inventory.Hand == name && !inventory.CanStack(name, new(21, 10)), "preserve non-stackable state " + name);
            inventory.Exchange(Kit, 0);
            var limits = new SupplyLimits(21, 2);
            for (int i = 0; i < 500; i++) inventory.Exchange(Kit, inventory.Destination(limits));
            check(inventory.CanStack(Kit, limits), "unlimited stack");
            inventory.Exchange(name, inventory.Destination(limits, 0), 0);
            var state = SupplySnapshot.Encode(12, inventory, 0, limits);
            check(SupplySnapshot.TryRead(state, 12, inventory.Revision, out var copy, out _) &&
                copy.Hand == name && copy[1] == new SupplyItem(Kit, 501), "owner snapshot includes metadata " + name);
            check(!SupplySnapshot.TryRead(state, 13, 0, out _, out _) && !SupplySnapshot.TryRead(state, 12, inventory.Revision + 1, out _, out _) &&
                !SupplySnapshot.TryRead(state.AsSpan(0, state.Length - 1), 12, 0, out _, out _), "wrong player, old or truncated snapshot");
            state[23] = 11;
            check(!SupplySnapshot.TryRead(state, 12, 0, out _, out _), "invalid echoed slot limit");
            state[23] = (byte)limits.Slots;
            state[SupplySnapshot.Header + state[17]] = 10;
            check(!SupplySnapshot.TryRead(state, 12, 0, out _, out _), "invalid slot");
        }
        check(SupplyItem.Identify("Key-Farm") == SupplyKind.None && SupplyItem.Identify("Door") == SupplyKind.None, "keys and interactions excluded");
        var pickup = new SupplyRequest(SupplyRequest.Pickup, 22, 33, Three, 123, 19, -50, HandObservation.MatchesSnapshot, true);
        var bytes = pickup.Encode();
        check(SupplyRequest.TryRead(bytes, out var received) && received == pickup, "stack request roundtrip");
        check(!SupplyRequest.TryRead(bytes.AsSpan(1), out _) &&
            !SupplyRequest.TryRead((pickup with { Hand = (HandObservation)3 }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Sequence = 0 }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Player = 0 }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Limits = new(22, 10) }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Limits = new(5, 11) }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Action = SupplyRequest.Select, Item = 3 }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Action = SupplyRequest.Protection, Item = 16 }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Action = 6 }).Encode(), out _), "invalid supply requests");
    }
}

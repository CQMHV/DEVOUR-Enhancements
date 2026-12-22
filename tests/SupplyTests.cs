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
        pack.Observe(Pig);
        check(!pack.CanStack(Pig, Three) && !pack.CanAdd(SupplyKind.Egg, Three), "one offering includes the hand");
        foreach (string kind in new[] { Oil, Bone })
        {
            check(pack.CanAdd(SupplyItem.Identify(kind), Three), "distinct native pickup");
            pack.Stow();
            pack.Observe(kind);
            for (int count = 1; count < 5; count++)
            {
                check(pack.CanStack(kind, Three), "one copy fits");
                pack.AddCopy(kind);
            }
        }
        check(!pack.CanAdd(SupplyKind.FirstAid, Three) && !pack.CanStack(Oil, Three) && !pack.CanStack(Bone, Three) &&
            pack.Used == 3 && pack[0] == new SupplyItem(Pig, 1) && pack[1] == new SupplyItem(Oil, 5) &&
            pack[2] == new SupplyItem(Bone, 5) && pack.Spare(2) == 4, "one pig plus five gasoline and five bones fills three slots");
        check(pack.Next(1) == 0 && pack.Next(-1) == 1, "wheel wrap");
        pack.Select(0);
        check(pack.Hand == Pig && pack.Next(-1) == 2 && pack.Spare(2) == 5, "active inventory is never counted twice");
        uint version = pack.Revision;
        pack.Observe(Pig);
        check(pack.Revision == version, "no stock change on replication of the same hand");
        pack.Observe("");
        check(pack[0] == default && pack.Next(1) == 1 && pack.Refill == 1, "empty native slot after ritual");
        pack.Select(1);
        pack.Observe(null);
        check(pack.Refill == 1 && pack[1].Count == 4, "consumption prefers remaining copies");
        pack.Select(1);
        check(pack.CanStack(Oil, Three) && pack.CanStack(Bone, new(Supplies.Unlimited, 3)) &&
            !pack.CanStack(Kit, Three), "independent counts and limits");
        check(!pack.CanStack(Bone, new(Supplies.Unlimited, 2)) && !pack.CanStack(Oil, new(5, 1)),
            "a pending capacity reduction cannot select an out-of-range stack");
        pack.Compact(2);
        check(pack.CanStack(Bone, new(Supplies.Unlimited, 2)), "stack pickups resume after compaction");
        check(pack.Excess(new(5, 2), true) == -1 && pack.Active == 1 && pack[0].Name == Bone, "compact beyond lowered limit");
        check(pack.Excess(new(5, 1), true) == 0, "lower slot count protects selected hand");
        check(pack.Excess(new(3, 3), true) == 1, "lower stack count frees excess from selected hand");
        for (int i = 0; i < 8; i++)
        {
            int release = pack.Excess(Three, false);
            check(release >= 0, "release all spare copies");
            pack.RemoveCopy(release);
        }
        check(pack.Hand == Oil && pack[1].Count == 1 && pack.Excess(Three, false) < 0, "native death handles only the hand");

        var eggs = new SupplyInventory();
        eggs.Observe(Kit);
        eggs.Stow();
        eggs.Observe("Egg-Dirty-2");
        eggs.Select(0);
        eggs.Observe(null);
        eggs.Select(1);
        eggs.Observe("Egg-Clean-2");
        check(eggs.Active == 1 && eggs.Used == 1 && eggs[1] == new SupplyItem("Egg-Clean-2", 1),
            "cleaning an egg keeps its shortcut even when an earlier slot has become empty");
        eggs.Stow();
        eggs.Observe(Kit);
        check(eggs.Displaced("RitualBook-Inactive-2") == 1 && eggs.Displaced(Oil) < 0,
            "a forced second offering cannot overwrite an existing one's metadata");

        foreach (string name in new[] { "SurvivalGoat", "SurvivalRat", Pig, "Egg-Clean-1", "Egg-Dirty-2",
            "Head-Dirty-Jane", "Head-Clean-Jane", "RitualBook-Inactive-2", "RitualBook-Active-1", "SurvivalDollHead",
            "MusicBox-Armed", "MusicBox-Idle", "Matchbox-3", "SurvivalSpade", "SurvivalCoin" })
        {
            var inventory = new SupplyInventory();
            inventory.Observe(name);
            check(inventory.Hand == name && !inventory.CanStack(name, new(21, 10)), "preserve non-stackable state " + name);
            inventory.Stow();
            inventory.Observe(Kit);
            for (int i = 0; i < 500; i++) inventory.AddCopy(Kit);
            check(inventory.CanStack(Kit, new(21, 2)), "unlimited stack");
            inventory.Select(0);
            var state = SupplySnapshot.Encode(12, inventory);
            check(SupplySnapshot.TryRead(state, 12, inventory.Revision, out var copy) &&
                copy.Hand == name && copy[1] == new SupplyItem(Kit, 501), "owner snapshot includes metadata " + name);
            check(!SupplySnapshot.TryRead(state, 13, 0, out _) && !SupplySnapshot.TryRead(state, 12, inventory.Revision + 1, out _) &&
                !SupplySnapshot.TryRead(state.AsSpan(0, state.Length - 1), 12, 0, out _), "wrong player, old or truncated snapshot");
            state[17] = 10;
            check(!SupplySnapshot.TryRead(state, 12, 0, out _), "invalid slot");
        }
        check(SupplyItem.Identify("Key-Farm") == SupplyKind.None && SupplyItem.Identify("Door") == SupplyKind.None, "keys and interactions excluded");
        var pickup = new SupplyRequest(SupplyRequest.Pickup, 22, 33, Three, false, 123);
        var bytes = pickup.Encode();
        check(SupplyRequest.TryRead(bytes, out var received) && received == pickup, "stack request roundtrip");
        check(!SupplyRequest.TryRead(bytes.AsSpan(1), out _) &&
            !SupplyRequest.TryRead((pickup with { Player = 0 }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Limits = new(22, 10) }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Limits = new(5, 11) }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Action = SupplyRequest.Select, Item = 3 }).Encode(), out _) &&
            !SupplyRequest.TryRead((pickup with { Action = 5 }).Encode(), out _), "invalid supply requests");
    }
}

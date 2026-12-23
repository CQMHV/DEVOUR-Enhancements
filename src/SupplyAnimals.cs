// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks.Movement;
using BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject;
using HarmonyLib;
using Pathfinding;
using TaskStatus = BehaviorDesigner.Runtime.Tasks.TaskStatus;
using Photon.Bolt;
using UnityEngine;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    private static readonly HashSet<GoatBehaviour> resting = new();

    internal static void AfterDrop(string __2, BoltEntity __3, bool __4, BoltEntity __5, BoltEntity __result)
    {
        try
        {
            if (__4 || __5 || __2 is not ("SurvivalGoat" or "SurvivalRat" or "SurvivalPig") ||
                !__result || !__result.IsAttached || !__result.IsOwner || !__3 || !__3.IsAttached ||
                !Simulating || !Settings.PreventOfferingEscape) return;
            if (bags.TryGetValue(__3.NetworkId.PackedValue, out var bag) && bag.Releasing) return;
            var animal = __result.GetComponent<GoatBehaviour>();
            if (!animal) return;
            resting.Add(animal);
        }
        catch (Exception e) { Report(e); }
    }

    // Keep the native behavior tree and pickup eligibility running. Only
    // horizontal navigation is constrained, so drops can settle on the floor.
    internal static bool HoldAnimal(AIBase agent)
    {
        if (resting.Count == 0 || !Settings.PreventOfferingEscape) return false;
        var animal = agent.GetComponent<GoatBehaviour>();
        return animal && resting.Contains(animal) && animal.entity && animal.entity.IsAttached && animal.entity.IsOwner;
    }

    // The animal trees use Hay for each map's own bait. Keep the original
    // visibility, consumption and pickup checks, but match detection to reach.
    private const float FeedReach = 1f;

    private static void InstallAnimalTasks(Harmony hooks)
    {
        hooks.Patch(AccessTools.DeclaredMethod(typeof(GoatFlee), "OnUpdate"),
            prefix: new HarmonyMethod(typeof(SurvivalTools), nameof(BeforeFlee)));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(AdvancedWithinDistance), "OnUpdate"),
            prefix: new HarmonyMethod(typeof(SurvivalTools), nameof(BeforeAnimalScan)),
            finalizer: new HarmonyMethod(typeof(SurvivalTools), nameof(AfterFoodScan)));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(AdvancedSeek), "OnUpdate"),
            prefix: new HarmonyMethod(typeof(SurvivalTools), nameof(BeforeFoodSeek)),
            finalizer: new HarmonyMethod(typeof(SurvivalTools), nameof(AfterFoodSeek)));
    }

    private static GoatBehaviour ProtectedAnimal(Behavior owner)
    {
        if (!owner || !Simulating || !Settings.PreventOfferingEscape) return null;
        var animal = owner.GetComponent<GoatBehaviour>();
        return animal && !animal.TryCast<DollBehaviour>() && animal.entity &&
            animal.entity.IsAttached && animal.entity.IsOwner ? animal : null;
    }

    private static bool Feeding(Behavior owner) =>
        ProtectedAnimal(owner) is { } animal && resting.Contains(animal);

    // End a flight already in progress when the host enables the option.
    internal static bool BeforeFlee(GoatFlee __instance, ref TaskStatus __result)
    {
        if (!ProtectedAnimal(__instance.Owner)) return true;
        __result = TaskStatus.Success;
        return false;
    }

    internal struct ScanState
    {
        public AdvancedWithinDistance Scan;
        public float Squared;
        public float Range;
    }

    internal static bool BeforeAnimalScan(AdvancedWithinDistance __instance, ref TaskStatus __result, out ScanState __state)
    {
        __state = default;
        // Only the player proximity branch feeds GoatFlee. Wild animals keep
        // their original wander task and full bait detection radius.
        if (__instance.returnedObject?.Name == "PlayerWithinDistance" && ProtectedAnimal(__instance.Owner))
        {
            __result = TaskStatus.Failure;
            return false;
        }
        if (resting.Count == 0 || __instance.targetTag?.Value != "Hay" ||
            !Feeding(__instance.Owner) || __instance.magnitude == null) return true;
        __state = new() { Scan = __instance, Squared = __instance.sqrMagnitude, Range = __instance.magnitude.Value };
        float range = Math.Min(__state.Range, FeedReach);
        __instance.magnitude.Value = range;
        __instance.sqrMagnitude = range * range;
        return true;
    }

    internal static void AfterFoodScan(ScanState __state)
    {
        if (__state.Scan == null) return;
        __state.Scan.sqrMagnitude = __state.Squared;
        __state.Scan.magnitude.Value = __state.Range;
    }

    internal struct SeekState
    {
        public SharedFloat Distance;
        public float Original;
    }

    internal static void BeforeFoodSeek(AdvancedSeek __instance, out SeekState __state)
    {
        __state = default;
        if (resting.Count == 0 || __instance.target?.Name != "Hay" ||
            !Feeding(__instance.Owner) || __instance.arriveDistance == null) return;
        var distance = __instance.arriveDistance;
        __state = new() { Distance = distance, Original = distance.Value };
        distance.Value = FeedReach;
    }

    internal static void AfterFoodSeek(SeekState __state)
    {
        if (__state.Distance != null) __state.Distance.Value = __state.Original;
    }

    internal static void AnimalDetached(GoatBehaviour __instance) => resting.Remove(__instance);
}

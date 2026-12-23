// SPDX-License-Identifier: AGPL-3.0-only
using HarmonyLib;
using UnityEngine;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    // Both animal interactables call IsEating || IsTamed after the base checks.
    // Scope the answer to that one animal and restore it even on nested calls.
    [ThreadStatic] private static GoatBehaviour pickupQuery;

    private static void InstallOfferingPickup(Harmony hooks)
    {
        var begin = new HarmonyMethod(typeof(SurvivalTools), nameof(BeginPickupQuery));
        var end = new HarmonyMethod(typeof(SurvivalTools), nameof(EndPickupQuery));
        foreach (var type in new[] { typeof(GoatInteractable), typeof(GoatMetadataInteractable) })
        {
            hooks.Patch(AccessTools.DeclaredMethod(type, "CanInteract"), prefix: begin,
                postfix: new HarmonyMethod(typeof(SurvivalTools), nameof(CanInteract)), finalizer: end);
            hooks.Patch(AccessTools.DeclaredMethod(type, "ShouldAllowInteractRequest"),
                prefix: begin, finalizer: end);
        }
        hooks.Patch(AccessTools.DeclaredMethod(typeof(GoatBehaviour), "IsTamed"),
            postfix: new HarmonyMethod(typeof(SurvivalTools), nameof(AllowUnfedPickup)));
    }

    internal static void BeginPickupQuery(GoatInteractable __instance, out GoatBehaviour __state)
    {
        __state = pickupQuery;
        pickupQuery = null;
        if (Available && Settings.FreeOfferingPickup && __instance && __instance.isActiveAndEnabled)
            pickupQuery = __instance.goatBehaviour;
    }

    internal static void AllowUnfedPickup(GoatBehaviour __instance, ref bool __result)
    {
        if (pickupQuery && pickupQuery == __instance) __result = true;
    }

    internal static void EndPickupQuery(GoatBehaviour __state) => pickupQuery = __state;
}

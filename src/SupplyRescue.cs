// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    private static bool KeepInventory(NolanBehaviour p) => p && p.entity && p.entity.IsAttached &&
        (p.entity.IsOwner ? Settings.Flag(Key.KeepInventory) && (Authority || Settings.HasHostRules) :
            Protected(p, Key.KeepInventory, ProtectionFlags.Keep));

    // The owner clears the replicated hand separately from the host spawning the drop.
    private static void SaveHand(NolanBehaviour __instance, out string __state) =>
        __state = KeepInventory(__instance) && __instance.entity.IsOwner ? __instance.state.CarryObjectName : null;

    private static void ReturnHand(NolanBehaviour __instance, string __state)
    {
        if (!string.IsNullOrEmpty(__state) && string.IsNullOrEmpty(__instance.state.CarryObjectName))
            __instance.state.CarryObjectName = __state;
    }
}

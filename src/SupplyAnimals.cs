// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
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
                !Simulating || !Settings.KeepAnimals) return;
            if (bags.TryGetValue(__3.NetworkId.PackedValue, out var bag) && bag.Releasing) return;
            var animal = __result.GetComponent<GoatBehaviour>();
            if (!animal) return;
            // The game's Tamed branch leaves group zero disabled. If the
            // ordinary drop enabled it, enter the same animation exactly once.
            var main = __result.gameObject.GetComponents<Behavior>().FirstOrDefault(tree => tree && tree.Group == 0);
            if (!main) return;
            if (main.enabled && !animal.IsTamed())
            {
                main.enabled = false;
                try { animal.Tamed(); }
                catch { main.enabled = true; throw; }
            }
            resting.Add(animal);
        }
        catch (Exception e) { Report(e); }
    }

    internal static bool WaitForAnimal(GoatBehaviour._WaitForTamedToEnd_d__48 __instance, ref bool __result)
    {
        if (__instance.__1__state != 1 || resting.Count == 0) return true;
        var animal = __instance.__4__this;
        if (!animal || !resting.Contains(animal)) return true;
        if (!animal.entity || !animal.entity.IsAttached || !Simulating || !Settings.KeepAnimals)
        {
            resting.Remove(animal);
            return true;
        }
        // Resume at the same yield point next frame. Once released, the
        // original coroutine resets the animation and enables the AI.
        __instance.__2__current = null;
        __result = true;
        return false;
    }

    internal static void AnimalDetached(GoatBehaviour __instance) => resting.Remove(__instance);
}

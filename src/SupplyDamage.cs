// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime.Tasks.UltimateCharacterController;
using HarmonyLib;
using Photon.Bolt;
using UnityEngine;
using TaskStatus = BehaviorDesigner.Runtime.Tasks.TaskStatus;
using Occupants = Il2CppSystem.Collections.Generic.List<UnityEngine.GameObject>;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    private static readonly Dictionary<ulong, (NolanBehaviour Player, BoltConnection Peer, float Until)> protection = new();
    private static nint protectionServer;
    private static ulong protectedId;
    private static float nextProtection;

    private static void InstallDamage(Harmony hooks)
    {
        void Before(Type type, string method, string name) =>
            hooks.Patch(AccessTools.DeclaredMethod(type, method), prefix: new HarmonyMethod(typeof(SurvivalTools), name));
        Before(typeof(StartStopKnockoutAbility), "OnUpdate", nameof(BeforeGrab));
        Before(typeof(StartStopDemonKnockoutAbility), "OnUpdate", nameof(BeforeDemonGrab));
        Before(typeof(KnockoutBox), "OnTriggerEnter", nameof(BeforeHazard));
        Before(typeof(ManorLumpController), "OnTriggerEnter", nameof(BeforeHazard));
        Before(typeof(NolanBehaviour), "OnExplode", nameof(BeforeExplosion));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(KnockoutBox), "AltarActivated"),
            prefix: new HarmonyMethod(typeof(SurvivalTools), nameof(BeforeAltar)),
            finalizer: new HarmonyMethod(typeof(SurvivalTools), nameof(AfterAltar)));
    }

    private static void ResetProtection()
    {
        protection.Clear();
        protectionServer = 0;
        protectedId = 0;
        nextProtection = 0;
    }

    // Report independently of backpack capacity, including when no inventory is enabled.
    private static void SyncProtection(NolanBehaviour player)
    {
        var server = Authority ? null : BoltNetwork.Server;
        if (server == null || server.Pointer != protectionServer)
        {
            protectionServer = server?.Pointer ?? IntPtr.Zero;
            protectedId = 0;
        }
        // A camera transition or a missing rules snapshot can be temporary.
        // Keep the outstanding grant for this connection so an opt-out still reaches the host.
        if (server == null || !Settings.HasHostRules || channel == null ||
            !player || !OwnsPlayer(player.entity, null))
        {
            nextProtection = 0;
            return;
        }
        ulong id = player.entity.NetworkId.PackedValue;
        bool enabled = Settings.Flag(Key.InstantImmunity);
        if (id == 0 || (!enabled && protectedId != id) ||
            (enabled && protectedId == id && Time.unscaledTime < nextProtection)) return;
        Request(SupplyRequest.Protection, enabled ? 1UL : 0UL);
        protectedId = enabled ? id : 0;
        nextProtection = Time.unscaledTime + 2;
    }

    private static void ReceiveProtection(NolanBehaviour player, BoltConnection peer, bool enabled)
    {
        var id = player.entity.NetworkId.PackedValue;
        if (enabled) protection[id] = (player, peer, Time.unscaledTime + 6);
        else protection.Remove(id);
    }

    internal static bool ImmuneToInstant(NolanBehaviour target)
    {
        if (!Simulating || !target || target.m_Survival != match) return false;
        if (target == local) return Settings.Flag(Key.InstantImmunity);
        var entity = target.entity;
        if (!entity || !entity.IsAttached || !protection.TryGetValue(entity.NetworkId.PackedValue, out var entry)) return false;
        return entry.Player == target && Time.unscaledTime < entry.Until && OwnsPlayer(entity, entry.Peer) &&
            Settings.Allowed(Key.InstantImmunity, 1) != 0;
    }

    private static bool ProtectedTarget(GameObject target) =>
        target && ImmuneToInstant(target.GetComponentInParent<NolanBehaviour>());

    // Both tasks set isBeingKnockedOut before TryStartAbility. Reject the
    // start at the task boundary, leaving chase selection and stop tasks alone.
    private static bool BeforeGrab(StartStopKnockoutAbility __instance, ref TaskStatus __result) =>
        AllowGrab(__instance.m_Start?.Value == true, __instance.m_ChasedPlayer?.Value, ref __result);

    private static bool BeforeDemonGrab(StartStopDemonKnockoutAbility __instance, ref TaskStatus __result) =>
        AllowGrab(__instance.m_Start?.Value == true, __instance.m_ChasedPlayer?.Value, ref __result);

    private static bool AllowGrab(bool start, GameObject target, ref TaskStatus result)
    {
        if (!start || !ProtectedTarget(target)) return true;
        result = TaskStatus.Failure;
        return false;
    }

    private static bool BeforeHazard(Collider __0) => !__0 || !ProtectedTarget(__0.gameObject);

    private static bool BeforeExplosion(NolanBehaviour __instance, GameObject __0) =>
        !__0 || !ImmuneToInstant(__instance) ||
        (__instance.transform.position - __0.transform.position).sqrMagnitude >=
            __instance.explosionKnockoutRadius * __instance.explosionKnockoutRadius;

    // A player may enable immunity after entering an inactive altar volume.
    internal static void BeforeAltar(KnockoutBox __instance, out Occupants __state)
    {
        __state = null;
        if (!Simulating) return;
        var all = __instance.playersInsideTrigger;
        if (all == null) return;
        Occupants filtered = null;
        for (int i = 0; i < all.Count; i++)
        {
            if (ProtectedTarget(all[i]))
            {
                if (filtered != null) continue;
                filtered = new Occupants();
                for (int j = 0; j < i; j++) filtered.Add(all[j]);
            }
            else filtered?.Add(all[i]);
        }
        if (filtered == null) return;
        __state = all;
        __instance.playersInsideTrigger = filtered;
    }

    internal static void AfterAltar(KnockoutBox __instance, Occupants __state)
    {
        if (__instance && __state != null) __instance.playersInsideTrigger = __state;
    }
}

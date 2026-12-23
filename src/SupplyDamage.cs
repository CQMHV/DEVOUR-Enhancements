// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime.Tasks.UltimateCharacterController;
using HarmonyLib;
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks.Unity.SharedVariables;
using Photon.Bolt;
using UnityEngine;
using TaskStatus = BehaviorDesigner.Runtime.Tasks.TaskStatus;
using Wait = BehaviorDesigner.Runtime.Tasks.Wait;
using Occupants = Il2CppSystem.Collections.Generic.List<UnityEngine.GameObject>;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    private static readonly Dictionary<ulong, (NolanBehaviour Player, BoltConnection Peer, uint Sequence, float Until, ProtectionFlags Flags)> protection = new();
    private static ProtectionFlags sentProtection;
    private static readonly Dictionary<int, float> releasedGrips = new();
    private static nint protectionServer;
    private static ulong protectedId;
    private static float nextProtection;

    private static void InstallDamage(Harmony hooks)
    {
        void Before(Type type, string method, string name) =>
            hooks.Patch(AccessTools.DeclaredMethod(type, method), prefix: new HarmonyMethod(typeof(SurvivalTools), name));
        Before(typeof(CompareSharedBool), "OnUpdate", nameof(BeforeCatch));
        Before(typeof(StartStopDemonKnockoutAbility), "OnUpdate", nameof(BeforeDemonGrab));
        Before(typeof(HoldPlayerTrigger), "OnTriggerExit", nameof(ExitGrip));
        Before(typeof(Wait), "OnUpdate", nameof(CheckGripTimer));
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
        releasedGrips.Clear();
        protectionServer = 0;
        protectedId = 0;
        sentProtection = 0;
        nextProtection = 0;
    }

    // Report independently of backpack capacity, including when no inventory is enabled.
    private static void SyncProtection(NolanBehaviour player)
    {
        if (Authority)
        {
            foreach (var (entityId, grant) in protection)
                if (!grant.Player ||
                    !OwnsPlayer(grant.Player.entity, grant.Peer) || grant.Player.entity.NetworkId.PackedValue != entityId)
                    protection.Remove(entityId);
            return;
        }
        var server = BoltNetwork.Server;
        if (server != null && server.Pointer != protectionServer)
        {
            protectionServer = server.Pointer;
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
        var flags = (Settings.Flag(Key.InstantImmunity) ? ProtectionFlags.Instant : 0) |
            (Settings.Flag(Key.NonInstantImmunity) ? ProtectionFlags.Gradual : 0) |
            (Settings.Flag(Key.KeepInventory) ? ProtectionFlags.Keep : 0) |
            (Settings.Flag(Key.SlowImmunity) ? ProtectionFlags.Slow : 0);
        if (id == 0 || (flags == 0 && protectedId != id) ||
            (flags == sentProtection && protectedId == id && Time.unscaledTime < nextProtection)) return;
        Request(SupplyRequest.Protection, (ulong)flags);
        sentProtection = flags;
        protectedId = flags != 0 ? id : 0;
        nextProtection = Time.unscaledTime + 2;
    }

    private static void ReceiveProtection(NolanBehaviour player, BoltConnection peer, uint sequence, ProtectionFlags flags)
    {
        var id = player.entity.NetworkId.PackedValue;
        if (protection.TryGetValue(id, out var last) && last.Player == player &&
            last.Peer.Pointer == peer.Pointer && !RoomClock.Newer(sequence, last.Sequence)) return;
        // Retain the serial even for opt-outs and expired grants until the owner changes.
        protection[id] = (player, peer, sequence, Time.unscaledTime + 6, flags);
    }

    internal static bool ImmuneToInstant(NolanBehaviour target) =>
        Protected(target, Key.InstantImmunity, ProtectionFlags.Instant);

    private static bool Protected(NolanBehaviour target, Key key, ProtectionFlags flag)
    {
        if (!Simulating || !target || target.m_Survival != match) return false;
        if (target == local) return Settings.Flag(key);
        var entity = target.entity;
        if (!entity || !entity.IsAttached || !protection.TryGetValue(entity.NetworkId.PackedValue, out var entry)) return false;
        if (entry.Player != target || !OwnsPlayer(entity, entry.Peer))
        {
            protection.Remove(entity.NetworkId.PackedValue);
            return false;
        }
        return Time.unscaledTime < entry.Until && (entry.Flags & flag) != 0 && Settings.Allowed(key, 1) != 0;
    }

    private static bool ProtectedTarget(GameObject target) =>
        target && ImmuneToInstant(target.GetComponentInParent<NolanBehaviour>());

    // In all seven boss trees this check precedes PlayerCaught, movement
    // suppression and interruption of the UV branch. Reject at the same point
    // as losing sight, while the native chase cleanup can still run.
    private static bool BeforeCatch(CompareSharedBool __instance, ref TaskStatus __result)
    {
        if (__instance.variable?.Name != "LineOfSightLostComplete" || !Simulating ||
            __instance.compareTo?.Value != false) return true;
        var owner = __instance.Owner;
        if (!owner || !owner.GetComponent<SurvivalAzazelBehaviour>()) return true;
        var target = owner.GetVariable("PlayerToChase")?.TryCast<SharedGameObject>()?.Value;
        if (!ProtectedTarget(target)) return true;
        __result = TaskStatus.Failure;
        return false;
    }

    // Check membership before DEVOUR removes the character from its own list.
    // The original trigger callback must still perform its bookkeeping.
    internal static void ExitGrip(HoldPlayerTrigger __instance, Collider __0)
    {
        if (!Simulating || !__0 || __instance.playersInsideTrigger?.Contains(__0.gameObject) != true) return;
        var demon = __instance.behaviour;
        if (!demon || !demon.entity || !demon.entity.IsAttached) return;
        var victim = __0.gameObject.GetComponentInParent<NolanBehaviour>();
        if (!victim || !victim.entity || !victim.entity.IsAttached || demon.GetHeldPlayer() != victim.entity ||
            !Protected(victim, Key.SlowImmunity, ProtectionFlags.Slow)) return;
        demon.LetGoOfPlayer();
        releasedGrips[demon.GetInstanceID()] = Time.time;
    }

    // The behavior tree can still be waiting on a previous grip when the
    // player crosses back into the trigger. Cancel just that wait.
    private static bool CheckGripTimer(Wait __instance, ref TaskStatus __result)
    {
        if (releasedGrips.Count == 0 || __instance.waitTime?.Name != "DemonKnockoutDelay" || !Simulating) return true;
        var owner = __instance.Owner;
        var demon = owner ? owner.GetComponent<SurvivalDemonBehaviour>() : null;
        if (!demon || !releasedGrips.Remove(demon.GetInstanceID(), out float exit) || __instance.startTime > exit)
            return true;
        __result = TaskStatus.Failure;
        return false;
    }

    private static bool BeforeDemonGrab(StartStopDemonKnockoutAbility __instance, ref TaskStatus __result)
    {
        if (__instance.m_Start?.Value != true || !Simulating) return true;
        var target = __instance.m_ChasedPlayer?.Value;
        if (!target) return true;
        var victim = target.GetComponentInParent<NolanBehaviour>();
        if (!victim) return true;
        var motor = __instance.m_CharacterLocomotion;
        var demon = motor ? motor.GetComponent<SurvivalDemonBehaviour>() : null;
        // The restraint timer ends in a knockout task, without a poison write.
        // Only release this attacker if its own network state names this victim.
        if (demon && demon.entity && demon.entity.IsAttached && victim.entity &&
            demon.GetHeldPlayer() == victim.entity)
        {
            // A completed restraint is accumulated damage, even though the
            // final ability is also used by attacks that knock out immediately.
            if (!Protected(victim, Key.NonInstantImmunity, ProtectionFlags.Gradual)) return true;
            demon.LetGoOfPlayer();
            __result = TaskStatus.Failure;
            return false;
        }
        if (!ImmuneToInstant(victim)) return true;
        __result = TaskStatus.Failure;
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

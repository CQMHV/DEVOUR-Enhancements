// SPDX-License-Identifier: AGPL-3.0-only
using Photon.Bolt;
using UnityEngine;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    // The native drop, the owner clearing the hand, and the backpack drain
    // can happen in different frames. All must use the same knockout decision.
    private sealed class KnockoutInventory(NolanBehaviour actor, BoltConnection peer, bool keep)
    {
        internal readonly NolanBehaviour Actor = actor;
        internal readonly BoltConnection Peer = peer;
        internal readonly bool Keep = keep;
        internal readonly float Began = Time.unscaledTime;
        internal bool Down;
    }

    private static readonly Dictionary<ulong, KnockoutInventory> knockouts = new();

    private static void UpdateKnockouts()
    {
        foreach (var (id, state) in knockouts)
        {
            var p = state.Actor;
            if (!p || p.m_Survival != match || !OwnsPlayer(p.entity, state.Peer) || p.entity.NetworkId.PackedValue != id)
                knockouts.Remove(id);
            else if (!ProgressSource.Ready(p) || p.purgatoryState?.Active == true)
                state.Down = true;
            // Allow the native event to precede its replicated state. A cancelled
            // transition that never actually incapacitated anyone must expire.
            else if (state.Down || Time.unscaledTime - state.Began >= 3)
                knockouts.Remove(id);
        }
    }

    private static bool KeepInventory(NolanBehaviour p)
    {
        if (!Available || !p || p.m_Survival != match || !p.entity || !p.entity.IsAttached ||
            !p.entity.IsOwner && !Authority) return false;
        var peer = p.entity.IsOwner ? null : p.entity.Source;
        if (!OwnsPlayer(p.entity, peer)) return false;
        ulong id = p.entity.NetworkId.PackedValue;
        if (knockouts.TryGetValue(id, out var state) && state.Actor == p && state.Peer?.Pointer == peer?.Pointer)
            return state.Keep;

        bool keep = p.entity.IsOwner ? Settings.Flag(Key.KeepInventory) && (Authority || Settings.HasHostRules) :
            Protected(p, Key.KeepInventory, ProtectionFlags.Keep);
        knockouts[id] = new(p, peer, keep) { Down = !ProgressSource.Ready(p) };
        return keep;
    }

    private static void SaveHand(NolanBehaviour __instance, BoltEntity __1, out string __state)
    {
        __state = null;
        if (__1 && __instance.entity == __1 && KeepInventory(__instance) && __1.IsOwner)
            __state = __instance.state.CarryObjectName;
    }

    private static void ReturnHand(NolanBehaviour __instance, string __state)
    {
        if (!string.IsNullOrEmpty(__state) && string.IsNullOrEmpty(__instance.state.CarryObjectName))
            __instance.state.CarryObjectName = __state;
    }

    private static bool Knockout(NolanBehaviour __instance)
    {
        try
        {
            if (KeepInventory(__instance)) return false;
            if (Authority && __instance && __instance.entity && __instance.entity.IsAttached &&
                bags.TryGetValue(__instance.entity.NetworkId.PackedValue, out var bag) &&
                bag.Owner == __instance) bag.BeginDrop();
        }
        catch (Exception e) { Report(e); }
        return true;
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Opsive.UltimateCharacterController.UI;
using Photon.Bolt;
using UnityEngine;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    private static KeyCode Digit(int slot) => slot == 9 ? KeyCode.Alpha0 : KeyCode.Alpha1 + slot;

    private static bool InventoryInput => Carries && Personal.Enabled && local.gameUI &&
        !local.gameUI.UIOpen() && !local.gameUI.EmotesIsOpen() && !local.gameUI.isVoteActive;

    // A selection made in the V wheel uses a forced emote. Only suppress
    // shortcuts from the local number row, never other players or the wheel.
    private static bool AllowEmote(Emote __instance)
    {
        try
        {
            if (__instance.m_ForcedEmote != null || __instance.m_NolanBehaviour != local || !InventoryInput) return true;
            for (int i = 0; i < Supplies.MaxSlots; i++)
                if (Input.GetKey(Digit(i))) return false;
        }
        catch (Exception e) { Report(e); }
        return true;
    }

    // The message icon can retain a filled image after a long action fades.
    // Check the active ability and its input instead of the rendered pixels.
    private static bool LongInteraction(NolanBehaviour player)
    {
        var group = player.gameUI?.messageMonitorCanvasGroup;
        var monitor = group ? group.GetComponent<SurvivalMessageMonitor>() : null;
        if (!monitor || monitor.m_Ability is not { } ability || !monitor.IsLongInteractAbility(ability)) return false;
        var input = player.devourInput;
        return ability.IsActive || input && input.GetButton("Action") && input.GetButtonDownProgress("Action") > 0;
    }

    private static void TickInventory(NolanBehaviour player)
    {
        ulong id = player && OwnsPlayer(player.entity, null) ? player.entity.NetworkId.PackedValue : 0;
        bool authority = Authority;
        nint server = !authority && Settings.HasHostRules ? BoltNetwork.Server?.Pointer ?? IntPtr.Zero : IntPtr.Zero;
        var limits = Personal;
        if (id != viewer || server != inventoryServer || !authority && server == 0)
        {
            pendingRequest = default;
            viewer = id;
            inventoryServer = server;
            view = null;
            requested = acknowledged = default;
            nextSync = 0;
            mismatchSince = -1;
            bar.Clear();
        }

        // A missing final reply can leave the hand unchanged (same-item
        // stack). Reconcile once even when Bolt's hand name still matches.
        bool expired = pendingRequest != default && Time.unscaledTime >= pendingUntil;
        if (expired) pendingRequest = default;
        else if (pendingRequest != default && handPhase == HandPhase.Equipped &&
            (player.state.CarryObjectName ?? "") != (pendingName ?? "") &&
            channel != null && BoltNetwork.Server is { } peer && peer.Pointer == inventoryServer)
        {
            // The player used or dropped the new hand before the host confirmed
            // it. Bolt may coalesce the two state changes into a single update.
            var proof = pendingRequest with { Action = SupplyRequest.Applied };
            peer.StreamBytes(channel, new Il2CppStructArray<byte>(proof.Encode()));
            handPhase = HandPhase.Reported;
        }
        // Bolt replicates the hand separately from the inventory stream.
        // Allow normal delivery skew, then request only an authoritative snapshot.
        bool mismatch = !authority && id != 0 && limits.Enabled && view != null &&
            (string.IsNullOrEmpty(player.state.CarryObjectName) ||
                SupplyItem.Identify(player.state.CarryObjectName) != SupplyKind.None) &&
            !view.MatchesHand(player.state.CarryObjectName);
        if (!mismatch) mismatchSince = -1;
        else if (mismatchSince < 0) mismatchSince = Time.unscaledTime;
        bool stale = mismatch && Time.unscaledTime - mismatchSince >= 1f;
        if (!authority)
        {
            string status = !Settings.HasHostRules ? Settings.SupplyStatus : id == 0 ? "no-player" :
                !limits.Enabled ? "disabled" : view == null ? "waiting-snapshot" : !CanTransfer ? "waiting-clock" :
                acknowledged != limits ? "waiting-limits" : stale ? "stale-hand" : "ready";
            if (lastGuestStatus != status)
            {
                lastGuestStatus = status;
                TraceSupply($"guest state={status} channel={Settings.SupplyChannel} host={Settings.HostChannel} stack={limits.Stack} slots={limits.Slots}");
            }
        }

        if (authority)
        {
            if (id != 0 && limits.Enabled && !bags.ContainsKey(id)) bags.Add(id, new Bag(player, null, id));
            foreach (var (key, bag) in bags)
                if (!bag.Update()) bags.Remove(key);
            view = bags.GetValueOrDefault(id)?.Pack;
        }
        else if (id != 0 && server != 0 && (limits.Enabled || requested.Enabled || requested != acknowledged) &&
            (limits != requested || expired || (view == null || stale || requested != acknowledged) && Time.unscaledTime >= nextSync))
        {
            Request(SupplyRequest.Sync, 0);
            nextSync = Time.unscaledTime + 1f;
            requested = limits;
        }

        if (limits.Enabled && !authority && id != 0 && Settings.HasHostRules && view == null &&
            ProgressSource.Ready(player) && player.gameUI && !player.gameUI.UIOpen())
        {
            bar.Show(player.gameUI, null, limits.Slots);
            return;
        }
        if (!limits.Enabled || !Carries || !ProgressSource.Ready(player) || !player.gameUI || player.gameUI.UIOpen() ||
            !authority && !view.MatchesHand(player.state.CarryObjectName))
        {
            bar.Clear();
            return;
        }

        if (InventoryInput && CanTransfer)
        {
            bool allowDrop = Settings.Flag(Key.DropOnSwitch);
            int slot = -1;
            if (Input.anyKeyDown)
                for (int i = 0; i < limits.Slots; i++)
                    if (Input.GetKeyDown(Digit(i))) { slot = i; break; }
            float wheel = Input.mouseScrollDelta.y;
            if (slot < 0 && wheel != 0 && !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt))
            {
                slot = view.Next(wheel > 0 ? -1 : 1, limits, allowDrop);
                if (slot < 0 && !allowDrop && view.Destination(limits) < 0) fullUntil = Time.unscaledTime + 1.5f;
            }
            if (slot >= 0 && slot < limits.Slots && view[slot].Name != view.Hand &&
                view.MatchesHand(player.state.CarryObjectName) && SwitchingAllowed(player) && !LongInteraction(player))
            {
                if (!allowDrop && view[slot].Count > 0 && view.Destination(limits, slot) < 0) fullUntil = Time.unscaledTime + 1.5f;
                else
                {
                    fullUntil = 0;
                    Request(SupplyRequest.Select, (ulong)slot);
                }
            }
        }
        bar.Show(player.gameUI, view, limits.Slots);
    }
}

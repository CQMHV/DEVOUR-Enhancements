// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using UnityEngine;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    private static SupplyLimits Personal => new((int)Settings[Key.Stack], (int)Settings[Key.Slots]);

    private static bool SwitchingAllowed(NolanBehaviour player) =>
        ProgressSource.Ready(player) && player.purgatoryState?.Active != true && !player.IsBeingHeld() &&
        !player.IsHiding() && !player.IsPlacingObject() && !player.emoteStateActive && !player.isUsingSpade &&
        !player.pendingPlopObject && string.IsNullOrEmpty(player.pendingCarryObjectNameHost) &&
        player.dropObjectAbility?.IsActive != true && !player.state.Reviving &&
        (!player.survivalPlopLongInteractable || !player.survivalPlopLongInteractable.IsInteracting(player)) &&
        (!player.manorFountainInteractable || !player.manorFountainInteractable.IsInteracting(player)) &&
        (!player.manorShrineSoilInteractable || !player.manorShrineSoilInteractable.IsLongInteracting);

    private sealed class Bag(NolanBehaviour owner, BoltConnection peer, ulong id)
    {
        internal readonly NolanBehaviour Owner = owner;
        internal readonly BoltConnection Peer = peer;
        internal readonly Supplies.Hold Hold = new();
        internal readonly SupplyInventory Pack = new();
        internal SupplyLimits Requested = new(1, 1);
        private Vector3 position = owner.transform.position;
        private float emptySince = -1, nextSwitch;
        private uint sent;
        private string outgoing;
        private bool releasing;

        private SupplyLimits Limits => Peer == null ? Personal : new(
            (int)Settings.Allowed(Key.Stack, Requested.Stack), (int)Settings.Allowed(Key.Slots, Requested.Slots));

        private bool Attached => Owner && Owner.entity && Owner.entity.IsAttached && Owner.entity.IsOwner &&
            Owner.entity.NetworkId.PackedValue == id && (Peer == null || Owner.entity.IsController(Peer));

        internal void Notify(bool force = false)
        {
            if (Peer == null || !force && sent == Pack.Revision || !Attached || outgoing != null) return;
            Peer.StreamBytes(channel, new Il2CppStructArray<byte>(SupplySnapshot.Encode(id, Pack)));
            TraceSupply($"host snapshot sent used={Pack.Used} stack={Limits.Stack} slots={Limits.Slots}");
            sent = Pack.Revision;
        }

        // The native interaction has already passed the game's checks. It is
        // about to drop the old item, and will apply the replacement afterwards.
        internal bool TryStow(string previous)
        {
            if (releasing || !Attached || outgoing != null || previous != Owner.state.CarryObjectName ||
                !ProgressSource.Ready(Owner) || string.IsNullOrEmpty(previous)) return false;
            var next = SupplyItem.Identify(Owner.pendingCarryObjectNameHost);
            if (next == SupplyKind.None || Limits.Slots <= 1) return false;
            if (Pack.Displaced(previous) >= 0) return false;
            Pack.Observe(previous);
            if (Pack.Hand != previous || !Pack.CanAdd(next, Limits)) return false;
            outgoing = previous;
            return true;
        }

        internal bool Accepts(string name, uint revision) => outgoing == null && Pack.Revision == revision &&
            Pack.MatchesHand(Owner.state.CarryObjectName) && Pack.CanStack(name, Limits) && SwitchingAllowed(Owner);

        // After the world pickup succeeds, commit the count and the new
        // hand in one snapshot. A pickup is not a manual slot switch.
        internal void Collect(string name)
        {
            int slot = Pack.AddCopy(name);
            if (slot != Pack.Active) Equip(slot);
            Notify();
        }

        internal void Switch(int slot, uint revision)
        {
            var limits = Limits;
            if (!Attached || outgoing != null || revision != Pack.Revision || limits.Slots < 2 ||
                slot < 0 || slot >= limits.Slots || slot == Pack.Active || Pack[slot].Count == 0 ||
                Pack.Used > limits.Slots || !SwitchingAllowed(Owner) || Time.time < nextSwitch ||
                Owner.state.CarryObjectName != Pack.Hand || Pack.Active < 0) return;
            Equip(slot);
        }

        private void Equip(int slot)
        {
            string name = Pack[slot].Name;
            // The existing Bolt callback updates the prop, native item icon,
            // action binding and other players' view of the selected item.
            Owner.state.CarryObjectName = name;
            if (Owner.state.CarryObjectName != name) return;
            Pack.Select(slot);
            nextSwitch = Time.time + Math.Max(.1f, Owner.delayCarryObject);
            emptySince = -1;
        }

        private bool Release(int slot, bool attached, bool ready)
        {
            string name = Pack[slot].Name;
            var game = InGameHelpers.singleton;
            if (attached) position = game.GetObjectDropPosition(Owner.gameObject);
            // The native helper also runs BeforeDrop. A reserve release is
            // never the swap that hook is looking for.
            releasing = true;
            try
            {
                if (!game.CreateDroppedObject(game.GetPrefabId(name), position, name, attached ? Owner.entity : null,
                    !ready, null)) return false;
            }
            finally { releasing = false; }
            Pack.RemoveCopy(slot);
            return true;
        }

        internal bool Update(bool force = false)
        {
            bool attached = Attached;
            bool ready = attached && ProgressSource.Ready(Owner);
            var limits = Limits;
            string held = attached ? Owner.state.CarryObjectName : null;
            if (outgoing != null)
            {
                // Keep the old icon selected until Bolt commits the new hand.
                // A cancelled request leaves the old hand exactly as it was.
                if (ready && (held == outgoing || string.IsNullOrEmpty(held)) &&
                    !string.IsNullOrEmpty(Owner.pendingCarryObjectNameHost)) return true;
                if (held != outgoing) Pack.Stow();
                outgoing = null;
            }
            if (attached)
            {
                position = Owner.transform.position + Vector3.up * .35f;
                int displaced = Pack.Displaced(held);
                if (displaced >= 0 && (!Release(displaced, true, ready) || Pack[displaced].Count > 0)) return true;
                Pack.Observe(held);
                if (!string.IsNullOrEmpty(held) || !ready) emptySince = -1;
                else if (emptySince < 0) emptySince = Time.time;
            }
            int excess = Pack.Excess(limits, ready);
            if (excess >= 0) Release(excess, attached, ready);
            else if (!attached) return false;
            else if (ready && Pack.Active < 0 && Pack.Used > 0 && emptySince >= 0 &&
                Time.time - emptySince >= .35f && SwitchingAllowed(Owner))
            {
                // Let the native plop/drop or pickup finish before taking the
                // next copy. A freshly equipped item is never added twice.
                int slot = Pack.Refill;
                if (slot >= 0) Equip(slot);
            }
            if (ready) Pack.Compact(limits.Slots);
            Notify(force);
            return true;
        }
    }
}

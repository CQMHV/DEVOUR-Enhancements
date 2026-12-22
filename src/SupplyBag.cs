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
        internal SupplyLimits Requested = new(1, 0);
        private Vector3 position = owner.transform.position;
        private int reserved;
        private bool draining;
        private string incoming;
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
            if (draining || releasing || !Attached || outgoing != null || previous != Owner.state.CarryObjectName ||
                !ProgressSource.Ready(Owner) || string.IsNullOrEmpty(previous)) return false;
            var next = Owner.pendingCarryObjectNameHost;
            if (SupplyItem.Identify(next) == SupplyKind.None) return false;
            Pack.Observe(previous);
            if (Pack.Hand != previous || (reserved = Pack.Destination(Limits)) < 0) return false;
            outgoing = previous;
            incoming = next;
            return true;
        }

        internal bool Accepts(string name, uint revision) => !draining && outgoing == null && Pack.Revision == revision &&
            Pack.MatchesHand(Owner.state.CarryObjectName) && Pack.CanStack(name, Limits) && SwitchingAllowed(Owner);

        internal void Collect(string name)
        {
            int destination = Pack.Destination(Limits);
            Owner.state.CarryObjectName = name;
            Pack.Exchange(name, destination);
            Notify();
        }

        internal void Switch(int slot, uint revision, bool allowDrop)
        {
            var limits = Limits;
            if (!Attached || draining || outgoing != null || revision != Pack.Revision ||
                slot < 0 || slot >= limits.Slots || Pack.Used > limits.Slots ||
                !SwitchingAllowed(Owner) || !Pack.MatchesHand(Owner.state.CarryObjectName)) return;
            string name = Pack[slot].Name;
            if (name == Pack.Hand) return;
            if (name == null)
            {
                Owner.state.CarryObjectName = "";
                if (string.IsNullOrEmpty(Owner.state.CarryObjectName)) Pack.Exchange(null, slot);
                return;
            }

            int destination = Pack.Destination(limits, slot);
            if (destination < 0 && (!allowDrop || (Peer == null ? !Settings.Flag(Key.DropOnSwitch) :
                Settings.Allowed(Key.DropOnSwitch, 1) == 0))) return;
            Owner.state.CarryObjectName = name;
            if (Owner.state.CarryObjectName != name) return;
            if (destination >= 0)
            {
                Pack.Exchange(name, destination, slot);
                return;
            }

            // A split stack cannot free its own slot. Only commit the
            // withdrawal if the original hand actually spawned in the world.
            bool dropped = false;
            try { dropped = Spawn(Pack.Hand, true, true); }
            finally { if (!dropped) Owner.state.CarryObjectName = Pack.Hand; }
            if (!dropped) return;
            Pack.Observe(null);
            Pack.Exchange(name, slot, slot);
        }

        private bool Spawn(string name, bool attached, bool ready)
        {
            var game = InGameHelpers.singleton;
            if (attached) position = game.GetObjectDropPosition(Owner.gameObject);
            // The native helper also runs BeforeDrop. A reserve release is
            // never the swap that hook is looking for.
            releasing = true;
            try
            {
                return game.CreateDroppedObject(game.GetPrefabId(name), position, name, attached ? Owner.entity : null,
                    !ready, null);
            }
            finally { releasing = false; }
        }

        private bool Release(int slot, bool attached, bool ready)
        {
            if (!Spawn(Pack[slot].Name, attached, ready)) return false;
            Pack.RemoveCopy(slot);
            return true;
        }

        internal void BeginDrop()
        {
            // KnockoutDropObject prioritizes the pending native replacement.
            // The suppressed drop of the previous hand must still be returned.
            if (outgoing != null && Owner.pendingCarryObjectNameHost == incoming)
            {
                Pack.Exchange(incoming, reserved);
                outgoing = incoming = null;
            }
            if (Pack.Used > 0) draining = true;
        }

        internal bool Update(bool force = false)
        {
            bool attached = Attached;
            bool ready = attached && !Owner.IsCrawling() && !Owner.IsBeingKnockedOut() && !Owner.IsBeingCarried();
            var limits = Limits;
            string held = attached ? Owner.state.CarryObjectName : null;
            if (outgoing != null)
            {
                // Identical animals have the same Bolt name. The accepted
                // native pickup still represents a second physical object.
                bool identical = incoming == outgoing;
                if (ready && !identical && (held == outgoing || string.IsNullOrEmpty(held)) &&
                    !string.IsNullOrEmpty(Owner.pendingCarryObjectNameHost)) return true;
                if (identical || held != outgoing) Pack.Exchange(held, reserved);
                // No Bolt property change means OnCarryObjectName cannot
                // clear the host lock for a second animal with the same name.
                if (identical && attached && held == incoming && Owner.pendingCarryObjectNameHost == incoming)
                    Owner.pendingCarryObjectNameHost = null;
                outgoing = incoming = null;
            }
            if (attached)
            {
                position = Owner.transform.position + Vector3.up * .35f;
                Pack.Observe(held);
            }
            if (!ready && Pack.Used > 0) draining = true;
            int excess = Pack.Excess(limits, ready && !draining);
            if (excess >= 0) Release(excess, attached, ready && !draining);
            if (Pack.Used == 0)
            {
                draining = false;
                if (!attached) return false;
            }
            if (ready) Pack.Compact(limits.Slots);
            Notify(force);
            return true;
        }
    }
}

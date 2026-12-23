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
        internal bool Releasing => releasing;
        private Vector3 position = owner.transform.position;
        private int reserved;
        private bool draining;
        private string incoming;
        private uint sent;
        private string outgoing;
        private bool releasing;

        private SupplyLimits Limits => Peer == null ? Personal : new(
            (int)Settings.Allowed(Key.Stack, Requested.Stack), (int)Settings.Allowed(Key.Slots, Requested.Slots));

        private bool Attached => Owner && OwnsPlayer(Owner.entity, Peer) && Owner.entity.NetworkId.PackedValue == id;
        private SupplyRequest approved;
        private string expected;
        private float deadline;

        private void Approve(SupplyRequest frame, string name, int destination)
        {
            approved = frame;
            expected = name;
            reserved = destination;
            deadline = Time.unscaledTime + 5;
            Peer.StreamBytes(channel, new Il2CppStructArray<byte>(frame.Encode()));
            TraceSupply($"host approved hand action={frame.Action}");
        }

        // The guest owns the player state. Keep stock reserved until Bolt
        // replicates the approved hand, even if a duplicate request arrives.
        private bool ResolveApproval(bool attached, bool ready, string held)
        {
            if (approved == default) return true;
            bool pickup = approved.Action == SupplyRequest.Pickup;
            if (attached && (string.IsNullOrEmpty(held) ? null : held) == expected)
            {
                if (reserved < 0)
                {
                    if (!Spawn(Pack.Hand, attached, ready)) return false;
                    Pack.Observe(null);
                }
                int take = pickup || expected == null ? -1 : (int)approved.Item;
                Pack.Exchange(expected, reserved < 0 ? take : reserved, take);
                TraceSupply("host confirmed guest hand");
            }
            else
            {
                if (ready && Pack.MatchesHand(held) && Time.unscaledTime < deadline) return false;
                if (pickup && !Spawn(expected, attached, ready)) return false;
                sent = 0;
                TraceSupply("host cancelled unconfirmed hand");
            }
            approved = default;
            expected = null;
            return true;
        }

        internal void Notify(bool force = false)
        {
            if (Peer == null || approved != default || !force && sent == Pack.Revision || !Attached || outgoing != null) return;
            Peer.StreamBytes(channel, new Il2CppStructArray<byte>(SupplySnapshot.Encode(id, Pack)));
            TraceSupply($"host snapshot sent used={Pack.Used} stack={Limits.Stack} slots={Limits.Slots}");
            sent = Pack.Revision;
        }

        // The native interaction has already passed the game's checks. It is
        // about to drop the old item, and will apply the replacement afterwards.
        internal bool TryStow(string previous)
        {
            if (approved != default || draining || releasing || !Attached || outgoing != null || previous != Owner.state.CarryObjectName ||
                !ProgressSource.Ready(Owner) || string.IsNullOrEmpty(previous)) return false;
            var next = Owner.pendingCarryObjectNameHost;
            if (SupplyItem.Identify(next) == SupplyKind.None) return false;
            Pack.Observe(previous);
            if (Pack.Hand != previous || (reserved = Pack.Destination(Limits)) < 0) return false;
            outgoing = previous;
            incoming = next;
            return true;
        }

        internal bool Accepts(string name, uint revision) => approved == default && !draining && outgoing == null && Pack.Revision == revision &&
            Pack.MatchesHand(Owner.state.CarryObjectName) && Pack.CanStack(name, Limits) && SwitchingAllowed(Owner);

        internal void Collect(string name, SupplyRequest frame)
        {
            int destination = Pack.Destination(Limits);
            if (Peer != null && name != Pack.Hand)
            {
                Approve(frame, name, destination);
                return;
            }
            if (Peer == null) Owner.state.CarryObjectName = name;
            Pack.Exchange(name, destination);
            Notify();
        }

        internal void Switch(SupplyRequest frame)
        {
            int slot = (int)frame.Item;
            var limits = Limits;
            if (!Attached || approved != default || draining || outgoing != null || frame.Revision != Pack.Revision ||
                slot < 0 || slot >= limits.Slots || Pack.Used > limits.Slots ||
                !SwitchingAllowed(Owner) || !Pack.MatchesHand(Owner.state.CarryObjectName)) return;
            string name = Pack[slot].Name;
            if (name == Pack.Hand) return;
            if (name == null)
            {
                if (Peer != null) { Approve(frame, null, slot); return; }
                Owner.state.CarryObjectName = "";
                if (string.IsNullOrEmpty(Owner.state.CarryObjectName)) Pack.Exchange(null, slot);
                return;
            }

            int destination = Pack.Destination(limits, slot);
            if (destination < 0 && (!frame.DropOnSwitch || (Peer == null ? !Settings.Flag(Key.DropOnSwitch) :
                Settings.Allowed(Key.DropOnSwitch, 1) == 0))) return;
            if (Peer != null) { Approve(frame, name, destination); return; }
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
            if (!ResolveApproval(attached, ready, held)) return true;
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
            bool retain = ready || attached && KeepInventory(Owner);
            if (!retain && Pack.Used > 0) draining = true;
            if (ready && !draining) Pack.Repack(limits);
            int excess = Pack.Excess(limits, retain && !draining);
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

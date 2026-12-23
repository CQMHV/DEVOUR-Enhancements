// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;
using static Devour.Enhancements.RescueAction;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    private const string Aid = "SurvivalFirstAid";
    private sealed class RescueClock
    {
        private float last = Time.time;
        internal float Work { get; private set; }
        // UdpConnection.UpdatePing reports smoothed round-trip seconds. Only
        // credit the first valid start, never a retry or a client's progress.
        internal void StartRemote(NolanBehaviour actor, float age, float rtt)
        {
            if (!float.IsFinite(rtt) || rtt <= 0) return;
            last -= Math.Min(age, Math.Min(.25f, rtt * .5f)) * Time.timeScale;
            Advance(actor);
        }

        internal void Advance(NolanBehaviour actor)
        {
            float elapsed = Time.time - last;
            last = Time.time;
            if (elapsed <= 0 || Work >= 1) return;
            var perks = actor.nolanPerkController;
            bool Has(string key) => perks && perks.HasPerk(key);
            float rate = Supplies.RescueRate(Has("PERK_FIELD_MEDIC"),
                Has("PERK_TEAM_LEADER") && InGameHelpers.singleton.IsPlayerNearby(actor.gameObject, null),
                Has("PERK_UNDER_PRESSURE") && InGameHelpers.singleton.IsLastPlayerAlive(actor.gameObject));
            Work = Math.Min(1, Work + elapsed * rate);
        }
    }

    // One active pickup or terminal receipt per player. Never restart a clock on retransmit.
    private sealed class RescueSession
    {
        internal NolanBehaviour Actor;
        internal BoltConnection Peer;
        internal RescueFrame Frame;
        internal readonly RescueClock Clock = new();
        internal readonly float Deadline = Time.unscaledTime + 20;
        internal Vector3 Position;
        internal bool Finishing;
        internal bool Returning;
    }

    private static readonly Dictionary<ulong, RescueSession> rescues = new();
    private static RescueFrame attempt;
    private static nint rescueServer;
    private static uint sequence;
    private static RescueClock preview;
    private static float retryAt, abandonAt;
    private static string savedHand;
    private static NolanBehaviour rescuer;
    private static ProgressValue? rescueRing;
    internal static ProgressValue? RescueProgress(NolanBehaviour owner) => owner && owner == rescuer ? rescueRing : null;

    private static void RestoreHand()
    {
        if (savedHand != null && rescuer && OwnsPlayer(rescuer.entity, null) &&
            (rescuer.state.CarryObjectName == Aid || string.IsNullOrEmpty(rescuer.state.CarryObjectName)))
            rescuer.state.CarryObjectName = savedHand;
        savedHand = null;
    }

    private static void ResetRescue()
    {
        RestoreHand();
        rescues.Clear();
        rescueServer = 0;
        attempt = default;
        rescuer = null;
        rescueRing = null;
        kit = null;
        preview = null;
    }

    private static bool Eligible(NolanBehaviour actor, BoltConnection peer) =>
        actor && actor.m_Survival == match && OwnsPlayer(actor.entity, peer) && CanRescue(actor) &&
        (peer == null ? Settings.Flag(Key.Rescue) : Settings.Allowed(Key.Rescue, 1) != 0);

    private static bool StandingTeammate(NolanBehaviour p) =>
        Object.FindObjectsOfType<CharacterLoader>().Any(c => c && c.behaviour && c.behaviour != p &&
            c.entity && c.entity.IsAttached && ProgressSource.Ready(c.behaviour));

    private static void ReceiveRescue(BoltConnection peer, RescueFrame frame)
    {
        if (!Authority)
        {
            if (peer.Pointer == rescueServer && peer.Pointer == BoltNetwork.Server?.Pointer) AcceptReceipt(frame);
            return;
        }
        if (frame.Action > Finish) return;
        var entity = BoltNetwork.FindEntity(new NetworkId(frame.Player));
        if (!OwnsPlayer(entity, peer)) return;
        var actor = entity.GetComponent<NolanBehaviour>();
        if (actor && actor != local && actor.entity == entity) HandleRescue(actor, peer, frame);
    }

    private static void Reply(RescueSession session, RescueAction action)
    {
        session.Frame = session.Frame with { Action = action };
        if (session.Peer == null) AcceptReceipt(session.Frame);
        else if (session.Actor && OwnsPlayer(session.Actor.entity, session.Peer))
            session.Peer.StreamBytes(channel, new Il2CppStructArray<byte>(session.Frame.Encode()));
    }

    private static void HandleRescue(NolanBehaviour actor, BoltConnection peer, RescueFrame request)
    {
        if (rescues.TryGetValue(request.Player, out var prior) && prior.Actor == actor &&
            prior.Peer?.Pointer == peer?.Pointer)
        {
            if (request.Attempt == prior.Frame.Attempt)
            {
                if (request.Kit != prior.Frame.Kit || request.BeganAt != prior.Frame.BeganAt) return;
                if (prior.Frame.Action != Started) Reply(prior, prior.Frame.Action);
                else if (request.Action == Cancel) ReleaseKit(prior);
                else if (request.Action == Finish)
                {
                    prior.Finishing = true;
                    AdvanceSession(prior);
                }
                else Reply(prior, Started);
                return;
            }
            if (!RoomClock.Newer(request.Attempt, prior.Frame.Attempt)) return;
        }
        if (request.Action == Finish) return;
        var session = new RescueSession { Actor = actor, Peer = peer, Frame = request, Position = actor.transform.position };
        float age = 0;
        if (request.Action == Begin && peer != null && (!RoomClock.TryNow(out int now) ||
            !RoomClock.TryAge(request.BeganAt, now, out age, SupplyRequest.WindowMs)))
        {
            // A stale start must not release the kit in a live attempt.
            if (prior?.Frame.Action != Started) rescues[request.Player] = session;
            Reply(session, Rejected);
            return;
        }
        if (prior?.Frame.Action == Started && !ReleaseKit(prior)) return;
        rescues[request.Player] = session;
        if (request.Action == Cancel) { Reply(session, Cancelled); return; }
        if (Time.time >= nextScan || !world.ContainsKey(request.Kit)) Scan();
        var item = world.GetValueOrDefault(request.Kit);
        if (!Eligible(actor, peer) || !item || item.prefabName != Aid || !CanReachKit(actor, item) ||
            !item.m_BoltEntity.IsOwner || !StandingTeammate(actor) || !claimed.Add(request.Kit))
        {
            Reply(session, Rejected);
            return;
        }

        if (peer != null) session.Clock.StartRemote(actor, age, peer.PingNetwork);

        // Same split as a backpack pickup: host removes the world entity,
        // only the owner writes the actual Bolt hand. Never stow in a bag slot.
        try { BoltNetwork.Destroy(item.m_BoltEntity.gameObject); }
        catch { claimed.Remove(request.Kit); Reply(session, Rejected); throw; }
        Reply(session, Started);
    }

    private static bool ReleaseKit(RescueSession session)
    {
        session.Returning = true;
        var actor = session.Actor;
        bool attached = actor && OwnsPlayer(actor.entity, session.Peer);
        var game = InGameHelpers.singleton;
        if (attached) session.Position = game.GetObjectDropPosition(actor.gameObject);
        if (!game.CreateDroppedObject(game.GetPrefabId(Aid), session.Position, Aid,
            attached ? actor.entity : null, false, null)) return false;
        Reply(session, Cancelled);
        return true;
    }

    private static void AdvanceSession(RescueSession session)
    {
        var p = session.Actor;
        if (session.Returning || Time.unscaledTime >= session.Deadline || !Eligible(p, session.Peer) ||
            p.entity.NetworkId.PackedValue != session.Frame.Player)
        {
            ReleaseKit(session);
            return;
        }
        session.Position = p.transform.position;
        session.Clock.Advance(p);
        if (!session.Finishing || session.Clock.Work < 1 || p.state.CarryObjectName != Aid) return;
        if (!StandingTeammate(p)) { ReleaseKit(session); return; }
        var ev = ReviveEvent.Create(GlobalTargets.Everyone);
        ev.Player = p.entity;
        ev.Reviver = p.entity;
        ev.Send();
        Reply(session, Completed);
    }

    private static void AcceptReceipt(RescueFrame receipt)
    {
        if (attempt == default || receipt with { Action = attempt.Action } != attempt) return;
        if (receipt.Action == Started && attempt.Action == Begin && rescuer && OwnsPlayer(rescuer.entity, null))
        {
            savedHand = rescuer.state.CarryObjectName ?? "";
            rescuer.state.CarryObjectName = Aid;
            attempt = receipt;
        }
        else if (receipt.Action is Completed or Cancelled or Rejected && attempt.Action is Begin or Started or Finish or Cancel)
        {
            RestoreHand();
            attempt = receipt;
            rescueRing = receipt.Action == Completed ? new ProgressValue(ProgressKind.Rescue, 1) : null;
        }
    }

    private static void SendRescue(RescueAction action)
    {
        attempt = attempt with { Action = action };
        retryAt = Time.unscaledTime + .5f;
        if (Authority) HandleRescue(rescuer, null, attempt);
        else if (channel != null && BoltNetwork.Server is { } server)
            server.StreamBytes(channel, new Il2CppStructArray<byte>(attempt.Encode()));
    }

    private static void TickRescue(NolanBehaviour player)
    {
        if (Authority)
            foreach (var session in rescues.Values)
                if (session.Frame.Action == Started) AdvanceSession(session);

        rescueRing = null;
        if (rescuer != player || player && player.entity && attempt != default && player.entity.NetworkId.PackedValue != attempt.Player)
        {
            if (!player) return;
            RestoreHand();
            attempt = default;
            rescuer = player;
            kit = null;
            nextSearch = 0;
        }
        if (!player || !OwnsPlayer(player.entity, null)) return;
        // A lost terminal receipt must not leave the owner holding a temporary kit forever.
        if (attempt.Action is Begin or Started or Finish or Cancel &&
            (Time.unscaledTime >= abandonAt || (Authority ? rescueServer != 0 : BoltNetwork.Server?.Pointer != rescueServer)))
        {
            RestoreHand();
            attempt = attempt with { Action = Rejected };
        }
        bool enabled = (Authority || Settings.HasHostRules) && Eligible(player, null) &&
            player.gameUI && !player.gameUI.UIOpen() && Application.isFocused;
        bool held = enabled && player.devourInput && player.devourInput.GetButton("Action");
        if (attempt.Action == Finish)
        {
            if (!player.IsCrawling()) { RestoreHand(); attempt = default; return; }
            rescueRing = new(ProgressKind.Rescue, .99f);
            if (Time.unscaledTime >= retryAt) SendRescue(Finish);
            return;
        }
        if (attempt.Action == Cancel)
        {
            if (Time.unscaledTime >= retryAt) SendRescue(Cancel);
            return;
        }
        if (attempt.Action is Completed or Rejected or Cancelled)
        {
            if (held || attempt.Action == Completed && player.IsCrawling()) return;
            attempt = default;
            kit = null;
            nextSearch = 0;
        }
        if (attempt.Action is Started or Begin)
        {
            if (!held || attempt.Action == Started && player.state.CarryObjectName != Aid)
            {
                SendRescue(Cancel);
                return;
            }
            preview.Advance(player);
            rescueRing = new(ProgressKind.Rescue, Math.Min(.99f, preview.Work));
            if (attempt.Action == Begin)
            {
                if (Time.unscaledTime >= retryAt) SendRescue(Begin);
            }
            else if (preview.Work >= 1) SendRescue(Finish);
            return;
        }
        if (!enabled) return;
        if (Time.time >= nextSearch)
        {
            nextSearch = Time.time + .15f;
            if (Time.time >= nextScan) Scan();
            kit = world.Values.Where(i => i && i.prefabName == Aid && CanReachKit(player, i) &&
                !claimed.Contains(i.m_BoltEntity.NetworkId.PackedValue))
                .OrderBy(i => (i.transform.position - player.transform.position).sqrMagnitude).FirstOrDefault();
        }
        if (!kit || !CanReachKit(player, kit)) return;
        rescueRing = new(ProgressKind.Rescue, 0);
        if (!held) return;
        int stamp = 0;
        rescueServer = Authority ? IntPtr.Zero : BoltNetwork.Server?.Pointer ?? IntPtr.Zero;
        if (!Authority && (rescueServer == 0 || channel == null || !RoomClock.TryNow(out stamp))) return;
        abandonAt = Time.unscaledTime + 25;
        preview = new();
        attempt = new(Begin, player.entity.NetworkId.PackedValue, kit.m_BoltEntity.NetworkId.PackedValue,
            RoomClock.Next(ref sequence), stamp);
        SendRescue(Begin);
    }
}

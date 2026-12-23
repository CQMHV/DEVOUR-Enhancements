// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using BehaviorDesigner.Runtime.Tasks.UltimateCharacterController;
using TaskStatus = BehaviorDesigner.Runtime.Tasks.TaskStatus;
using Devour.Enhancements;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using Photon.Realtime;
using UdpKit;
using UdpKit.Platform.Photon;
using UnityEngine;
using Object = UnityEngine.Object;

internal static partial class SupplyTests
{
    private static void Network(Action<bool, string> check, Action start, Drop drop,
        Action<BoltConnection, UdpStreamData> receive, StartGrab<StartStopDemonKnockoutAbility> demonGrab,
        CanInteract can, Func<SurvivalInteractable, GameObject, bool> interact)
    {
        var old = (PhotonPoller._instance, BoltNetwork.Server, Plugin.Options, Physics.Obstacle);
        var config = new ConfigFile();
        using var host = Plugin.Options = new Settings(config);
        using var guest = new Settings(new ConfigFile());
        var room = new Room(64) { Players = { [1] = new(1), [2] = new(2) } };
        var client = new LoadBalancingClient { CurrentRoom = room, LocalPlayer = room.Players[1] };
        PhotonPoller._instance = new PhotonPoller { LoadBalancerClient = client };
        BoltNetwork.IsSinglePlayer = false;
        BoltNetwork.IsServer = true;
        var peer = new BoltConnection();
        var stranger = new BoltConnection();
        var server = BoltNetwork.Server = new BoltConnection();
        var owner = Character(201, new Survival());
        var other = Character(202, owner.m_Survival);
        other.entity.IsOwner = false;
        other.entity.Source = peer;
        const ulong id = 202;
        var gas = Ground(411, Oil);
        var kit = Ground(412, Kit);
        var raised = Ground(413, Oil);
        var fellow = new CharacterLoader { entity = owner.entity, behaviour = owner };
        Object.Scene = [owner.entity, other.entity, fellow, gas, kit, raised];
        void Tick(NolanBehaviour player, float dt = .25f)
        {
            Time.time += dt;
            Time.unscaledTime = Time.time;
            SurvivalTools.Tick(player);
        }
        start();
        host.PollRules(1);
        Tick(owner);
        other.state.CarryObjectName = Pig;
        var request = new SupplyRequest(SupplyRequest.Sync, id, 0, Three, 0, 0, 0, HandObservation.Unknown);
        uint serial = 0;
        int Now() => client.LoadBalancingPeer.timeInt;
        void Deliver(SupplyRequest frame, BoltConnection from = null)
            => receive(from ?? peer, new(BoltNetwork.Channel, new Il2CppStructArray<byte>(frame.Encode())));
        SupplyRequest Send(SupplyRequest frame, BoltConnection from = null)
        {
            var sent = frame with { Sequence = ++serial, SentAt = Now() };
            Deliver(sent, from);
            return sent;
        }
        SupplyInventory Last()
        {
            if (!SupplySnapshot.TryRead(peer.Sent.Last().Data.Data, id, 0, out var pack, out _)) throw new Exception("host snapshot invalid");
            return pack;
        }
        check(host[Key.Stack] == 1 && host[Key.Slots] == 0 &&
            host.Allowed(Key.Stack, 21) == 21 && host.Allowed(Key.Slots, 10) == 10,
            "one-slot host allows ten guest slots and unlimited stacks");
        var protect = request with { Action = SupplyRequest.Protection, Item = 1 };
        var policy = (ConfigEntry<Policy>)config.Entries[("HostRules", "InstantImmunity")];
        var gradualPolicy = (ConfigEntry<Policy>)config.Entries[("HostRules", "NonInstantImmunity")];
        var demon = new SurvivalDemonBehaviour { entity = new BoltEntity { IsAttached = true }, victim = other.entity };
        var grip = new StartStopDemonKnockoutAbility();
        other.gameObject.Component = other;
        grip.m_Start.Value = true;
        grip.m_ChasedPlayer.Value = other.gameObject;
        grip.m_CharacterLocomotion.Component = demon;
        var gripStatus = TaskStatus.Running;
        var gradual = protect with { Item = (ulong)ProtectionFlags.Gradual };
        var trigger = new HoldPlayerTrigger { behaviour = demon, playersInsideTrigger = { other.gameObject } };
        var exiting = new Collider { gameObject = other.gameObject };
        var slowPolicy = (ConfigEntry<Policy>)config.Entries[("HostRules", "SlowImmunity")];
        Send(protect with { Item = (ulong)ProtectionFlags.Slow });
        slowPolicy.Value = Policy.Disabled;
        SurvivalTools.ExitGrip(trigger, exiting);
        check(demon.victim == other.entity, "host can forbid guest restraint escape");
        slowPolicy.Value = Policy.Free;
        SurvivalTools.ExitGrip(trigger, exiting);
        check(!demon.victim && !SurvivalTools.ImmuneToInstant(other), "guest escape leaves instant damage intact");
        demon.victim = other.entity;
        Send(gradual, stranger);
        check(demonGrab(grip, ref gripStatus), "cannot request another player's timed protection");
        Send(gradual);
        gradualPolicy.Value = Policy.Disabled;
        check(demonGrab(grip, ref gripStatus) && demon.victim, "room rule can forbid restraint immunity");
        gradualPolicy.Value = Policy.Free;
        check(!demonGrab(grip, ref gripStatus) && !demon.victim && !SurvivalTools.ImmuneToInstant(other),
            "guest avoids restraint knockout without gaining boss immunity");
        Send(protect with { Item = 0 });
        Send(protect, stranger);
        check(!SurvivalTools.ImmuneToInstant(other), "only the controlling peer can opt in");
        Send(protect);
        check(SurvivalTools.ImmuneToInstant(other) && !SurvivalTools.ImmuneToInstant(owner), "independent guest immunity");
        demon.victim = other.entity;
        check(demonGrab(grip, ref gripStatus) && demon.victim == other.entity,
            "guest instant immunity alone cannot prevent timed restraint damage");
        policy.Value = Policy.Disabled;
        check(!SurvivalTools.ImmuneToInstant(other), "host restriction takes effect immediately");
        policy.Value = Policy.Free;
        other.entity.Source = stranger;
        check(!SurvivalTools.ImmuneToInstant(other), "protection cannot transfer to another peer");
        other.entity.Source = peer;
        check(!SurvivalTools.ImmuneToInstant(other), "returning control cannot reactivate a revoked grant");
        Send(protect);
        other.entity.IsAttached = false;
        Tick(owner);
        other.entity.IsAttached = true;
        check(!SurvivalTools.ImmuneToInstant(other), "reattaching the same entity requires a fresh protection request");
        var granted = Send(protect);
        Send(protect with { Item = 0 });
        Deliver(granted);
        check(!SurvivalTools.ImmuneToInstant(other), "guest opt-out survives an older grant");
        Send(protect);
        Tick(owner, 7);
        check(!SurvivalTools.ImmuneToInstant(other), "stale guest protection expires");
        other.entity.Source = null;
        Send(request);
        other.entity.Source = peer;
        Send(request, stranger);
        Send(request with { Player = 201 });
        Send(request with { Limits = new(3, 50) });
        check(peer.Sent.Count == 0 && stranger.Sent.Count == 0, "foreign controllers and invalid limits rejected");
        var initialLimits = Send(request);
        check(peer.Sent.Count == 1 && Last().Hand == Pig, "one reply to authorized owner, independent of host's empty backpack");
        other.pendingCarryObjectNameHost = Oil;
        check(!drop(Pig, other.entity, false, null), "modded guest can stow a pig");
        Tick(owner);
        other.state.CarryObjectName = Oil;
        other.pendingCarryObjectNameHost = null;
        Tick(owner);
        var snapshot = Last();
        check(snapshot.Used == 1 && snapshot.Hand == Oil && snapshot[0].Name == Pig, "remote pickup committed after native acceptance");
        Send(request);
        Deliver(initialLimits with { Limits = new(1, 0) });
        Send(request with { Action = SupplyRequest.Pickup, Item = 411, Revision = snapshot.Revision, Limits = new(1, 0) });
        Tick(owner);
        check(InGameHelpers.Drops.Count == 0 && Last()[0].Name == Pig && Last().Revision == snapshot.Revision &&
            BoltNetwork.Destroyed.Count == 0, "neither a stale settings packet nor a hand command can reduce capacity");
        Send(protect with { Item = (ulong)ProtectionFlags.Keep });
        other.Crawling = true;
        Tick(owner);
        Tick(owner, 6.1f);
        Send(protect with { Item = 0 });
        Tick(owner);
        check(InGameHelpers.Drops.Count == 0 && Last()[0].Name == Pig,
            "no setting refresh or opt-out can start draining an already retained backpack");
        other.Crawling = false;
        Tick(owner);
        var pickup = request with { Action = SupplyRequest.Pickup, Item = 411, Revision = snapshot.Revision };
        Physics.Obstacle = _ => new BoxCollider();
        Send(pickup);
        Physics.Obstacle = null;
        check(BoltNetwork.Destroyed.Count == 0, "host rechecks line of sight");
        other.state.Reviving = owner.entity;
        Send(pickup);
        other.state.Reviving = null;
        other.pendingPlopObject = true;
        Send(pickup);
        other.pendingPlopObject = false;
        check(BoltNetwork.Destroyed.Count == 0 && Last()[1].Count == 0,
            "a delayed request cannot take an item during a revival or placement");
        Deliver(pickup with { Sequence = ++serial, SentAt = Now() - SupplyRequest.WindowMs });
        check(BoltNetwork.Destroyed.Count == 0, "expired pickup never touches the world");
        Deliver(Send(pickup));
        check(Last()[1].Count == 1 && BoltNetwork.Destroyed.Count == 1, "duplicate request consumes one physical pickup");
        var select = request with { Action = SupplyRequest.Select, Item = 0, Revision = snapshot.Revision };
        Send(select);
        check(other.state.CarryObjectName == Oil, "stale slot request cannot select changed stock");
        select = select with { Revision = Last().Revision };
        Send(select, stranger);
        check(other.state.CarryObjectName == Oil, "another connection cannot select our slot");
        foreach (var action in new[] { other.survivalPlopLongInteractable, other.manorFountainInteractable, other.manorShrineSoilInteractable })
        {
            action.IsLongInteracting = true;
            Send(select);
            check(other.state.CarryObjectName == Oil, "long interaction keeps the previous hand");
            action.IsLongInteracting = false;
        }
        other.state.Reviving = owner.entity;
        Send(select);
        check(other.state.CarryObjectName == Oil, "cannot switch midway through a revival");
        other.state.Reviving = null;
        var selection = Send(select);
        check(other.state.CarryObjectName == Oil && SupplyRequest.TryRead(peer.Sent.Last().Data.Data, out var approval) &&
            approval == selection, "host approves only, without writing remote Bolt state");
        other.state.CarryObjectName = Pig;
        Tick(owner);
        check(Last().Hand == Pig && Last()[1].Count == 2 && other.state.CarryObjectName == Pig,
            "server changes the hand without spending a copy");
        var selected = peer.Sent.Last();
        // The controller's view is not the host's camera. Only the remote
        // character's anchor, stance and inventory belong to this request.
        other.locomotion.LookSource = null;
        owner.locomotion.LookSource.GameObject.transform.position = new(30, 1.6f, 20);
        var nextCan = pickup with { Item = 413, Revision = Last().Revision };
        var shape = raised.gameObject.GetComponent<BoxCollider>();
        raised.transform.position = new(0, 1.35f, 4);
        shape.bounds = new(new(0, 1.64f, 4), new(.7f, .58f, .47f));
        Send(nextCan);
        check(Last().Hand == Pig && Last()[1].Count == 2 && BoltNetwork.Destroyed.Count == 1,
            "a remote pickup too far from the player cannot change the hand");
        raised.transform.position = new(0, 1.35f, 1.3f);
        shape.bounds = new(new(0, 1.64f, 1.3f), new(.7f, .58f, .47f));
        shape.enabled = false;
        Send(nextCan);
        shape.enabled = true;
        var wall = new BoxCollider();
        Physics.Segment = (eye, point) => eye.y + (point.y - eye.y) * (.55f / point.z) < 1.35f ? wall : null;
        var standing = other.Body.bounds;
        other.Body.bounds = new(new(0, .4f, 0), new(.7f, .8f, .7f));
        Send(nextCan);
        check(other.state.CarryObjectName == Pig && Last().Revision == nextCan.Revision && BoltNetwork.Destroyed.Count == 1,
            "disabled pickup boxes and a completely occluded crouched view cannot change the guest hand");
        other.Body.bounds = standing;
        int replies = peer.Sent.Count;
        var acceptedRequest = Send(nextCan);
        Deliver(acceptedRequest);
        Physics.Segment = null;
        check(peer.Sent.Count == replies + 1 && SupplyRequest.TryRead(peer.Sent.Last().Data.Data, out var accepted) &&
            accepted == acceptedRequest && other.state.CarryObjectName == Pig, "one approval per guest pickup");
        other.state.CarryObjectName = Oil;
        Tick(owner);
        check(peer.Sent.Count == replies + 2 && Last().Hand == Oil && Last().Used == 2 &&
            Last()[1].Count == 2 && Last()[0] == new SupplyItem(Pig, 1) && other.state.CarryObjectName == Oil &&
            BoltNetwork.Destroyed.Count == 2 && BoltNetwork.Destroyed.Last() == raised.gameObject,
            "one guest pickup commits count and auto-equip together even just after a manual switch");
        var collected = peer.Sent.Last();
        var unconfirmed = select with { Revision = Last().Revision };
        var reserved = unconfirmed with { Sequence = ++serial, SentAt = Now() - 2000 };
        Deliver(reserved);
        Tick(owner, 3.1f);
        Deliver(reserved);
        check(Last().Hand == Oil && Last()[0].Name == Pig && Last().Revision == unconfirmed.Revision,
            "expired approval cannot spend or duplicate the reserved item");
        Tick(owner);
        Send(select with { Revision = Last().Revision });
        other.state.CarryObjectName = Pig;
        Tick(owner);
        check(other.state.CarryObjectName == Pig && Last()[1].Count == 3, "stored offering can be reselected");
        var cap = (ConfigEntry<Policy>)config.Entries[("HostRules", "Slots")];
        cap.Value = Policy.Cap;
        ((ConfigEntry<float>)config.Entries[("HostValues", "Slots")]).Value = 0;
        Tick(owner);
        Tick(owner);
        Tick(owner);
        check(InGameHelpers.Drops.SequenceEqual([Oil, Oil, Oil]) && Last().Used == 0 && other.state.CarryObjectName == Pig,
            "host live cap returns all extra copies");
        InGameHelpers.Drops.Clear();
        cap.Value = Policy.Free;
        other.pendingCarryObjectNameHost = Kit;
        check(!drop(Pig, other.entity, false, null), "release cap resumes inventory");
        other.state.CarryObjectName = Kit;
        other.pendingCarryObjectNameHost = null;
        Tick(owner);
        other.state.CarryObjectName = "";
        Tick(owner);
        // Reproduce the 1.4.0 lock: a kit is taken and used between host
        // updates. The Bolt hand is still empty so no name callback fires.
        var evidence = request with { Revision = Last().Revision, Hand = HandObservation.Empty };
        other.pendingCarryObjectNameHost = Kit;
        Tick(owner);
        Tick(owner, 4);
        Send(evidence);
        check(other.pendingCarryObjectNameHost == Kit, "leave an in-flight native exchange alone");
        Tick(owner, 2);
        Send(evidence, stranger);
        Send(evidence with { Hand = HandObservation.MatchesSnapshot });
        Deliver(evidence with { Sequence = ++serial, SentAt = Now() - 2500 });
        check(other.pendingCarryObjectNameHost == Kit && Last()[0].Name == Pig,
            "time, foreign, mismatched and pre-timeout observations cannot clear a pickup");
        var fromEmpty = select with { Revision = Last().Revision, Hand = HandObservation.Empty };
        var approvedEmpty = Send(fromEmpty);
        check(other.pendingCarryObjectNameHost == null && InGameHelpers.Drops.Count == 0 &&
            SupplyRequest.TryRead(peer.Sent.Last().Data.Data, out var unlocked) && unlocked == approvedEmpty,
            "unchanged owner and host hands recover on selection without dropping the pack");
        Deliver(approvedEmpty);
        other.state.CarryObjectName = Pig;
        Tick(owner);
        check(Last().Hand == Pig && Last().Used == 0 && other.state.CarryObjectName == Pig,
            "remote empty hand retrieves last slot once even with replay");
        other.pendingCarryObjectNameHost = Kit;
        Tick(owner);
        Tick(owner, 6);
        Send(evidence with { Revision = fromEmpty.Revision, Hand = HandObservation.MatchesSnapshot });
        Send(evidence with { Revision = Last().Revision, Hand = HandObservation.Empty });
        check(other.pendingCarryObjectNameHost == Kit,
            "a nonempty hand requires evidence for the current inventory revision");
        Send(evidence with { Revision = Last().Revision, Hand = HandObservation.MatchesSnapshot });
        check(other.pendingCarryObjectNameHost == null && Last().Hand == Pig && Last().Used == 0 &&
            InGameHelpers.Drops.Count == 0, "matching nonempty hands recover without a second item");
        other.pendingCarryObjectNameHost = Kit;
        check(!drop(Pig, other.entity, false, null), "store animal after retrieval");
        other.state.CarryObjectName = "";
        Tick(owner);
        Tick(owner, 6);
        Send(evidence with { Revision = fromEmpty.Revision });
        check(other.pendingCarryObjectNameHost == null && Last().Hand == null && Last().Used == 1 &&
            Last()[0] == new SupplyItem(Pig, 1) && InGameHelpers.Drops.Count == 0,
            "resync preserves exactly one reserved animal when the incoming kit was used immediately");
        other.state.CarryObjectName = Kit;
        Tick(owner);
        var rapid = Send(select with { Revision = Last().Revision });
        int beforeUse = peer.Sent.Count;
        other.state.CarryObjectName = ""; // Kit -> Pig -> empty in one Bolt interval.
        Tick(owner);
        var proof = rapid with { Action = SupplyRequest.Applied };
        Deliver(proof, stranger);
        Deliver(proof with { Item = 1 });
        Deliver(proof with { Sequence = proof.Sequence - 1 });
        check(peer.Sent.Count == beforeUse, "an unrelated receipt cannot settle a selection");
        Deliver(proof);
        Deliver(proof);
        check(Last().Hand == null && Last().Used == 1 && Last()[0] == new SupplyItem(Kit, 1) &&
            peer.Sent.Count == beforeUse + 1 && InGameHelpers.Drops.Count == 0,
            "a rapid use consumes the approved item once and retains the old hand");
        Send(select with { Revision = Last().Revision });
        other.entity.IsAttached = false;
        Tick(owner);
        Tick(owner);
        check(InGameHelpers.Drops.SequenceEqual([Kit]), "disconnect with unconfirmed hand returns reserve once, native hand remains the game's responsibility");
        InGameHelpers.Drops.Clear();
        other.entity.IsAttached = true;
        other.state.CarryObjectName = Pig;
        Send(request);
        other.pendingCarryObjectNameHost = Oil;
        check(!drop(Pig, other.entity, false, null), "swap in progress before disconnect");
        Tick(owner);
        other.entity.IsAttached = false;
        Tick(owner);
        Tick(owner);
        check(InGameHelpers.Drops.SequenceEqual([Pig]), "disconnect during the exchange releases the outgoing item exactly once");
        InGameHelpers.Drops.Clear();
        other.pendingCarryObjectNameHost = null;
        other.entity.IsAttached = true;
        other.state.CarryObjectName = "";
        other.Crawling = true;
        check(!host.Flag(Key.Rescue) && host.Allowed(Key.Rescue, 1) == 1, "guest rescue independent of host toggle");
        void Rescue(RescueFrame f, BoltConnection from = null) =>
            receive(from ?? peer, new(BoltNetwork.Channel, new Il2CppStructArray<byte>(f.Encode())));
        var begin = new RescueFrame(RescueAction.Begin, id, 412, 1, Now());
        Rescue(begin, stranger);
        Rescue(begin with { Action = RescueAction.Cancel });
        Rescue(begin);
        check(BoltNetwork.Destroyed.Count == 2, "forged and cancelled starts never pick up");
        Rescue(begin with { Attempt = 2, BeganAt = Now() - 5100 });
        check(BoltNetwork.Destroyed.Count == 2, "stale self-revive cannot take the kit");
        peer.PingNetwork = .4f;
        begin = begin with { Attempt = 3, BeganAt = Now() - 220 };
        Rescue(begin);
        other.state.CarryObjectName = Kit;
        Tick(owner, 2);
        Rescue(begin);
        Rescue(begin with { Action = RescueAction.Cancel, Attempt = 1 });
        Rescue(begin with { Action = RescueAction.Finish, Attempt = 4 });
        Rescue(begin with { Attempt = 4, BeganAt = Now() - 5100 });
        check(InGameHelpers.Drops.Count == 0 && RescueFrame.TryRead(peer.Sent.Last().Data.Data, out var refused) &&
            refused.Action == RescueAction.Rejected, "a stale start cannot evict an active rescue");
        Rescue(begin with { Action = RescueAction.Finish });
        Tick(owner, .65f);
        check(ReviveEvent.Sent.Count == 0, "early finish and retries cannot double-count transit");
        Tick(owner, .16f);
        Rescue(begin with { Action = RescueAction.Finish });
        Rescue(begin with { Action = RescueAction.Cancel });
        other.state.CarryObjectName = "";
        check(ReviveEvent.Sent.Count == 1 && ReviveEvent.Sent[0].Player == other.entity &&
            BoltNetwork.Destroyed.Count == 3, "one medkit and one multiplayer self-revive via the revised channel");
        ReviveEvent.Sent.Clear();
        BoltNetwork.Destroyed.Clear();
        var expiredKit = Ground(416, Kit);
        Object.Scene = [owner.entity, other.entity, fellow, expiredKit];
        var abandoned = begin with { Attempt = 4, Kit = 416, BeganAt = Now() };
        Rescue(abandoned);
        Tick(owner, 21);
        Rescue(abandoned with { Action = RescueAction.Finish });
        Rescue(abandoned);
        check(ReviveEvent.Sent.Count == 0 && InGameHelpers.Drops.SequenceEqual([Kit]) &&
            BoltNetwork.Destroyed.Count == 1, "a lost cancel expires once and late finish cannot revive");
        InGameHelpers.Drops.Clear();
        BoltNetwork.Destroyed.Clear();
        other.Crawling = false;
        var hostKit = Ground(414, Kit);
        hostKit.PendingState = hostKit.interactObjectState;
        hostKit.interactObjectState = null;
        var standingGuest = new CharacterLoader { entity = other.entity, behaviour = other };
        Object.Scene = [owner.entity, other.entity, standingGuest, hostKit];
        owner.Crawling = true;
        owner.devourInput.Held = true;
        host.Set(Option.All[(int)Key.Rescue], 1);
        Physics.Obstacle = _ => wall;
        for (int i = 0; i < 20; i++) Tick(owner);
        check(ReviveEvent.Sent.Count == 0 && BoltNetwork.Destroyed.Count == 0, "no self-revive through a wall");
        Physics.Obstacle = _ => hostKit.gameObject.GetComponent<BoxCollider>();
        owner.devourInput.Held = false;
        Tick(owner);
        check(SurvivalTools.RescueProgress(owner) is { Kind: ProgressKind.Rescue, Percent: 0 },
            "untouched kit shows the self progress ring");
        using (var progress = new ProgressSource(host))
        {
            progress.Read(owner);
            check(progress.Self.Any(r => r.Kind == ProgressKind.Rescue && r.Percent == 0), "native self ring receives rescue");
        }
        host.Set(Option.All[(int)Key.KeepInventory], 1);
        owner.state.CarryObjectName = Pig;
        owner.devourInput.Held = true;
        for (int i = 0; i < 6; i++) Tick(owner);
        check(owner.state.CarryObjectName == Kit && SurvivalTools.RescueProgress(owner) is { Percent: > 0 and < 100 },
            "kit occupies the real hand during rescue");
        owner.devourInput.Held = false;
        Tick(owner);
        Tick(owner);
        check(ReviveEvent.Sent.Count == 0 && owner.state.CarryObjectName == Pig && InGameHelpers.Drops.SequenceEqual([Kit]),
            "cancel drops the real kit once and restores the offering");
        InGameHelpers.Drops.Clear();
        BoltNetwork.Destroyed.Clear();
        hostKit = Ground(415, Kit);
        Object.Scene = [owner.entity, other.entity, standingGuest, hostKit];
        owner.nolanPerkController = owner.gameObject.AddComponent<NolanPerkController>();
        owner.nolanPerkController.Applied.Add("PERK_FIELD_MEDIC");
        owner.devourInput.Held = true;
        Tick(owner, .5f);
        Tick(owner, .75f);
        check(ReviveEvent.Sent.Count == 0, "medic takes one second");
        Tick(owner, .26f);
        check(owner.state.CarryObjectName == Pig, "successful self revive restores saved hand");
        host.Set(Option.All[(int)Key.KeepInventory], 0);
        check(ReviveEvent.Sent.Count == 1 && ReviveEvent.Sent[0].Player == owner.entity &&
            BoltNetwork.Destroyed.Single() == hostKit.gameObject, "host holds Action on a visible kit and consumes it once");
        owner.Crawling = owner.devourInput.Held = false;
        Physics.Obstacle = null;
        BoltNetwork.Destroyed.Clear();
        ReviveEvent.Sent.Clear();
        Object.Scene = [owner.entity, other.entity, fellow, kit];
        SurvivalTools.Reset();

        // Replay the actual server snapshot in the other role. The guest cannot
        // display, equip, or change stock without the correct server session.
        Plugin.Options = guest;
        BoltNetwork.IsServer = false;
        other.entity.IsOwner = true;
        other.entity.Source = null;
        client.LocalPlayer = room.Players[2];
        guest.Set(Option.All[(int)Key.Slots], 3);
        guest.Set(Option.All[(int)Key.Stack], 5);
        start();
        Tick(other);
        check(server.Sent.Count == 0 && SupplyBar.Bottom == 0, "silent until host handshake");
        guest.PollRules(2);
        Tick(other);
        check(guest.HasHostRules && server.Sent.Count == 1 &&
            SupplyRequest.TryRead(server.Sent[0].Data.Data, out var sync) &&
            sync.Action == SupplyRequest.Sync && sync.Limits == Three, "guest reports both limits on handshake");
        receive(stranger, selected);
        other.state.CarryObjectName = Pig;
        Tick(other);
        check(SupplyBar.Bottom > 0 && Widget(1, "Quantity").GetComponent<UnityEngine.UI.Text>().text == "…",
            "pending guest slots never treat a non-server message as contents");
        other.state.CarryObjectName = Oil;
        receive(server, selected);
        Tick(other);
        check(SupplyBar.Bottom == 0, "defer mismatched Bolt hand and layout");
        int beforeRefresh = server.Sent.Count;
        Tick(other, .75f);
        check(server.Sent.Count == beforeRefresh, "allow normal hand replication skew");
        Tick(other, .5f);
        check(server.Sent.Count == beforeRefresh + 1 &&
            SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var refresh) &&
            refresh.Action == SupplyRequest.Sync && refresh.Item == 0 && refresh.Limits == Three,
            "stale guest hand requests a snapshot without replaying an action");
        Tick(other);
        check(server.Sent.Count == beforeRefresh + 1, "throttle stale guest refresh");
        other.state.CarryObjectName = Pig;
        Tick(other, 1.25f);
        check(server.Sent.Count == beforeRefresh + 1, "matching hand stops refresh");
        check(SupplyBar.Bottom > 0 && Widget(2, "Quantity").GetComponent<UnityEngine.UI.Text>().text == "×2" &&
            Widget(2, "Item").GetComponent<UnityEngine.UI.Image>().sprite == other.gameUI.heldItemGasolineIcon.GetComponent<UnityEngine.UI.Image>().sprite &&
            ((RectTransform)other.gameUI.heldItemCanvasGroup.transform).anchoredPosition == new Vector2(15, -15),
            "guest sees just the two stored cans, without moving the hand");
        client.LoadBalancingPeer.serverTimeOffsetIsAvailable = false;
        var vanilla = false;
        can(gas, other.gameObject, ref vanilla);
        int beforeClock = server.Sent.Count;
        Input.Digit = KeyCode.Alpha2;
        Tick(other);
        Input.Digit = KeyCode.None;
        check(!vanilla && interact(gas, other.gameObject) && server.Sent.Count == beforeClock && SupplyBar.Bottom > 0,
            "missing clock keeps backpack visible and leaves the native pickup path intact");
        client.LoadBalancingPeer.serverTimeOffsetIsAvailable = true;
        var prompt = new GameObject("message", typeof(RectTransform));
        var monitor = prompt.AddComponent<Opsive.UltimateCharacterController.UI.SurvivalMessageMonitor>();
        var group = other.gameUI.messageMonitorCanvasGroup = prompt.AddComponent<CanvasGroup>();
        group.Component = monitor;
        monitor.m_Ability = new() { IsActive = true };
        monitor.m_LongInteractIcon = prompt.AddComponent<UnityEngine.UI.Image>();
        monitor.m_LongInteractIcon.fillAmount = 1;
        int beforeLongAction = server.Sent.Count;
        Input.Digit = KeyCode.Alpha2;
        Tick(other);
        monitor.m_Ability.IsActive = false;
        other.devourInput.Held = true;
        Tick(other);
        check(server.Sent.Count == beforeLongAction, "real long interactions still prevent slot changes");
        other.devourInput.Held = false;
        Tick(other);
        Input.Digit = KeyCode.None;
        other.gameUI.messageMonitorCanvasGroup = null;
        check(other.state.CarryObjectName == Pig && SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var next) &&
            next.Action == SupplyRequest.Select && next.Item == 1 && next.Revision > 0,
            "a stale filled icon cannot block guest selection or change the hand without approval");
        var expired = server.Sent.Last();
        Tick(other, SupplyRequest.Window + .1f);
        check(SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var reconcile) &&
            reconcile.Action == SupplyRequest.Sync, "timeout reconciles without replaying the last action");
        Input.Digit = KeyCode.Alpha2;
        Tick(other);
        Input.Digit = KeyCode.None;
        var reply = server.Sent.Last();
        receive(server, expired);
        check(other.state.CarryObjectName == Pig, "old approval cannot authorize a second identical selection");
        receive(stranger, reply);
        check(other.state.CarryObjectName == Pig, "foreign approval ignored");
        receive(server, reply);
        check(other.state.CarryObjectName == Oil, "guest owner applies the approved selection");
        other.state.CarryObjectName = Pig;
        receive(server, reply);
        check(other.state.CarryObjectName == Pig, "a repeated approval cannot re-equip a used item");
        int beforeReport = server.Sent.Count;
        Tick(other);
        Tick(other);
        check(server.Sent.Count == beforeReport + 1 &&
            SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var reported) &&
            SupplyRequest.TryRead(reply.Data.Data, out var original) &&
            reported == (original with { Action = SupplyRequest.Applied }),
            "a rapid change reports only the approved transaction, once");
        int waiting = server.Sent.Count;
        Tick(other, SupplyRequest.Window + .1f);
        check(server.Sent.Count == waiting + 1 &&
            SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var missingFinal) &&
            missingFinal.Action == SupplyRequest.Sync, "missing inventory result reconciles even if the hand matches again");
        other.state.CarryObjectName = Oil;
        receive(server, collected);
        Tick(other);
        receive(server, selected);
        Tick(other);
        check(SupplyBar.Bottom > 0 && Widget(1, "Item").GetComponent<UnityEngine.UI.Image>().sprite ==
            other.gameUI.heldItemPigIcon.GetComponent<UnityEngine.UI.Image>().sprite &&
            Widget(2, "Quantity").GetComponent<UnityEngine.UI.Text>().text == "×2",
            "late snapshot cannot double count the equipped can");
        guest.Set(Option.All[(int)Key.Slots], 10);
        guest.Set(Option.All[(int)Key.Stack], Supplies.Unlimited);
        Tick(other);
        check(SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var full) &&
            full.Limits == new SupplyLimits(Supplies.Unlimited, 10) && full.Action == SupplyRequest.Sync,
            "guest sends maximum capacity while host keeps native limits");
        int outstandingLimits = server.Sent.Count;
        Tick(other, .75f);
        check(server.Sent.Count == outstandingLimits, "do not spam capacity changes");
        Tick(other, .35f);
        var maximum = new SupplyLimits(Supplies.Unlimited, 10);
        check(server.Sent.Count == outstandingLimits + 1 &&
            SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var syncOnly) &&
            syncOnly.Action == SupplyRequest.Sync && syncOnly.Limits == maximum,
            "retry unacknowledged settings without replaying an action even if the hand matches");
        if (!SupplySnapshot.TryRead(collected.Data.Data, id, 0, out var inventory, out var received))
            throw new Exception("invalid replay");
        receive(server, new(BoltNetwork.Channel, new Il2CppStructArray<byte>(
            SupplySnapshot.Encode(id, inventory, received.Settled, maximum))));
        Tick(other, 1.5f);
        check(server.Sent.Count == outstandingLimits + 1, "capacity acknowledgement stops repeated requests");
        guest.Set(Option.All[(int)Key.Slots], 1);
        Tick(other);
        check(SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var saved) && saved.Limits.Slots == 1 &&
            saved.Action == SupplyRequest.Sync, "guest limit reduction reaches host without additional pickup");
        guest.Set(Option.All[(int)Key.Rescue], 1);
        other.state.CarryObjectName = "";
        other.Crawling = other.devourInput.Held = true;
        Tick(other);
        check(RescueFrame.TryRead(server.Sent.Last().Data.Data, out var hold) && hold.Action == RescueAction.Begin &&
            hold.Kit == 412 && BoltNetwork.Destroyed.Count == 0, "guest starts on the nearest kit");
        Tick(other, .6f);
        check(RescueFrame.TryRead(server.Sent.Last().Data.Data, out var retry) && retry == hold, "lost start ACK retries same id");
        Rescue(hold with { Action = RescueAction.Started }, stranger);
        check(other.state.CarryObjectName == "", "ignore forged pickup");
        Rescue(hold with { Action = RescueAction.Started }, server);
        other.devourInput.Held = false;
        Tick(other);
        check(RescueFrame.TryRead(server.Sent.Last().Data.Data, out var stop) && stop.Action == RescueAction.Cancel,
            "guest release cancels the hold");
        Tick(other, .6f);
        check(RescueFrame.TryRead(server.Sent.Last().Data.Data, out retry) && retry == stop, "retry lost cancel");
        Rescue(stop with { Action = RescueAction.Cancelled }, server);
        Tick(other);
        other.devourInput.Held = true;
        Tick(other);
        check(RescueFrame.TryRead(server.Sent.Last().Data.Data, out var again) && again.Attempt != hold.Attempt, "new rescue id");
        Rescue(again with { Action = RescueAction.Started }, server);
        Rescue(stop with { Action = RescueAction.Cancelled }, server);
        Tick(other, 3.1f);
        check(RescueFrame.TryRead(server.Sent.Last().Data.Data, out var finish) && finish.Action == RescueAction.Finish &&
            SurvivalTools.RescueProgress(other) is { Percent: 99 }, "await authority at 99 percent");
        Tick(other, 1);
        check(RescueFrame.TryRead(server.Sent.Last().Data.Data, out retry) && retry == finish &&
            SurvivalTools.RescueProgress(other) is { Percent: 99 }, "missing result never restarts progress");
        Rescue(finish with { Action = RescueAction.Completed }, server);
        check(other.state.CarryObjectName == "" && SurvivalTools.RescueProgress(other) is { Percent: 100 },
            "matching result closes rescue");
        other.devourInput.Held = other.Crawling = false;
        Tick(other);
        other.devourInput.Held = other.Crawling = true;
        other.state.CarryObjectName = Pig;
        Tick(other);
        if (!RescueFrame.TryRead(server.Sent.Last().Data.Data, out var interrupted))
            throw new Exception("expected another self-revive start");
        Rescue(interrupted with { Action = RescueAction.Started }, server);
        check(other.state.CarryObjectName == Kit, "temporary kit replaces the held offering");
        var replacement = BoltNetwork.Server = new BoltConnection();
        Tick(other, 3.5f);
        check(other.state.CarryObjectName == Pig && SurvivalTools.RescueProgress(other) == null &&
            !replacement.Sent.Any(packet => RescueFrame.TryRead(packet.Data.Data, out _)),
            "changing servers restores the hand and prevents forwarding an old rescue");
        BoltNetwork.Server = server;
        other.state.CarryObjectName = "";
        other.devourInput.Held = false;
        other.Crawling = false;
        guest.Set(Option.All[(int)Key.Slots], 0);
        guest.Set(Option.All[(int)Key.Stack], 1);
        Tick(other);
        guest.Set(Option.All[(int)Key.InstantImmunity], 1);
        Tick(other);
        check(SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var enable) &&
            enable.Action == SupplyRequest.Protection && enable.Item == 1, "guest without backpack requests immunity");
        guest.Set(Option.All[(int)Key.SlowImmunity], 1);
        guest.Set(Option.All[(int)Key.NonInstantImmunity], 1);
        Tick(other);
        check(SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var allFlags) &&
            allFlags.Action == SupplyRequest.Protection && allFlags.Item == 7, "host receives three independent protections immediately");
        guest.Set(Option.All[(int)Key.SlowImmunity], 0);
        guest.Set(Option.All[(int)Key.NonInstantImmunity], 0);
        guest.Set(Option.All[(int)Key.InstantImmunity], 0);
        Tick(other);
        check(SupplyRequest.TryRead(server.Sent.Last().Data.Data, out var disable) &&
            disable.Action == SupplyRequest.Protection && disable.Item == 0, "guest cancels without a backpack");
        guest.Set(Option.All[(int)Key.InstantImmunity], 1);
        Tick(other);
        int sentBeforeGap = server.Sent.Count;
        BoltNetwork.Server = null;
        Tick(other);
        BoltNetwork.Server = server;
        client.CurrentRoom = null;
        guest.PollRules(3);
        guest.Set(Option.All[(int)Key.InstantImmunity], 0);
        Tick(other);
        check(server.Sent.Count == sentBeforeGap, "no messages during rules interruption");
        client.CurrentRoom = room;
        guest.PollRules(4);
        Tick(other);
        check(server.Sent.Count > sentBeforeGap && server.Sent.Skip(sentBeforeGap).Any(packet =>
            SupplyRequest.TryRead(packet.Data.Data, out var cancel) && cancel.Action == SupplyRequest.Protection &&
            cancel.Item == 0), "cancel outstanding protection after transient rule interruption");
        client.CurrentRoom = null;
        guest.PollRules(5);
        Tick(other);
        check(!guest.HasHostRules && SupplyBar.Bottom == 0, "clear inventory upon losing room");
        SurvivalTools.Reset();
        (PhotonPoller._instance, BoltNetwork.Server, Plugin.Options, Physics.Obstacle) = old;
    }
}

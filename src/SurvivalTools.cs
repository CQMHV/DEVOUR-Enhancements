// SPDX-License-Identifier: AGPL-3.0-only
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using Photon.Bolt.Internal;
using UdpKit;
using UnityEngine;
using Object = UnityEngine.Object;
using Attribute = Opsive.UltimateCharacterController.Traits.Attribute;

namespace Devour.Enhancements;

internal static partial class SurvivalTools
{
    private const string ChannelName = "Devour.Enhancements.Supplies.6";
    private static UdpChannelName channel;
    private static NolanBehaviour local;
    private static Survival match;
    private static Settings Settings => Plugin.Options;
    private static bool reported;
    private static nint updating;
    private static float nextSearch, nextScan;
    private static SurvivalInteractable kit;
    private static SupplyInventory view;
    private static SupplyRequest pendingRequest;
    private static string pendingName;
    private static float pendingUntil;
    private enum HandPhase { AwaitApproval, Equipped, Reported }
    private static HandPhase handPhase;
    private static nint inventoryServer;
    private static uint supplySequence;

    private static bool OwnsPlayer(BoltEntity entity, BoltConnection peer) =>
        entity && entity.IsAttached && (peer == null ? entity.IsOwner :
            !entity.IsOwner && entity.Source != null && entity.Source.Pointer == peer.Pointer);
    private static SupplyLimits requested, acknowledged;
    private static ulong viewer;
    private static float nextSync, fullUntil;
    private static float mismatchSince = -1;
    private static string lastGuestStatus;
    private static readonly HashSet<string> supplyEvents = new();
    private static void TraceSupply(string message)
    {
        if (supplyEvents.Count < 80 && supplyEvents.Add(message))
            Plugin.LogInfo("[Supplies] " + message);
    }
    private static readonly SupplyBar bar = new();
    private static readonly SupplyLabel label = new();
    private static readonly Dictionary<ulong, Bag> bags = new();
    private static readonly HashSet<ulong> claimed = new();
    private static readonly Dictionary<ulong, SurvivalInteractable> world = new();

    internal static void Install(Harmony hooks)
    {
        void Prefix(Type type, string method, string callback) =>
            hooks.Patch(AccessTools.DeclaredMethod(type, method), prefix: new HarmonyMethod(typeof(SurvivalTools), callback));
        void After(Type type, string method, string callback) =>
            hooks.Patch(AccessTools.DeclaredMethod(type, method), postfix: new HarmonyMethod(typeof(SurvivalTools), callback));
        Prefix(typeof(Attribute), "set_Value", nameof(ChangeAttribute));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(Attribute), "UpdateValue"),
            prefix: new HarmonyMethod(typeof(SurvivalTools), nameof(BeforeDrain)),
            finalizer: new HarmonyMethod(typeof(SurvivalTools), nameof(AfterDrain)));
        InstallDamage(hooks);
        Prefix(typeof(SurvivalInteractable), "Interact", nameof(Interact));
        After(typeof(SurvivalInteractable), "CanInteract", nameof(CanInteract));
        After(typeof(SurvivalMetadataInteractable), "CanInteract", nameof(CanInteract));
        After(typeof(ManorCleanHeadInteractable), "CanInteract", nameof(CanInteract));
        InstallOfferingPickup(hooks);
        hooks.Patch(AccessTools.DeclaredMethod(typeof(NolanBehaviour), "OnKnockoutEvent"),
            prefix: new HarmonyMethod(typeof(SurvivalTools), nameof(SaveHand)),
            postfix: new HarmonyMethod(typeof(SurvivalTools), nameof(ReturnHand)));
        Prefix(typeof(NolanBehaviour), "KnockoutDropObject", nameof(Knockout));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(InGameHelpers), "CreateDroppedObject"),
            prefix: new HarmonyMethod(typeof(SurvivalTools), nameof(BeforeDrop)),
            postfix: new HarmonyMethod(typeof(SurvivalTools), nameof(AfterDrop)));
        InstallAnimalTasks(hooks);
        Prefix(typeof(GoatBehaviour), "Detached", nameof(AnimalDetached));
        Prefix(typeof(Emote), "CanStartAbility", nameof(AllowEmote));
        After(typeof(GlobalEventListenerBase), "BoltStartBeginInvoke", nameof(Start));
        After(typeof(GlobalEventListenerBase), "BoltShutdownBeginInvoke", nameof(Reset));
        After(typeof(GlobalEventListenerBase), "StreamDataReceivedInvoke", nameof(Receive));
    }

    internal static void Report(Exception e)
    {
        if (!reported) Plugin.LogError(e);
        reported = true;
    }

    private static void Start()
    {
        Reset();
        try
        {
            channel = BoltNetwork.CreateStreamChannel(ChannelName, UdpChannelMode.Reliable, 1);
            Settings.SupplyChannel = channel.Id;
            Plugin.LogInfo($"[Supplies] registered channel={channel.Id} name={ChannelName}");
        }
        catch (Exception e) { Report(e); }
    }

    internal static void Reset()
    {
        channel = null;
        if (Settings != null) Settings.SupplyChannel = -1;
        Clear();
    }

    private static void Clear()
    {
        world.Clear();
        claimed.Clear();
        bags.Clear();
        local = null;
        match = null;
        viewer = 0;
        requested = acknowledged = default;
        resting.Clear();
        ResetProtection();
        nextSync = fullUntil = 0;
        mismatchSince = -1;
        lastGuestStatus = null;
        supplyEvents.Clear();
        pendingRequest = default;
        inventoryServer = 0;
        pendingName = null;
        view = null;
        bar.Clear();
        ResetRescue();
        kit = null;
        nextSearch = nextScan = 0;
        reported = false;
        label.Clear();
    }

    // Opsive schedules the next tick here. Adjust just this tick, leaving
    // the active perk and difficulty state intact even on an exception.
    private static void BeforeDrain(Attribute __instance, out float? __state)
    {
        __state = null;
        if (!local || !match || updating != 0 || local.batteryAttribute?.Pointer != __instance.Pointer ||
            __instance.AutoUpdateValueType != Attribute.AutoUpdateValue.Decrease || !local.IsFrying()) return;
        float rate = Settings[Key.Drain];
        if (rate == 1) return;
        __state = __instance.m_AutoUpdateAmount;
        updating = __instance.Pointer;
        __instance.m_AutoUpdateAmount *= rate;
    }

    private static void AfterDrain(Attribute __instance, float? __state)
    {
        if (!__state.HasValue) return;
        updating = 0;
        __instance.m_AutoUpdateAmount = __state.Value;
    }

    private static void ChangeAttribute(Attribute __instance, ref float __0)
    {
        if (!local || !match) return;
        try
        {
            if (updating != __instance.Pointer && local.batteryAttribute?.Pointer == __instance.Pointer)
            {
                float rate = Settings[Key.Drain];
                if (rate != 1 && __0 < __instance.Value)
                    __0 = Supplies.Battery(__instance.Value, __0, rate, local.IsFrying());
            }
            else if (local.poisonAttribute?.Pointer == __instance.Pointer && Settings.Flag(Key.NonInstantImmunity)
                && __0 > __instance.Value) __0 = __instance.Value;
        }
        catch (Exception e) { Report(e); }
    }

    private static bool Authority => BoltNetwork.IsServer || BoltNetwork.IsSinglePlayer;
    private static bool Available => match && !match.m_endingPlaying && !match.m_startingToPlayFailEnding;
    internal static bool Simulating => BoltNetwork.IsRunning && Available && Authority;

    // Only the local interaction query changes. Opening, key use and the door's
    // shared state remain the responsibility of the original interactable.
    private static bool PersonalDoor(LockedInteractable gate, GameObject actor) =>
        Settings.UnlockDoors && Available && local && actor && actor == local.gameObject &&
        gate && gate.isLocked && gate.doorBehaviour && !gate.lockboxBehaviour;

    internal static void CheckDoor(LockedInteractable __instance, GameObject __0, ref bool __result)
    {
        if (!__result && PersonalDoor(__instance, __0)) __result = true;
    }

    internal static void CheckLockedFeedback(LockedFeedbackInteractable __instance, GameObject __0, ref bool __result)
    {
        if (__result && PersonalDoor(__instance.lockedInteractable, __0)) __result = false;
    }
    private static bool Ground(SurvivalInteractable item) => item && item.isActiveAndEnabled &&
        item.m_BoltEntity && item.m_BoltEntity.IsAttached && !item.startingCarry &&
        // The native query lazily binds interactObjectState on untouched pickups.
        item.IsInteractable() && item.interactObjectState != null && !item.interactObjectState.DisableInteract;

    private static bool Carries => Available && local && local.entity && local.entity.IsAttached &&
        (Authority || Settings.HasHostRules) && view != null && viewer == local.entity.NetworkId.PackedValue;

    // Preserve ordinary interaction when the guest cannot issue a timed
    // transaction. The last inventory stays visible during clock acquisition.
    private static bool CanTransfer => Authority || channel != null && inventoryServer != 0 &&
        BoltNetwork.Server?.Pointer == inventoryServer && RoomClock.TryNow(out _);

    private static bool StackTarget(SurvivalInteractable item, GameObject actor) =>
        Carries && actor == local.gameObject && view.CanStack(item.prefabName, Personal) &&
        view.MatchesHand(local.state.CarryObjectName) && SwitchingAllowed(local) && CanTransfer && Ground(item);

    private static void CanInteract(ObjectInteractable __instance, GameObject __0, ref bool __result)
    {
        try
        {
            if (!Carries || __0 != local.gameObject || !CanTransfer) return;
            var pickup = __instance.TryCast<SurvivalInteractable>();
            if (pickup && StackTarget(pickup, __0)) { __result = true; return; }
            if (!__result || !Personal.Enabled) return;
            if (pickup && view.CanStack(pickup.prefabName, Personal) && !SwitchingAllowed(local))
            {
                __result = false;
                return;
            }
            string name;
            if (__instance.TryCast<GoatMetadataInteractable>() is { } head) name = head.goatState?.Metadata;
            else if (__instance.TryCast<GoatInteractable>() is { } animal) name = animal.prefabName;
            else if (__instance.TryCast<SurvivalMetadataInteractable>() != null) name = pickup.interactObjectState?.Metadata;
            else name = pickup?.prefabName;
            var kind = SupplyItem.Identify(name);
            if (kind != SupplyKind.None && (!view.MatchesHand(local.state.CarryObjectName) || view.Destination(Personal) < 0)) __result = false;
        }
        catch (Exception e) { Report(e); }
    }

    private static bool Interact(SurvivalInteractable __instance, GameObject __0)
    {
        try
        {
            if (!StackTarget(__instance, __0)) return true;
            Request(SupplyRequest.Pickup, __instance.m_BoltEntity.NetworkId.PackedValue, __instance.prefabName);
            return false;
        }
        catch (Exception e) { Report(e); return false; }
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

    private static bool BeforeDrop(string __2, BoltEntity __3, bool __4, BoltEntity __5)
    {
        try
        {
            if (!Available || !Authority || __4 || __5 || !__3 || !__3.IsAttached ||
                !bags.TryGetValue(__3.NetworkId.PackedValue, out var bag)) return true;
            // ObjectInteractable.OnEvent has set pendingCarryObjectNameHost
            // only after accepting this exchange. Manual drops have no replacement.
            return !bag.TryStow(__2);
        }
        catch (Exception e) { Report(e); return true; }
    }

    private static void Request(byte action, ulong item, string pickup = null)
    {
        bool hand = action is SupplyRequest.Pickup or SupplyRequest.Select;
        int stamp = 0;
        if (!Authority && action != SupplyRequest.Protection)
        {
            bool timed = RoomClock.TryNow(out stamp);
            if (hand && (!timed || pendingRequest != default)) return;
        }
        var observed = string.IsNullOrEmpty(local.state.CarryObjectName) ? HandObservation.Empty :
            view?.MatchesHand(local.state.CarryObjectName) == true ? HandObservation.MatchesSnapshot : HandObservation.Unknown;
        var request = new SupplyRequest(action, local.entity.NetworkId.PackedValue, item, Personal,
            view?.Revision ?? 0, RoomClock.Next(ref supplySequence), stamp, observed, Settings.Flag(Key.DropOnSwitch));
        if (Authority) Handle(local, null, request);
        else if (Settings.HasHostRules && channel != null && BoltNetwork.Server is { } server)
        {
            if (hand)
            {
                pendingRequest = request;
                handPhase = HandPhase.AwaitApproval;
                pendingName = action == SupplyRequest.Select ? view[(int)item].Name : pickup;
                pendingUntil = Time.unscaledTime + SupplyRequest.Window;
            }
            server.StreamBytes(channel, new Il2CppStructArray<byte>(request.Encode()));
            TraceSupply($"guest sent action={action} stack={request.Limits.Stack} slots={request.Limits.Slots}");
        }
        else if (!Authority) TraceSupply("guest cannot send: missing rules, channel or server");
    }

    private static void Receive(BoltConnection __0, UdpStreamData __1)
    {
        try
        {
            if (!Available || channel == null || __0 == null || __1?.Channel == null ||
                __1.Channel.Id != channel.Id || __1.Channel.Name != ChannelName) return;
            var data = __1.Data;
            if (data == null || data.Length > SupplySnapshot.MaxSize || Authority && data.Length != SupplyRequest.Size && data.Length != RescueFrame.Size) return;
            var bytes = new byte[data.Length];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = data[i];
            if (RescueFrame.TryRead(bytes, out var rescue))
            {
                ReceiveRescue(__0, rescue);
                return;
            }
            if (!Authority)
            {
                if (__0.Pointer == inventoryServer && __0.Pointer == BoltNetwork.Server?.Pointer &&
                    Settings.HasHostRules && local && local.entity &&
                    OwnsPlayer(local.entity, null) && viewer == local.entity.NetworkId.PackedValue)
                {
                    // Only the player owner can replicate a new hand. An approval
                    // echoes the exact request, never an arbitrary item name.
                    if (SupplyRequest.TryRead(bytes, out var approval))
                    {
                        if (handPhase == HandPhase.AwaitApproval && approval == pendingRequest && approval.Player == viewer &&
                            Time.unscaledTime < pendingUntil && view?.Revision == approval.Revision &&
                            Personal == approval.Limits && RoomClock.TryNow(out int now) &&
                            RoomClock.TryAge(approval.SentAt, now, out _, SupplyRequest.WindowMs) &&
                            view.MatchesHand(local.state.CarryObjectName) && SwitchingAllowed(local))
                        {
                            // A fast use/drop can make the hand match the old
                            // snapshot again. Keep waiting for the inventory result.
                            local.state.CarryObjectName = pendingName ?? "";
                            if ((local.state.CarryObjectName ?? "") == (pendingName ?? ""))
                                handPhase = HandPhase.Equipped;
                            TraceSupply("guest applied approved hand");
                        }
                        return;
                    }
                    if (!SupplySnapshot.TryRead(bytes, viewer, view?.Revision ?? 0, out var updated, out var receipt)) return;
                    acknowledged = receipt.Limits;
                    if (updated.Revision != view?.Revision || receipt.Settled == pendingRequest.Sequence)
                        pendingRequest = default;
                    view = updated;
                    TraceSupply($"guest snapshot accepted used={view.Used}");
                }
                else TraceSupply($"guest snapshot rejected server={__0.Pointer == BoltNetwork.Server?.Pointer} rules={Settings.HasHostRules} local={local != null} bytes={bytes.Length}");
                return;
            }
            if (!SupplyRequest.TryRead(bytes, out var request)) { TraceSupply("host invalid request"); return; }
            var entity = BoltNetwork.FindEntity(new NetworkId(request.Player));
            if (!entity || !entity.IsAttached) { TraceSupply("host missing attached entity"); return; }
            if (!OwnsPlayer(entity, __0))
            {
                TraceSupply($"host rejected owner={entity.IsOwner} sourceMatches={entity.Source?.Pointer == __0.Pointer}");
                return;
            }
            var player = entity.GetComponent<NolanBehaviour>();
            if (player && player != local && request.Action == SupplyRequest.Protection)
                ReceiveProtection(player, __0, request.Sequence, (ProtectionFlags)request.Item);
            else if (player && player != local) Handle(player, __0, request);
            else TraceSupply("host missing remote player");
        }
        catch (Exception e) { Report(e); }
    }

    private static void Scan()
    {
        world.Clear();
        foreach (var item in Object.FindObjectsOfType<SurvivalInteractable>())
            if (item && item.m_BoltEntity && item.m_BoltEntity.IsAttached)
                world[item.m_BoltEntity.NetworkId.PackedValue] = item;
        nextScan = Time.time + .3f;
    }

    private static bool CanReachPickup(NolanBehaviour player, SurvivalInteractable item)
    {
        if (!Ground(item)) return false;

        // Opsive aims from the look source. A remote controller has no
        // local camera here, so use that player's anchor inside their capsule.
        Vector3 eye;
        if (player == local)
        {
            var source = player.locomotion?.LookSource?.GameObject;
            if (!source) return false;
            eye = source.transform.position;
        }
        else
        {
            var anchor = player.cameraAnchor;
            var body = player.GetCapsuleCollider();
            if (!anchor || !body) return false;
            eye = body.ClosestPoint(anchor.transform.position);
        }

        const float reach = 3f;
        bool Visible(Vector3 point) => (point - eye).sqrMagnitude <= reach * reach &&
            (!Physics.Linecast(eye, point, out var hit, player.obstaclesLayerMask, QueryTriggerInteraction.Ignore) ||
                hit.collider && hit.collider.transform.IsChildOf(item.transform));

        // A bale or shelf may hide the pivot while the pickup box is in
        // plain view. Probe the actual surface, also for rotated items.
        foreach (var box in item.gameObject.GetComponents<BoxCollider>())
        {
            if (!box || !box.enabled) continue;
            if (Visible(box.ClosestPoint(eye))) return true;
            var bounds = box.bounds;
            if (Visible(bounds.center) || Visible(box.ClosestPoint(bounds.center + Vector3.up * bounds.size.y)))
                return true;
        }
        return false;
    }

    private static bool CanReachKit(NolanBehaviour player, SurvivalInteractable item)
    {
        const float distance = 1.65f;
        if (!Ground(item)) return false;
        var from = player.transform.position + Vector3.up * .45f;
        var to = item.transform.position + Vector3.up * .1f;
        return (from - to).sqrMagnitude <= distance * distance &&
            (!Physics.Linecast(from, to, out var hit, player.obstaclesLayerMask, QueryTriggerInteraction.Ignore) ||
                hit.collider && hit.collider.transform.IsChildOf(item.transform));
    }

    private static bool CanRescue(NolanBehaviour p) =>
        !BoltNetwork.IsSinglePlayer && p.IsCrawling() && !p.IsBeingCarried() &&
        !p.IsBeingKnockedOut() && !p.jumpScareActive && !p.m_beingRevivedBy;

    private static void Handle(NolanBehaviour p, BoltConnection peer, SupplyRequest frame)
    {
        if (!Available || !p || !OwnsPlayer(p.entity, peer) || p.entity.NetworkId.PackedValue != frame.Player) return;
        if (!bags.TryGetValue(frame.Player, out var bag))
        {
            if (frame.Action == SupplyRequest.Applied) return;
            bags.Add(frame.Player, bag = new Bag(p, peer, frame.Player));
        }
        if (bag.Owner != p || peer?.Pointer != bag.Peer?.Pointer) return;
        if (frame.Action == SupplyRequest.Applied)
        {
            bag.ConfirmApplied(frame);
            return;
        }
        if (!bag.Prepare(frame)) return;
        if (frame.Action == SupplyRequest.Select)
        {
            bag.Switch(frame);
            bag.Notify(true);
            return;
        }
        if (Time.time >= nextScan) Scan();
        var item = world.GetValueOrDefault(frame.Item);
        if (!item || !item.m_BoltEntity || !item.m_BoltEntity.IsOwner || claimed.Contains(frame.Item) ||
            !bag.Accepts(item.prefabName, frame.Revision) || !CanReachPickup(p, item))
        {
            bag.Notify(true);
            return;
        }
        string name = item.prefabName;
        var obj = item.m_BoltEntity.gameObject;
        bool bait = item.CompareTag("Hay");
        claimed.Add(frame.Item);
        try
        {
            if (bait) match.onHayCarried(item.gameObject);
            BoltNetwork.Destroy(obj);
        }
        catch
        {
            claimed.Remove(frame.Item);
            if (bait && item && item.m_BoltEntity && item.m_BoltEntity.IsAttached)
                match.onHayDropped(item.gameObject);
            throw;
        }
        bag.Collect(name, frame);
    }

    internal static void Tick(NolanBehaviour player)
    {
        if (!BoltNetwork.IsRunning)
        {
            if (local != null || match != null || bags.Count != 0) Clear();
            return;
        }
        if (player && player.m_Survival != match) Clear();
        if (player) match = player.m_Survival;
        local = player;
        if (!Simulating || !Settings.PreventOfferingEscape) resting.Clear();
        if (!Available) { ResetRescue(); label.Clear(); bar.Clear(); return; }
        SyncProtection(player);
        TickInventory(player);
        TickRescue(player);
        label.Show(player, player && player.gameUI && !player.gameUI.UIOpen() &&
            Time.unscaledTime < fullUntil && ProgressSource.Ready(player) ? Settings.BackpackFull : null);
    }
}

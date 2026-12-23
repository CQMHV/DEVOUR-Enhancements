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
    private const string ChannelName = "Devour.Enhancements.Supplies.4";
    private static UdpChannelName channel;
    private static NolanBehaviour local;
    private static Survival match;
    private static Settings Settings => Plugin.Options;
    private static bool reported;
    private static nint updating;
    private static float nextHold, nextSearch, nextScan;
    private static SurvivalInteractable kit;
    private static ulong holding;
    private static SupplyInventory view;
    private static SupplyRequest pendingRequest;
    private static string pendingName;
    private static float pendingUntil;

    private static bool OwnsPlayer(BoltEntity entity, BoltConnection peer) =>
        entity && entity.IsAttached && (peer == null ? entity.IsOwner :
            !entity.IsOwner && entity.Source != null && entity.Source.Pointer == peer.Pointer);
    private static SupplyLimits requested;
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
    private static readonly Supplies.Hold preview = new();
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
        requested = default;
        resting.Clear();
        ResetProtection();
        nextSync = fullUntil = 0;
        mismatchSince = -1;
        lastGuestStatus = null;
        supplyEvents.Clear();
        pendingRequest = default;
        pendingName = null;
        view = null;
        bar.Clear();
        holding = 0;
        kit = null;
        preview.Advance(0, 0);
        nextHold = nextSearch = nextScan = 0;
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

    private static bool StackTarget(SurvivalInteractable item, GameObject actor) =>
        Carries && actor == local.gameObject && view.CanStack(item.prefabName, Personal) &&
        view.MatchesHand(local.state.CarryObjectName) && SwitchingAllowed(local) && Ground(item);

    private static void CanInteract(ObjectInteractable __instance, GameObject __0, ref bool __result)
    {
        try
        {
            if (!Carries || __0 != local.gameObject) return;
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
        var request = new SupplyRequest(action, local.entity.NetworkId.PackedValue, item, Personal,
            Settings.Flag(Key.Rescue), view?.Revision ?? 0, Settings.Flag(Key.DropOnSwitch));
        if (Authority) Handle(local, null, request);
        else if (Settings.HasHostRules && channel != null && BoltNetwork.Server is { } server)
        {
            if (action is SupplyRequest.Pickup or SupplyRequest.Select)
            {
                if (pendingRequest != default && Time.unscaledTime < pendingUntil) return;
                pendingRequest = request;
                pendingName = action == SupplyRequest.Select ? view[(int)item].Name : pickup;
                pendingUntil = Time.unscaledTime + 3;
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
            if (data == null || data.Length > SupplySnapshot.MaxSize || Authority && data.Length != SupplyRequest.Size) return;
            var bytes = new byte[data.Length];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = data[i];
            if (!Authority)
            {
                if (__0.Pointer == BoltNetwork.Server?.Pointer && Settings.HasHostRules && local && local.entity &&
                    OwnsPlayer(local.entity, null) && viewer == local.entity.NetworkId.PackedValue)
                {
                    // Only the player owner can replicate a new hand. An approval
                    // echoes the exact request, never an arbitrary item name.
                    if (SupplyRequest.TryRead(bytes, out var approval))
                    {
                        if (approval == pendingRequest && approval.Player == viewer &&
                            Time.unscaledTime < pendingUntil && view?.Revision == approval.Revision &&
                            view.MatchesHand(local.state.CarryObjectName) && SwitchingAllowed(local))
                        {
                            pendingRequest = default;
                            local.state.CarryObjectName = pendingName ?? "";
                            TraceSupply("guest applied approved hand");
                        }
                        return;
                    }
                    if (!SupplySnapshot.TryRead(bytes, viewer, view?.Revision ?? 0, out var updated)) return;
                    if (updated.Revision != view?.Revision) pendingRequest = default;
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
                ReceiveProtection(player, __0, (ProtectionFlags)request.Item);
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
        !p.IsBeingKnockedOut() && !p.jumpScareActive && !p.m_beingRevivedBy &&
        string.IsNullOrEmpty(p.state.CarryObjectName);

    private static void Handle(NolanBehaviour p, BoltConnection peer, SupplyRequest frame)
    {
        if (!Available || !p || !OwnsPlayer(p.entity, peer) || p.entity.NetworkId.PackedValue != frame.Player) return;
        if (!bags.TryGetValue(frame.Player, out var bag))
            bags.Add(frame.Player, bag = new Bag(p, peer, frame.Player));
        if (bag.Owner != p || peer?.Pointer != bag.Peer?.Pointer) return;
        bag.Requested = frame.Limits;
        if (frame.Action == SupplyRequest.Sync)
        {
            bag.Update(true);
            return;
        }
        if (frame.Action == SupplyRequest.Select)
        {
            bag.Switch(frame);
            bag.Notify(true);
            return;
        }
        if (frame.Action == SupplyRequest.Hold && frame.Item == 0)
        {
            bag.Hold.Advance(0, Time.time);
            return;
        }
        if (Time.time >= nextScan) Scan();
        var item = world.GetValueOrDefault(frame.Item);
        if (!item || !item.m_BoltEntity || !item.m_BoltEntity.IsOwner || claimed.Contains(frame.Item)) return;
        bool rescue = frame.Action == SupplyRequest.Hold;
        if (rescue)
        {
            bool valid = CanRescue(p) && frame.Rescue && item.prefabName == "SurvivalFirstAid" &&
                (peer == null ? Settings.Flag(Key.Rescue) : Settings.Allowed(Key.Rescue, 1) != 0) &&
                CanReachKit(p, item);
            if (!bag.Hold.Advance(valid ? frame.Item : 0, Time.time)) return;
            if (!Object.FindObjectsOfType<CharacterLoader>().Any(c =>
                c && c.behaviour && c.behaviour != p && c.entity && c.entity.IsAttached &&
                ProgressSource.Ready(c.behaviour))) return;
        }
        else
        {
            if (!bag.Accepts(item.prefabName, frame.Revision) || !CanReachPickup(p, item))
            {
                bag.Notify(true);
                return;
            }
        }
        var prefab = item.m_BoltEntity.PrefabId;
        string name = item.prefabName;
        var position = item.transform.position;
        var obj = item.m_BoltEntity.gameObject;
        bool bait = !rescue && item.CompareTag("Hay");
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
        if (rescue)
        {
            try
            {
                var ev = ReviveEvent.Create(GlobalTargets.Everyone);
                ev.Player = p.entity;
                ev.Reviver = p.entity;
                ev.Send();
            }
            catch
            {
                BoltNetwork.Instantiate(prefab, position, Quaternion.identity);
                throw;
            }
        }
        else bag.Collect(name, frame);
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
        if (!Available) { label.Clear(); bar.Clear(); return; }
        SyncProtection(player);
        TickInventory(player);
        if (!player || !player.entity || !player.entity.IsAttached || !player.gameUI || player.gameUI.UIOpen())
        {
            if (holding != 0 && player && player.entity && player.entity.IsAttached)
                Request(SupplyRequest.Hold, 0);
            holding = 0;
            preview.Advance(0, Time.time);
            label.Clear();
            bar.Clear();
            return;
        }
        bool rescue = Settings.Flag(Key.Rescue) && (Authority || Settings.HasHostRules) && CanRescue(player);
        if (rescue && Time.time >= nextSearch)
        {
            nextSearch = Time.time + .15f;
            if (Time.time >= nextScan) Scan();
            kit = world.Values.Where(i => i && i.prefabName == "SurvivalFirstAid" && CanReachKit(player, i))
                .OrderBy(i => (i.transform.position - player.transform.position).sqrMagnitude).FirstOrDefault();
        }
        bool near = rescue && kit && CanReachKit(player, kit);
        // ObjectInteractable and SurvivalMessageMonitor use Rewired's Action binding.
        ulong next = near && player.devourInput && player.devourInput.GetButton("Action")
            ? kit.m_BoltEntity.NetworkId.PackedValue : 0;
        if (player.IsCrawling() && !BoltNetwork.IsSinglePlayer)
            TraceSupply($"rescue enabled={Settings.Flag(Key.Rescue)} authority={Authority} eligible={rescue} near={near} held={next != 0}");
        if (next != holding || next != 0 && Time.time >= nextHold)
        {
            holding = next;
            nextHold = Time.time + .15f;
            Request(SupplyRequest.Hold, next);
        }
        preview.Advance(next, Time.time);
        label.Show(player, near ? Settings.CaptionForRescue + "  " + (int)(100 * preview.Progress) + "%" :
            Time.unscaledTime < fullUntil && ProgressSource.Ready(player) ? Settings.BackpackFull : null);
    }
}

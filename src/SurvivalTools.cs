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

internal static class SurvivalTools
{
    private const string ChannelName = "Devour.Enhancements.Supplies.1";
    private static UdpChannelName channel;
    private static NolanBehaviour local;
    private static Survival match;
    private static Settings Settings => Plugin.Options;
    private static bool reported;
    private static nint updating;
    private static float nextHold, nextSearch, nextScan;
    private static SurvivalInteractable kit;
    private static ulong holding;
    private static int count;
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
        Prefix(typeof(NolanBehaviour), "OnPoisonDamage", nameof(AllowDamage));
        Prefix(typeof(SurvivalInteractable), "Interact", nameof(Interact));
        After(typeof(SurvivalInteractable), "CanInteract", nameof(CanInteract));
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
        count = 0;
        holding = 0;
        kit = null;
        preview.Advance(0, 0);
        nextHold = nextSearch = nextScan = 0;
        reported = false;
        label.Clear();
    }

    private static bool AllowDamage(NolanBehaviour __instance, float __1) =>
        !local || __instance != local || !match || __1 <= 0 || !Settings.Flag(Key.Immunity);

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
            else if (local.poisonAttribute?.Pointer == __instance.Pointer && Settings.Flag(Key.Immunity)
                && __0 > __instance.Value) __0 = __instance.Value;
        }
        catch (Exception e) { Report(e); }
    }

    private static bool Authority => BoltNetwork.IsServer || BoltNetwork.IsSinglePlayer;
    private static bool Available => match && !match.m_endingPlaying && !match.m_startingToPlayFailEnding;
    private static bool Ground(SurvivalInteractable item) => item && item.isActiveAndEnabled &&
        item.m_BoltEntity && item.m_BoltEntity.IsAttached && !item.startingCarry &&
        item.interactObjectState != null && !item.interactObjectState.DisableInteract && item.IsInteractable();

    private static bool StackTarget(SurvivalInteractable item, GameObject actor) =>
        local && Available && (Authority || Settings.HasHostRules) &&
        Settings[Key.Stack] > 1 && actor == local.gameObject && local.entity && local.entity.IsAttached &&
        ProgressSource.Ready(local) && Ground(item) &&
        Supplies.CanStack(item.prefabName, local.state.CarryObjectName, count, (int)Settings[Key.Stack]);

    private static void CanInteract(SurvivalInteractable __instance, GameObject __0, ref bool __result)
    {
        try { if (!__result && StackTarget(__instance, __0)) __result = true; }
        catch (Exception e) { Report(e); }
    }

    private static bool Interact(SurvivalInteractable __instance, GameObject __0)
    {
        try
        {
            if (!StackTarget(__instance, __0)) return true;
            Request(SupplyFrame.Pickup, __instance.m_BoltEntity.NetworkId.PackedValue);
            return false;
        }
        catch (Exception e) { Report(e); return false; }
    }

    private static void Request(byte action, ulong item)
    {
        var frame = new SupplyFrame(action, local.entity.NetworkId.PackedValue, item,
            (int)Settings[Key.Stack], Settings.Flag(Key.Rescue));
        if (Authority) Handle(local, null, frame);
        else if (Settings.HasHostRules && channel != null && BoltNetwork.Server is { } server)
            server.StreamBytes(channel, new Il2CppStructArray<byte>(frame.Encode()));
    }

    private static void Receive(BoltConnection __0, UdpStreamData __1)
    {
        try
        {
            if (!Available || !local || channel == null || __0 == null || __1?.Channel == null ||
                __1.Channel.Id != channel.Id || __1.Channel.Name != ChannelName) return;
            var data = __1.Data;
            if (data == null || data.Length != SupplyFrame.Size) return;
            var bytes = new byte[data.Length];
            for (int i = 0; i < data.Length; i++) bytes[i] = data[i];
            if (!SupplyFrame.TryRead(bytes, out var frame)) return;
            if (!Authority)
            {
                if (__0.Pointer == BoltNetwork.Server?.Pointer && Settings.HasHostRules &&
                    frame.Action == SupplyFrame.Count && local.entity && local.entity.IsAttached &&
                    local.entity.NetworkId.PackedValue == frame.Player) count = (int)frame.Item;
                return;
            }
            if (frame.Action == SupplyFrame.Count) return;
            foreach (var loader in Object.FindObjectsOfType<CharacterLoader>())
            {
                if (!loader || !loader.behaviour || loader.behaviour == local) continue;
                var entity = loader.entity;
                if (!entity || !entity.IsAttached || entity.NetworkId.PackedValue != frame.Player) continue;
                if (!entity.IsOwner || !entity.IsController(__0)) return;
                Handle(loader.behaviour, __0, frame);
                return;
            }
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

    private static bool Close(NolanBehaviour player, SurvivalInteractable item, float distance)
    {
        if (!Ground(item)) return false;
        var from = player.transform.position + Vector3.up * .45f;
        var to = item.transform.position + Vector3.up * .1f;
        return (from - to).sqrMagnitude <= distance * distance &&
            !Physics.Linecast(from, to, player.obstaclesLayerMask, QueryTriggerInteraction.Ignore);
    }

    private static bool CanRescue(NolanBehaviour p) =>
        !BoltNetwork.IsSinglePlayer && p.IsCrawling() && !p.IsBeingCarried() &&
        !p.IsBeingKnockedOut() && !p.jumpScareActive && !p.m_beingRevivedBy &&
        string.IsNullOrEmpty(p.state.CarryObjectName);

    private static void Handle(NolanBehaviour p, BoltConnection peer, SupplyFrame frame)
    {
        if (!Available || !p || !p.entity || !p.entity.IsAttached || !p.entity.IsOwner) return;
        if (!bags.TryGetValue(frame.Player, out var bag))
            bags.Add(frame.Player, bag = new Bag(p, peer, frame.Player));
        if (bag.Owner != p || peer?.Pointer != bag.Peer?.Pointer) return;
        if (frame.Action == SupplyFrame.Hold && frame.Item == 0)
        {
            bag.Hold.Advance(0, Time.time);
            return;
        }
        if (Time.time >= nextScan) Scan();
        var item = world.GetValueOrDefault(frame.Item);
        if (!item || !item.m_BoltEntity || !item.m_BoltEntity.IsOwner || claimed.Contains(frame.Item)) return;
        bool rescue = frame.Action == SupplyFrame.Hold;
        if (rescue)
        {
            bool valid = CanRescue(p) && frame.Rescue && item.prefabName == "SurvivalFirstAid" &&
                (peer == null ? Settings.Flag(Key.Rescue) : Settings.Allowed(Key.Rescue, 1) != 0) &&
                Close(p, item, 1.65f);
            if (!bag.Hold.Advance(valid ? frame.Item : 0, Time.time)) return;
            if (!Object.FindObjectsOfType<CharacterLoader>().Any(c =>
                c && c.behaviour && c.behaviour != p && c.entity && c.entity.IsAttached &&
                ProgressSource.Ready(c.behaviour))) return;
        }
        else
        {
            int limit = peer == null ? (int)Settings[Key.Stack] : (int)Settings.Allowed(Key.Stack, frame.Limit);
            if (!ProgressSource.Ready(p) || !Close(p, item, 3f) ||
                !Supplies.CanStack(item.prefabName, p.state.CarryObjectName, bag.Extra, limit) ||
                bag.Extra > 0 && bag.Name != item.prefabName) return;
        }
        var prefab = item.m_BoltEntity.PrefabId;
        string name = item.prefabName;
        var position = item.transform.position;
        var obj = item.m_BoltEntity.gameObject;
        claimed.Add(frame.Item);
        try { BoltNetwork.Destroy(obj); }
        catch { claimed.Remove(frame.Item); throw; }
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
        else
        {
            bag.Name = name;
            bag.Prefab = prefab;
            bag.Limit = frame.Limit;
            bag.Extra++;
            bag.Notify();
        }
    }

    private sealed class Bag(NolanBehaviour owner, BoltConnection peer, ulong id)
    {
        internal readonly NolanBehaviour Owner = owner;
        internal readonly BoltConnection Peer = peer;
        internal readonly Supplies.Hold Hold = new();
        internal int Extra, Limit;
        internal PrefabId Prefab;
        internal string Name;
        private Vector3 position = owner.transform.position;
        private float emptySince = -1;

        internal void Notify()
        {
            if (Peer == null) count = Extra;
            else if (Owner && Owner.entity && Owner.entity.IsAttached && Owner.entity.IsController(Peer))
                Peer.StreamBytes(channel, new Il2CppStructArray<byte>(
                    new SupplyFrame(SupplyFrame.Count, id, (ulong)Extra, 1, false).Encode()));
        }

        internal bool Update()
        {
            bool attached = Owner && Owner.entity && Owner.entity.IsAttached && Owner.entity.NetworkId.PackedValue == id;
            if (attached) position = Owner.transform.position;
            if (Extra == 0) return attached;
            string held = attached ? Owner.state.CarryObjectName : null;
            int max = Peer == null ? (int)Settings[Key.Stack] : (int)Settings.Allowed(Key.Stack, Limit);
            bool release = Supplies.ReturnExtra(Extra, max, held, Name, attached && Owner.entity.IsOwner &&
                ProgressSource.Ready(Owner) && (Peer == null || Owner.entity.IsController(Peer)));
            if (release)
            {
                emptySince = -1;
                if (BoltNetwork.Instantiate(Prefab, position + Vector3.up * .35f, Quaternion.identity))
                {
                    Extra--;
                    Notify();
                }
                return true;
            }
            if (!string.IsNullOrEmpty(held)) { emptySince = -1; return true; }
            // Allow a normal swap to finish before refilling the native slot.
            if (emptySince < 0) emptySince = Time.time;
            if (Time.time - emptySince < .35f) return true;
            Owner.state.CarryObjectName = Name;
            if (Owner.state.CarryObjectName != Name) return true;
            Extra--;
            emptySince = -1;
            Notify();
            return true;
        }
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
        if (!Available) { label.Clear(); return; }
        if (Authority)
            foreach (var (id, bag) in bags)
                if (!bag.Update()) bags.Remove(id);
        if (!player || !player.entity || !player.entity.IsAttached || !player.gameUI || player.gameUI.UIOpen())
        {
            if (holding != 0 && player && player.entity && player.entity.IsAttached)
                Request(SupplyFrame.Hold, 0);
            holding = 0;
            preview.Advance(0, Time.time);
            label.Clear();
            return;
        }
        bool rescue = Settings.Flag(Key.Rescue) && (Authority || Settings.HasHostRules) && CanRescue(player);
        if (rescue && Time.time >= nextSearch)
        {
            nextSearch = Time.time + .15f;
            if (Time.time >= nextScan) Scan();
            kit = world.Values.Where(i => i && i.prefabName == "SurvivalFirstAid" && Close(player, i, 1.65f))
                .OrderBy(i => (i.transform.position - player.transform.position).sqrMagnitude).FirstOrDefault();
        }
        bool near = rescue && kit && Close(player, kit, 1.65f);
        ulong next = near && player.devourInput && player.devourInput.GetButton("Interact")
            ? kit.m_BoltEntity.NetworkId.PackedValue : 0;
        if (next != holding || next != 0 && Time.time >= nextHold)
        {
            holding = next;
            nextHold = Time.time + .15f;
            Request(SupplyFrame.Hold, next);
        }
        preview.Advance(next, Time.time);
        label.Show(player, near ? Settings.CaptionForRescue + "  " + (int)(100 * preview.Progress) + "%" :
            count > 0 && !string.IsNullOrEmpty(player.state.CarryObjectName) ? "×" + (count + 1) : null);
    }
}

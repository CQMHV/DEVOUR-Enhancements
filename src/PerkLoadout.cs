// SPDX-License-Identifier: AGPL-3.0-only
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Opsive.UltimateCharacterController.StateSystem;
using Photon.Bolt;
using UdpKit.Platform.Photon;
using UnityEngine;
using Properties = ExitGames.Client.Photon.Hashtable;
using Actor = Photon.Realtime.Player;

namespace Devour.Enhancements;

// The game's Perk and Perk2 remain the actual equipped slots. This layer
// extends gameplay queries only, never inventory ownership or loadout saves.
internal static class PerkLoadout
{
    private const string Property = "devour.enhancements.perks";
    private static readonly Dictionary<NolanPerkController, HashSet<string>> extra = new();
    private static readonly Dictionary<int, string> catalog = new();
    private static NolanBehaviour owner;
    private static Actor publisher;
    private static Photon.Realtime.Room room;
    private static string scope, published;
    private static bool enabled;
    private static float next, retry;

    internal static void Install(Harmony hooks)
    {
        void After(Type t, string method, string patch) =>
            hooks.Patch(AccessTools.DeclaredMethod(t, method), postfix: new HarmonyMethod(typeof(PerkLoadout), patch));
        After(typeof(NolanPerkController), "HasPerk", nameof(HasPerk));
        After(typeof(NolanPerkController), "GetPerks", nameof(GetPerks));
        After(typeof(NolanPerkController), "OnCarryObjectName", nameof(CarryChanged));
        After(typeof(InGameHelpers), "HasPerk", nameof(LocalPerk));
        After(typeof(InGameHelpers), "GetNearbyPlayerPerks", nameof(Nearby));
    }

    internal static void HasPerk(NolanPerkController __instance, string __0, ref bool __result)
    {
        if (!__result && extra.TryGetValue(__instance, out var perks)) __result = perks.Contains(__0);
    }

    // Native OnCarryObjectName returns after Supply Runner. Both can be
    // equipped now, so evaluate the skipped First Responder branch as well.
    internal static void CarryChanged(NolanPerkController __instance)
    {
        if (!owner || owner.nolanPerkController != __instance || !owner.entity || !owner.entity.IsAttached ||
            !extra.TryGetValue(__instance, out var names)) return;
        bool Equipped(string key) => names.Contains(key) || owner.state.Perk == key || owner.state.Perk2 == key;
        if (Equipped("PERK_SUPPLY_RUNNER") && Equipped("PERK_FIRST_RESPONDER"))
            StateManager.SetState(__instance.gameObject, "PerkFirstResponder", owner.state.CarryObjectName == "SurvivalFirstAid");
    }

    internal static void LocalPerk(string __0, ref bool __result)
    {
        if (!__result && extra.Count > 0 && owner && owner.nolanPerkController) HasPerk(owner.nolanPerkController, __0, ref __result);
    }

    internal static void GetPerks(NolanPerkController __instance, ref Il2CppStringArray __result)
    {
        if (__result == null || !extra.TryGetValue(__instance, out var perks)) return;
        var merged = new List<string>();
        foreach (var key in __result) merged.Add(key);
        int before = merged.Count;
        foreach (var key in perks) if (!merged.Contains(key)) merged.Add(key);
        if (merged.Count != before) __result = new Il2CppStringArray(merged.ToArray());
    }

    internal static void Nearby(Il2CppReferenceArray<InGameHelpers.NearbyPerks> __result)
    {
        if (__result == null || extra.Count == 0) return;
        foreach (var row in __result)
        {
            if (row == null || !row.character) continue;
            var controller = row.character.GetComponent<NolanPerkController>();
            if (!controller || !extra.ContainsKey(controller)) continue;
            var names = row.perks;
            GetPerks(controller, ref names);
            row.perks = names;
        }
    }

    private static void Remove(NolanPerkController c, string key)
    {
        var obj = c.gameObject;
        void Off(string name) => StateManager.SetState(obj, name, false);
        void Battery(string name) => c.batteryAttribute?.SetState(name, false);
        switch (key)
        {
            case "PERK_SPEEDY": Off("PerkSpeedy"); break;
            case "PERK_FAST_WORKER": Off("FastWorkerPerk"); break;
            case "PERK_FIELD_MEDIC": Off("PerkFieldMedic"); break;
            case "PERK_SPEED_WALKER": Off("PerkSpeedWalker"); break;
            case "PERK_TEAMWORK": c.hasTeamworkPerk = false; Battery("PerkTeamwork"); break;
            case "PERK_REGENERATION": Battery("PerkRegeneration"); Battery("PerkRegenerationHardMode"); break;
            case "PERK_CONSERVATIONIST": Battery("PerkConservationist"); Battery("PerkConservationistHardMode"); break;
            case "PERK_PATIENT": Battery("PerkPatient"); Battery("PerkPatientHardMode"); break;
            case "PERK_FULLY_CHARGED": Battery("PerkFullyCharged"); break;
            case "PERK_FIRST_RESPONDER": Off("PerkFirstResponder"); break;
            case "PERK_SUPPLY_RUNNER": Off("PerkSupplyRunner"); break;
            case "PERK_ACCELERATION": Off("PerkAcceleration"); break;
            case "PERK_AFTERSHOCK": Off("PerkAftershock"); break;
            case "PERK_CRAWLER": Off("PerkCrawler"); Off("PerkCrawlerVent"); break;
            case "PERK_EVADER": Off("PerkEvader"); break;
            case "PERK_DURACELL_BUNNY": Off("PerkDuracellBunny"); break;
        }
    }

    private static void Apply(NolanBehaviour player, HashSet<string> names)
    {
        var c = player.nolanPerkController;
        names.Remove(player.state.Perk);
        names.Remove(player.state.Perk2);
        extra.TryGetValue(c, out var old);
        if (old == null && names.Count == 0 || old != null && old.SetEquals(names)) return;
        if (names.Count == 0) extra.Remove(c);
        else extra[c] = names;
        if (player != owner) return;
        if (old != null)
            foreach (var key in old)
                if (!names.Contains(key) && key != player.state.Perk && key != player.state.Perk2) Remove(c, key);
        foreach (var key in names)
            if (old == null || !old.Contains(key)) c.PerkChanged(key);
        if (names.Contains("PERK_FIRST_RESPONDER") || names.Contains("PERK_SUPPLY_RUNNER") ||
            old?.Contains("PERK_FIRST_RESPONDER") == true || old?.Contains("PERK_SUPPLY_RUNNER") == true)
            c.OnCarryObjectName();
        if (names.Contains("PERK_CONSERVATIONIST")) c.OnIsFlashlightActive(player.state.IsFlashlightActive);
    }

    private static string Read(Actor actor) => actor.CustomProperties?[Property]?.ToString();

    internal static void Clear()
    {
        if (owner && owner.entity && owner.entity.IsAttached && owner.nolanPerkController)
            Apply(owner, new());
        extra.Clear();
        if (published != null && publisher != null && PhotonPoller._instance &&
            PhotonPoller._instance.LoadBalancerClient?.CurrentRoom?.Pointer == room?.Pointer &&
            Read(publisher) == published)
            publisher.SetCustomProperties(new Properties { [Property] = "" }, null, null);
        owner = null;
        room = null;
        publisher = null;
        published = scope = null;
        next = retry = 0;
    }

    internal static void Tick(NolanBehaviour player, Settings settings)
    {
        if (!BoltNetwork.IsRunning || !player || !player.entity || !player.entity.IsAttached ||
            !player.m_Survival || !player.nolanPerkController)
        {
            if (owner != null || publisher != null || extra.Count != 0) Clear();
            return;
        }
        var client = !BoltNetwork.IsSinglePlayer && PhotonPoller._instance ? PhotonPoller._instance.LoadBalancerClient : null;
        var here = client?.InRoom == true ? client.CurrentRoom : null;
        if (owner != player || here?.Pointer != room?.Pointer || here != null && publisher?.ActorNumber != client.LocalPlayer?.ActorNumber)
        {
            Clear();
            owner = player;
            room = here;
            publisher = here == null ? null : client.LocalPlayer;
            if (room != null) scope = $"1-{room.Name}-";
        }
        bool active = settings.Flag(Key.AllUnlockedPerks);
        float now = Time.unscaledTime;
        if (active == enabled && now < next) return;
        enabled = active;
        next = now + .5f;
        if (!active && room == null && extra.Count == 0) return;
        catalog.Clear();
        var options = OptionsHelpers.singleton;
        var inventory = active ? SteamInventoryManager.Instance : null;
        var ids = new List<int>();
        var names = new HashSet<string>();
        if (options && options.perks != null)
            foreach (var perk in options.perks)
            {
                if (perk == null || perk.steamItemDefID <= 0 || string.IsNullOrEmpty(perk.localizedNameKey) ||
                    !catalog.TryAdd(perk.steamItemDefID, perk.localizedNameKey)) continue;
                if (!inventory || !inventory.UserHasItem(perk.steamItemDefID)) continue;
                names.Add(perk.localizedNameKey);
                ids.Add(perk.steamItemDefID);
            }
        Apply(player, names);
        if (publisher == null) return;
        ulong localId = player.entity.NetworkId.PackedValue;
        string marker = ids.Count == 0 ? "" : $"{scope}{localId:X16}:{string.Join(",", ids)}";
        if (published != marker) { published = marker; retry = 0; }
        if (now >= retry && (Read(publisher) ?? "") != marker)
        {
            retry = now + 2;
            publisher.SetCustomProperties(new Properties { [Property] = marker }, null, null);
        }
        var seen = new HashSet<NolanPerkController> { player.nolanPerkController };
        if (!BoltNetwork.IsServer || settings.Allowed(Key.AllUnlockedPerks, 1) != 0)
            foreach (var actor in room.Players.Values)
            {
                if (actor == null || actor.IsInactive || actor.ActorNumber == publisher.ActorNumber) continue;
                string data = Read(actor);
                if (data == null || data.Length <= scope.Length + 17 || data.Length > 2048 ||
                    !data.StartsWith(scope, StringComparison.Ordinal) || data[scope.Length + 16] != ':' ||
                    !ulong.TryParse(data.AsSpan(scope.Length, 16), System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture, out var id) || id == 0 || id == localId) continue;
                var entity = BoltNetwork.FindEntity(new NetworkId(id));
                if (!entity || !entity.IsAttached) continue;
                var remote = entity.GetComponent<NolanBehaviour>();
                if (!remote || remote == player || !remote.nolanPerkController || remote.entity != entity) continue;
                var keys = new HashSet<string>();
                foreach (var raw in data[(scope.Length + 17)..].Split(','))
                    if (int.TryParse(raw, out int def) && catalog.TryGetValue(def, out var key)) keys.Add(key);
                if (seen.Add(remote.nolanPerkController)) Apply(remote, keys);
            }
        foreach (var c in extra.Keys.ToArray()) if (!seen.Contains(c)) extra.Remove(c);
    }
}

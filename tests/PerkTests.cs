// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.Enhancements;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using Photon.Realtime;
using UdpKit.Platform.Photon;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    internal class Il2CppStringArray(string[] names) : List<string>(names);
    internal class Il2CppReferenceArray<T> : List<T>
    {
        public Il2CppReferenceArray() { }
        public Il2CppReferenceArray(int count) { AddRange(Enumerable.Repeat(default(T), count)); }
        public int Length => Count;
    }
}
namespace Opsive.UltimateCharacterController.StateSystem
{
    internal class State
    {
        public string Name;
        public bool m_Active;
        public bool Active => m_Active;
        public Il2CppReferenceArray<State> m_BlockStates;
        public bool IsBlocked() => m_BlockStates?.Any(s => s.Active && !s.IsBlocked()) == true;
    }
    internal class StateManager
    {
        public static StateManager Instance { get; } = new();
        public int Refreshes;
        public void CombineStates(State target, bool active, Il2CppReferenceArray<State> states)
        {
            if (!active || !target.Active || !states.Contains(target)) throw new Exception("invalid state refresh");
            Refreshes++;
        }
        public static readonly HashSet<string> Active = new();
        public static void SetState(GameObject obj, string key, bool active)
        {
            if (active) Active.Add(key); else Active.Remove(key);
        }
    }
}
internal sealed record CharacterPerk(int steamItemDefID, string localizedNameKey);
internal sealed class OptionsHelpers : MonoBehaviour
{
    public static OptionsHelpers singleton;
    public List<CharacterPerk> perks = new();
}
internal sealed class SteamInventoryManager : MonoBehaviour
{
    public static SteamInventoryManager Instance;
    internal readonly HashSet<int> Owned = new();
    public bool UserHasItem(int id) => Owned.Contains(id);
}
internal partial class InGameHelpers
{
    internal class NearbyPerks
    {
        public GameObject character { get; set; }
        public Il2CppStringArray perks { get; set; }
    }
}
internal partial class NolanBehaviour
{
    public NolanPerkController nolanPerkController { get; set; }
}
internal class NolanPerkController : MonoBehaviour
{
    public bool hasTeamworkPerk { get; set; }
    public Opsive.UltimateCharacterController.Traits.Attribute batteryAttribute = new();
    public readonly List<string> Applied = new();
    public bool HasPerk(string key) => Applied.Contains(key);
    public void PerkChanged(string key) => Applied.Add(key);
    public void OnCarryObjectName() { }
    public void OnIsFlashlightActive(bool active) { }
}

internal static partial class SupplyTests
{
    internal static void Perks(Action<bool, string> check)
    {
        var saved = (PhotonPoller._instance, Object.Scene, BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer,
            BoltNetwork.IsServer, Time.unscaledTime);
        using var options = new Settings(new ConfigFile());
        var toggle = Option.All[(int)Key.AllUnlockedPerks];
        check(toggle.Toggle && toggle.Page == 5 && toggle.HasRule && !options.Flag(toggle.Key), "perks off by default");
        var hooks = new HarmonyLib.Harmony();
        PerkLoadout.Install(hooks);
        check(hooks.Hooks.Count == 5, "personal and proximity perk hooks");
        var me = Character(56, new Survival());
        var other = Character(57, me.m_Survival);
        other.entity.IsOwner = false;
        me.nolanPerkController = me.gameObject.AddComponent<NolanPerkController>();
        other.nolanPerkController = other.gameObject.AddComponent<NolanPerkController>();
        Object.Scene = [me.entity, other.entity];
        BoltNetwork.IsSinglePlayer = BoltNetwork.IsServer = BoltNetwork.IsRunning = true;
        var inventory = SteamInventoryManager.Instance = new();
        inventory.Owned.UnionWith([1, 2, 3]);
        OptionsHelpers.singleton = new() { perks = [new(1, "PERK_SPEEDY"), new(2, "PERK_FIELD_MEDIC"),
            new(3, "PERK_FAST_WORKER"), new(4, "PERK_EVADER")] };
        me.state.Perk = "PERK_FIELD_MEDIC";
        me.state.Perk2 = "PERK_FAST_WORKER";
        void Tick()
        {
            Time.unscaledTime++;
            PerkLoadout.Tick(me, options);
        }
        bool Has(NolanBehaviour p, string name)
        {
            bool result = false;
            PerkLoadout.HasPerk(p.nolanPerkController, name, ref result);
            return result;
        }
        Tick();
        check(!Has(me, "PERK_SPEEDY"), "no extra perks before enabling");
        options.Set(toggle, 1);
        Tick();
        Tick();
        check(me.nolanPerkController.Applied.SequenceEqual(["PERK_SPEEDY"]) && !Has(me, "PERK_EVADER"),
            "only earned extras, no repeated activation");
        var names = new Il2CppStringArray([me.state.Perk, me.state.Perk2]);
        PerkLoadout.GetPerks(me.nolanPerkController, ref names);
        check(names.SequenceEqual(["PERK_FIELD_MEDIC", "PERK_FAST_WORKER", "PERK_SPEEDY"]), "retain original slots");
        var room = new Room(71) { Players = { [1] = new(1), [2] = new(2) } };
        var client = new LoadBalancingClient { CurrentRoom = room, LocalPlayer = room.Players[1] };
        PhotonPoller._instance = new() { LoadBalancerClient = client };
        BoltNetwork.IsSinglePlayer = false;
        Tick();
        const string key = "devour.enhancements.perks";
        var peer = room.Players[2];
        check(client.LocalPlayer.CustomProperties[key].EndsWith(":1,2,3"), "only owned definitions advertised");
        peer.CustomProperties[key] = $"1-{room.Name}-{57:X16}:4,999";
        Tick();
        check(Has(other, "PERK_EVADER") && !Has(me, "PERK_EVADER"), "remote effect isolated");
        var nearby = new InGameHelpers.NearbyPerks { character = other.gameObject, perks = new(["original"]) };
        PerkLoadout.Nearby([nearby]);
        check(nearby.perks.SequenceEqual(["original", "PERK_EVADER"]), "AI sees teammate perks from catalog");
        OptionsHelpers.singleton.perks.Add(new(5, "PERK_SUPPLY_RUNNER"));
        OptionsHelpers.singleton.perks.Add(new(6, "PERK_FIRST_RESPONDER"));
        inventory.Owned.UnionWith([5, 6]);
        Tick();
        var states = Opsive.UltimateCharacterController.StateSystem.StateManager.Active;
        me.state.CarryObjectName = "SurvivalFirstAid";
        PerkLoadout.CarryChanged(me.nolanPerkController);
        check(states.Contains("PerkFirstResponder"), "first responder with supply runner");
        me.state.CarryObjectName = "SurvivalGoat";
        PerkLoadout.CarryChanged(me.nolanPerkController);
        check(!states.Contains("PerkFirstResponder"), "leaving the kit removes the effect");
        peer.IsInactive = true;
        options.Set(toggle, 0);
        Tick();
        check(!Has(other, "PERK_EVADER") && !Has(me, "PERK_SPEEDY") &&
            client.LocalPlayer.CustomProperties[key] == "" && me.state.Perk == "PERK_FIELD_MEDIC" &&
            me.state.Perk2 == "PERK_FAST_WORKER", "restore on disable and departure");
        peer.IsInactive = false;
        client.CurrentRoom = new Room(72) { Players = { [1] = client.LocalPlayer, [2] = peer } };
        Tick();
        check(!Has(other, "PERK_EVADER"), "no stale perks in new room");
        PerkLoadout.Clear();
        OptionsHelpers.singleton = null;
        SteamInventoryManager.Instance = null;
        (PhotonPoller._instance, Object.Scene, BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer,
            BoltNetwork.IsServer, Time.unscaledTime) = saved;
    }
}

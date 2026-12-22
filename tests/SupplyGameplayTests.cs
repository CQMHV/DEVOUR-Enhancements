// SPDX-License-Identifier: AGPL-3.0-only
using System.Reflection;
using BepInEx.Configuration;
using Devour.Enhancements;
using Devour.LocalizationAPI;
using HarmonyLib;
using Photon.Bolt;
using UdpKit;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

internal static partial class SupplyTests
{
    private delegate void CanInteract(ObjectInteractable item, GameObject player, ref bool result);
    private delegate bool Drop(string name, BoltEntity owner, bool knockout, BoltEntity attacker);

    internal static GameUI Interface()
    {
        var ui = new GameUI { mapController = new ManorMapController() };
        var canvas = new GameObject("Canvas", typeof(RectTransform));
        ui.uiCanvasRT = (RectTransform)canvas.transform;
        var hand = new GameObject("Held Item", typeof(RectTransform));
        hand.transform.SetParent(canvas.transform, false);
        var rect = (RectTransform)hand.transform;
        ((RectTransform)canvas.transform).sizeDelta = new(1280, 720);
        rect.anchorMin = rect.anchorMax = rect.pivot = new(0, 1);
        rect.anchoredPosition = new(15, -15);
        rect.sizeDelta = new(50, 50);
        ui.heldItemCanvasGroup = hand.AddComponent<CanvasGroup>();
        ui.heldItemCanvasGroup.Component = rect;
        foreach (var icon in typeof(GameUI).GetProperties().Where(p => p.PropertyType == typeof(GameObject) && p.Name.StartsWith("heldItem")))
        {
            var obj = new GameObject(icon.Name, typeof(RectTransform));
            obj.transform.SetParent(rect, false);
            obj.AddComponent<Image>().sprite = new Sprite();
            icon.SetValue(ui, obj);
        }
        return ui;
    }

    private static NolanBehaviour Character(ulong id, Survival match)
    {
        var player = new NolanBehaviour { m_Survival = match, gameUI = Interface() };
        player.cameraAnchor.transform.position = new Vector3(0, 1.644f, 0);
        player.locomotion.LookSource.GameObject.transform.position = player.cameraAnchor.transform.position;
        player.Body.bounds = new(new(0, .91f, 0), new(.7f, 1.82f, .7f));
        player.entity = new BoltEntity
        {
            NetworkId = new(id), IsAttached = true, IsOwner = true, Component = player,
            gameObject = player.gameObject
        };
        return player;
    }

    private static SurvivalInteractable Ground(ulong id, string name)
    {
        var obj = new GameObject(name);
        obj.AddComponent<BoxCollider>().bounds = new(new(0, .15f, 0), new(.3f, .3f, .3f));
        return new SurvivalInteractable
        {
            prefabName = name, interactObjectState = new(), gameObject = obj,
            m_BoltEntity = new BoltEntity { IsAttached = true, IsOwner = true, NetworkId = new(id), gameObject = obj, PrefabId = name }
        };
    }

    private static GameObject Widget(int slot, string name)
    {
        return GameObject.Widgets.Last(o => o.Name == name && o.transform.parent?.gameObject.Name == "Carry slot " + slot &&
            o.transform.parent.parent.gameObject.Alive);
    }

    private static void Gameplay(Action<bool, string> check)
    {
        var old = (Time.time, Time.unscaledTime, Object.Scene, LocalizationApi.LanguageFont,
            BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, BoltNetwork.IsServer);
        LocalizationApi.LanguageFont = new Font();
        using var settings = Plugin.Options = new Settings(new ConfigFile());
        void Set(Key key, int n) => settings.Set(Option.All[(int)key], n);
        var hooks = new Harmony();
        SurvivalTools.Install(hooks);
        T Hook<T>(string name) where T : Delegate
        {
            var method = hooks.Hooks[name];
            return method.Type.GetMethod(method.Name, BindingFlags.NonPublic | BindingFlags.Static).CreateDelegate<T>();
        }
        var start = Hook<Action>("GlobalEventListenerBase.BoltStartBeginInvoke");
        var can = Hook<CanInteract>("SurvivalInteractable.CanInteract");
        var pickup = Hook<Func<SurvivalInteractable, GameObject, bool>>("SurvivalInteractable.Interact");
        var emote = Hook<Func<Emote, bool>>("Emote.CanStartAbility");
        var drop = Hook<Drop>("InGameHelpers.CreateDroppedObject");
        var receive = Hook<Action<BoltConnection, UdpStreamData>>("GlobalEventListenerBase.StreamDataReceivedInvoke");
        start();
        BoltNetwork.IsRunning = BoltNetwork.IsSinglePlayer = BoltNetwork.IsServer = true;
        var player = Character(101, new Survival());
        var ui = player.gameUI;
        var hand = (RectTransform)ui.heldItemCanvasGroup.transform;
        var home = hand.anchoredPosition;
        var shortcut = new Emote { m_NolanBehaviour = player };
        var supplies = Enumerable.Range(0, 10).Select(i => Ground((ulong)(1000 + i), i < 5 ? Oil : Bone)).ToArray();
        Object.Scene = [player.entity, ..supplies];
        void Tick(float dt = .2f)
        {
            Time.time += dt;
            Time.unscaledTime = Time.time;
            SurvivalTools.Tick(player);
        }
        void Press(KeyCode key, float scroll = 0)
        {
            Input.Digit = key;
            Input.mouseScrollDelta = new(0, scroll);
            Tick();
            Input.Digit = KeyCode.None;
            Input.mouseScrollDelta = default;
        }
        bool Allowed(ObjectInteractable item, bool native = true)
        {
            can(item, player.gameObject, ref native);
            return native;
        }
        void Take(string item)
        {
            string previous = player.state.CarryObjectName;
            player.pendingCarryObjectNameHost = item;
            if (!string.IsNullOrEmpty(previous))
            {
                var oldPosition = hand.anchoredPosition;
                check(!drop(previous, player.entity, false, null), "accepted swap stows old hand " + previous);
                Tick();
                Tick();
                check(hand.anchoredPosition == oldPosition, "pending native swap keeps its active icon in place");
            }
            player.state.CarryObjectName = item;
            player.pendingCarryObjectNameHost = null;
            Tick();
        }
        string Count(int i) => Widget(i, "Quantity").GetComponent<Text>().text;
        Sprite Icon(int i) => Widget(i, "Item").GetComponent<Image>().sprite;
        bool Displayed(int i) => Widget(i, "Item").GetComponent<Image>().enabled && Icon(i);
        bool Selected(int i) => Widget(i, "Selected").GetComponent<Image>().enabled;
        RectTransform Cell(int i) => (RectTransform)Widget(i, "Item").transform.parent;
        void CheckBar(int count, int selected)
        {
            var root = (RectTransform)Cell(1).parent;
            var bounds = hand.rect;
            check(root.parent == hand.parent && root.anchoredPosition.x == hand.anchoredPosition.x &&
                root.anchoredPosition.y < hand.anchoredPosition.y - bounds.height - 25,
                "inventory starts below the original icon and use binding");
            for (int i = 1; i <= count; i++)
            {
                var rect = Cell(i);
                check(Displayed(i) && Selected(i) == (i == selected) && rect.gameObject.activeInHierarchy &&
                    !string.IsNullOrEmpty(Count(i)), "show all quantities and one selected item " + i);
                check(rect.sizeDelta == new Vector2(bounds.width / 2, bounds.height / 2) &&
                    ((RectTransform)Widget(i, "Item").transform).sizeDelta == rect.sizeDelta &&
                    ((RectTransform)Widget(i, "Mark").transform).sizeDelta == rect.sizeDelta,
                    "slot, icon and offering mark each use a quarter of the native area");
                var label = (RectTransform)Widget(i, "Quantity").transform;
                check(label.anchoredPosition.y + label.sizeDelta.y / 2 < -rect.sizeDelta.y / 2 &&
                    -root.anchoredPosition.y - rect.anchoredPosition.y + rect.sizeDelta.y / 2 -
                        label.anchoredPosition.y + label.sizeDelta.y / 2 <= SupplyBar.Bottom,
                    "quantity clears the small icon and stays above the top-left radar exclusion");
                for (int j = 1; j < i; j++)
                {
                    var other = Cell(j);
                    check(Math.Abs(other.anchoredPosition.x - rect.anchoredPosition.x) >= label.sizeDelta.x ||
                        Math.Abs(other.anchoredPosition.y - rect.anchoredPosition.y) >= rect.sizeDelta.y + 23,
                        "adjacent key, icon and quantity groups do not overlap");
                }
            }
        }
        player.state.CarryObjectName = Pig;
        Tick();
        Input.Digit = KeyCode.Alpha1;
        check(emote(shortcut) && SupplyBar.Bottom == 0, "one slot preserves native input and native UI");
        Set(Key.Stack, 5);
        Set(Key.Slots, 3);
        Tick();
        check(!emote(shortcut) && emote(new Emote { m_NolanBehaviour = player, m_ForcedEmote = new() }) &&
            emote(new Emote { m_NolanBehaviour = new NolanBehaviour() }), "only local digit emotes intercepted");
        Input.Digit = KeyCode.None;
        check(emote(shortcut), "no key, no suppression");
        check(!Allowed(new GoatInteractable { prefabName = "SurvivalGoat" }) && Allowed(supplies[0]) &&
            Allowed(new SurvivalInteractable { prefabName = "Key" }), "no second offering and no key restrictions");
        check(drop(Pig, player.entity, false, null) && drop(Pig, player.entity, true, null), "normal manual and knockout drops");
        player.pendingCarryObjectNameHost = Oil;
        check(!drop(Pig, player.entity, false, null), "reserve the old item while the exchange is pending");
        Tick();
        check(Displayed(1) && Selected(1) && hand.anchoredPosition == home,
            "pending exchange keeps the pig visible in both hand and inventory");
        player.pendingCarryObjectNameHost = null;
        Tick();
        check(Count(1) == "×1" && Displayed(1) && player.state.CarryObjectName == Pig,
            "cancellation keeps both icons without increasing stock");
        CheckBar(1, 1);
        Take(Oil);
        Take(Bone);
        player.Placing = true;
        check(!Allowed(supplies[0]) && !Allowed(supplies[5]), "no reserve or hand stacking during placement");
        player.Placing = false;
        // The bale sits between the player's knees and the can. From the
        // native look position the pickup is directly in sight.
        var bale = new BoxCollider();
        var raised = supplies[0];
        raised.transform.position = new(0, 1.35f, 1.3f);
        var canShape = raised.gameObject.GetComponent<BoxCollider>();
        canShape.bounds = new(new(0, 1.64f, 1.3f), new(.7f, .58f, .47f));
        Physics.Segment = (eye, point) => eye.y + (point.y - eye.y) * (.7f / point.z) < 1.35f ? bale : canShape;
        check(Allowed(raised) && !pickup(raised, player.gameObject), "interact with a can at eye level");
        Physics.Segment = null;
        Tick();
        check(Count(2) == "×2" && BoltNetwork.Destroyed.SequenceEqual([raised.gameObject]),
            "pick up the can on the bale without climbing onto it");
        check(Selected(2) && !Selected(3) && player.state.CarryObjectName == Oil && Count(3) == "×1",
            "picking up another can equips the oil stack and stores the bone");
        foreach (var item in supplies.Where((_, i) => i is not (0 or 4 or 9)))
        {
            check(Allowed(item, false) && !pickup(item, player.gameObject), "stack on selected and reserved slots");
            Tick();
            check(player.state.CarryObjectName == item.prefabName && Selected(item.prefabName == Oil ? 2 : 3),
                "each stack pickup selects its own item without spending the old hand");
        }
        check(Count(1) == "×1" && Count(2) == "×5" && Count(3) == "×5" && BoltNetwork.Destroyed.Count == 8 &&
            Icon(1) == ui.heldItemPigIcon.GetComponent<Image>().sprite && Icon(2) == ui.heldItemGasolineIcon.GetComponent<Image>().sprite &&
            Icon(3) == ui.heldItemBoneIcon.GetComponent<Image>().sprite && hand.anchoredPosition == home,
            "all three inventory icons including the selected bone with native hand unmoved");
        CheckBar(3, 3);
        check(!Allowed(supplies[4]) && !Allowed(supplies[9]) && !Allowed(Ground(99, Kit)), "both stacks and slots full");
        check(!Allowed(new ManorCleanHeadInteractable { interactObjectState = new() { Metadata = "Head-Clean-Mary" } }),
            "the Manor's specialized interaction enforces the offering and slot limits");
        int widgets = GameObject.Widgets.Count;
        for (int i = 0; i < 20; i++) Tick();
        check(widgets == GameObject.Widgets.Count, "no HUD growth during steady inventory");
        Press(KeyCode.Alpha1);
        check(player.state.CarryObjectName == Pig && hand.anchoredPosition == home && Count(2) == "×5", "digit selects live pig");
        CheckBar(3, 1);
        ui.isVoteActive = true;
        Press(KeyCode.Alpha2);
        ui.isVoteActive = false;
        ui.Wheel = true;
        Press(KeyCode.None, -1);
        ui.Wheel = false;
        player.Placing = true;
        Press(KeyCode.Alpha2);
        player.Placing = false;
        check(player.state.CarryObjectName == Pig, "voting, emote wheel and placement block switches");
        Press(KeyCode.None, 1);
        check(player.state.CarryObjectName == Bone, "wheel back wraps to last used slot");
        Press(KeyCode.None, -1);
        check(player.state.CarryObjectName == Pig, "wheel forward wraps to first slot");
        Press(KeyCode.Alpha2);
        player.state.CarryObjectName = "";
        Tick();
        check(player.state.CarryObjectName == "" && Count(2) == "×4", "immediate count after actual use");
        Tick(.36f);
        check(player.state.CarryObjectName == Oil && Count(2) == "×4", "auto-refill is not a second pickup");
        ui.Open = true;
        Press(KeyCode.Alpha1);
        check(hand.anchoredPosition == home && SupplyBar.Bottom == 0 && player.state.CarryObjectName == Oil, "menu restores original control");
        ui.Open = false;
        Tick();
        check(hand.anchoredPosition == home, "resuming never moves the native hand");
        CheckBar(3, 2);
        player.Crawling = true;
        InGameHelpers.FailDrop = true;
        Tick();
        InGameHelpers.FailDrop = false;
        for (int i = 0; i < 15; i++) Tick();
        var drops = InGameHelpers.Drops;
        check(drops.Count == 9 && drops.Count(x => x == Pig) == 1 && drops.Count(x => x == Oil) == 3 &&
            drops.Count(x => x == Bone) == 5 && SupplyBar.Bottom == 0, "failed drop retried, no duplicate of the hand on knockout");
        drops.Clear();
        player.state.CarryObjectName = "";
        player.Crawling = false;
        Tick();
        Take("Egg-Clean-2");
        check(Displayed(1) && Selected(1) && Widget(1, "Mark").GetComponent<Image>().enabled &&
            Widget(1, "Mark").GetComponent<Image>().sprite == ui.heldItemEggTypeSprites[2],
            "active egg still shows its symbol on the inventory icon");
        Take(Kit);
        check(Icon(1) == ui.heldItemEggCleanIcon.GetComponent<Image>().sprite &&
            Widget(1, "Mark").GetComponent<Image>().sprite == ui.heldItemEggTypeSprites[2], "stored clean egg keeps its symbol");
        Set(Key.Slots, 1);
        Tick();
        check(drops.SequenceEqual(["Egg-Clean-2"]) && player.state.CarryObjectName == Kit &&
            hand.anchoredPosition == home && Count(1) == "×1", "reduce capacity drops exact metadata and preserves selected slot");
        drops.Clear();
        Set(Key.Slots, 10);
        foreach (var supply in new[] { Oil, Bone, "SurvivalHay", "SurvivalBattery", "SurvivalRottenFood", "SurvivalBleach",
            "SurvivalFuse", "SurvivalCake", "RitualBook-Active-1" }) Take(supply);
        check(Widget(10, "Key").GetComponent<Text>().text == "0" && hand.anchoredPosition == home &&
            Cell(6).anchoredPosition == new Vector2(0, -50) && SupplyBar.Bottom == 195,
            "two rows of five leave the native hand in place at 1280 wide");
        CheckBar(10, 10);
        Press(KeyCode.Alpha4);
        check(player.state.CarryObjectName == "SurvivalHay" && Icon(10) == ui.heldItemRitualBookActiveIcon.GetComponent<Image>().sprite &&
            Widget(10, "Mark").GetComponent<Image>().sprite == ui.heldItemRitualBookSprites[1], "active ritual book keeps its mark in reserve");
        Press(KeyCode.Alpha0);
        var hay = Ground(950, "SurvivalHay");
        hay.Tag = "Hay";
        hay.transform.position = new(0, 1.3f, 1.4f);
        hay.gameObject.GetComponent<BoxCollider>().bounds = new(new(0, 1.38f, 1.4f), new(.55f, .36f, 1.23f));
        Object.Scene = [player.entity, hay];
        Tick(.4f);
        BoltNetwork.FailDestroy = true;
        bool failed = false;
        try { pickup(hay, player.gameObject); }
        catch (Exception e) when (e.InnerException is InvalidOperationException { Message: "Simulated pickup failure" })
        {
            failed = true;
        }
        finally { BoltNetwork.FailDestroy = false; }
        Tick();
        check(failed && player.m_Survival.Carried.Count == 0 && Count(4) == "×1" && Selected(10) &&
            player.state.CarryObjectName == "RitualBook-Active-1",
            "a failed pickup leaves the lure active, the stack unchanged and the book equipped");
        var look = player.locomotion.LookSource.GameObject.transform;
        look.position = new(0, 1.1f, 0);
        Physics.Segment = (eye, point) => eye == look.position && point.y > 1.5f ? null : bale;
        check(!pickup(hay, player.gameObject) && player.m_Survival.Carried.Single() == hay.gameObject,
            "the visible top of a pickup box works when its pivot and near face are behind a ledge");
        Physics.Segment = null;
        look.position = player.cameraAnchor.transform.position;
        Tick();
        check(Selected(4) && Count(4) == "×2" && player.state.CarryObjectName == "SurvivalHay" &&
            Count(10) == "×1" && Widget(10, "Mark").GetComponent<Image>().sprite == ui.heldItemRitualBookSprites[1],
            "stacked bait replaces the hand while preserving the ritual book and its mark");
        Press(KeyCode.Alpha0);
        check(player.state.CarryObjectName == "RitualBook-Active-1" && Count(4) == "×2", "digit zero selects slot ten");
        ((RectTransform)hand.parent).sizeDelta = new Vector2(1920, 1080);
        Tick();
        check(SupplyBar.Bottom == 145 && hand.anchoredPosition == home && Cell(10).anchoredPosition.y == 0,
            "ten small icons in one row at 1920, with the hand still at its native position");
        CheckBar(10, 10);
        hand.sizeDelta = new(64, 48);
        hand.anchoredPosition = new(22, -30);
        Tick();
        CheckBar(10, 10);
        check(hand.sizeDelta == new Vector2(64, 48) && hand.anchoredPosition == new Vector2(22, -30),
            "follow runtime native layout changes without writing to the held item");
        hand.sizeDelta = new(50, 50);
        hand.anchoredPosition = home;
        Tick();
        player.state.CarryObjectName = "RitualBook-Inactive-1";
        Tick();
        check(Displayed(10) && Selected(10) && Icon(10) == ui.heldItemRitualBookInactiveIcon.GetComponent<Image>().sprite,
            "in-place activation changes also refresh the currently selected small icon");
        Press(KeyCode.Alpha1);
        check(Icon(10) == ui.heldItemRitualBookInactiveIcon.GetComponent<Image>().sprite &&
            Count(10) == "×1", "transformed book is a single item with the new state");
        var floor = Ground(951, Oil);
        Object.Scene = [player.entity, floor];
        player.state.CarryObjectName = "";
        Tick(.4f);
        check(Allowed(floor) && !pickup(floor, player.gameObject) && player.state.CarryObjectName == Oil,
            "a pickup fills the briefly empty hand before auto-refill");
        Tick(.4f);
        check(Selected(2) && Count(2) == "×2" && Count(4) == "×2" && Count(10) == "×1",
            "the delayed refill never duplicates or replaces a new pickup");
        SurvivalTools.Reset();
        check(SupplyBar.Bottom == 0 && hand.anchoredPosition == home, "shutdown releases UI");
        BoltNetwork.Destroyed.Clear();
        Network(check, start, drop, receive);
        (Time.time, Time.unscaledTime, Object.Scene, LocalizationApi.LanguageFont,
            BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, BoltNetwork.IsServer) = old;
        Plugin.Options = null;
    }
}

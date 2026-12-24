// SPDX-License-Identifier: AGPL-3.0-only
using System.Reflection;
using Battery = Opsive.UltimateCharacterController.Traits.Attribute;
using BehaviorDesigner.Runtime.Tasks.Unity.SharedVariables;
using BehaviorDesigner.Runtime.Tasks.UltimateCharacterController;
using TaskStatus = BehaviorDesigner.Runtime.Tasks.TaskStatus;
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
    private delegate void BatteryTick(Battery target, out float? savedAmount);
    private delegate void AttributeWrite(Opsive.UltimateCharacterController.Traits.Attribute target, ref float value);
    private delegate bool StartGrab<T>(T task, ref TaskStatus result);
    private delegate void SaveHand(NolanBehaviour player, BoltEntity victim, out string hand);
    private delegate bool Drop(string name, BoltEntity owner, bool knockout, BoltEntity attacker);

    internal static GameUI Interface()
    {
        var ui = new GameUI { mapController = new ManorMapController() };
        var canvas = new GameObject("Canvas", typeof(RectTransform));
        ui.uiCanvasRT = (RectTransform)canvas.transform;
        canvas.AddComponent<Canvas>();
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
        T Hook<T>(string name, bool finalizer = false) where T : Delegate
        {
            var method = (finalizer ? hooks.Finalizers : hooks.Hooks)[name];
            return method.Type.GetMethod(method.Name, BindingFlags.NonPublic | BindingFlags.Static).CreateDelegate<T>();
        }
        var start = Hook<Action>("GlobalEventListenerBase.BoltStartBeginInvoke");
        var can = Hook<CanInteract>("SurvivalInteractable.CanInteract");
        var pickup = Hook<Func<SurvivalInteractable, GameObject, bool>>("SurvivalInteractable.Interact");
        var emote = Hook<Func<Emote, bool>>("Emote.CanStartAbility");
        var knockout = Hook<Func<NolanBehaviour, bool>>("NolanBehaviour.KnockoutDropObject");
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
        RectTransform Cell(int i) => (RectTransform)Widget(i, "Item").transform.parent;
        void CheckBar(int count)
        {
            var root = (RectTransform)Cell(1).parent;
            var bounds = hand.rect;
            check(root.parent == hand.parent && root.anchoredPosition.x == hand.anchoredPosition.x &&
                root.anchoredPosition.y < hand.anchoredPosition.y - bounds.height - 25,
                "inventory starts below the original icon and use binding");
            for (int i = 1; i <= count; i++)
            {
                var rect = Cell(i);
                check(Displayed(i) && rect.gameObject.activeInHierarchy &&
                    !string.IsNullOrEmpty(Count(i)), "show every stored quantity " + i);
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
        check(!hooks.Hooks.ContainsKey("NolanBehaviour.OnPoisonDamage"), "damage toggle never skips native hit reactions");
        var write = Hook<AttributeWrite>("Attribute.set_Value");
        var battery = player.batteryAttribute;
        var before = Hook<BatteryTick>("Attribute.UpdateValue");
        var after = Hook<Action<Battery, float?>>("Attribute.UpdateValue", finalizer: true);
        Set(Key.Recharge, 2);
        battery.AutoUpdateValueType = Battery.AutoUpdateValue.Increase;
        battery.m_AutoUpdateAmount = 3;
        before(battery, out var savedAmount);
        check(savedAmount == 3 && battery.m_AutoUpdateAmount == 6, "natural UV recharge rate");
        after(battery, savedAmount);
        float pickupCharge = 40;
        write(battery, ref pickupCharge);
        check(battery.m_AutoUpdateAmount == 3 && pickupCharge == 40, "restore native amount and preserve battery pickups");
        player.UV = true;
        battery.AutoUpdateValueType = Battery.AutoUpdateValue.Decrease;
        before(battery, out savedAmount);
        check(savedAmount == null && battery.m_AutoUpdateAmount == 3, "recharge never scales discharge");
        after(battery, savedAmount);
        player.UV = false;
        Set(Key.Recharge, 1);
        var bossGrab = Hook<StartGrab<CompareSharedBool>>("CompareSharedBool.OnUpdate");
        var gate = new CompareSharedBool();
        gate.Owner.Component = new SurvivalAzazelBehaviour();
        var chased = new BehaviorDesigner.Runtime.SharedGameObject { Value = player.gameObject };
        gate.Owner.Variables["PlayerToChase"] = chased;
        gate.variable.Name = "LineOfSightLostComplete";
        var demonGrab = Hook<StartGrab<StartStopDemonKnockoutAbility>>("StartStopDemonKnockoutAbility.OnUpdate");
        var exitGrip = Hook<Action<HoldPlayerTrigger, Collider>>("HoldPlayerTrigger.OnTriggerExit");
        var timer = Hook<StartGrab<BehaviorDesigner.Runtime.Tasks.Wait>>("Wait.OnUpdate");
        var boxHit = Hook<Func<Collider, bool>>("KnockoutBox.OnTriggerEnter");
        var lumpHit = Hook<Func<Collider, bool>>("ManorLumpController.OnTriggerEnter");
        var explosion = Hook<Func<NolanBehaviour, GameObject, bool>>("NolanBehaviour.OnExplode");
        player.gameObject.Component = player;
        var hitbox = new Collider { gameObject = player.gameObject };
        var task = new StartStopDemonKnockoutAbility();
        task.m_ChasedPlayer.Value = player.gameObject;
        var bomb = new GameObject("box");
        var stranger = Character(404, player.m_Survival);
        stranger.gameObject.Component = stranger;
        var trap = new KnockoutBox { playersInsideTrigger = { player.gameObject, stranger.gameObject } };
        player.poisonAttribute.Value = 55;
        foreach (bool gradual in new[] { false, true })
        foreach (bool instant in new[] { false, true })
        foreach (bool slow in new[] { false, true })
        {
            Set(Key.NonInstantImmunity, gradual ? 1 : 0);
            Set(Key.InstantImmunity, instant ? 1 : 0);
            Set(Key.SlowImmunity, slow ? 1 : 0);
            float damage = 105, healing = 20, foreign = 100;
            write(player.poisonAttribute, ref damage);
            write(player.poisonAttribute, ref healing);
            write(stranger.poisonAttribute, ref foreign);
            check(damage == (gradual ? 55 : 105) && healing == 20 && foreign == 100, "gradual damage independent of lethal hits and slow");
            var status = TaskStatus.Running;
            task.m_Start.Value = true;
            check(bossGrab(gate, ref status) == !instant && status == (instant ? TaskStatus.Failure : TaskStatus.Running),
                "reject the targeted boss grab before knockout begins");
            check(demonGrab(task, ref status) == !instant, "demon knockout follows instant toggle");
            var demon = new SurvivalDemonBehaviour { entity = new BoltEntity { IsAttached = true }, victim = player.entity };
            var trigger = new HoldPlayerTrigger { behaviour = demon, playersInsideTrigger = { player.gameObject, stranger.gameObject } };
            var wait = new BehaviorDesigner.Runtime.Tasks.Wait
            {
                Owner = new BehaviorDesigner.Runtime.Behavior { Component = demon },
                startTime = Time.time - 1
            };
            wait.waitTime.Name = "DemonKnockoutDelay";
            check(timer(wait, ref status) && demon.victim, "restraint timer runs while inside");
            exitGrip(trigger, new Collider { gameObject = stranger.gameObject });
            check(demon.victim == player.entity, "other player's exit does not free victim");
            exitGrip(trigger, hitbox);
            check((demon.victim == null) == slow, "only movement immunity releases on exit");
            wait.waitTime.Name = "Wander";
            check(timer(wait, ref status), "no effect on unrelated timers");
            wait.waitTime.Name = "DemonKnockoutDelay";
            demon.victim = player.entity;
            check(timer(wait, ref status) == !slow && (!slow || status == TaskStatus.Failure),
                "immediate reentry cannot inherit previous grip timer");
            wait.startTime = Time.time + .1f;
            check(timer(wait, ref status), "new hold runs a fresh timer");
            task.m_CharacterLocomotion.Component = demon;
            status = TaskStatus.Running;
            check(demonGrab(task, ref status) == !gradual &&
                (gradual ? status == TaskStatus.Failure && !demon.victim : demon.victim == player.entity),
                "only non-instant immunity cancels a completed restraint");
            demon.victim = stranger.entity;
            check(demonGrab(task, ref status) == !instant && demon.victim == stranger.entity,
                "do not release a different victim");
            task.m_CharacterLocomotion.Component = null;
            task.m_Start.Value = false;
            check(demonGrab(task, ref status), "never prevent stop tasks");
            gate.variable.Name = "PlayerCaught";
            check(bossGrab(gate, ref status), "unrelated boss tasks are not intercepted");
            gate.variable.Name = "LineOfSightLostComplete";
            chased.Value = stranger.gameObject;
            check(bossGrab(gate, ref status), "boss can acquire an unprotected target after contact");
            chased.Value = player.gameObject;
            check(boxHit(hitbox) == !instant && lumpHit(hitbox) == !instant, "trap and lump follow instant toggle");
            bomb.transform.position = player.transform.position;
            check(explosion(player, bomb) == !instant, "close explosion knockout");
            bomb.transform.position += new Vector3(3,0,0);
            check(explosion(player, bomb), "outer explosion damage remains a native hit");
            SurvivalTools.BeforeAltar(trap, out var savedOccupants);
            check(trap.playersInsideTrigger.Count == (instant ? 1 : 2) && trap.playersInsideTrigger.Contains(stranger.gameObject),
                "altar only excludes protected occupants");
            SurvivalTools.AfterAltar(trap, savedOccupants);
            check(trap.playersInsideTrigger.Count == 2, "restore trigger membership");
        }
        player.poisonAttribute.Value = 0;
        Set(Key.NonInstantImmunity, 0);
        Set(Key.InstantImmunity, 0);
        Set(Key.SlowImmunity, 0);
        Input.Digit = KeyCode.Alpha1;
        check(emote(shortcut) && SupplyBar.Bottom == 0, "one slot preserves native input and native UI");
        Input.Digit = KeyCode.None;
        Set(Key.Stack, 5);
        Set(Key.Slots, 3);
        Tick();
        Input.Digit = KeyCode.Alpha1;
        check(!emote(shortcut) && emote(new Emote { m_NolanBehaviour = player, m_ForcedEmote = new() }) &&
            emote(new Emote { m_NolanBehaviour = new NolanBehaviour() }), "only local digit emotes intercepted");
        Input.Digit = KeyCode.None;
        check(emote(shortcut), "no key, no suppression");
        check(Allowed(new GoatInteractable { prefabName = "SurvivalGoat" }) && Allowed(supplies[0]) &&
            Allowed(new SurvivalInteractable { prefabName = "Key" }), "second offering allowed and no key restrictions");
        check(drop(Pig, player.entity, false, null) && drop(Pig, player.entity, true, null), "normal manual and knockout drops");
        player.pendingCarryObjectNameHost = Oil;
        check(!drop(Pig, player.entity, false, null), "reserve the old item while the exchange is pending");
        Tick();
        check(!Displayed(1) && hand.anchoredPosition == home, "pending pickup has no duplicate icon");
        player.pendingCarryObjectNameHost = null;
        Tick();
        check(!Displayed(1) && player.state.CarryObjectName == Pig, "cancelled exchange never stores a copy");
        player.pendingCarryObjectNameHost = Pig;
        check(!drop(Pig, player.entity, false, null), "second identical animal");
        Tick();
        check(player.pendingCarryObjectNameHost == null && Count(1) == "×1", "unchanged Bolt name releases host lock");
        Take(Pig);
        Press(KeyCode.Alpha3);
        check(string.IsNullOrEmpty(player.state.CarryObjectName) && Displayed(3), "store in explicit empty slot");
        Press(KeyCode.Alpha3);
        check(player.state.CarryObjectName == Pig && !Displayed(3) && Count(3) == "" &&
            Widget(3, "Key").GetComponent<Text>().text == "3", "withdraw and keep numbered empty cell");
        Take("Egg-Clean-2");
        CheckBar(3);
        check(!Allowed(new GoatInteractable { prefabName = Pig }) &&
            !Allowed(new ManorCleanHeadInteractable { interactObjectState = new() { Metadata = "Head-Clean-Mary" } }),
            "full pack rejects new offerings");
        Press(KeyCode.Alpha1);
        check(player.state.CarryObjectName == Pig && Widget(1, "Mark").GetComponent<Image>().sprite ==
            ui.heldItemEggTypeSprites[2], "full pack exchanges single offering and preserves egg metadata");
        foreach (var alt in new[] { KeyCode.LeftAlt, KeyCode.RightAlt })
        foreach (float direction in new[] { -1f, 1f })
        {
            Press(alt, direction);
            check(player.state.CarryObjectName == Pig, "Alt wheel never switches inventory");
        }
        Press(KeyCode.None, -1);
        check(player.state.CarryObjectName == "Egg-Clean-2", "wheel reaches only different item across identical pigs");
        player.Crawling = true;
        InGameHelpers.FailDrop = true;
        Tick();
        InGameHelpers.FailDrop = false;
        player.Crawling = false;
        var drops = InGameHelpers.Drops;
        for (int i = 0; i < 5; i++) Tick();
        check(drops.SequenceEqual([Pig, Pig, Pig]) && !Displayed(1), "retry and finish death drops even after revival");
        drops.Clear();
        player.state.CarryObjectName = Pig;
        Tick();
        Take(Oil);
        Take(Bone);
        player.Placing = true;
        check(!Allowed(supplies[0], false) && !Allowed(supplies[5], false), "no reserve or hand stacking during placement");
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
        check(Count(2) == "×1" && Count(3) == "×1" && BoltNetwork.Destroyed.SequenceEqual([raised.gameObject]) &&
            player.state.CarryObjectName == Oil, "raised can in hand, previous bone stored");
        foreach (var item in supplies.Where((_, i) => i is not (0 or 4)))
        {
            check(Allowed(item, false) && !pickup(item, player.gameObject), "stack on hand or reserve");
            Tick();
            check(player.state.CarryObjectName == item.prefabName, "equip latest pickup");
        }
        CheckBar(3);
        check(Count(1) == "×1" && Count(2) == "×5" && Count(3) == "×5" &&
            Icon(1) == ui.heldItemPigIcon.GetComponent<Image>().sprite && hand.anchoredPosition == home,
            "three full slots plus a single bone in hand");
        check(!Allowed(Ground(99, Kit)), "cannot stow with full backpack");
        int widgets = GameObject.Widgets.Count;
        for (int i = 0; i < 20; i++) Tick();
        check(widgets == GameObject.Widgets.Count, "no HUD growth during steady inventory");
        Press(KeyCode.Alpha1);
        check(player.state.CarryObjectName == Pig && Count(1) == "×1", "swap with single item at capacity");
        Press(KeyCode.Alpha2);
        check(player.state.CarryObjectName == Pig && Count(2) == "×5" &&
            GameObject.Widgets.Last(o => o.Name == "Supplies").GetComponent<Text>().text.Length > 0,
            "full bag cannot split a stack if the outgoing pig has nowhere to go");
        ui.isVoteActive = true;
        Press(KeyCode.Alpha1);
        ui.isVoteActive = false;
        ui.Wheel = true;
        Press(KeyCode.None, -1);
        ui.Wheel = false;
        player.Placing = true;
        Press(KeyCode.Alpha1);
        player.Placing = false;
        check(player.state.CarryObjectName == Pig, "voting, emote wheel and placement block switches");
        player.state.CarryObjectName = "";
        Tick(.4f);
        Tick(.4f);
        check(player.state.CarryObjectName == "" && Count(2) == "×5", "empty hand keeps all reserves");
        Press(KeyCode.Alpha2);
        check(player.state.CarryObjectName == Oil && Count(2) == "×4", "take one from a stack with empty hand");
        Press(KeyCode.None, -1);
        check(player.state.CarryObjectName == Bone && Count(2) == "×5" && Count(3) == "×4", "wheel merges old hand");
        Press(KeyCode.None, 1);
        check(player.state.CarryObjectName == Oil && Count(2) == "×4" && Count(1) == "×2" && Count(3) == "×4", "reverse wheel");
        ui.Open = true;
        Press(KeyCode.Alpha1);
        check(hand.anchoredPosition == home && SupplyBar.Bottom == 0 && player.state.CarryObjectName == Oil, "menu restores original control");
        ui.Open = false;
        Tick();
        CheckBar(3);
        check(!settings.Flag(Key.KeepInventory), "inventory retention off by default");
        Set(Key.KeepInventory, 1);
        check(!knockout(player), "suppress native hand drop");
        var save = Hook<SaveHand>("NolanBehaviour.OnKnockoutEvent");
        var restore = typeof(SurvivalTools).GetMethod("ReturnHand", BindingFlags.NonPublic | BindingFlags.Static)
            .CreateDelegate<Action<NolanBehaviour, string>>();
        save(player, stranger.entity, out var another);
        check(another == null, "knockout events for another player cannot capture the local hand");
        save(player, player.entity, out var saved);
        player.state.CarryObjectName = "";
        restore(player, saved);
        check(player.state.CarryObjectName == Oil, "restore the native owner hand after knockout clears it");
        player.Crawling = true;
        for (int i = 0; i < 15; i++) Tick();
        Set(Key.KeepInventory, 0);
        Tick();
        check(drops.Count == 0 && player.state.CarryObjectName == Oil, "retention settings take effect on the next knockout");
        player.Crawling = false;
        Tick();
        CheckBar(3);
        Set(Key.KeepInventory, 0);
        player.Crawling = true;
        for (int i = 0; i < 15; i++) Tick();
        check(drops.Count == 10 && drops.Count(x => x == Oil) == 4 && drops.Count(x => x == Bone) == 6 &&
            SupplyBar.Bottom == 0, "all stored copies dropped, native hand excluded");
        drops.Clear();
        player.state.CarryObjectName = "";
        player.Crawling = false;
        Set(Key.Slots, 1);
        Tick();
        Take("Egg-Clean-2");
        Take(Kit);
        check(Icon(1) == ui.heldItemEggCleanIcon.GetComponent<Image>().sprite &&
            Widget(1, "Mark").GetComponent<Image>().sprite == ui.heldItemEggTypeSprites[2], "stored clean egg keeps its symbol");
        player.state.CarryObjectName = null;
        Tick();
        Press(KeyCode.None, 1);
        check(player.state.CarryObjectName == "Egg-Clean-2" && !Displayed(1), "wheel works from empty hand with one slot");
        Take(Kit);
        Set(Key.Slots, 0);
        Tick();
        check(drops.SequenceEqual(["Egg-Clean-2"]) && player.state.CarryObjectName == Kit &&
            hand.anchoredPosition == home && SupplyBar.Bottom == 0, "disabling returns reserves only");
        drops.Clear();
        Set(Key.Slots, 1);
        Tick();
        player.pendingCarryObjectNameHost = Pig;
        check(!drop(Kit, player.entity, false, null), "native exchange before knockout");
        knockout(player);
        knockout(player);
        player.pendingCarryObjectNameHost = null;
        player.state.CarryObjectName = "";
        Tick();
        Tick();
        check(drops.SequenceEqual([Kit]), "knockout returns old hand once while vanilla drops pending pig");
        drops.Clear();
        Take(Kit);
        Take(Kit);
        Take(Pig);
        Set(Key.DropOnSwitch, 1);
        InGameHelpers.FailDrop = true;
        Press(KeyCode.Alpha1);
        check(player.state.CarryObjectName == Pig && Count(1) == "×2" && drops.Count == 0, "drop failure rolls back selection");
        InGameHelpers.FailDrop = false;
        Press(KeyCode.None, 1);
        check(player.state.CarryObjectName == Kit && Count(1) == "×1" && drops.SequenceEqual([Pig]),
            "opt-in full pack swap drops old hand exactly once");
        Set(Key.DropOnSwitch, 0);
        Set(Key.Slots, 0);
        Tick();
        drops.Clear();
        Set(Key.Slots, 10);
        foreach (var supply in new[] { Oil, Bone, "SurvivalHay", "SurvivalBattery", "SurvivalRottenFood", "SurvivalBleach",
            "SurvivalFuse", "SurvivalCake", "RitualBook-Active-1", Kit }) Take(supply);
        check(Widget(10, "Key").GetComponent<Text>().text == "0" && hand.anchoredPosition == home &&
            Cell(6).anchoredPosition == new Vector2(0, -50) && SupplyBar.Bottom == 195,
            "two rows of five leave the native hand in place at 1280 wide");
        CheckBar(10);
        check(Icon(10) == ui.heldItemRitualBookActiveIcon.GetComponent<Image>().sprite &&
            Widget(10, "Mark").GetComponent<Image>().sprite == ui.heldItemRitualBookSprites[1], "book mark in reserve");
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
        check(failed && player.m_Survival.Carried.Count == 0 && Count(4) == "×1" && player.state.CarryObjectName == Kit,
            "a failed pickup leaves the lure active, the stack unchanged and the kit equipped");
        var look = player.locomotion.LookSource.GameObject.transform;
        look.position = new(0, 1.1f, 0);
        Physics.Segment = (eye, point) => eye == look.position && point.y > 1.5f ? null : bale;
        check(!pickup(hay, player.gameObject) && player.m_Survival.Carried.Single() == hay.gameObject,
            "the visible top of a pickup box works when its pivot and near face are behind a ledge");
        Physics.Segment = null;
        look.position = player.cameraAnchor.transform.position;
        Tick();
        check(Count(1) == "×2" && Count(4) == "×1" && player.state.CarryObjectName == "SurvivalHay" &&
            Count(10) == "×1" && Widget(10, "Mark").GetComponent<Image>().sprite == ui.heldItemRitualBookSprites[1],
            "stacked bait replaces the hand while preserving the ritual book and its mark");
        ((RectTransform)hand.parent).sizeDelta = new Vector2(1920, 1080);
        Tick();
        check(SupplyBar.Bottom == 145 && hand.anchoredPosition == home && Cell(10).anchoredPosition.y == 0,
            "ten small icons in one row at 1920, with the hand still at its native position");
        CheckBar(10);
        hand.sizeDelta = new(64, 48);
        hand.anchoredPosition = new(22, -30);
        Tick();
        CheckBar(10);
        check(hand.sizeDelta == new Vector2(64, 48) && hand.anchoredPosition == new Vector2(22, -30),
            "follow runtime native layout changes without writing to the held item");
        hand.sizeDelta = new(50, 50);
        hand.anchoredPosition = home;
        Tick();
        Press(KeyCode.Alpha0);
        check(player.state.CarryObjectName == "RitualBook-Active-1" && Count(4) == "×2", "digit zero selects slot ten");
        player.state.CarryObjectName = "RitualBook-Inactive-1";
        Tick();
        Press(KeyCode.Alpha2);
        check(Icon(2) == ui.heldItemRitualBookInactiveIcon.GetComponent<Image>().sprite &&
            Count(2) == "×1", "transformed book is a single item with the new state");
        var floor = Ground(951, Kit);
        Object.Scene = [player.entity, floor];
        player.state.CarryObjectName = "";
        Tick(.4f);
        check(Allowed(floor) && !pickup(floor, player.gameObject) && player.state.CarryObjectName == Kit,
            "a pickup fills an empty hand with a full backpack");
        Tick(.4f);
        check(Count(1) == "×2" && Count(4) == "×2" && Count(2) == "×1", "pickup leaves reserves untouched");
        SurvivalTools.Reset();
        check(SupplyBar.Bottom == 0 && hand.anchoredPosition == home, "shutdown releases UI");
        BoltNetwork.Destroyed.Clear();
        Network(check, start, drop, receive, demonGrab, can, pickup);
        (Time.time, Time.unscaledTime, Object.Scene, LocalizationApi.LanguageFont,
            BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, BoltNetwork.IsServer) = old;
        Plugin.Options = null;
    }
}

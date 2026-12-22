// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime.Tasks.Movement;
using Devour.Enhancements;
using Devour.ModSettingsMenu;
using Plugin = Devour.Enhancements.Plugin;
using Opsive.UltimateCharacterController.Character;
using Pathfinding;
using Photon.Bolt;
using UnityEngine;

internal class LockedInteractable : MonoBehaviour
{
    public bool isLocked = true;
    public MonoBehaviour doorBehaviour, lockboxBehaviour;
}
internal class LockedFeedbackInteractable : MonoBehaviour
{
    public LockedInteractable lockedInteractable;
}
namespace BehaviorDesigner.Runtime.Tasks.Movement
{
    internal class GhostMoveTowards
    {
        public SharedFloat speed = new();
    }
}

internal static class MatchTests
{
    internal static void Run(Settings settings, ToggleSetting doors, SliderSetting boss, SliderSetting minion, ToggleSetting stay,
        Action<bool, string> check)
    {
        var prior = (Plugin.Options, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer);
        Plugin.Options = settings;
        var hooks = new HarmonyLib.Harmony();
        MatchSpeed.Install(hooks);
        check(hooks.Hooks.Count == 3, "three movement hooks");
        check(!settings.UnlockDoors && settings.BossSpeed == 1 && settings.MinionSpeed == 1, "stock match defaults");
        check(boss.Display(10) == "1× (Vanilla)" && minion.Display(10) == "1× (Vanilla)" &&
            boss.Display(11) == "1.1×", "original monster speeds");
        boss.Change(20);
        minion.Change(5);
        check(settings.BossSpeed == 2 && settings.MinionSpeed == .5f, "independent multipliers");
        var match = new Survival();
        var me = new NolanBehaviour { m_Survival = match, entity = new BoltEntity { IsAttached = true } };
        var door = new LockedInteractable { doorBehaviour = new MonoBehaviour() };
        var feedback = new LockedFeedbackInteractable { lockedInteractable = door };
        var peer = new GameObject("other player");
        void Query(GameObject actor, bool allowed)
        {
            bool result = false, denied = true;
            SurvivalTools.CheckDoor(door, actor, ref result);
            SurvivalTools.CheckLockedFeedback(feedback, actor, ref denied);
            check(result == allowed && denied != allowed && door.isLocked, "personal query with no shared lock mutation");
        }
        void Motor(UnityEngine.Object actor, float factor)
        {
            var original = new Vector3(2, 0, 6);
            var motor = new CharacterLocomotion { Component = actor, MotorAcceleration = original,
                MotorAirborneAcceleration = original * .5f };
            motor.MoveDirection = new(4, -3, 8);
            MatchSpeed.BeforeCollision(motor);
            check(motor.MoveDirection == new Vector3(4 * factor, -3, 8 * factor) &&
                motor.MotorAcceleration == original && motor.MotorAirborneAcceleration == original * .5f,
                "scale actual horizontal step without changing acceleration or gravity");
        }
        void Agent(RichAI agent, float multiplier)
        {
            float initial = agent.maxSpeed;
            agent.simulatedPosition = new(2, 7, -8);
            var next = new Vector3(12, 5, 12);
            MatchSpeed.BeforePosition(agent, ref next);
            float y = agent.Component is CrowBehaviour ? 7 - 2 * multiplier : 5;
            check(next == new Vector3(2 + 10 * multiplier, y, -8 + 20 * multiplier) && agent.maxSpeed == initial,
                "scale navigation displacement relative to the current position");
        }
        void Ghost(float multiplier)
        {
            var ghost = new GhostMoveTowards();
            ghost.speed.Value = 4;
            MatchSpeed.BeforeGhost(ghost, out var saved);
            try { check(ghost.speed.Value == 4 * multiplier, "ghost movement speed"); }
            finally { MatchSpeed.AfterGhost(saved); }
            check(ghost.speed.Value == 4, "ghost shared variable restored");
        }
        BoltNetwork.IsRunning = true;
        BoltNetwork.IsServer = BoltNetwork.IsSinglePlayer = false;
        SurvivalTools.Tick(me);
        Query(me.gameObject, false);
        stay.Advance();
        check(!settings.KeepAnimals, "guests cannot change animal behavior");
        doors.Advance();
        Query(me.gameObject, true);
        Query(peer, false);
        door.lockboxBehaviour = new MonoBehaviour();
        Query(me.gameObject, false);
        door.lockboxBehaviour = null;
        door.doorBehaviour = null;
        Query(me.gameObject, false);
        door.doorBehaviour = new MonoBehaviour();
        door.isLocked = false;
        bool nativeOpen = true, nativeFeedback = false;
        SurvivalTools.CheckDoor(door, me.gameObject, ref nativeOpen);
        SurvivalTools.CheckLockedFeedback(feedback, me.gameObject, ref nativeFeedback);
        check(nativeOpen && !nativeFeedback && !door.isLocked, "already unlocked doors keep native interaction");
        door.isLocked = true;
        boss.Change(boss.Count);
        minion.Change(minion.Count);
        check(settings.BossSpeed == 2 && settings.MinionSpeed == .5f, "guest cannot change simulation");
        Motor(new SurvivalAzazelBehaviour(), 1);
        var spider = new RichAI { Component = new SpiderBehaviour(), maxSpeed = 3 };
        Agent(spider, 1);
        Ghost(1);
        foreach (bool solo in new[] { true, false })
        {
            BoltNetwork.IsSinglePlayer = solo;
            BoltNetwork.IsServer = !solo;
            stay.Advance();
            check(settings.KeepAnimals, "solo or host can keep dropped animals");
            var dropper = new BoltEntity { IsAttached = true, IsOwner = solo };
            foreach (string name in new[] { "SurvivalRat", "SurvivalGoat", "SurvivalPig" })
            {
                var tree = new BehaviorDesigner.Runtime.Behavior();
                var animal = new GoatBehaviour();
                var entity = animal.entity = new BoltEntity { IsAttached = true, IsOwner = true, Component = animal };
                entity.gameObject.Children = [tree];
                SurvivalTools.AfterDrop(name, dropper, true, null, entity);
                SurvivalTools.AfterDrop(name, dropper, false, me.entity, entity);
                SurvivalTools.AfterDrop("SurvivalDollHead", dropper, false, null, entity);
                check(tree.enabled && animal.Tames == 0, "no knockout, AI or unrelated drop");
                SurvivalTools.AfterDrop(name, dropper, false, null, entity);
                check(!tree.enabled && animal.Tames == 1, "normal drop enters tamed state");
                var timer = new GoatBehaviour._WaitForTamedToEnd_d__48 { __4__this = animal, __2__current = new object() };
                bool wait = false;
                check(SurvivalTools.WaitForAnimal(timer, ref wait), "run original animation setup");
                timer.__1__state = 1;
                check(!SurvivalTools.WaitForAnimal(timer, ref wait) && wait && timer.__2__current == null,
                    "defer original release after the timer");
                stay.Reset();
                check(SurvivalTools.WaitForAnimal(timer, ref wait), "resume native release when disabled");
                stay.Advance();
                SurvivalTools.AfterDrop(name, dropper, false, null, entity);
                check(animal.Tames == 1, "do not start a second native timer");
                SurvivalTools.AnimalDetached(animal);
                check(SurvivalTools.WaitForAnimal(timer, ref wait), "pickup clears held animation");
            }
            stay.Reset();
            Query(me.gameObject, true);
            Motor(new SurvivalAzazelBehaviour(), 2);
            Motor(new SurvivalDemonBehaviour(), .5f);
            Motor(new CharacterLoader(), 1);
            Agent(spider, .5f);
            spider.maxSpeed = 5;
            Agent(spider, .5f);
            Agent(new RichAI { Component = new SurvivalAzazelBehaviour() }, 2);
            foreach (var actor in new MonoBehaviour[] { new CorpseBehaviour(), new PurgatoryCorpseBehaviour(),
                new CrowBehaviour(), new MonkeyBehaviour(), new BoarBehaviour(), new SurvivalDemonBehaviour() })
                Agent(new RichAI { Component = actor }, .5f);
            Agent(new RichAI { Component = new SurvivalDemonBehaviour(), Children = [new CharacterLocomotion()], updatePosition = false }, 1);
            Agent(new RichAI { Component = new BoarBehaviour(), isStopped = true }, .5f);
            Agent(new RichAI { Component = new MonkeyBehaviour(), updatePosition = false }, 1);
            Agent(new RichAI { Component = new GoatBehaviour() }, 1);
            Ghost(.5f);
        }
        match.m_endingPlaying = true;
        Query(me.gameObject, false);
        Agent(spider, 1);
        Ghost(1);
        match.m_endingPlaying = false;
        BoltNetwork.IsServer = false;
        Agent(spider, 1);
        Query(me.gameObject, true);
        BoltNetwork.IsServer = true;
        boss.Change(boss.Count);
        minion.Change(0);
        check(settings.BossSpeed == 3 && settings.MinionSpeed == 0, "speed slider endpoints");
        Motor(new SurvivalAzazelBehaviour(), 3);
        Agent(spider, 0);
        Agent(new RichAI { Component = new CrowBehaviour() }, 0);
        Ghost(0);
        boss.Change(0);
        Motor(new SurvivalAzazelBehaviour(), 0);
        Agent(new RichAI { Component = new SurvivalAzazelBehaviour() }, 0);
        boss.Change(1);
        minion.Change(1);
        Motor(new SurvivalAzazelBehaviour(), .1f);
        Agent(spider, .1f);
        Ghost(.1f);
        doors.Reset();
        check(boss.Count == 30 && minion.Count == 30, "31 monster speed positions");
        for (int i = 0; i <= 30; i++)
        {
            boss.Change(i);
            minion.Change(30 - i);
            check(Math.Abs(settings.BossSpeed - i / 10f) < .00001f &&
                Math.Abs(settings.MinionSpeed - (30 - i) / 10f) < .00001f, "independent speed steps " + i);
        }
        boss.Reset();
        minion.Reset();
        Query(me.gameObject, false);
        Agent(spider, 1);
        SurvivalTools.Reset();
        (Plugin.Options, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer) = prior;
    }
}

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
    internal static void Run(Settings settings, ToggleSetting doors, SliderSetting boss, SliderSetting minion,
        Action<bool, string> check)
    {
        var prior = (Plugin.Options, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer);
        Plugin.Options = settings;
        var hooks = new HarmonyLib.Harmony();
        MatchSpeed.Install(hooks);
        check(hooks.Hooks.Count == 3, "three movement hooks");
        check(!settings.UnlockDoors && settings.BossSpeed == 1 && settings.MinionSpeed == 1, "stock match defaults");
        boss.Change(19);
        minion.Change(4);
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
            MatchSpeed.BeforeMotor(motor, out var saved);
            try
            {
                check(motor.MotorAcceleration == original * factor &&
                    motor.MotorAirborneAcceleration == original * (.5f * factor), "monster throttle only");
            }
            finally { MatchSpeed.AfterMotor(motor, saved); }
            check(motor.MotorAcceleration == original && motor.MotorAirborneAcceleration == original * .5f,
                "native throttle restored");
        }
        void Agent(RichAI agent, float multiplier)
        {
            float initial = agent.maxSpeed;
            MatchSpeed.BeforeAgent(agent, out var saved);
            try { check(agent.maxSpeed == initial * multiplier, "navigation speed during calculation"); }
            finally { MatchSpeed.AfterAgent(agent, saved); }
            check(agent.maxSpeed == initial, "navigation speed restored");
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
        boss.Change(49);
        minion.Change(49);
        check(settings.BossSpeed == 2 && settings.MinionSpeed == .5f, "guest cannot change simulation");
        Motor(new SurvivalAzazelBehaviour(), 1);
        var spider = new RichAI { Component = new SpiderBehaviour(), maxSpeed = 3 };
        Agent(spider, 1);
        Ghost(1);
        foreach (bool solo in new[] { true, false })
        {
            BoltNetwork.IsSinglePlayer = solo;
            BoltNetwork.IsServer = !solo;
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
            Agent(new RichAI { Component = new SurvivalDemonBehaviour(), Children = [new CharacterLocomotion()] }, 1);
            Agent(new RichAI { Component = new BoarBehaviour(), isStopped = true }, 1);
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
        check(settings.BossSpeed == 5 && settings.MinionSpeed == .1f, "speed slider endpoints");
        Motor(new SurvivalAzazelBehaviour(), 5);
        Agent(spider, .1f);
        Ghost(.1f);
        doors.Reset();
        boss.Reset();
        minion.Reset();
        Query(me.gameObject, false);
        Agent(spider, 1);
        SurvivalTools.Reset();
        (Plugin.Options, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer) = prior;
    }
}

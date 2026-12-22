// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks.Movement;
using HarmonyLib;
using Opsive.UltimateCharacterController.Character;
using Pathfinding;
using UnityEngine;

namespace Devour.Enhancements;

internal static class MatchSpeed
{
    internal static void Install(Harmony hooks)
    {
        Patch(typeof(CharacterLocomotion), "UpdateMotorThrottle", nameof(BeforeMotor), nameof(AfterMotor));
        Patch(typeof(RichAI), "MovementUpdateInternal", nameof(BeforeAgent), nameof(AfterAgent));
        Patch(typeof(GhostMoveTowards), "OnFixedUpdate", nameof(BeforeGhost), nameof(AfterGhost));

        void Patch(Type type, string method, string before, string after) =>
            hooks.Patch(AccessTools.DeclaredMethod(type, method),
                prefix: new HarmonyMethod(typeof(MatchSpeed), before),
                finalizer: new HarmonyMethod(typeof(MatchSpeed), after));
    }

    // Scale each native calculation only for its duration. The AI may change
    // the base speed between wandering, pursuit and a stun.
    internal struct MotorState
    {
        internal bool Applied;
        internal Vector3 Ground, Air;
    }

    internal static void BeforeMotor(CharacterLocomotion __instance, out MotorState __state)
    {
        __state = default;
        if (!SurvivalTools.Simulating) return;
        var settings = Plugin.Options;
        if (settings.BossSpeed == 1 && settings.MinionSpeed == 1) return;
        float scale = __instance.GetComponent<SurvivalAzazelBehaviour>() ? settings.BossSpeed :
            __instance.GetComponent<SurvivalDemonBehaviour>() ? settings.MinionSpeed : 1;
        if (scale == 1) return;
        __state.Ground = __instance.MotorAcceleration;
        __state.Air = __instance.MotorAirborneAcceleration;
        __state.Applied = true;
        __instance.MotorAcceleration = __state.Ground * scale;
        __instance.MotorAirborneAcceleration = __state.Air * scale;
    }

    internal static void AfterMotor(CharacterLocomotion __instance, MotorState __state)
    {
        if (!__state.Applied || !__instance) return;
        try { __instance.MotorAcceleration = __state.Ground; }
        finally { __instance.MotorAirborneAcceleration = __state.Air; }
    }

    internal static void BeforeAgent(RichAI __instance, out float __state)
    {
        __state = 0;
        if (!SurvivalTools.Simulating || !__instance.updatePosition || __instance.isStopped) return;
        var settings = Plugin.Options;
        if (settings.MinionSpeed == 1 && settings.BossSpeed == 1) return;
        // An Opsive character also has a path agent. Do not multiply its speed twice.
        var motor = __instance.GetComponent<CharacterLocomotion>();
        if (motor && motor.isActiveAndEnabled) return;
        float scale = __instance.GetComponent<SurvivalAzazelBehaviour>() ? settings.BossSpeed :
            IsMinion(__instance) ? settings.MinionSpeed : 1;
        if (scale == 1) return;
        float current = __instance.maxSpeed;
        if (!(current > 0) || !float.IsFinite(current)) return;
        __state = current;
        __instance.maxSpeed = current * scale;
    }

    private static bool IsMinion(RichAI agent) =>
        agent.GetComponent<SurvivalDemonBehaviour>() || agent.GetComponent<SpiderBehaviour>() ||
        agent.GetComponent<CorpseBehaviour>() || agent.GetComponent<PurgatoryCorpseBehaviour>() ||
        agent.GetComponent<BoarBehaviour>() || agent.GetComponent<CrowBehaviour>() ||
        agent.GetComponent<MonkeyBehaviour>();

    internal static void AfterAgent(RichAI __instance, float __state)
    {
        if (__state > 0 && __instance) __instance.maxSpeed = __state;
    }

    internal struct GhostState
    {
        internal SharedFloat Speed;
        internal float Original;
    }

    // GhostMoveTowards reads translation from speed in the physics step.
    // Its per-frame rotationSpeed and the rest of the behavior tree stay untouched.
    internal static void BeforeGhost(GhostMoveTowards __instance, out GhostState __state)
    {
        __state = default;
        if (!SurvivalTools.Simulating || Plugin.Options.MinionSpeed == 1) return;
        var speed = __instance.speed;
        if (speed == null) return;
        float current = speed.Value;
        if (!(current > 0) || !float.IsFinite(current)) return;
        __state.Speed = speed;
        __state.Original = current;
        speed.Value = current * Plugin.Options.MinionSpeed;
    }

    internal static void AfterGhost(GhostState __state)
    {
        if (__state.Speed != null) __state.Speed.Value = __state.Original;
    }
}

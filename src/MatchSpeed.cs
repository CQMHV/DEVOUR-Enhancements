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
        hooks.Patch(AccessTools.DeclaredMethod(typeof(CharacterLocomotion), "DeflectHorizontalCollisions"),
            prefix: new HarmonyMethod(typeof(MatchSpeed), nameof(BeforeCollision)));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(AIBase), "FinalizePosition"),
            prefix: new HarmonyMethod(typeof(MatchSpeed), nameof(BeforePosition)));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(GhostMoveTowards), "OnFixedUpdate"),
            prefix: new HarmonyMethod(typeof(MatchSpeed), nameof(BeforeGhost)),
            finalizer: new HarmonyMethod(typeof(MatchSpeed), nameof(AfterGhost)));
    }

    private static readonly HashSet<(string Driver, bool Boss, float Scale)> logged = new();

    private static void Trace(string driver, bool boss, float scale)
    {
        if (logged.Add((driver, boss, scale)))
            Plugin.LogInfo($"[MatchSpeed] driver={driver} boss={boss} scale={scale:0.0}");
    }

    private static float Factor(Component actor)
    {
        var settings = Plugin.Options;
        if (settings.BossSpeed == 1 && settings.MinionSpeed == 1) return 1;
        if (actor.GetComponent<SurvivalAzazelBehaviour>()) return settings.BossSpeed;
        return actor.GetComponent<SurvivalDemonBehaviour>() || actor.GetComponent<SpiderBehaviour>() ||
            actor.GetComponent<CorpseBehaviour>() || actor.GetComponent<PurgatoryCorpseBehaviour>() ||
            actor.GetComponent<BoarBehaviour>() || actor.GetComponent<CrowBehaviour>() ||
            actor.GetComponent<MonkeyBehaviour>() ? settings.MinionSpeed : 1;
    }

    // UpdatePosition has already combined animation and motor displacement.
    // Scale one step, leaving the next tick's throttle and gravity untouched.
    internal static void BeforeCollision(CharacterLocomotion __instance)
    {
        if (Player.ApplyFlight(__instance) || !SurvivalTools.Simulating) return;
        float scale = Factor(__instance);
        if (scale == 1) return;
        var step = __instance.MoveDirection;
        __instance.MoveDirection = new Vector3(step.x * scale, step.y, step.z * scale);
        if (step.x != 0 || step.z != 0) Trace("motor", __instance.GetComponent<SurvivalAzazelBehaviour>(), scale);
    }

    // A path follower only owns translation when updatePosition is enabled.
    // Scale the proposed step before A* constrains it to the walkable surface.
    internal static void BeforePosition(AIBase __instance, ref Vector3 __0)
    {
        if (!SurvivalTools.Simulating || !__instance.updatePosition) return;
        var start = __instance.simulatedPosition;
        if (SurvivalTools.HoldAnimal(__instance))
        {
            __0 = new Vector3(start.x, __0.y, start.z);
            return;
        }
        float scale = Factor(__instance);
        if (scale == 1) return;
        if (__0 != start) Trace("path", __instance.GetComponent<SurvivalAzazelBehaviour>(), scale);
        float y = __instance.GetComponent<CrowBehaviour>() ? start.y + (__0.y - start.y) * scale : __0.y;
        __0 = new Vector3(start.x + (__0.x - start.x) * scale, y, start.z + (__0.z - start.z) * scale);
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
        Trace("ghost", false, Plugin.Options.MinionSpeed);
    }

    internal static void AfterGhost(GhostState __state)
    {
        if (__state.Speed != null) __state.Speed.Value = __state.Original;
    }
}

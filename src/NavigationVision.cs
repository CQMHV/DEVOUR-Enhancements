// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime.Tasks.Movement;
using HarmonyLib;
using UnityEngine;
using TaskStatus = BehaviorDesigner.Runtime.Tasks.TaskStatus;

namespace Devour.Enhancements;

// Read the AI's decision. Never run its sensors or infer sight from a pursuit.
internal static class NavigationVision
{
    private readonly record struct Observation(SurvivalAzazelBehaviour Boss, NolanBehaviour Player, float Time);
    private static readonly Dictionary<nint, Observation> seen = new();
    private static bool reported;

    internal static void Install(Harmony hooks)
    {
        hooks.Patch(AccessTools.DeclaredMethod(typeof(CanSeePlayer), "OnUpdate"),
            postfix: new HarmonyMethod(typeof(NavigationVision), nameof(Primary)));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(CanSeeOtherSurvivalPlayer), "OnUpdate"),
            postfix: new HarmonyMethod(typeof(NavigationVision), nameof(Other)));
    }

    private static void Primary(CanSeePlayer __instance, TaskStatus __result)
    {
        try { Observe(__instance.Pointer, __result, __instance.gameObject, __instance.returnedObject?.Value); }
        catch (Exception e) { Report(e); }
    }

    private static void Other(CanSeeOtherSurvivalPlayer __instance, TaskStatus __result)
    {
        try { Observe(__instance.Pointer, __result, __instance.gameObject, __instance.otherPlayerToChase?.Value); }
        catch (Exception e) { Report(e); }
    }

    private static void Report(Exception e)
    {
        if (!reported) Plugin.LogError(e);
        reported = true;
    }

    internal static void Observe(nint task, TaskStatus result, GameObject agent, GameObject subject)
    {
        if (result != TaskStatus.Success || !agent || !subject)
        {
            seen.Remove(task);
            return;
        }
        var boss = agent.GetComponentInParent<SurvivalAzazelBehaviour>();
        var player = subject.GetComponentInParent<NolanBehaviour>();
        if (!boss || !player) { seen.Remove(task); return; }
        seen[task] = new(boss, player, Time.unscaledTime);
    }

    internal static void Read(BossFrame frame)
    {
        foreach (var (task, sample) in seen)
        {
            var (boss, player, time) = sample;
            if (Time.unscaledTime - time is < 0 or > .3f || !boss || !boss.isActiveAndEnabled ||
                !ProgressSource.Ready(player) || player.purgatoryState?.Active == true ||
                !boss.entity || !boss.entity.IsAttached || boss.state.IsHidden)
            {
                seen.Remove(task);
                continue;
            }
            ulong id = NavigationSampler.Id(boss.entity), target = NavigationSampler.Id(player.entity);
            if (id != 0 && target != 0 && target != id && frame.Seen.Count < BossFrame.MaxSeen &&
                !frame.Seen.Contains((id, target))) frame.Seen.Add((id, target));
        }
    }

    internal static void Clear() => seen.Clear();
}

// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject;
using Pathfinding;
using Photon.Bolt;
using UnityEngine;
using CornerList = Il2CppSystem.Collections.Generic.List<UnityEngine.Vector3>;

namespace Devour.Enhancements;

// The controlling AI alone has the active task stacks and the remaining path.
// Look-at, remembered targets and the closest player do not establish a chase.
internal sealed class NavigationSampler
{
    private CornerList corners;
    private bool pathError;
    internal readonly NavigationDiagnostics Diagnostics = new();
    private readonly Dictionary<ulong, (ushort Path, Intent Kind, ulong Target)> destinations = new();

    internal static ulong Id(BoltEntity entity) => entity && entity.IsAttached ? entity.NetworkId.PackedValue : 0;

    internal void Read(BossFrame frame, PursuitInfo wanted)
    {
        frame.Clear();
        Diagnostics.Sampling();
        var manager = BehaviorManager.instance;
        if (!manager || wanted == 0) return;
        var trees = manager.BehaviorTrees;
        if (trees == null) return;
        for (int i = 0; i < trees.Count; i++)
        {
            var tree = trees[i];
            var owner = tree.behavior;
            if (!owner || owner.isPaused || tree.destroyBehavior) continue;
            var stacks = tree.activeStack;
            var tasks = tree.taskList;
            if (stacks == null || tasks == null) continue;
            for (int j = 0; j < stacks.Count; j++)
            {
                var stack = stacks[j];
                if (stack == null || stack.Count == 0) continue;
                int index = stack.Peek();
                if (index < 0 || index >= tasks.Count) continue;
                var task = tasks[index];
                if (task == null) continue;

                ulong target = 0;
                Intent kind;
                if (task.TryCast<AnnaPursue>() is { } chase)
                {
                    if (chase.isSeekingUnreachablePlayer?.Value == true) kind = Intent.Search;
                    else
                    {
                        var subject = chase.target?.Value;
                        if (!subject) { Diagnostics.For(chase.azazelBehaviour)?.Sample(Intent.Chase, "no-target"); continue; }
                        // AnnaPursue tracks the character, which can be a child
                        // of the player root. Outfit loading is independent.
                        var player = subject.GetComponentInParent<NolanBehaviour>();
                        if (!player) { Diagnostics.For(chase.azazelBehaviour)?.Sample(Intent.Chase, "no-player-component"); continue; }
                        if (!ProgressSource.Ready(player) || player.purgatoryState?.Active == true)
                        {
                            Diagnostics.For(chase.azazelBehaviour)?.Sample(Intent.Chase, "target-unavailable");
                            continue;
                        }
                        target = Id(player.entity);
                        if (target == 0) { Diagnostics.For(chase.azazelBehaviour)?.Sample(Intent.Chase, "target-detached"); continue; }
                        kind = Intent.Chase;
                    }
                }
                else if ((wanted & (PursuitInfo.WanderPath | PursuitInfo.SearchPoint)) == 0) continue;
                else if (task.TryCast<AnnaWander>() is { } wander)
                    kind = wander.isSeekingHidingSpot?.Value == true ? Intent.Search : Intent.Wander;
                // AdvancedSeek also moves to egg, hole, ritual and calm-down
                // points. Only the search bindings identify a search objective.
                else if (task.TryCast<AdvancedSeek>() is { } seek &&
                    (seek.targetPosition?.Name == "HidingSpotPoint" || seek.target?.Name == "UnreachableSeekPoint"))
                    kind = Intent.Search;
                else continue;

                bool path = (wanted & BossPlan.RouteInfo(kind)) != 0;
                if (!path && !(kind == Intent.Chase && (wanted & PursuitInfo.Target) != 0)) continue;
                var boss = owner.GetComponentInParent<SurvivalAzazelBehaviour>();
                var trace = Diagnostics.For(boss);
                if (!boss || !boss.isActiveAndEnabled) { trace?.Sample(kind, "boss-disabled"); continue; }
                ulong id = Id(boss.entity);
                if (id == 0 || id == target) { trace?.Sample(kind, "invalid-boss"); continue; }
                if (boss.state.IsHidden) { trace?.Sample(kind, "hidden"); continue; }
                if (boss.state.AbilityIntData is 911 or 912) { trace?.Sample(kind, "stagger"); continue; }
                if (boss.IsCalmingDown()) { trace?.Sample(kind, "calming"); continue; }
                var plan = frame.Add(id, kind, target);
                if (plan == null) continue;
                if (!path) { trace?.Sample(kind, "target-only"); continue; }
                try
                {
                    string state = ReadPath(boss, plan);
                    trace?.Sample(kind, state, plan.Count);
                }
                catch (Exception error)
                {
                    plan.Count = 0;
                    trace?.Sample(kind, "path-error");
                    if (!pathError) Plugin.LogError(error);
                    pathError = true;
                }
            }
        }
        foreach (ulong id in destinations.Keys)
            if (frame.Find(id) == null) destinations.Remove(id);
    }

    private string ReadPath(SurvivalAzazelBehaviour boss, BossPlan plan)
    {
        var agent = boss.GetComponent<RichAI>();
        if (!agent || !agent.isActiveAndEnabled) return "no-agent";
        if (!agent.hasPath) return "no-current-path";
        if (agent.isStopped) return "stopped";
        if (agent.reachedEndOfPath) return "completed";
        if (agent.traversingOffMeshLink) return "special-link";

        // AnnaPursue requests the next path while RichAI is walking the
        // current one. Only the completed path identifies the corners below.
        // Never label the last patrol or a previous victim's path as a chase.
        bool pending = agent.pathPending;
        if (pending && plan.Kind != Intent.Chase) return "pending";
        var completed = agent.seeker?.prevPath;
        if (completed != null)
        {
            var destination = (completed.pathID, plan.Kind, plan.Target);
            if (pending && destinations.TryGetValue(plan.Boss, out var old) &&
                old.Path == destination.pathID && old != destination) return "previous-destination";
            destinations[plan.Boss] = destination;
        }
        corners ??= new CornerList();
        corners.Clear();
        agent.GetRemainingPath(corners, out bool stale);
        int total = corners.Count;
        if (stale) return "stale";
        if (total < 2) return "no-corners";

        // The first point is the agent. A search uses the actual last corner,
        // never the last point of a truncated packet or a line to a player.
        int first = plan.Kind == Intent.Search ? total - 1 : 1;
        int count = Math.Min(BossPlan.Capacity, total - first);
        for (int i = 0; i < count; i++)
        {
            var point = corners[first + i];
            if (!BossPlan.Valid(point)) return "invalid-corner";
            plan.Points[i] = point;
        }
        plan.Count = count;
        return pending ? "following-while-replanning" : "following";
    }
}

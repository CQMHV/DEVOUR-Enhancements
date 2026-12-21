// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject;
using Devour.Enhancements;
using Pathfinding;
using Photon.Bolt;
using UdpKit.Platform.Photon;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

internal static class PursuitTests
{
    internal static void Run(Player player, Action<bool, string> check)
    {
        var owner = player.Owner;
        var prior = (owner.entity, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer,
            BehaviorManager.instance, player.Camera.transform.forward);
        BoltNetwork.IsRunning = BoltNetwork.IsServer = BoltNetwork.IsSinglePlayer = true;
        player.Camera.transform.forward = new(0, 0, 1);
        var boss = new AzazelZaraBehaviour { entity = Entity(1) };
        var agent = new RichAI { Corners = [new(0, 0, 5), new(-3, 0, 5), new(-3, 0, 0), default] };
        boss.transform.position = agent.Corners[0];
        boss.gameObject.Component = boss;
        boss.Children = [agent, boss.entity];
        var me = Loader(owner, 2);
        var ally = Loader(new NolanBehaviour(), 3);
        ally.transform.position = new(8, 0, 6);
        ally.state.PlayerName = "江\n南";
        Object.Scene = [boss, ally, ally.entity, owner.entity, boss.entity];
        UnityEngine.SceneManagement.SceneManager.Current++;

        var chase = new AnnaPursue();
        chase.target.Value = me.gameObject;
        var wander = new AnnaWander();
        var seek = new AdvancedSeek();
        var stack = new Stack<int>([0]);
        var tree = new BehaviorManager.BehaviorTree { taskList = [chase, wander, seek], activeStack = [stack] };
        tree.behavior.gameObject = boss.gameObject;
        BehaviorManager.instance = new BehaviorManager { BehaviorTrees = [tree] };
        void Task(int index) { stack.Clear(); stack.Push(index); }

        var sampler = new NavigationSampler();
        var frame = new BossFrame();
        BossPlan Sample(PursuitInfo info = PursuitInfo.All)
        {
            sampler.Read(frame, info);
            return frame.Find(1);
        }
        check(Sample(PursuitInfo.Target) is { Count: 0, Target: 2, Kind: Intent.Chase } && agent.Queries == 0,
            "target-only sampling never asks the game to calculate a path");
        var plan = Sample();
        check(plan.Count == 3 && plan.Points[0] == new Vector3(-3, 0, 5) && plan.Points[2] == default,
            "the path starts at the displayed actor and excludes the sampled origin");
        agent.Stale = true;
        check(Sample() is { Count: 0, Target: 2 }, "stale corners are not drawn, active lock remains");
        agent.Stale = false;
        agent.traversingOffMeshLink = true;
        check(Sample().Count == 0, "do not interpolate off-mesh links");
        agent.traversingOffMeshLink = false;
        agent.pathPending = true;
        check(Sample().Count == 0, "do not join obsolete path to new focus");
        agent.pathPending = false;
        agent.isStopped = true;
        check(Sample().Count == 0, "stopped agent");
        agent.isStopped = false;
        agent.reachedEndOfPath = true;
        check(Sample().Count == 0, "path complete");
        agent.reachedEndOfPath = false;
        agent.hasPath = false;
        check(Sample().Count == 0, "no straight line invented when the AI has no path");
        agent.hasPath = true;
        var savedPath = agent.Corners;
        agent.Corners = [default, new(5, 0, 4), new(float.NaN, 0, 8)];
        check(Sample().Count == 0, "invalid corner clears the entire line");
        agent.Corners = Enumerable.Range(0, 49).Select(i => new Vector3(i, 0, i)).ToArray();
        check(Sample().Count == BossPlan.Capacity && plan.Points[^1].x == BossPlan.Capacity, "truncate without shortcuts");
        chase.isSeekingUnreachablePlayer.Value = true;
        check(Sample() is { Kind: Intent.Search, Count: 1, Target: 0 } && plan.Points[0].x == 48, "actual search goal");
        chase.isSeekingUnreachablePlayer.Value = false;
        Task(1);
        check(Sample() is { Kind: Intent.Wander, Target: 0 }, "stale target variables cannot retain a lock");
        wander.isSeekingHidingSpot.Value = true;
        check(Sample() is { Kind: Intent.Search, Count: 1 }, "wander searching hiding place");
        wander.isSeekingHidingSpot.Value = false;
        Task(2);
        foreach (string name in new[] { "HeadbangSpotPos", "EggSpawnPoint", "NearestHolePosition", "ExitHolePosition", "CalmDownPoint" })
        {
            seek.targetPosition.Name = name;
            check(Sample() == null, "special destination is not player search " + name);
        }
        seek.targetPosition.Name = "HidingSpotPoint";
        check(Sample() is { Kind: Intent.Search, Count: 1 }, "hiding spot");
        seek.targetPosition.Name = null;
        seek.target.Name = "UnreachableSeekPoint";
        check(Sample() is { Kind: Intent.Search, Count: 1 }, "unreachable seek point");
        tree.activeStack.Add(new Stack<int>([0]));
        check(Sample().Kind == Intent.Chase && frame.Count == 1, "chase wins over parallel search for one actor");
        tree.activeStack.RemoveAt(1);
        Task(0);
        tree.behavior.gameObject = new GameObject("small demon") { Component = new SurvivalDemonBehaviour() };
        check(Sample() == null, "movement task on minion cannot report pursuit");
        tree.behavior.gameObject = boss.gameObject;
        boss.state.AbilityIntData = 911;
        check(Sample() == null, "stagger releases pursuit");
        boss.state.AbilityIntData = 0;
        boss.Calming = true;
        check(Sample() == null, "calming releases pursuit");
        boss.Calming = false;
        boss.state.IsHidden = true;
        check(Sample() == null, "hidden boss");
        boss.state.IsHidden = false;
        tree.behavior.isPaused = true;
        check(Sample() == null, "paused tree");
        tree.behavior.isPaused = false;
        tree.destroyBehavior = true;
        check(Sample() == null, "destroyed tree");
        tree.destroyBehavior = false;
        Task(-1);
        check(Sample() == null, "popped task");

        (owner.entity, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer,
            BehaviorManager.instance, player.Camera.transform.forward) = prior;
        PursuitNetworkTests.Run(check);
    }

    private static BoltEntity Entity(ulong id) => new() { NetworkId = new(id), IsAttached = true };
    private static CharacterLoader Loader(NolanBehaviour owner, ulong id)
    {
        var value = owner.entity = Entity(id);
        var loader = new CharacterLoader { behaviour = owner, entity = value, Component = value };
        value.Component = loader.gameObject.Component = loader;
        return loader;
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using System.Reflection;
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject;
using Devour.Enhancements;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using TaskStatus = BehaviorDesigner.Runtime.Tasks.TaskStatus;

internal static class PursuitDiagnosticsTests
{
    internal static void Run(Player player, SurvivalAzazelBehaviour boss, AnnaPursue chase, GameObject me,
        Action<int> activate, Func<CommandBuffer> render, Action tick, Action<bool, string> check)
    {
        var hooks = new Harmony();
        NavigationDiagnostics.Install(hooks);
        T Hook<T>(string name) where T : Delegate
        {
            var method = hooks.Hooks["AnnaPursue." + name];
            return method.Type.GetMethod(method.Name, BindingFlags.NonPublic | BindingFlags.Static).CreateDelegate<T>();
        }
        var start = Hook<Action<AnnaPursue>>("OnStart");
        var update = Hook<Action<AnnaPursue, TaskStatus>>("OnUpdate");
        var end = Hook<Action<AnnaPursue>>("OnEnd");
        var logs = Plugin.Messages;
        int first = logs.Count;
        var actor = player.Owner;
        var agent = chase.richAI;
        var old = (chase.target.Value, chase.target.Name, actor.UV, boss.state.AbilityIntData);
        var focus = new PlayersFocusingMeWait { Owner = BehaviorManager.instance.BehaviorTrees.Single().behavior };
        void Step(bool drawn, params string[] expected)
        {
            int before = logs.Count;
            check((render() != null) == drawn, "tracing preserves draw decision for " + expected.Last() + " got " + logs.Last());
            check(logs.Skip(before).Any(line => expected.All(s => line.Contains(s))),
                "expected pursuit sample " + string.Join(" ", expected) + " got " + logs.Last());
        }

        Time.unscaledTime += 1.1f;
        chase.target.Value = me;
        chase.target.Name = "PlayerToChase";
        actor.UV = false;
        agent.pathPending = true;
        int reads = agent.Queries;
        start(chase);
        update(chase, TaskStatus.Running);
        Step(false, "path=previous-destination", "world=empty-path");
        check(agent.Queries == reads, "no extra queries while new target awaits a path");
        agent.seeker.prevPath.pathID++;
        update(chase, TaskStatus.Running);
        Step(true, "episode=1", "branch=pursuit", "native=ticking", "uv=False", "intent=Chase",
            "path=following-while-replanning", "world=queued", "inView=", "pending=True");
        check(agent.Queries == reads + 1, "diagnostics do not run extra path queries");

        actor.UV = true;
        update(chase, TaskStatus.Running);
        Step(true, "uv=True", "focus=inactive", "world=queued");
        boss.state.AbilityIntData = 666;
        focus.numPlayersFocusingMe.Value = 1;
        focus.waitDuration = 1.477f;
        ProgressSource.AfterFocusTick(focus);
        update(chase, TaskStatus.Running);
        Step(true, "uv=True", "focus=1 remaining=1.477s", "data=666", "world=queued");

        focus.numPlayersFocusingMe.Value = 0;
        focus.waitDuration = 1.010f;
        ProgressSource.AfterFocusTick(focus);
        update(chase, TaskStatus.Running);
        Step(true, "uv=True", "focus=0 remaining=1.010s", "world=queued");
        actor.UV = false;
        boss.state.AbilityIntData = 0;
        update(chase, TaskStatus.Running);
        Step(true, "uv=False", "focus=inactive", "world=queued");

        // The native task can still execute while the sampled stack misses it.
        activate(-1);
        update(chase, TaskStatus.Running);
        Time.unscaledTime += 1.1f;
        Step(true, "native=ticking", "intent=Chase", "world=queued", "hasPath=True");
        Time.unscaledTime += 1.1f;
        activate(0);
        update(chase, TaskStatus.Running);
        Step(true, "native=ticking", "intent=Chase", "world=queued");

        Time.unscaledTime += 1.1f;
        update(chase, TaskStatus.Failure);
        end(chase);
        activate(-1);
        Step(false, "native=end", "lastResult=Failure", "world=no-plan");
        Time.unscaledTime += 1.1f;
        activate(0);
        start(chase);
        update(chase, TaskStatus.Running);
        Step(true, "episode=2", "path=following-while-replanning", "world=queued");
        check(logs.Skip(first).Count(s => s.Contains("event=start")) == 2 &&
            logs.Skip(first).Count(s => s.Contains("event=end")) == 1,
            "two starts with the same path state are not merged");

        boss.state.AbilityIntData = 911;
        update(chase, TaskStatus.Running);
        Step(false, "data=911", "path=stagger", "world=no-plan");
        boss.state.AbilityIntData = 912;
        update(chase, TaskStatus.Running);
        Step(false, "data=912", "path=stagger");
        boss.state.AbilityIntData = 0;
        boss.Calming = true;
        update(chase, TaskStatus.Running);
        Step(false, "calming=True", "path=calming");
        boss.Calming = false;
        agent.Stale = true;
        update(chase, TaskStatus.Running);
        Step(false, "path=stale", "world=empty-path");
        agent.Stale = false;
        agent.isStopped = true;
        update(chase, TaskStatus.Running);
        Step(false, "path=stopped", "stopped=True");
        agent.isStopped = false;
        update(chase, TaskStatus.Running);
        Step(true, "calming=False", "world=queued", "stopped=False");

        Time.unscaledTime += 1.1f;
        tick();
        Step(true, "world=no-camera", "native=tick-gap");
        check(logs.Last().Contains("world=queued"), "new frame after missing camera has its own outcome");
        var eye = player.Camera.transform.position;
        player.Camera.transform.position = new Vector3(0, 0, 30);
        Time.unscaledTime += 1.1f;
        update(chase, TaskStatus.Running);
        Step(true, "world=queued", "inView=0/12");
        player.Camera.transform.position = eye;
        check(logs.Skip(first).All(s => !s.Contains("江") && !s.Contains("PlayerToChase") &&
            (!s.Contains("[Pursuit]") || s.Contains("utc=") && s.Contains("frame=") && s.Contains("boss=#"))),
            "diagnostics carry a common clock and no player or variable names");

        Time.unscaledTime += 1.1f;
        int burst = logs.Count;
        for (int i = 0; i < 16; i++)
        {
            actor.UV = i % 2 == 0;
            update(chase, TaskStatus.Running);
            render();
        }
        check(logs.Count - burst <= 8, "bound flicker logs per second");
        Time.unscaledTime += 1.1f;
        update(chase, TaskStatus.Running);
        render();
        check(logs.Last().Contains("suppressed=") && !logs.Last().Contains("suppressed=0"), "account for noisy transitions");
        end(chase);
        agent.pathPending = false;
        (chase.target.Value, chase.target.Name, actor.UV, boss.state.AbilityIntData) = old;
    }
}

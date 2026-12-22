// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime.Tasks;
using BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject;
using HarmonyLib;
using Pathfinding;
using Photon.Bolt;
using UnityEngine;
using TaskStatus = BehaviorDesigner.Runtime.Tasks.TaskStatus;

namespace Devour.Enhancements;

// The native task hooks feed pursuit state independently of optional logging.
internal sealed class NavigationDiagnostics : IDisposable
{
    private static NavigationDiagnostics active;
    private readonly Dictionary<int, Trace> traces = new();
    private bool waitingForCamera, failed;
    private NolanBehaviour player;

    internal static void Install(Harmony hooks)
    {
        void Watch(string method, string observer) =>
            hooks.Patch(AccessTools.DeclaredMethod(typeof(AnnaPursue), method),
                postfix: new HarmonyMethod(typeof(NavigationDiagnostics), observer));
        Watch(nameof(AnnaPursue.OnStart), nameof(Started));
        Watch(nameof(AnnaPursue.OnUpdate), nameof(Updated));
        Watch(nameof(AnnaPursue.OnEnd), nameof(Ended));
        Plugin.LogInfo("[Pursuit] Trace installed. Enable World routes and Chase route to record the chase timeline.");
    }

    private static void Started(AnnaPursue __instance) => Native(__instance, "start");
    private static void Updated(AnnaPursue __instance, TaskStatus __result) => Native(__instance, "tick", __result);
    private static void Ended(AnnaPursue __instance) => Native(__instance, "end");

    private static void Native(AnnaPursue task, string phase, TaskStatus result = default)
    {
        try
        {
            NavigationSampler.Observe(chase: task, running: phase == "tick" && result == TaskStatus.Running);
        }
        catch (Exception e) { Plugin.LogError(e); }
        var watch = active;
        if (watch == null) return;
        try { watch.For(task.azazelBehaviour)?.Task(task, phase, result); }
        catch (Exception e) { watch.Fail(e); }
    }

    internal static bool Watching => active != null;

    internal static void Focus(SurvivalAzazelBehaviour boss, PlayersFocusingMeWait task)
    {
        var watch = active;
        if (watch == null) return;
        try { watch.For(boss)?.Focus(task); }
        catch (Exception e) { watch.Fail(e); }
    }

    private void Fail(Exception error)
    {
        if (failed) return;
        failed = true;
        Dispose();
        Plugin.LogError(error);
    }

    internal Trace For(SurvivalAzazelBehaviour boss)
    {
        if (active != this || !boss) return null;
        try
        {
            int id = boss.GetInstanceID();
            if (!traces.TryGetValue(id, out var trace) || trace.Boss != boss)
                traces[id] = trace = new Trace(boss, id);
            return trace;
        }
        catch (Exception e) { Fail(e); return null; }
    }

    internal void Begin(NolanBehaviour owner, bool enabled, bool visible)
    {
        if (failed || !enabled || !owner)
        {
            if (active == this) Dispose();
            return;
        }
        if (owner != player)
        {
            Dispose();
            player = owner;
        }
        active = this;
        if (waitingForCamera) Report("no-camera");
        waitingForCamera = visible;
        if (!visible)
        {
            Sampling();
            Report("view-hidden");
        }
    }

    internal void Sampling()
    {
        foreach (var trace in traces.Values) trace.ResetSample();
    }

    internal void BeginDraw()
    {
        foreach (var trace in traces.Values) trace.Draw("no-actor");
    }

    // A queued draw is reported only after AddCommandBuffer succeeds.
    internal void Report(string blocked = null, Camera camera = null)
    {
        if (active != this) return;
        waitingForCamera = false;
        if (traces.Count == 0) return;
        try
        {
            bool uv = player && player.IsFrying();
            foreach (var (id, trace) in traces)
            {
                if (!trace.Boss) traces.Remove(id);
                else trace.Report(uv, blocked, camera);
            }
        }
        catch (Exception e) { Fail(e); }
    }

    public void Dispose()
    {
        if (active == this) active = null;
        player = null;
        traces.Clear();
        waitingForCamera = false;
    }

    internal sealed class Trace(SurvivalAzazelBehaviour boss, int id)
    {
        internal SurvivalAzazelBehaviour Boss => boss;
        private string phase = "none", branch = "-", path = "not-read", world = "no-actor";
        private int tick = -1, focusTick = -1, focusing, corners, samples, triangles, episode;
        private float remaining, length, nextReport, nextWindow;
        private int events, reports, suppressed;
        private Intent kind;
        private TaskStatus result;
        private RichAI agent;
        private RouteStrip submitted;
        private State? previous;

        private readonly record struct State(string Native, int Episode, Intent Kind, string Path, string World,
            bool UV, int Focus, int Ability, int Data, bool Hidden, bool Calming);

        private string Stamp => FormattableString.Invariant(
            $"[Pursuit] utc={DateTime.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ} frame={Time.frameCount} boss=#{id}");

        internal void Task(AnnaPursue task, string action, TaskStatus status)
        {
            phase = action;
            tick = Time.frameCount;
            agent = task.richAI;
            if (action == "tick") { result = status; return; }
            if (action == "start")
            {
                episode++;
                result = default;
                branch = task.target?.Name switch
                {
                    "PlayerSeenDuringWander" => "encounter",
                    "PlayerToChase" => "pursuit",
                    _ => "other"
                };
            }
            if (events++ < 8) Plugin.LogInfo($"{Stamp} event={action} episode={episode} branch={branch}");
            else suppressed++;
        }

        internal void Focus(PlayersFocusingMeWait task)
        {
            focusTick = Time.frameCount;
            focusing = task.numPlayersFocusingMe?.Value ?? 0;
            remaining = task.waitDuration;
        }

        internal void ResetSample()
        {
            kind = 0;
            path = "not-read";
            corners = 0;
        }

        internal void Sample(Intent intent, string reason, int count = 0)
        {
            if (intent < kind) return;
            kind = intent;
            path = reason;
            corners = count;
        }

        internal void Draw(string stage, RouteStrip strip = null)
        {
            world = stage;
            submitted = stage == "queued" ? strip : null;
            samples = strip?.Samples ?? 0;
            triangles = strip?.Triangles ?? 0;
            length = strip?.Length ?? 0;
        }

        // Project a bounded sample of the existing ribbon only when writing
        // a log. A point in the viewport does not prove that a pixel survived.
        private string InView(Camera camera)
        {
            if (!camera || submitted == null) return "";
            int pairs = submitted.Vertices / 2;
            int count = Math.Min(pairs, 12), visible = 0;
            for (int i = 0; i < count; i++)
            {
                int p = 2 * (i * (pairs - 1) / Math.Max(1, count - 1));
                var point = camera.WorldToViewportPoint((submitted.Positions[p] + submitted.Positions[p + 1]) * .5f);
                if (point.z > 0 && point.x is >= 0 and <= 1 && point.y is >= 0 and <= 1) visible++;
            }
            return $" inView={visible}/{count}";
        }

        internal void Report(bool uv, string blocked, Camera camera)
        {
            int frame = Time.frameCount;
            int age = tick < 0 ? -1 : frame - tick;
            string native = phase == "tick" ? age <= 1 ? "ticking" : "tick-gap" : phase;
            int focus = focusTick >= 0 && frame - focusTick <= 1 ? focusing : -1;
            var state = boss.entity && boss.entity.IsAttached ? boss.state : null;
            string stage = blocked ?? world;
            // Repath requests normally alternate every few frames. Keep the
            // exact reason in the log without treating every request as a change.
            var current = new State(native, episode, kind, path == "following-while-replanning" ? "following" : path,
                stage, uv, focus, state?.AbilityIndex ?? -1, state?.AbilityIntData ?? -1,
                state?.IsHidden == true, state != null && boss.IsCalmingDown());
            float now = Time.unscaledTime;
            bool busy = kind == Intent.Chase || native is "start" or "ticking" || uv || focus > 0;
            if (now >= nextWindow)
            {
                reports = events = 0;
                nextWindow = now + 1;
            }
            if (previous == current && (!busy || now < nextReport) && suppressed == 0) return;
            // Log brief interruptions immediately. Bound noisy frame-to-frame
            // changes and mark the gap rather than silently losing it.
            if (reports++ >= 8) { suppressed++; return; }
            previous = current;
            nextReport = now + 1;

            string mode = BoltNetwork.IsSinglePlayer ? "solo" : BoltNetwork.IsServer ? "host" : "guest";
            string task = kind == 0 ? "none" : kind.ToString();
            string hit = focus < 0 ? "inactive" : FormattableString.Invariant($"{focus} remaining={remaining:0.000}s");
            string nav = agent ? $"hasPath={agent.hasPath} pending={agent.pathPending} stopped={agent.isStopped} " +
                $"reached={agent.reachedEndOfPath} link={agent.traversingOffMeshLink} pathID={agent.seeker?.prevPath?.pathID}" : "agent=unobserved";
            string mesh = blocked == null ? FormattableString.Invariant(
                $" probes={samples} triangles={triangles} length={length:0.00}m") : "";
            Plugin.LogInfo($"{Stamp} role={mode} episode={episode} branch={branch} native={native} lastResult={result} " +
                $"tickAge={age} uv={uv} focus={hit} ability={current.Ability} data={current.Data} " +
                $"hidden={current.Hidden} calming={current.Calming} intent={task} path={path} corners={corners} " +
                $"world={stage}{mesh}{InView(camera)} {nav} suppressed={suppressed}");
            suppressed = 0;
        }
    }
}

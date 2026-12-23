// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;
using LumpTimer = ManorLumpController._WaitToKnockout_d__68;

namespace Devour.Enhancements;

internal readonly record struct ProgressTarget(Transform Root, Transform Anchor, Collider Shape, ProgressValue Value, BossTrace Trace = null, float AimRange = 0)
{
    internal bool Monster => Value.Hint || Value.Kind is ProgressKind.Burn or ProgressKind.Calm;

    internal bool Project(Camera camera, int obstacles, ProgressBodies bodies, out Vector3 viewport, out float distanceSquared)
    {
        viewport = default;
        distanceSquared = 0;
        if (!Root || !Root.gameObject.activeInHierarchy || !Anchor) { Trace?.Hud("inactive"); return false; }
        if (AimRange > 0)
        {
            if (!Shape || !Shape.enabled || !Shape.gameObject.activeInHierarchy) return false;
            var ray = camera.ViewportPointToRay(new Vector3(.5f, .5f, 0));
            if (!Shape.Raycast(ray, out var aim, AimRange)) return false;
            if (Physics.Linecast(camera.transform.position, aim.point, out var block, obstacles, QueryTriggerInteraction.Ignore)
                && (!block.collider || !block.collider.transform.IsChildOf(Root))) return false;
        }
        Vector3 center;
        if (Monster)
        {
            if (!bodies.Center(Root, camera.cullingMask, out center)) { Trace?.Hud("no-body"); return false; }
        }
        else center = Shape && Shape.enabled && Shape.gameObject.activeInHierarchy ? Shape.bounds.center : Anchor.position;
        distanceSquared = (center - camera.transform.position).sqrMagnitude;
        viewport = camera.WorldToViewportPoint(center);
        if (viewport.z <= 0 || viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1)
        {
            Trace?.Hud(viewport.z <= 0 ? "behind-camera" : "offscreen");
            return false;
        }
        // Occlusion is independent of the outline modes. A web can itself block the ray.
        bool visible = !Physics.Linecast(camera.transform.position, center, out var hit, obstacles, QueryTriggerInteraction.Ignore) ||
            (hit.collider && hit.collider.transform.IsChildOf(Root));
        if (!visible) Trace?.Hud("occluded");
        return visible;
    }
}

// All values come from this client's running game. Never invoke an AI action,
// change a Bolt state, or drive the game's own message monitor.
internal sealed class ProgressSource(Settings settings) : IDisposable
{
    private readonly List<CharacterLoader> teammates = new();
    private readonly List<InnWebController> webs = new();
    private readonly List<ManorLumpController> lumps = new();
    private readonly Dictionary<ulong, (float Value, float Changed, ProgressHandoff Handoff)> observations = new();
    private readonly Dictionary<ulong, float> focused = new();
    private bool clientSide;
    private ProgressInterest publishing, needed;
    private bool Sends(ProgressInterest group) => (publishing & group) != 0;
    private bool Reads(ProgressInterest group) => (needed & group) != 0;
    private int generation;
    private readonly Dictionary<int, ProgressValue> holds = new();
    private readonly List<ProgressEntry> outgoing = new();
    private readonly ProgressChannel channel = new();
    private readonly ProgressInjury injuries = new();
    private GuestProgress guest;
    private readonly Dictionary<int, LumpTimer> timers = new();
    private readonly ProgressDiagnostics diagnostics = new();
    private readonly List<SurvivalAzazelBehaviour> bosses = new();
    private readonly Dictionary<int, (Behavior Owner, PlayersFocusingMeWait Task, int Frame)> focusTicks = new();
    private Behavior calmTree;
    private ShouldCalmDown calm;
    private SurvivalAzazelBehaviour calmBoss;
    private float nextScan;
    private static ProgressSource active;

    internal readonly List<ProgressValue> Self = new(2);
    internal readonly List<ProgressTarget> Targets = new();

    // Parallel branches can finish between HUD samples. Observe the actual timer update.
    internal static void AfterFocusTick(PlayersFocusingMeWait __instance)
    {
        if (active == null && !NavigationDiagnostics.Watching) return;
        var behavior = __instance.Owner;
        if (!behavior) return;
        var boss = behavior.GetComponentInParent<SurvivalAzazelBehaviour>();
        if (!boss) return;
        NavigationDiagnostics.Focus(boss, __instance);
        if (active != null) active.focusTicks[behavior.GetInstanceID()] = (behavior, __instance, Time.frameCount);
    }

    // The manor countdown is local to this coroutine. Observe its actual
    // remaining time, including early releases and pauses, without changing it.
    internal static void AfterLumpTick(LumpTimer __instance, bool __result)
    {
        if (active == null) return;
        var lump = __instance.__4__this;
        if (!lump) return;
        int id = lump.GetInstanceID();
        if (__result) active.timers[id] = __instance;
        else active.timers.Remove(id);
    }

    internal void Read(NolanBehaviour owner)
    {
        active = this;
        Self.Clear();
        if (SurvivalTools.RescueProgress(owner) is { } rescue) Self.Add(rescue);
        Targets.Clear();
        holds.Clear();
        outgoing.Clear();
        float now = Time.unscaledTime;
        bool online = BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer;
        if (online || BoltNetwork.IsSinglePlayer) clientSide = online && !BoltNetwork.IsServer;
        var wanted = ProgressChannel.Interests(settings, false);
        if (online) channel.Poll(now, (byte)wanted);
        else channel.Dispose();
        publishing = channel.Publishing
            ? (ProgressInterest)channel.Demand & ProgressChannel.Interests(settings, true)
            : ProgressInterest.None;
        if (needed != (wanted | publishing)) nextScan = 0;
        needed = wanted | publishing;
        if (generation != channel.RoomGeneration)
        {
            generation = channel.RoomGeneration;
            observations.Clear();
            focused.Clear();
            guest = null;
            nextScan = 0;
        }
        if (online && owner && Attached(owner.entity))
            injuries.Tick(owner.entity.NetworkId.PackedValue, Ready(owner) ? owner.poisonAttribute?.Value ?? 0 : 0,
                settings.Flag(Key.TeammateProgress), now);
        else injuries.Disconnect();
        var remote = online && clientSide ? channel.Remote(now) : null;
        if (needed == ProgressInterest.None)
        {
            guest = null;
            observations.Clear();
            focused.Clear();
            nextScan = 0;
            return;
        }
        if (Time.unscaledTime >= nextScan)
        {
            foreach (var (id, last) in focused)
                if (now - last is < 0 or >= .4f) focused.Remove(id);
            bosses.Clear();
            if (Reads(ProgressInterest.Boss))
                foreach (var boss in Object.FindObjectsOfType<SurvivalAzazelBehaviour>())
                    if (boss) bosses.Add(boss);
            teammates.Clear();
            webs.Clear();
            lumps.Clear();
            if (settings.Flag(Key.TeammateProgress))
                foreach (var loader in Object.FindObjectsOfType<CharacterLoader>()) teammates.Add(loader);
            if (Reads(ProgressInterest.Obstacle))
            {
                foreach (var web in Object.FindObjectsOfType<InnWebController>()) webs.Add(web);
                foreach (var lump in Object.FindObjectsOfType<ManorLumpController>()) lumps.Add(lump);
            }
            nextScan = Time.unscaledTime + .5f;
        }

        foreach (var boss in bosses) if (boss) diagnostics.Track(boss);
        diagnostics.Begin(owner, !online ? "solo" : BoltNetwork.IsServer ? "host" : "guest", settings.Flag(Key.BossProgress));
        if (clientSide)
        {
            guest ??= new GuestProgress(settings, diagnostics);
            guest.Read(owner, remote, Targets, Hold);
        }
        else
        {
            guest = null;
            ReadTasks();
        }
        focusTicks.Clear();
        diagnostics.End();
        bool hints = owner && settings.Flag(Key.BossProgress) && settings.Flag(Key.CalmHint);
        if (hints || Sends(ProgressInterest.Boss)) ReadHints(owner, hints, remote, now);
        if (clientSide) timers.Clear();
        foreach (var (id, timer) in timers)
        {
            var lump = timer.__4__this;
            if (!lump || !lump.isActiveAndEnabled || !Attached(lump.entity) || !lump.state.On ||
                !timer.player || lump.state.HoldingPlayer != timer.player)
            {
                timers.Remove(id);
                continue;
            }
            Hold(timer.player, new(ProgressKind.Restraint, Progress.Burn(timer._duration_5__2, lump.TIME_TO_KNOCKOUT)), lump.entity);
        }
        if (Reads(ProgressInterest.Obstacle)) ReadObstacles(remote, now);
        channel.Send(outgoing, now);
        if (settings.Flag(Key.SelfProgress) && Ready(owner))
            PlayerDamage(owner.entity, new(ProgressKind.Injury, Progress.Injury(owner.poisonAttribute?.Value ?? 0)), null);
        if (settings.Flag(Key.TeammateProgress))
            foreach (var loader in teammates)
            {
                if (!loader || !loader.hasLoadedOutfit || !loader.hipsTransform || !loader.behaviour ||
                    loader.behaviour == owner || !Attached(loader.entity)) continue;
                var entity = loader.entity;
                if (Rules.Local(entity.HasControl, entity.IsOwner, entity.IsControlled) || !Ready(loader.behaviour)) continue;
                PlayerDamage(entity, injuries.Read(entity.NetworkId.PackedValue, loader.state.Poison, now), loader);
            }
    }

    private static bool Attached(BoltEntity entity) => entity && entity.IsAttached;

    internal static bool Ready(NolanBehaviour player) => player && player.isActiveAndEnabled &&
        !player.IsCrawling() && !player.IsBeingKnockedOut() && !player.IsBeingCarried() && !player.jumpScareActive;

    private void Hold(BoltEntity victim, ProgressValue value, BoltEntity source)
    {
        if (!Attached(victim) || !(value.Fraction > 0)) return;
        int id = victim.GetInstanceID();
        if (holds.GetValueOrDefault(id).Fraction >= value.Fraction) return;
        holds[id] = value;
        if (Attached(source)) Publish(victim, value, source.NetworkId.PackedValue);
    }

    private void Publish(BoltEntity entity, ProgressValue value, ulong source = 0)
    {
        if (!channel.Publishing || !Attached(entity) || value.Estimated || !(value.Fraction > 0) && !value.Stopped) return;
        var id = entity.NetworkId.PackedValue;
        var entry = new ProgressEntry(id, value, source);
        if (id == 0 || !entry.ValidSource || !Sends(entry.Category)) return;
        if (value.Kind is ProgressKind.Calm or ProgressKind.Burn) focused[id] = Time.unscaledTime;
        for (int i = 0; i < outgoing.Count; i++)
        {
            if (outgoing[i].Entity != id) continue;
            // Multiple active branches can observe the same enemy. An idle
            // branch is not evidence that the running timer has stopped.
            if (!value.Stopped) outgoing[i] = entry;
            return;
        }
        if (outgoing.Count < ProgressProtocol.MaxTargets) outgoing.Add(entry);
    }

    private void PlayerDamage(BoltEntity entity, ProgressValue damage, CharacterLoader teammate)
    {
        if (!Attached(entity)) return;
        Add(damage);
        Add(holds.GetValueOrDefault(entity.GetInstanceID()));

        void Add(ProgressValue value)
        {
            if (value.Fraction <= 0) return;
            if (teammate) Targets.Add(new(teammate.transform, teammate.hipsTransform, null, value));
            else Self.Add(value);
        }
    }

    private void ReadObstacles(ProgressProtocol remote, float now)
    {
        bool show = settings.Flag(Key.ObstacleProgress);
        foreach (var web in webs)
        {
            if (!web || !web.isActiveAndEnabled || !web.webParent || !web.webParent.activeInHierarchy ||
                !Attached(web.entity) || !web.state.On) continue;
            Read(web.entity, web.transform, web.webParent.transform, web.playerBlockingCollider,
                web.fryDuration, web.timeToFry);
        }
        foreach (var lump in lumps)
        {
            if (!lump || !lump.isActiveAndEnabled || !lump.lump || !lump.lump.gameObject.activeInHierarchy ||
                !Attached(lump.entity) || !lump.state.On) continue;
            Read(lump.entity, lump.transform, lump.lump, lump.triggerCollider, lump.fryDuration, lump.timeToFry);
        }

        void Read(BoltEntity entity, Transform root, Transform anchor, Collider shape, float remaining, float duration)
        {
            var id = entity.NetworkId.PackedValue;
            float amount = Progress.Burn(remaining, duration);
            ProgressValue value;
            if (entity.IsOwner || (!clientSide && (!BoltNetwork.IsRunning || BoltNetwork.IsSinglePlayer)))
            {
                if (amount is <= 0 or >= 1) return;
                value = new(ProgressKind.Break, amount);
                Publish(entity, value);
            }
            else
            {
                if (!clientSide || id == 0) return;
                bool known = observations.TryGetValue(id, out var prior);
                float changed = !known ? float.NegativeInfinity : prior.Value != amount ? now : prior.Changed;
                value = remote?.Display(id, now) ?? default;
                if (value.Kind != ProgressKind.Break)
                    value = amount is > 0 and < 1 && now - changed is >= 0 and < RoomClock.MaxAge
                        ? new(ProgressKind.Break, Math.Min(.99f, amount), Estimated: true) : default;
                value = prior.Handoff.Show(value, now);
                observations[id] = (amount, changed, prior.Handoff);
                if (value.Fraction is <= 0 or >= 1) return;
            }
            if (show) Targets.Add(new(root, anchor, shape, value));
        }
    }

    private bool CalmDisabled(SurvivalAzazelBehaviour boss, ProgressProtocol remote, float now, bool globalDisabled)
    {
        if (clientSide)
            return remote?.Display(boss.entity.NetworkId.PackedValue, now).Kind switch
            {
                ProgressKind.CalmDisabled => true,
                ProgressKind.Calm or ProgressKind.StaggerImmune => false,
                _ => globalDisabled
            };

        // All maps bind the task to the shared DisableCalmDown flag. It remains
        // readable between focus ticks even when nobody is aiming at the boss.
        bool disabled = calmBoss == boss && calmTree && calmTree.isActiveAndEnabled && calm?.disableCalmDown != null
            ? calm.disableCalmDown.Value : globalDisabled;
        if (disabled) Publish(boss.entity, new(ProgressKind.CalmDisabled, 1));
        return disabled;
    }

    // Red eyes can outlast the focus task. Read the same live AI counters
    // even when no player is shining UV or the host has hidden their HUD.
    private ProgressValue RedEyes(SurvivalAzazelBehaviour boss, ProgressProtocol remote, float now)
    {
        ProgressValue count = default;
        if (clientSide)
            count = guest.RedEyes(boss.entity.NetworkId.PackedValue, remote, now);
        else if (BehaviorManager.instance?.BehaviorTrees is { } trees)
        {
            for (int i = 0; i < trees.Count; i++)
            {
                var tree = trees[i];
                if (tree.destroyBehavior || !tree.behavior || tree.taskList == null ||
                    tree.behavior.GetComponentInParent<SurvivalAzazelBehaviour>() != boss) continue;
                foreach (var task in tree.taskList)
                    if (task?.TryCast<ShouldCalmDown>() is { } check)
                    {
                        count = CalmProgress(check, 0, null);
                        break;
                    }
                if (count.Required > 0) break;
            }
        }
        var hint = new ProgressValue(ProgressKind.StaggerImmune, 1);
        if (count.Required <= 0) return hint;
        hint = count with { Kind = ProgressKind.StaggerImmune, Fraction = 1 };
        if (!clientSide) Publish(boss.entity, hint);
        return hint;
    }

    private void ReadHints(NolanBehaviour owner, bool show, ProgressProtocol remote, float now)
    {
        var mode = (CalmHintMode)settings[Key.CalmHint];
        if (show && mode == CalmHintMode.UV && !owner.IsFrying()) show = false;
        var globals = GlobalVariables.Instance;
        float range = show && globals ? globals.GetVariable("FryingDistance")?.TryCast<SharedFloat>()?.Value ?? 0 : 0;
        if (!float.IsFinite(range) || range <= 0) show = false;
        bool globalDisabled = globals && globals.GetVariable("DisableCalmDown")?.TryCast<SharedBool>()?.Value == true;
        foreach (var boss in bosses)
        {
            if (!boss || !boss.isActiveAndEnabled || !Attached(boss.entity) || boss.state.IsHidden) continue;
            bool calming = boss.IsCalmingDown() || boss.state.AbilityIntData == 912;
            var status = calming ? new ProgressValue(ProgressKind.Calming, 1) :
                CalmDisabled(boss, remote, now, globalDisabled) ? new ProgressValue(ProgressKind.CalmDisabled, 1) :
                boss.HasEnragedEyes() ? RedEyes(boss, remote, now) : default;
            if (!show || mode == CalmHintMode.Aim && !boss.m_CapsuleCollider) continue;
            var root = boss.transform;
            if ((owner.transform.position - root.position).sqrMagnitude > range * range ||
                mode == CalmHintMode.UV && !owner.FocusHitAI(root)) continue;
            bool activeTimer = false;
            foreach (var target in Targets)
                if (target.Root == root && target.Value.Kind == ProgressKind.Calm) { activeTimer = true; break; }
            if (activeTimer) continue;
            if (!status.Hint)
            {
                if (boss.IsEnraged() || boss.m_IsEnraged || owner.annaEnraged ||
                    boss.state.AbilityIntData == 911) continue;
                status = new(ProgressKind.Peaceful, 1);
            }
            Targets.Add(new(root, root, boss.m_CapsuleCollider, status, AimRange: mode == CalmHintMode.Aim ? range : 0));
        }
    }

    private void ReadTasks()
    {
        var manager = BehaviorManager.instance;
        if (!manager) return;
        if (Reads(ProgressInterest.Boss))
            foreach (var (owner, task, frame) in focusTicks.Values)
                if (owner && owner.isActiveAndEnabled && !owner.isPaused && Time.frameCount - frame <= 1)
                    ReadFocus(manager, owner, task);
        var trees = manager.BehaviorTrees;
        if (trees == null) return;
        bool readHolds = Reads(ProgressInterest.Restraint);
        bool readMinions = Reads(ProgressInterest.Minion);
        if (!readHolds && !readMinions) return;
        // Like BehaviorManager.GetActiveTasks, only the top of each active
        // branch is executing. Reading these stacks avoids a new list per AI.
        for (int i = 0; i < trees.Count; i++)
        {
            var tree = trees[i];
            var behavior = tree.behavior;
            if (!behavior || behavior.isPaused || tree.destroyBehavior) continue;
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
                if (readMinions && task?.TryCast<PlayersFocusingMeWait>() is { } focus &&
                    !behavior.GetComponentInParent<SurvivalAzazelBehaviour>())
                    ReadFocus(manager, behavior, focus);
                else if (readHolds && task?.TryCast<Wait>() is { } wait && wait.waitTime?.Name == "DemonKnockoutDelay")
                {
                    var demon = behavior.GetComponent<SurvivalDemonBehaviour>();
                    if (demon && Attached(demon.entity))
                        Hold(demon.GetHeldPlayer(), new(ProgressKind.Restraint,
                            Progress.Elapsed(Time.time - wait.startTime, wait.waitDuration)), demon.entity);
                }
            }
        }
    }

    private static ProgressValue CalmProgress(ShouldCalmDown calm, float amount, BossTrace trace)
    {
        ProgressValue Skip(string reason)
        {
            if (trace != null) trace.Reason = reason;
            return default;
        }
        if (calm.disableCalmDown == null) return Skip("missing-calm-flag");
        if (calm.disableCalmDown.Value) return Skip("calm-disabled");
        if (calm.staggerCount == null) return Skip("missing-stagger-count");
        int completed = calm.staggerCount.Value;
        if (trace != null) trace.Count = completed;
        var thresholds = calm.staggersToCalmDown?.Value;
        if (thresholds == null || thresholds.Count == 0) return Skip("missing-thresholds");
        int stage = calm.mapController ? calm.mapController.GetMapProgress() :
            calm.burnController ? calm.burnController.NumBurntObjects() : 0;
        if (trace != null) trace.Stage = stage;
        if (stage < 0) return Skip("negative-stage");
        int threshold = thresholds[Math.Min(stage, thresholds.Count - 1)];
        if (trace != null) trace.Threshold = threshold;
        var result = Progress.Calm(completed, amount, threshold, BoltNetwork.IsSinglePlayer);
        return result.Required > 0 ? result : Skip("invalid-or-complete");
    }

    private void ReadFocus(BehaviorManager manager, Behavior behavior, PlayersFocusingMeWait task)
    {
        var boss = behavior.GetComponentInParent<SurvivalAzazelBehaviour>();
        var trace = boss ? diagnostics.Track(boss) : null;
        if (trace != null) trace.Focus = task;
        void Skip(string reason) { if (trace != null) trace.Reason = reason; }
        if (task.numPlayersFocusingMe?.Value is not > 0)
        {
            // An observed stop is different from not finding the task. Repeat
            // briefly for loss, without filling the packet with idle monsters.
            if (channel.Publishing && task.numPlayersFocusingMe?.Value == 0)
            {
                var entity = boss ? boss.entity : behavior.GetComponent<BoltEntity>();
                if (Attached(entity) && focused.TryGetValue(entity.NetworkId.PackedValue, out float last) &&
                    Time.unscaledTime - last is >= 0 and < .4f)
                    Publish(entity, new(boss ? ProgressKind.CalmStopped : ProgressKind.BurnStopped, 0));
            }
            Skip("no-focusing-player");
            return;
        }
        if (task.waitTime == null || task.players?.Value == null) { Skip("missing-timer-input"); return; }
        float amount = Progress.Focus(task.waitDuration, task.waitTime.Value, task.players.Value.Count);
        if (amount <= 0) { Skip("timer-not-advanced"); return; }
        if (!boss)
        {
            var burn = new ProgressValue(ProgressKind.Burn, amount);
            if (channel.Publishing) Publish(behavior.GetComponent<BoltEntity>(), burn);
            if (settings.Flag(Key.MinionProgress))
                Targets.Add(new(behavior.transform, behavior.transform, behavior.GetComponent<Collider>(), burn));
            return;
        }
        if (!Reads(ProgressInterest.Boss)) { Skip("option-off"); return; }
        if (!Attached(boss.entity)) { Skip("detached"); return; }
        if (boss.IsCalmingDown()) { Skip("already-calming"); return; }
        if (boss.HasEnragedEyes()) { Skip("enraged-eyes"); return; }
        if (calmTree != behavior || calm == null)
        {
            calmBoss = boss;
            calmTree = behavior;
            calm = null;
            var tasks = manager.GetTaskList(behavior);
            if (tasks == null) { Skip("missing-task-list"); return; }
            for (int i = 0; i < tasks.Count; i++)
                if (tasks[i]?.TryCast<ShouldCalmDown>() is { } check) { calm = check; break; }
        }
        if (calm == null) { Skip("no-calm-task"); return; }
        var value = CalmProgress(calm, amount, trace);
        if (value.Required == 0) return;
        trace.Value = value;
        trace.Reason = value.Fraction <= 0 ? "invalid-or-complete" :
            settings.Flag(Key.BossProgress) ? "active" : "publish-only";
        Publish(boss.entity, value);
        if (value.Fraction > 0 && settings.Flag(Key.BossProgress))
            Targets.Add(new(boss.transform, boss.transform, boss.m_CapsuleCollider, value, trace));
    }

    public void Dispose()
    {
        if (active == this) active = null;
        channel.Dispose();
        injuries.Dispose();
        timers.Clear();
    }
}

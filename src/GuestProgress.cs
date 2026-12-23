// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

// Only used by a non-authoritative client. Time.time follows the game's time
// scale. Stagger transitions are counted once, never inferred from seconds.
internal sealed class GuestProgress(Settings settings, ProgressDiagnostics diagnostics)
{
    private sealed class Enemy
    {
        internal MonoBehaviour Root;
        internal BoltEntity Entity;
        internal SurvivalAzazelBehaviour Boss;
        internal SurvivalDemonBehaviour Demon;
        internal Collider Shape;
        internal string Duration, Tolerance;
        internal int Ability, Staggers;
        internal float LastHit = float.NegativeInfinity, Elapsed;
        internal int Scan;
        internal ProgressHandoff Handoff;
        internal float EndedAt = float.NegativeInfinity;
        private float aimingSince = float.NegativeInfinity;
        private bool aiming;

        internal void EndFocus(float now)
        {
            aiming = false;
            EndedAt = now;
            ClearTimer();
        }

        private void ClearTimer()
        {
            LastHit = float.NegativeInfinity;
            Elapsed = 0;
            Handoff = default;
        }

        internal bool Stop(float sampledAt, bool stopped)
        {
            if (stopped && aiming && aimingSince > sampledAt) return false;
            ClearTimer();
            return true;
        }

        internal bool Immune()
        {
            if (!Boss) return Demon && Demon.staggered;
            int next = Boss.state.AbilityIntData;
            // DEVOUR distinguishes the ordinary stagger (911) from the
            // final one that sends the boss away to calm down (912).
            if (next == 911 && Ability != next) Staggers++;
            Ability = next;
            if (next == 912 || Boss.IsCalmingDown())
            {
                Staggers = 0;
                return true;
            }
            return next == 911 || Boss.HasEnragedEyes() || Boss.state.IsHidden;
        }

        internal ProgressValue Estimate(NolanBehaviour owner, GlobalVariables globals, float time, int players)
        {
            float range = owner && globals && owner.IsFrying() ? Parameter(globals, "FryingDistance") : 0;
            if (!(range > 0) || (owner.transform.position - Root.transform.position).sqrMagnitude > range * range ||
                !owner.FocusHitAI(Root.transform))
            {
                aiming = false;
                return default;
            }
            if (!aiming) aimingSince = Time.unscaledTime;
            aiming = true;
            float gap = time - LastHit;
            LastHit = time;
            if (gap < 0 || gap > Parameter(globals, Tolerance)) Elapsed = 0;
            else
            {
                // A two-player room can tell when *all* players are focusing.
                // Larger groups don't expose an exact count for enemies.
                float bonus = Boss && players == 2 && Boss.state.MultipleFocus
                    ? Parameter(globals, "AnnaFocusMaxBonusPercentage") / 100 : 0;
                Elapsed += gap * (1 + bonus);
            }
            float amount = Math.Min(.99f, Progress.Elapsed(Elapsed, Parameter(globals, Duration)));
            if (amount <= 0) return default;
            if (!Boss) return new(ProgressKind.Burn, amount, Estimated: true);
            return EstimateCalm(globals, amount);
        }

        internal ProgressValue EstimateCalm(GlobalVariables globals, float amount)
        {
            if (!globals || globals.GetVariable("DisableCalmDown")?.TryCast<SharedBool>()?.Value != false) return default;
            var table = globals.GetVariable(Boss.TryCast<AzazelZaraBehaviour>()
                ? "ZaraStaggersToCalm" : "StaggersToCalm")?.TryCast<SharedIntList>()?.Value;
            if (table == null || table.Count == 0) return default;
            int stage = Boss.mapController ? Boss.mapController.GetMapProgress() :
                Boss.burnController ? Boss.burnController.NumBurntObjects() : 0;
            if (stage < 0) return default;
            return Progress.Calm(Staggers, amount, table[Math.Min(stage, table.Count - 1)], false)
                with { Estimated = true };
        }
    }

    internal ProgressValue RedEyes(ulong id, ProgressProtocol remote, float now)
    {
        var confirmed = remote?.Display(id, now) ?? default;
        if (confirmed.Kind == ProgressKind.StaggerImmune) return confirmed;
        if (!enemies.TryGetValue(id, out var target) || !target.Boss) return default;
        return target.EstimateCalm(GlobalVariables.Instance, 0);
    }

    private static float Parameter(GlobalVariables globals, string name) =>
        globals.GetVariable(name)?.TryCast<SharedFloat>()?.Value ?? 0;

    private readonly Dictionary<ulong, Enemy> enemies = new();
    private readonly List<ManorLumpController> traps = new();
    private sealed class Grip(BoltEntity player, float start)
    {
        internal readonly BoltEntity Player = player;
        internal float Start = start;
        internal int Frame;
        internal ProgressHandoff Handoff;
    }

    private readonly Dictionary<ulong, Grip> grips = new();
    private readonly Dictionary<ulong, float> released = new();
    private float nextScan;
    private int scan, frame, players;
    private ProgressProtocol lastRemote;
    private uint lastSequence;

    private void Collect<T>(Func<T, BoltEntity> entity) where T : MonoBehaviour
    {
        foreach (var root in Object.FindObjectsOfType<T>())
        {
            if (!root || !root.isActiveAndEnabled) continue;
            var link = entity(root);
            if (!link || !link.IsAttached || link.IsOwner) continue;
            ulong id = link.NetworkId.PackedValue;
            if (id == 0) continue;
            if (!enemies.TryGetValue(id, out var target) || target.Root != root)
            {
                var boss = root.TryCast<SurvivalAzazelBehaviour>();
                var demon = root.TryCast<SurvivalDemonBehaviour>();
                enemies[id] = target = new Enemy
                {
                    Entity = link, Root = root, Boss = boss, Demon = demon, Shape = root.GetComponent<Collider>(),
                    Duration = boss ? "AnnaStaggerFocusTime" : demon ? "DemonStaggerFocusTime" : "SpiderStaggerFocusTime",
                    Tolerance = boss ? "AnnaFocusTolerance" : root.TryCast<GhostBehaviour>() ?
                        "GhostFocusTolerance" : "DemonFocusTolerance"
                };
            }
            target.Scan = scan;
        }
    }

    private void Scan(bool injuries)
    {
        scan++;
        if (settings.Flag(Key.BossProgress))
        {
            Collect<SurvivalAzazelBehaviour>(actor => actor.entity);
            players = Object.FindObjectsOfType<CharacterLoader>().Length;
        }
        bool minions = settings.Flag(Key.MinionProgress);
        if (injuries || minions) Collect<SurvivalDemonBehaviour>(actor => actor.entity);
        if (minions)
        {
            Collect<GhostBehaviour>(actor => actor.entity);
            Collect<SpiderBehaviour>(actor => actor.entity);
            Collect<BoarBehaviour>(actor => actor.entity);
            Collect<CorpseBehaviour>(actor => actor.entity);
            Collect<CrowBehaviour>(actor => actor.entity);
            Collect<MonkeyBehaviour>(actor => actor.entity);
        }
        foreach (var (id, target) in enemies)
            if (target.Scan != scan) enemies.Remove(id);
        traps.Clear();
        if (injuries)
            foreach (var trap in Object.FindObjectsOfType<ManorLumpController>()) traps.Add(trap);
        nextScan = Time.unscaledTime + .5f;
    }

    internal void Read(NolanBehaviour owner, ProgressProtocol remote, List<ProgressTarget> targets,
        Action<BoltEntity, ProgressValue, BoltEntity> hold)
    {
        bool injuries = settings.Flag(Key.SelfProgress) || settings.Flag(Key.TeammateProgress);
        if (!injuries && !settings.Flag(Key.MinionProgress) && !settings.Flag(Key.BossProgress)) return;
        if (Time.unscaledTime >= nextScan) Scan(injuries);
        var globals = GlobalVariables.Instance;
        float time = Time.time;
        float now = Time.unscaledTime;
        bool received = remote != null && (remote != lastRemote || lastSequence != remote.Sequence);
        lastRemote = remote;
        lastSequence = remote?.Sequence ?? 0;
        frame++;
        foreach (var (id, target) in enemies)
        {
            if (!target.Root || !target.Root.isActiveAndEnabled || !target.Entity || !target.Entity.IsAttached ||
                target.Entity.NetworkId.PackedValue != id || target.Entity.IsOwner) continue;
            if (EntityLife.Gone(target.Root))
            {
                target.EndFocus(now);
                continue;
            }
            if (injuries && target.Demon && globals)
                ObserveGrip(id, target.Demon.GetHeldPlayer(), Parameter(globals, "DemonKnockoutDelay"));
            if (!settings.Flag(target.Boss ? Key.BossProgress : Key.MinionProgress)) continue;
            if (target.Immune())
            {
                if (target.Boss)
                {
                    diagnostics.Track(target.Boss).Reason = "guest-immune-or-hidden";
                    if (remote?.Display(id, Time.unscaledTime) is { Kind: ProgressKind.StaggerImmune } redEyes)
                        target.Staggers = redEyes.Staggers;
                }
                target.EndFocus(now);
                continue;
            }
            // Always sample native hits. A packet describing a different target
            // carries no information about this one, even when the list is empty.
            var value = target.Estimate(owner, globals, time, players);
            var confirmed = remote != null && remote.SampledAt > target.EndedAt ? remote.Confirmed(id) : default;
            if (confirmed.Kind is ProgressKind.CalmDisabled or ProgressKind.StaggerImmune ||
                confirmed.Kind == (target.Boss ? ProgressKind.CalmStopped : ProgressKind.BurnStopped))
            {
                // Silence the entire old hit, not just the packet's first HUD
                // frame. A genuinely new hit can start after the reported stop.
                if (target.Stop(remote.SampledAt, confirmed.Stopped)) value = default;
            }
            else if (confirmed.Kind == (target.Boss ? ProgressKind.Calm : ProgressKind.Burn))
            {
                if (received)
                {
                    target.Staggers = confirmed.Staggers;
                    if (globals && target.LastHit == time)
                    {
                        float partial = target.Boss ? confirmed.Fraction * confirmed.Required - confirmed.Staggers :
                            confirmed.Fraction;
                        target.Elapsed = Math.Clamp(partial, 0, 1) * Parameter(globals, target.Duration);
                    }
                }
                value = remote.Display(id, now);
            }
            value = target.Handoff.Show(value, now);
            var trace = target.Boss ? diagnostics.Track(target.Boss) : null;
            if (trace != null)
            {
                trace.Reason = value.Fraction <= 0 ? "no-estimate" : value.Estimated ? "estimated" : "host-snapshot";
                trace.Value = value;
                trace.Count = value.Fraction > 0 ? value.Staggers : target.Staggers;
            }
            if (value.Fraction > 0) targets.Add(new(target.Root.transform, target.Root.transform, target.Shape, value, trace));
        }
        if (injuries)
            foreach (var trap in traps)
                if (trap && trap.isActiveAndEnabled && trap.entity && trap.entity.IsAttached && trap.state.On)
                    ObserveGrip(trap.entity.NetworkId.PackedValue, trap.state.HoldingPlayer, trap.TIME_TO_KNOCKOUT);
        foreach (var (id, grip) in grips)
            if (grip.Frame != frame)
            {
                released[id] = now;
                grips.Remove(id);
            }
        foreach (var (id, at) in released)
            if (now - at >= RoomClock.MaxAge) released.Remove(id);
        if (remote != null && injuries)
            foreach (var entry in remote.Current)
            {
                if (entry.Value.Kind != ProgressKind.Restraint ||
                    released.TryGetValue(entry.Source, out var at) && remote.SampledAt <= at) continue;
                var victim = BoltNetwork.FindEntity(new NetworkId(entry.Entity));
                if (!victim || !victim.IsAttached ||
                    grips.ContainsKey(entry.Source)) continue;
                hold(victim, remote.Display(entry.Entity, now), null);
            }

        void ObserveGrip(ulong source, BoltEntity victim, float duration)
        {
            if (source == 0 || !victim || !victim.IsAttached) return;
            if (!grips.TryGetValue(source, out var previous) || previous.Player != victim)
                grips[source] = previous = new(victim, time);
            previous.Frame = frame;
            ProgressValue value = default;
            if (remote != null)
                foreach (var entry in remote.Current)
                    if (entry.Value.Kind == ProgressKind.Restraint && entry.Source == source &&
                        entry.Entity == victim.NetworkId.PackedValue &&
                        (!released.TryGetValue(source, out float at) || remote.SampledAt > at))
                    {
                        if (received) previous.Start = time - duration * entry.Value.Fraction;
                        value = remote.Display(entry.Entity, now);
                        break;
                    }
            if (value.Kind != ProgressKind.Restraint)
            {
                float amount = Math.Min(.99f, Progress.Elapsed(time - previous.Start, duration));
                value = new(ProgressKind.Restraint, amount, Estimated: true);
            }
            if (value.Fraction > 0) hold(victim, previous.Handoff.Show(value, now), null);
        }
    }
}

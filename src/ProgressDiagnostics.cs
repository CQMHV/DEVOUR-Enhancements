// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;

namespace Devour.Enhancements;

// Observe each controller independently, including when the AI has no active focus task.
internal sealed class ProgressDiagnostics
{
    private readonly Dictionary<int, BossTrace> controllers = new();
    private float nextMissing;
    private bool uv;
    private string role;

    internal void Begin(NolanBehaviour owner, string mode, bool enabled)
    {
        role = mode;
        uv = owner && owner.isActiveAndEnabled && owner.IsFrying();
        foreach (var (id, trace) in controllers)
        {
            if (!trace.Boss) controllers.Remove(id);
            else trace.Reason = !enabled ? "option-off" : mode == "guest" ? "no-guest-target" : "no-active-focus-task";
        }
    }

    internal BossTrace Track(SurvivalAzazelBehaviour boss)
    {
        int id = boss.GetInstanceID();
        if (!controllers.TryGetValue(id, out var trace) || trace.Boss != boss)
            controllers[id] = trace = new BossTrace(boss, id);
        return trace;
    }

    internal void End()
    {
        if (uv && controllers.Count == 0 && Time.unscaledTime >= nextMissing)
        {
            Plugin.LogInfo($"[Calm] role={role} uv=true source=no-boss-controller");
            nextMissing = Time.unscaledTime + 5;
        }
        foreach (var trace in controllers.Values)
            trace.Report(role, uv);
    }
}

internal sealed class BossTrace(SurvivalAzazelBehaviour boss, int id)
{
    internal SurvivalAzazelBehaviour Boss => boss;
    internal string Reason;
    internal PlayersFocusingMeWait Focus;
    internal int? Stage, Count, Threshold;
    internal ProgressValue Value;
    private string lastReason, lastRole, lastHud;
    private bool lastUV;
    private float nextSample, nextChange, nextHud;
    private string Label => $"[Calm] {boss.gameObject.name}#{id}";

    internal void Report(string role, bool uv)
    {
        float now = Time.unscaledTime;
        bool changed = Reason != lastReason || role != lastRole || uv != lastUV;
        if (now >= nextChange && (changed || (now >= nextSample && (uv || Value.Fraction > 0 || Focus?.numPlayersFocusingMe?.Value > 0))))
        {
            string timer = Focus == null ? "" :
                $" focusing={Focus.numPlayersFocusingMe?.Value} players={Focus.players?.Value?.Count} remaining={Focus.waitDuration:0.000}s base={Focus.waitTime?.Value:0.000}s";
            Plugin.LogInfo($"{Label} role={role} uv={uv} source={Reason}{timer} stage={Stage} staggers={Count} threshold={Threshold} required={Value.Required} progress={Value.Percent}%");
            if (Value.Fraction <= 0) lastHud = null;
            lastReason = Reason;
            lastRole = role;
            lastUV = uv;
            nextSample = now + .5f;
            nextChange = now + .1f;
        }
        Focus = null;
        Stage = Count = Threshold = null;
        Value = default;
    }

    internal void Hud(string status)
    {
        if (lastHud == status || Time.unscaledTime < nextHud || !boss) return;
        Plugin.LogInfo($"{Label} hud={status}");
        lastHud = status;
        nextHud = Time.unscaledTime + .15f;
    }
}

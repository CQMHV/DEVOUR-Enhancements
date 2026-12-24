// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal enum HighlightMode { GameDefault, VisibleOnly, ThroughWalls }
internal enum RouteMode { Off, VisibleOnly, ThroughWalls }

internal enum CalmHintMode { Off, UV, Aim }

internal enum Key
{
    Brightness, Range, Angle, UV,
    StandingWalk, StandingSprint, Crouch, CrouchSprint, VentSpeed, VentSprint, CrawlSpeed, CrawlSprint, Air, Jump,
    AllowFlight, AllowNoClip, FlySpeed, FlySprint, FlyVertical, FlyLook,
    Grain, Aberration, Depth, Distortion, Vignette, Bloom, RadialBlur, ShadowLift, HighlightCompression, LocalAdaptation, DetailProtection,
    Items, Keys, Collectables, Offerings, Teammates, Bosses, Minions, HighlightDistance,
    BossOutlineWidth, MinionOutlineWidth, TeammateOutlineWidth,
    SelfProgress, TeammateProgress, BossProgress, MinionProgress, ObstacleProgress, CalmHint, Drain, Recharge, NonInstantImmunity, InstantImmunity, SlowImmunity, Stack, Slots, DropOnSwitch, KeepInventory, Rescue, AllUnlockedPerks,
    Compass, CompassDistance, CompassBosses, CompassMinions, CompassTeammates,
    CompassOfferings, CompassKeys, CompassItems, CompassCollectables,
    Radar, RadarDistance, RadarBosses, RadarMinions, RadarTeammates, RadarOfferings, RadarKeys, RadarItems, RadarCollectables,
    RadarPursuitRoute, RadarWanderRoute, RadarSearchPoint,
    SceneMode, SceneDistance, ScenePursuitRoute, SceneWanderRoute, SceneSearchPoint, SceneArrows, ScenePulse
}

internal record Option(Key Key, float Min = 0, float Max = 1, float Step = 1)
{
    private const int LastMode = (int)HighlightMode.ThroughWalls;
    public bool Progress => Key is >= Key.SelfProgress and <= Key.ObstacleProgress;
    public bool Travel => Key is >= Key.AllowFlight and <= Key.FlyLook;
    public bool Toggle => Key is Key.AllowFlight or Key.AllowNoClip or Key.FlyLook or Key.NonInstantImmunity or Key.InstantImmunity or Key.SlowImmunity or Key.DropOnSwitch or Key.KeepInventory or Key.Rescue or Key.AllUnlockedPerks or Key.Compass or Key.Radar ||
        Progress || Pursuit || Key is >= Key.Grain and <= Key.RadialBlur or >= Key.ScenePursuitRoute and <= Key.ScenePulse;
    public bool Pursuit => Key is >= Key.RadarPursuitRoute and <= Key.RadarSearchPoint;
    public bool Indicator => Key >= Key.Compass;
    public bool CompassMode => Key is >= Key.CompassBosses and <= Key.CompassCollectables;
    public bool RadarMode => Key is >= Key.RadarBosses and <= Key.RadarCollectables;
    public bool HudMode => CompassMode || RadarMode;
    public bool Distance => Key is Key.HighlightDistance or Key.CompassDistance or Key.RadarDistance or Key.SceneDistance;
    public bool Cappable => Highlight || HudMode || Distance || Key is Key.FlySpeed or Key.FlySprint or Key.FlyVertical or Key.SceneMode or Key.Slots;
    public string Label => Key switch
    {
        Key.RadarPursuitRoute or Key.ScenePursuitRoute => "option.PursuitRoute",
        Key.RadarWanderRoute or Key.SceneWanderRoute => "option.WanderRoute",
        Key.RadarSearchPoint or Key.SceneSearchPoint => "option.SearchPoint",
        _ => "option." + (HudMode ? Settings.Categories[Key - (CompassMode ? Key.CompassBosses : Key.RadarBosses)] : Key)
    };
    public string ViewPage => Page == 8 ? "page.routes" : Page == 7 ? "page.radar" : "page.compass";
    public bool Highlight => Key is >= Key.Items and <= Key.Minions;
    public bool HasRule => !OutlineWidth;
    public bool OutlineWidth => Key is Key.BossOutlineWidth or Key.MinionOutlineWidth or Key.TeammateOutlineWidth;
    public int Page => Key >= Key.SceneMode ? 8 : Key >= Key.Radar ? 7 : Indicator ? 6 : Key is Key.Drain or Key.Recharge ? 0 : Key >= Key.NonInstantImmunity ? 5 :
        Progress || Key == Key.CalmHint ? 4 : Key >= Key.Items ? 3 : Key >= Key.Grain ? 2 : Key >= Key.StandingWalk ? 1 : 0;
    public float Default => Key switch
    {
        >= Key.ShadowLift and <= Key.DetailProtection or Key.Slots => 0,
        Key.StandingSprint or Key.FlySprint => Rules.NativeSprintFactor,
        Key.CalmHint => (int)CalmHintMode.Aim,
        Key.SceneMode => (int)RouteMode.Off,
        >= Key.ScenePursuitRoute and <= Key.ScenePulse => 1,
        _ when Pursuit => 1,
        _ when Distance => 20,
        Key.Compass => 1,
        >= Key.CompassBosses and <= Key.CompassTeammates => (int)IndicatorMode.Unobstructed,
        >= Key.RadarBosses and <= Key.RadarItems => (int)IndicatorMode.Unobstructed,
        _ when HudMode => (int)IndicatorMode.Off,
        Key.Collectables => (int)HighlightMode.GameDefault,
        Key.BossOutlineWidth => 6,
        Key.MinionOutlineWidth => 5,
        Key.TeammateOutlineWidth => 3,
        _ when Highlight => (int)HighlightMode.VisibleOnly,
        _ when Progress => 1,
        _ => Toggle ? 0 : 1
    };
    public float DisabledValue => Highlight || Progress || Key == Key.CalmHint || Indicator && !Distance ? 0 : Default;
    public float Normalize(float value) => !float.IsFinite(value) ? Default :
        Math.Clamp(MathF.Round(Math.Clamp(value, Min, Max) / Step) * Step, Min, Max);

    public static readonly Option[] All =
    [
        new(Key.Brightness, .1f, 5, .1f),
        new(Key.Range, .1f, 10, .1f),
        new(Key.Angle, .1f, 6, .1f),
        new(Key.UV, .1f, 5, .1f),
        new(Key.StandingWalk, .1f, 5, .1f),
        new(Key.StandingSprint, 1, 10, .1f),
        new(Key.Crouch, .1f, 5, .1f),
        new(Key.CrouchSprint, 1, 10, .1f),
        new(Key.VentSpeed, .1f, 5, .1f),
        new(Key.VentSprint, 1, 10, .1f),
        new(Key.CrawlSpeed, .1f, 5, .1f),
        new(Key.CrawlSprint, 1, 10, .1f),
        new(Key.Air, .1f, 5, .1f),
        new(Key.Jump, .1f, 10, .1f),
        new(Key.AllowFlight), new(Key.AllowNoClip),
        new(Key.FlySpeed, .1f, 10, .1f), new(Key.FlySprint, 1, 10, .1f),
        new(Key.FlyVertical, .1f, 10, .1f), new(Key.FlyLook),
        new(Key.Grain),
        new(Key.Aberration),
        new(Key.Depth),
        new(Key.Distortion),
        new(Key.Vignette),
        new(Key.Bloom),
        new(Key.RadialBlur),
        new(Key.ShadowLift, Max: 200),
        new(Key.HighlightCompression, Max: 200),
        new(Key.LocalAdaptation, Max: 200),
        new(Key.DetailProtection, Max: 200),
        new(Key.Items, Max: LastMode),
        new(Key.Keys, Max: LastMode),
        new(Key.Collectables, Max: LastMode),
        new(Key.Offerings, Max: LastMode),
        new(Key.Teammates, Max: LastMode),
        new(Key.Bosses, Max: LastMode),
        new(Key.Minions, Max: LastMode),
        new(Key.HighlightDistance, 5, 100, 5),
        new(Key.BossOutlineWidth, 1, 10),
        new(Key.MinionOutlineWidth, 1, 10),
        new(Key.TeammateOutlineWidth, 1, 10),
        new(Key.SelfProgress),
        new(Key.TeammateProgress),
        new(Key.BossProgress),
        new(Key.MinionProgress),
        new(Key.ObstacleProgress),
        new(Key.CalmHint, Max: (int)CalmHintMode.Aim),
        new(Key.Drain, 0, 2, .05f),
        new(Key.Recharge, .1f, 3, .1f),
        new(Key.NonInstantImmunity),
        new(Key.InstantImmunity),
        new(Key.SlowImmunity),
        new(Key.Stack, 1, Supplies.Unlimited),
        new(Key.Slots, 0, Supplies.MaxSlots),
        new(Key.DropOnSwitch),
        new(Key.KeepInventory),
        new(Key.Rescue),
        new(Key.AllUnlockedPerks),
        new(Key.Compass),
        new(Key.CompassDistance, 5, 100, 5),
        new(Key.CompassBosses, Max: 3),
        new(Key.CompassMinions, Max: 3),
        new(Key.CompassTeammates, Max: 3),
        new(Key.CompassOfferings, Max: 3),
        new(Key.CompassKeys, Max: 3),
        new(Key.CompassItems, Max: 3),
        new(Key.CompassCollectables, Max: 3),
        new(Key.Radar),
        new(Key.RadarDistance, 5, 100, 5),
        new(Key.RadarBosses, Max: 3),
        new(Key.RadarMinions, Max: 3),
        new(Key.RadarTeammates, Max: 3),
        new(Key.RadarOfferings, Max: 3),
        new(Key.RadarKeys, Max: 3),
        new(Key.RadarItems, Max: 3),
        new(Key.RadarCollectables, Max: 3),
        new(Key.RadarPursuitRoute),
        new(Key.RadarWanderRoute),
        new(Key.RadarSearchPoint),
        new(Key.SceneMode, Max: (int)RouteMode.ThroughWalls),
        new(Key.SceneDistance, 5, 100, 5),
        new(Key.ScenePursuitRoute),
        new(Key.SceneWanderRoute),
        new(Key.SceneSearchPoint),
        new(Key.SceneArrows),
        new(Key.ScenePulse)
    ];
}

internal static class Rules
{
    public const float NativeSprintFactor = 2f;
    public static bool Local(bool hasControl, bool owner, bool controlled) => hasControl || (owner && !controlled);
    public static float Cone(float angle, float multiple) => multiple == 1 ? angle : Math.Clamp(angle * multiple, 1, 179);
}

// Observe game-side changes (perks, stance, etc.) before scaling the current base value.
internal struct Override<T> where T : struct
{
    private T baseline, written;
    private bool applied;

    public T Base(T current) => applied && EqualityComparer<T>.Default.Equals(current, written) ? baseline : current;

    public T Set(T current, T desired)
    {
        baseline = Base(current);
        written = desired;
        applied = !EqualityComparer<T>.Default.Equals(desired, baseline);
        return desired;
    }

    public T Release(T current)
    {
        var result = Base(current);
        applied = false;
        return result;
    }
}

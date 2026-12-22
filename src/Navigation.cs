// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.Enhancements;

internal enum IndicatorMode { Off, InView, Unobstructed, ThroughWalls }
internal enum Sight { Unknown, Clear, Blocked }
internal enum Danger { None, Near, Immediate }

// Two bits per category in the ordering used for the host's maximum permission.
internal readonly record struct IndicatorModes(int Bits)
{
    internal IndicatorMode For(Key key) => (IndicatorMode)((Bits >> (2 * (key - Key.Items))) & 3);
    internal IndicatorModes Set(Key key, IndicatorMode mode)
    {
        int shift = 2 * (key - Key.Items);
        return new((Bits & ~(3 << shift)) | ((int)mode << shift));
    }

    internal EntityMask Mask
    {
        get
        {
            var result = new EntityMask();
            foreach (var key in Settings.Categories)
                if (For(key) != IndicatorMode.Off) result = result.With(key);
            return result;
        }
    }
}

internal readonly record struct ViewLimits(IndicatorModes Modes, float Range, float Height, float WarningRange = 10, float BloodRange = 5)
{
    internal bool Enabled => Range > 0;
    internal IndicatorMode Mode(Key key) => Enabled ? Modes.For(key) : IndicatorMode.Off;
}

internal readonly record struct Bearing(float Yaw, float Angle, float Distance, float Radius, float Rise)
{
    internal static float Heading(float x, float z) => MathF.Atan2(x, z) * (180 / MathF.PI);
    internal static float Wrap(float angle) => angle - 360 * MathF.Floor((angle + 180) / 360);
    internal static Bearing From(Vector3 origin, Vector3 point, float yaw)
    {
        var offset = point - origin;
        float radius = MathF.Sqrt(offset.x * offset.x + offset.z * offset.z);
        float heading = radius < .001f ? yaw : Heading(offset.x, offset.z);
        return new(heading, Wrap(heading - yaw), MathF.Sqrt(offset.sqrMagnitude), radius, offset.y);
    }

    internal int Arrow(float threshold) => Math.Abs(Rise) + .00001f < threshold ? 0 : Math.Sign(Rise);
    internal Danger Threat(ViewLimits view) => Distance <= view.BloodRange ? Danger.Immediate : Distance <= view.WarningRange ? Danger.Near : Danger.None;

    // Linear interpolation through the distance landmarks, clamped at either end.
    internal (float Scale, float Alpha) Weight()
    {
        float d = Distance;
        if (d <= 5) return (1.3f, 1f);
        if (d < 10) return (1.3f - .04f * (d - 5), 1);
        if (d < 20) return (1.1f - .02f * (d - 10), 1 - .015f * (d - 10));
        if (d < 40) return (.9f - .0075f * (d - 20), .85f - .01f * (d - 20));
        if (d < 60) return (.75f - .005f * (d - 40), .65f - .0075f * (d - 40));
        return (.65f, .5f);
    }
}

internal struct OcclusionGate
{
    private bool shown, timing;
    private float since;
    private IndicatorMode last;

    internal bool Show(IndicatorMode mode, bool eligible, Sight sight, float now)
    {
        if (mode == IndicatorMode.Off || !eligible)
        {
            this = default;
            return false;
        }
        if (last == IndicatorMode.ThroughWalls && mode != last) this = default;
        last = mode;
        if (mode == IndicatorMode.ThroughWalls || sight != Sight.Blocked)
        {
            timing = false;
            return shown = true;
        }
        if (!shown) return false;
        if (!timing || now < since) { timing = true; since = now; }
        if (now >= since + .3f) shown = false;
        return shown;
    }
}

internal readonly record struct Marker(int Id, Key Kind, bool Down, Bearing Bearing, int Arrow, Danger Warning)
{
    internal ulong ActorId { get; init; }
    internal BossPlan Route { get; init; }
    internal bool ChasingMe { get; init; }
    internal bool Watching { get; init; }
    internal bool Targeted { get; init; }
    internal string ChasedName { get; init; }
    // A boss label of 5 m or 10 m must never appear before the player
    // actually enters that warning band. Do not quantize the trigger itself.
    internal int DisplayMetres => (int)(Kind == Key.Bosses
        ? MathF.Ceiling(Bearing.Distance) : MathF.Round(Bearing.Distance));

    internal int Priority => Kind switch
    {
        Key.Bosses => 0,
        Key.Minions => 1,
        Key.Teammates => Down ? 2 : 3,
        Key.Offerings => 4,
        Key.Keys => 5,
        Key.Items => 6,
        _ => 7
    };

    internal static int Compare(Marker left, Marker right)
    {
        int result = left.Priority.CompareTo(right.Priority);
        if (result == 0) result = left.Bearing.Distance.CompareTo(right.Bearing.Distance);
        return result != 0 ? result : left.Id.CompareTo(right.Id);
    }
}

// A stricter permission, a range exit, or an off-screen InView target bypasses
// the wall timer. A high target's warning has its own timer in through-wall mode.
internal struct IndicatorState
{
    private OcclusionGate compass, radar, warning, radarWarning, centerWarning;
    internal bool Compass, Radar;
    internal Danger Warning, MapWarning, CenterWarning;

    internal static bool NeedsSight(IndicatorMode mode, bool eligible) =>
        eligible && mode is IndicatorMode.InView or IndicatorMode.Unobstructed;

    internal void Decide(Key kind, Bearing bearing, ViewLimits top, ViewLimits map,
        bool onScreen, bool rear, Sight sight, float now, bool center = false)
    {
        var c = top.Mode(kind);
        var r = map.Mode(kind);
        Compass = compass.Show(c, bearing.Distance <= top.Range && (rear || Math.Abs(bearing.Angle) <= 90) &&
            (c != IndicatorMode.InView || onScreen), sight, now);
        Radar = radar.Show(r, bearing.Radius <= map.Range && (r != IndicatorMode.InView || onScreen), sight, now);

        Warning = Alert(ref warning, Compass, top);
        MapWarning = Alert(ref radarWarning, Radar, map);
        CenterWarning = Alert(ref centerWarning, center, top);

        Danger Alert(ref OcclusionGate gate, bool shown, ViewLimits view)
        {
            var danger = bearing.Threat(view);
            bool enabled = shown && kind == Key.Bosses && danger != Danger.None;
            return gate.Show(IndicatorMode.Unobstructed, enabled, bearing.Arrow(view.Height) != 0 ? sight : Sight.Clear, now)
                ? danger : Danger.None;
        }
    }
}

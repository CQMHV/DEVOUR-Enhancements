// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.Enhancements;

internal readonly struct RadarProjection
{
    private readonly float x, z, cos, sin;
    internal RadarProjection(Vector3 origin, float bearing, float scale)
    {
        x = origin.x;
        z = origin.z;
        float angle = bearing * (MathF.PI / 180);
        cos = MathF.Cos(angle) * scale;
        sin = MathF.Sin(angle) * scale;
    }

    internal Vector2 Project(Vector3 point)
    {
        float dx = point.x - x, dz = point.z - z;
        return new(dx * cos - dz * sin, dx * sin + dz * cos);
    }

    // Clip every segment independently. When a path leaves and re-enters the
    // disc we must not draw a shortcut between the two intersections.
    internal static bool Clip(Vector2 a, Vector2 b, float radius, out Vector2 start, out Vector2 end)
    {
        start = end = default;
        double dx = (double)b.x - a.x, dy = (double)b.y - a.y;
        double length2 = dx * dx + dy * dy;
        if (length2 < .01) return false;
        double center = -(a.x * dx + a.y * dy) / length2;
        double cross = a.x * dy - a.y * dx;
        double discriminant = radius * radius * length2 - cross * cross;
        if (discriminant <= 0) return false;
        double half = Math.Sqrt(discriminant) / length2;
        double from = Math.Max(0, center - half), to = Math.Min(1, center + half);
        if (to <= from) return false;
        start = new((float)(a.x + from * dx), (float)(a.y + from * dy));
        end = new((float)(a.x + to * dx), (float)(a.y + to * dy));
        return true;
    }
}

internal sealed partial class NavigationHud
{
    private void DrawRoutes(float radius, float range, float detection, bool north, float alpha, float now, float unit)
    {
        float limit = radius * Math.Min(1, detection / range);
        var projection = new RadarProjection(player.Owner.transform.position, north ? 0 : tracker.Yaw, radius / range);
        foreach (var item in layout.Markers)
        {
            if (item.Marker.Kind != Key.Bosses) break;
            if (item.Marker.Route is not { Count: > 0 } plan) continue;
            var tint = settings.Tint(Key.Bosses);
            if (plan.Kind == Intent.Search)
            {
                if (!settings.Flag(Key.RadarSearchPoint)) continue;
                var goal = projection.Project(plan.Points[0]);
                if (goal.x * goal.x + goal.y * goal.y <= limit * limit)
                {
                    float length = MathF.Sqrt(goal.x * goal.x + goal.y * goal.y);
                    float factor = Math.Min(1, (radius - NavigationLayout.RimPadding(radius, unit) - 6.5f) / Math.Max(1, length));
                    radar.Image(Glyph.SearchGoal, goal.x * factor, goal.y * factor, 13, 13,
                        new Color(tint.r, tint.g, tint.b, alpha), background: true);
                }
                continue;
            }

            bool wander = plan.Kind == Intent.Wander;
            if (!settings.Flag(wander ? Key.RadarWanderRoute : Key.RadarPursuitRoute)) continue;
            var color = new Color(tint.r, tint.g, tint.b, (wander ? .55f : 1) * alpha);
            float pulse = item.Marker.ChasingMe ? .5f + .5f * MathF.Sin(now * 7) : 0;
            var bearing = item.Marker.Bearing;
            var (startX, startY) = NavigationLayout.Polar(north ? bearing.Yaw : bearing.Angle, radius * bearing.Radius / range);
            var point = new Vector2(startX, startY);
            float phase = 0;
            int budget = 80;
            for (int i = 0; i < plan.Count && budget > 0; i++)
            {
                var next = projection.Project(plan.Points[i]);
                if (RadarProjection.Clip(point, next, limit - 1.5f, out var a, out var b))
                {
                    float dx = b.x - a.x, dy = b.y - a.y;
                    float length = MathF.Sqrt(dx * dx + dy * dy);
                    if (length >= .1f)
                    {
                        float angle = MathF.Atan2(dy, dx) * (180 / MathF.PI);
                        if (wander)
                        {
                            for (float pos = -phase; pos < length && budget > 0; pos += 10)
                            {
                                float first = Math.Max(0, pos), last = Math.Min(length, pos + 6);
                                if (last - first < .5f) continue;
                                float t = (first + last) * .5f / length;
                                radar.Image(Glyph.RouteStroke, a.x + dx * t, a.y + dy * t,
                                    last - first, 2.7f, color, angle, background: true);
                                budget--;
                            }
                            phase = (phase + length) % 10;
                        }
                        else
                        {
                            float x = (a.x + b.x) * .5f, y = (a.y + b.y) * .5f;
                            if (item.Marker.ChasingMe)
                                radar.Image(Glyph.RouteStroke, x, y, length, 5 + 5 * pulse,
                                    new Color(1, .02f, .04f, alpha * (.15f + .58f * pulse)), angle, background: true);
                            radar.Image(Glyph.RouteStroke, x, y, length + .45f, 3.5f, color, angle, background: true);
                        }
                    }
                }
                point = next;
            }
        }
    }
}

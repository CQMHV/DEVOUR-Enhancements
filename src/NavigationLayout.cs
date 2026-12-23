// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal readonly record struct PlacedMarker(Marker Marker, float X, float Y, int Edge, int Count = 1)
{
    internal float IconSize { get; init; }
    internal bool Covered { get; init; }

    internal bool Near(Marker other)
    {
        if (Marker.Kind != other.Kind || Marker.Kind is Key.Bosses or Key.Minions or Key.Teammates ||
            Marker.Arrow != other.Arrow || Math.Abs(Marker.Bearing.Rise - other.Bearing.Rise) > .8f) return false;
        var a = Marker.Bearing;
        var b = other.Bearing;
        float angle = Math.Abs(Bearing.Wrap(a.Yaw - b.Yaw));
        if (angle > 5 || Math.Abs(a.Radius - b.Radius) > 1.75f) return false;
        return a.Radius * a.Radius + b.Radius * b.Radius -
            2 * a.Radius * b.Radius * MathF.Cos(angle * (MathF.PI / 180)) <= 1.75f * 1.75f;
    }
}

internal sealed class NavigationLayout
{
    internal readonly List<PlacedMarker> Markers = new();

    internal static (float X, float Y) Polar(float angle, float radius)
    {
        float radians = angle * (MathF.PI / 180);
        return (MathF.Sin(radians) * radius, MathF.Cos(radians) * radius);
    }

    internal void Radar(List<Marker> sorted, float radius, float range, bool north)
    {
        Markers.Clear();
        foreach (var marker in sorted)
        {
            var b = marker.Bearing;
            if (b.Radius > range) continue;
            var (x, y) = Polar(north ? b.Yaw : b.Angle, radius * b.Radius / range);
            bool placed = false;
            for (int i = 0; i < Markers.Count; i++)
            {
                var earlier = Markers[i];
                float dx = x - earlier.X, dy = y - earlier.Y;
                if (dx * dx + dy * dy >= 14 * 14) continue;
                if (earlier.Near(marker))
                {
                    Markers[i] = earlier with { Count = earlier.Count + 1 };
                    placed = true;
                    break;
                }
                if (dx * dx + dy * dy < 9 * 9 && earlier.Marker.Arrow == marker.Arrow)
                {
                    placed = true;
                    break;
                }
            }
            if (!placed) Markers.Add(new(marker, x, y, 0));
        }
    }

    internal void Compass(List<Marker> sorted, float width, float range, bool scale)
    {
        Markers.Clear();
        foreach (var marker in sorted)
        {
            float angle = marker.Bearing.Angle;
            int edge = Math.Abs(angle) <= 90 ? 0 : Math.Sign(angle);
            float x = Math.Clamp(angle / 180f, -.5f, .5f) * width;
            float size = NavigationArt.MarkerSize(marker, 19, range, scale);
            // Earlier entries draw on top. All compass icons share the same vertical center.
            bool covered = false;
            foreach (var above in Markers)
            {
                if (Math.Abs(above.X - x) >= (above.IconSize + size) * .5f) continue;
                covered = true;
                break;
            }
            Markers.Add(new(marker, x, 0, edge) { IconSize = size, Covered = covered });
        }
    }
}

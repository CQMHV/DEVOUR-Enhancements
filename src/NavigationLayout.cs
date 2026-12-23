// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal readonly record struct PlacedMarker(Marker Marker, float X, float Y, int Edge)
{
    internal float IconSize { get; init; }
    internal bool OnRim { get; init; }
    internal bool Covered { get; init; }
}

internal sealed class NavigationLayout
{
    internal const float OutsideScale = .6f;

    // The dry-brush rim has a second, off-centre stroke. Reserve both strokes,
    // texture filtering, the one-pixel outline and pixel snapping.
    internal static float RimPadding(float radius, float unit) =>
        radius * .061f / NavigationBrush.Radius + 2 + 2 / unit;

    internal static (float X, float Y) RadarPosition(float angle, float radius, float range,
        float distance, float unit, float size, int arrow, bool dots, bool ping = false,
        bool targeted = false, bool watching = false, Danger warning = Danger.None)
    {
        bool outside = distance > range;
        float scale = outside ? OutsideScale : 1;
        float padding = RimPadding(radius, unit);
        float limit = outside ? radius + padding : radius - padding;
        float offset = outside ? limit : radius * distance / range;
        var (dx, dy) = Polar(angle, 1);

        // A separating tangent keeps every corner outside. Inside, solve for
        // the furthest position at which the whole rectangle fits in the disc.
        void Fit(float x, float y, float halfWidth, float halfHeight)
        {
            float reach = Math.Abs(dx) * halfWidth + Math.Abs(dy) * halfHeight;
            float along = dx * x + dy * y;
            if (outside)
            {
                offset = Math.Max(offset, limit - along + reach);
                return;
            }
            float across = Math.Abs(dx * y - dy * x) + Math.Abs(dy) * halfWidth + Math.Abs(dx) * halfHeight;
            offset = Math.Min(offset, MathF.Sqrt(Math.Max(0, limit * limit - across * across)) - along - reach);
        }

        if (dots)
        {
            float half = NavigationLayer.EvenPixels(size * unit) / (2 * unit);
            offset = outside ? limit + half : Math.Min(offset, limit - half);
            size = 2 * half;
        }
        else if (ping) Fit(0, 7 * scale, 6.5f * scale, 8 * scale);
        else Fit(0, 0, size / 2, size / 2);
        if (arrow != 0)
            Fit(0, arrow * (size / 2 + 4.5f * scale), NavigationLayer.EvenPixels(11 * scale * unit) / (2 * unit), 5 * scale);
        if (!dots)
        {
            if (targeted) Fit((dx > 0 ? -1 : 1) * (outside ? -20 : 20), 0, 6.8f, 6.8f);
            float badge = size / 2 + 9;
            if (watching) Fit(badge, 8, 7.5f, 7.5f);
            if (warning != Danger.None) Fit(badge, -8, 7.5f, 7.5f);
            if (warning == Danger.Immediate) Fit(badge, -19, 7.5f, 11);
        }
        return (dx * Math.Max(0, offset), dy * Math.Max(0, offset));
    }

    internal readonly List<PlacedMarker> Markers = new();

    internal static (float X, float Y) Polar(float angle, float radius)
    {
        float radians = angle * (MathF.PI / 180);
        return (MathF.Sin(radians) * radius, MathF.Cos(radians) * radius);
    }

    internal void Radar(List<Marker> sorted, float radius, float range, float detection, bool north, bool dots, float unit)
    {
        Markers.Clear();

        foreach (var marker in sorted)
        {
            var b = marker.Bearing;
            if (b.Radius > detection) continue;
            bool rim = b.Radius > range;
            float size = (dots ? 7.5f : 15f) * (rim ? OutsideScale : 1);
            var (x, y) = RadarPosition(north ? b.Yaw : b.Angle, radius, range, b.Radius, unit,
                size, marker.Arrow, dots, targeted: marker.Targeted, watching: marker.Watching || marker.ChasingMe,
                warning: marker.Warning);
            bool covered = false;
            foreach (var earlier in Markers)
            {
                float dx = x - earlier.X, dy = y - earlier.Y;
                float overlap = (size + earlier.IconSize) * .5f;
                if (dx * dx + dy * dy >= overlap * overlap) continue;
                covered = true;
                break;
            }
            Markers.Add(new(marker, x, y, 0) { IconSize = size, OnRim = rim, Covered = covered });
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

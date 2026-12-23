// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Corner = Devour.Enhancements.Settings.Corner;
using Detail = Devour.Enhancements.Settings.Detail;

namespace Devour.Enhancements;

internal sealed partial class NavigationHud
{
    private void DrawRadar(Font face, float width, float height, float unit, float now, float detection, bool top)
    {
        float range = settings.MapRadius;
        var style = settings.RadarStyle;
        bool dots = settings.RadarDots;
        float alpha = settings.Opacity;
        // Project everything in a 200-unit disc. Only captions keep the HUD font scale.
        const float diameter = 200, radius = diameter / 2;
        float hudUnit = unit;
        unit *= settings.RadarScalePercent / 100;
        float textRatio = hudUnit / unit;
        bool left = settings.Position is Corner.TopLeft or Corner.BottomLeft;
        bool upper = settings.Position is Corner.TopLeft or Corner.TopRight;
        float outside = detection > range ? NavigationLayout.RimPadding(radius, unit) + (dots ? 9 : 17) : 0;
        float headingRadius = radius + outside + 17 * textRatio;
        float diagonal = (headingRadius + 2 * textRatio) * .70710678f;
        float inset = Math.Max(headingRadius + 15 * textRatio, diagonal + 31 * textRatio) * unit;
        float drop = top && upper && 2 * inset > width * .215f ? 126 * hudUnit : 0;
        if (left && upper) drop = Math.Max(drop, SupplyBar.Bottom);
        float x = (left ? -1 : 1) * (width / 2 - inset);
        float y = upper ? Math.Max(-height / 2 + inset, height / 2 - inset - drop) : -height / 2 + inset;
        radar.Begin(face, monitor.m_Text.fontStyle, x, y, unit, hudUnit);
        var white = new Color(Ivory.r, Ivory.g, Ivory.b, alpha);
        float canvas = diameter / NavigationBrush.Radius;
        radar.Image(Glyph.Shade, 0, 0, canvas, canvas, new Color(.025f, .02f, .018f, .76f * alpha), background: true);
        radar.Image(Glyph.Rim, 0, 0, canvas, canvas, white, background: true);
        if (style[Detail.Rings])
        {
            int step = range <= 25 ? 5 : range <= 50 ? 10 : 20;
            for (int distance = step; distance < range; distance += step)
            {
                float size = canvas * distance / range;
                // Compensate for the narrower stroke on the smaller rings.
                var grid = new Color(.94f, .90f, .79f, (.91f - .52f * distance / range) * alpha);
                radar.Image(Glyph.RangeArc, 0, 0, size, size, grid, 113 * (distance / step), background: true);
            }
        }
        bool north = settings.NorthUp;
        if (style[Detail.Directions])
        {
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90 - (north ? 0 : tracker.Yaw);
                var (cx, cy) = NavigationLayout.Polar(angle, headingRadius);
                radar.Label(directions[2 * i], cx, cy, 28, 14,
                    i == 0 ? new Color(Brass.r, Brass.g, Brass.b, alpha) : white);
            }
        }
        if (style[Detail.Distances])
        {
            // Keep the entire range caption outside the path of all four
            // rotating labels, even on the smallest radar in a lower corner.
            radar.Label(metres[(int)range], (left ? 1 : -1) * (diagonal + 40 * textRatio), -diagonal - 20 * textRatio, 52, 13, white);
        }
        layout.Radar(tracker.Radar, radius, range, detection, north, dots, unit);
        DrawRoutes(radius, range, detection, north, alpha, now, unit);
        radar.Image(Glyph.Player, 0, 0, 20, 20, white, north ? -tracker.Yaw : 0);
        // Paint priority markers last.
        for (int i = layout.Markers.Count - 1; i >= 0; i--)
        {
            var item = layout.Markers[i];
            var marker = item.Marker;
            var color = settings.Tint(marker.Kind);
            var tint = new Color(color.r, color.g, color.b,
                alpha * (item.OnRim ? .6f : 1) * (item.Covered ? CoveredOpacity : 1));
            float size = item.IconSize;
            float arrowScale = item.OnRim ? NavigationLayout.OutsideScale : 1;
            if (dots)
            {
                radar.Image(Glyph.Dot, item.X, item.Y, size, size, tint);
                HeightArrow(radar, marker, item.X, item.Y, radar.DotSize(size), tint, arrowScale, 11, 4.5f);
                continue;
            }
            float side = item.X > 0 ? -1 : 1;
            if (marker.Kind == Key.Bosses) side = -1;
            else if (item.OnRim || (item.Y is > -24 and < 46 && Math.Abs(item.X) < 56 && !marker.Targeted)) side = -side;
            Symbol(radar, marker, item.X, item.Y, size, tint, side, now, teammateScale: .8f);
            HeightArrow(radar, marker, item.X, item.Y, size, tint, arrowScale, 11, 4.5f);
        }
        if (settings.PingRadar)
            foreach (var ping in pings.Visible)
            {
                var b = Bearing.From(player.Owner.transform.position, ping.Point, tracker.Yaw);
                if (b.Radius > detection) continue;
                bool rim = b.Radius > range;
                float scale = rim ? NavigationLayout.OutsideScale : 1;
                var (px, py) = NavigationLayout.RadarPosition(north ? b.Yaw : b.Angle, radius, range,
                    b.Radius, unit, 8 * scale, 0, dots, ping: true);
                var tint = new Color(ping.Color.r, ping.Color.g, ping.Color.b, rim ? alpha * .6f : alpha);
                if (dots) radar.Image(Glyph.Dot, px, py, 8 * scale, 8 * scale, tint);
                else radar.Image(Glyph.Ping, px, py + 7 * scale, 13 * scale, 16 * scale, tint);
            }
        radar.End();
    }
}

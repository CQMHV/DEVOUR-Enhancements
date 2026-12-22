// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Corner = Devour.Enhancements.Settings.Corner;
using Detail = Devour.Enhancements.Settings.Detail;

namespace Devour.Enhancements;

internal sealed partial class NavigationHud
{
    private void DrawRadar(Font face, float width, float height, float unit, float now, float range, bool top)
    {
        var style = settings.RadarStyle;
        float alpha = settings.Opacity;
        float diameter = Math.Min(settings.Diameter, Math.Min(height, width) * .48f / unit);
        float radius = diameter / 2;
        bool left = settings.Position is Corner.TopLeft or Corner.BottomLeft;
        bool upper = settings.Position is Corner.TopLeft or Corner.TopRight;
        float inset = (radius + 32) * unit;
        float drop = top && upper && (diameter + 65) * unit > width * .215f ? 126 * unit : 0;
        if (left && upper) drop = Math.Max(drop, SupplyBar.Bottom);
        float x = (left ? -1 : 1) * (width / 2 - inset);
        float y = upper ? Math.Max(-height / 2 + inset, height / 2 - inset - drop) : -height / 2 + inset;
        radar.Begin(face, monitor.m_Text.fontStyle, x, y, unit);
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
        float headingRadius = radius + 17;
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
            float diagonal = (headingRadius + 2) * .70710678f;
            radar.Label(metres[(int)range], (left ? 1 : -1) * (diagonal + 40), -diagonal - 20, 52, 13, white);
        }
        layout.Radar(tracker.Radar, radius, range, north);
        DrawRoutes(radius, range, north, alpha, now);
        radar.Image(Glyph.Player, 0, 0, 20, 20, white, north ? -tracker.Yaw : 0);
        // Paint priority markers last.
        for (int i = layout.Markers.Count - 1; i >= 0; i--)
        {
            var item = layout.Markers[i];
            var marker = item.Marker;
            var color = MarkerColor(marker, style, now);
            var tint = new Color(color.r, color.g, color.b, color.a * alpha);
            float size = NavigationArt.MarkerSize(marker, 15, unit, style[Detail.Scale]);
            float side = item.X > 0 ? -1 : 1;
            // Keep the alert and its entire drip trail clear of the player arrow.
            if (item.Y is > -24 and < 46 && Math.Abs(item.X) < 56) side = -side;
            Symbol(radar, marker, item.X, item.Y, size, tint, side, .8f, now);
            if (marker.Arrow != 0)
                radar.Image(Glyph.Chevron, item.X, item.Y + (size * .5f + 7) * marker.Arrow, 11, 10, tint,
                    marker.Arrow > 0 ? 0 : 180);
            if (item.Count > 1)
                radar.Label(Numbers[Math.Min(item.Count, 359)], item.X + 22 * side, item.Y + 2, 20, 11, white);
        }
        if (settings.PingRadar)
            foreach (var ping in pings.Visible)
            {
                var b = Bearing.From(player.Owner.transform.position, ping.Point, tracker.Yaw);
                if (b.Radius > range) continue;
                var (px, py) = NavigationLayout.Polar(north ? b.Yaw : b.Angle, radius * b.Radius / range);
                var tint = ping.Color;
                radar.Image(Glyph.Ping, px, py + 7, 13, 16, new Color(tint.r, tint.g, tint.b, alpha));
            }
        radar.End();
    }
}

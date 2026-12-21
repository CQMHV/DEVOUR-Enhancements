// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using Devour.ModSettingsMenu;
using Devour.LocalizationAPI;
using Opsive.UltimateCharacterController.UI;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

internal static class NavigationHudTests
{
    internal static void Run(Action<bool, string> check)
    {
        var layout = new NavigationLayout();
        var east = Bearing.From(default, new(5, 0, 0), 90);
        Marker eastern = new(42, Key.Bosses, false, east, 0, Danger.None);
        layout.Radar([eastern], 100, 20, false);
        check(layout.Markers.Single() is { X: 0, Y: 25 }, "east-facing player with a target five metres ahead");
        layout.Radar([eastern], 100, 20, true);
        check(layout.Markers.Single().X == 25 && Math.Abs(layout.Markers[0].Y) < .001f, "north up puts east at right");
        layout.Radar([eastern with { Bearing = east with { Radius = 20 } },
            eastern with { Id = 43, Bearing = east with { Radius = 20.01f } }], 100, 20, false);
        check(layout.Markers.Single().Y == 100, "radar outer boundary and out-of-range removal");
        Marker Point(int id, Key key, float angle = 2, bool down = false, int arrow = 0, float height = 0) =>
            new(id, key, down, new Bearing(angle, angle, 3, 3, height), arrow, Danger.None);
        var row = new List<Marker> { Point(1, Key.Teammates, down: true), Point(2, Key.Bosses),
            Point(3, Key.Minions), Point(4, Key.Teammates), Point(5, Key.Keys) };
        row.Sort(Marker.Compare);
        layout.Compass(row, 640, true, true);
        check(row.Select(m => m.Id).SequenceEqual([2, 3, 1, 4, 5]) &&
            layout.Markers.Select(m => m.Marker.Id).SequenceEqual([2, 3]), "both monsters over a downed ally");
        layout.Compass([Point(1, Key.Items), Point(2, Key.Items, 3), Point(3, Key.Items, 4, height: 3, arrow: 1)], 640, true, true);
        check(layout.Markers.Count == 2 && layout.Markers[0].Count == 2 && layout.Markers[1].Count == 1, "floor-aware grouping");
        foreach (int angle in new[] { -179, -91, -90, 0, 90, 91, 179 })
        {
            layout.Compass([Point(1, Key.Bosses, angle)], 640, false, true);
            check(layout.Markers.Single().Edge == (Math.Abs(angle) > 90 ? Math.Sign(angle) : 0),
                "unique rear cue " + angle);
        }
        var close = Point(1, Key.Bosses, 0) with { Warning = Danger.Immediate };
        var beside = Point(2, Key.Minions, 15, arrow: 1);
        foreach (bool labels in new[] { false, true })
        {
            layout.Compass([close, beside], 640, labels, true);
            check(layout.Markers[1].Y <= -60, "room for blood trail and a neighbour's height arrow");
            layout.Compass([close, beside], 640, labels, false);
            check(layout.Markers[1].Y == 0, "disabled blood needs no extra space");
            layout.Compass([close with { Warning = Danger.Near }, beside], 640, labels, true);
            check(layout.Markers[1].Y == 0, "ordinary warning keeps normal row spacing");
        }
        var star = NavigationArt.For(Point(1, Key.Offerings));
        bool Ink(float x, float y) => NavigationArt.Shape(star, x, y) < 0;
        check(star == Glyph.InvertedPentagram && star != NavigationArt.For(Point(2, Key.Collectables)) &&
            !Ink(0, .66f) && !Ink(0, 0), "inverted five-point offering with an open centre");
        // Follow all five chords from the bottom point around a regular {5/2} star.
        for (int i = 0; i < 5; i++)
        {
            var from = NavigationLayout.Polar(180 + 144 * i, .9f);
            var to = NavigationLayout.Polar(180 + 144 * (i + 1), .9f);
            check(Enumerable.Range(0, 33).All(n => Ink(from.X + (to.X - from.X) * n / 32,
                from.Y + (to.Y - from.Y) * n / 32)), "continuous stroke to the circle " + i);
        }
        check(Enumerable.Range(0, 360).All(angle =>
        {
            var (x, y) = NavigationLayout.Polar(angle, .9f);
            return Ink(x, y) && !Ink(x * 1.11f, y * 1.11f);
        }), "continuous, uncut circle around the inverted pentagram");
        foreach (float unit in new[] { .65f, .75f, 1f, 1.5f })
        foreach (float size in new[] { 15f, 19f })
        {
            var far = Point(1, Key.Offerings) with { Bearing = east with { Distance = 80 } };
            check(NavigationArt.MarkerSize(far, size, unit, true) * unit >= 13.99f &&
                NavigationArt.MarkerSize(far with { Kind = Key.Items }, size, unit, true) == size * .65f,
                "keep the ritual circle legible without changing regular items");
        }
        using (var art = new NavigationArt())
        {
            foreach (var glyph in Enum.GetValues<Glyph>())
            {
                var sprite = art.Get(glyph);
                var mask = sprite.texture.Pixels;
                check(sprite == art.Get(glyph) && mask.All(c => c.a is >= 0 and <= 1) &&
                    mask.Any(c => c.a == 0) && mask.Any(c => c.a > .6f),
                    "bounded, non-rectangular cached mask " + glyph);
            }
        }
    }
}

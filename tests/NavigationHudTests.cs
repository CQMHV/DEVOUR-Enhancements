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
    internal static void Run(Player player, Settings settings, Mod mod, Action<bool, string> check)
    {
        var layout = new NavigationLayout();
        foreach (float y in new[] { -.4f, 0, .4f })
        {
            float left = NavigationArt.Shape(Glyph.Chevron, -.5f, y);
            float right = NavigationArt.Shape(Glyph.Chevron, .5f, y);
            check(Math.Abs(Math.Abs(left - right) - .05f) < .0001f,
                "chevron keeps its slight hand-drawn slant");
        }
        var east = Bearing.From(default, new(5, 0, 0), 90);
        Marker eastern = new(42, Key.Bosses, false, east, 0, Danger.None);
        layout.Radar([eastern], 100, 20, 20, false, false, 1);
        check(layout.Markers.Single() is { X: 0, Y: 25 }, "east-facing player with a target five metres ahead");
        layout.Radar([eastern], 100, 20, 20, true, false, 1);
        check(layout.Markers.Single().X == 25 && Math.Abs(layout.Markers[0].Y) < .001f, "north up puts east at right");
        layout.Radar([eastern with { Bearing = east with { Radius = 20 } },
            eastern with { Id = 43, Bearing = east with { Radius = 20.01f } }], 100, 20, 20, false, false, 1);
        check(layout.Markers.Single().Y is > 75 and < 90, "radar outer boundary and out-of-range removal");
        Marker Point(int id, Key key, float angle = 2, bool down = false, int arrow = 0, float height = 0) =>
            new(id, key, down, new Bearing(angle, angle, 3, 3, height), arrow, Danger.None);
        foreach (bool dotsOnly in new[] { false, true })
        {
            var distant = eastern with { Id = 44, Bearing = east with { Radius = 19, Distance = 19 } };
            layout.Radar([eastern, distant], 100, 20, 20, false, dotsOnly, 1);
            check(layout.Markers.All(m => !m.Covered && m.IconSize == (dotsOnly ? 7.5f : 15f)),
                "fixed radar size at near and far distances");
            layout.Radar([eastern, eastern with { Id = 45 }, distant], 100, 20, 20, false, dotsOnly, 1);
            check(layout.Markers.Count == 3 && !layout.Markers[0].Covered && layout.Markers[1].Covered &&
                !layout.Markers[2].Covered, "overlapping radar targets fade in existing priority order");
        }
        var beyond = eastern with { Bearing = east with { Radius = 45 }, Arrow = 1 };
        layout.Radar([beyond, beyond with { Bearing = east with { Radius = 46 } }], 100, 20, 45, true, false, 1);
        check(layout.Markers.Single() is { X: > 114, IconSize: 9, OnRim: true, Marker.Arrow: 1 },
            "north up pins the detection boundary and preserves height");
        layout.Radar([beyond], 100, 20, 45, true, true, 1);
        check(layout.Markers.Single().IconSize == 4.5f, "outer dot uses sixty percent before pixel alignment");
        layout.Radar([eastern, beyond], 100, 50, 20, false, false, 1);
        check(layout.Markers.Single() is { Y: 10, OnRim: false }, "larger map does not extend detection");
        foreach (float radius in new[] { 70f, 100f, 170f })
        foreach (float unit in new[] { .65f * .25f, .65f, 1f, 1.5f, 1.55f * 2.5f })
        foreach (bool dotMode in new[] { false, true })
        foreach (bool outside in new[] { false, true })
        foreach (int arrow in new[] { -1, 0, 1 })
        {
            float iconFactor = outside ? .6f : 1;
            float size = (dotMode ? 7.5f : 15) * iconFactor;
            float half = dotMode ? NavigationLayer.EvenPixels(size * unit) / (2 * unit) : size / 2;
            float rim = radius * .061f / NavigationBrush.Radius + 1 / unit;
            for (int degree = 0; degree < 360; degree++)
            {
                var (x, y) = NavigationLayout.RadarPosition(degree, radius, 20, outside ? 21 : 20,
                    unit, size, arrow, dotMode);
                x = MathF.Round(x * unit) / unit;
                bool Clear(float cy, float w, float h)
                {
                    float a = outside ? Math.Max(0, Math.Abs(x) - w) : Math.Abs(x) + w;
                    float b = outside ? Math.Max(0, Math.Abs(cy) - h) : Math.Abs(cy) + h;
                    float r = MathF.Sqrt(a * a + b * b);
                    return outside ? r > radius + rim : r < radius - rim;
                }
                float d = MathF.Sqrt(x * x + y * y);
                bool clear = dotMode ? outside ? d - half > radius + rim : d + half < radius - rim : Clear(y, half, half);
                check(clear && (arrow == 0 || Clear(y + arrow * (half + 4.5f * iconFactor),
                    NavigationLayer.EvenPixels(11 * iconFactor * unit) / (2 * unit), 5 * iconFactor)),
                    "radar marker and height arrow avoid both edges of the brush stroke");
            }
        }
        var row = new List<Marker> { Point(1, Key.Teammates, down: true), Point(2, Key.Bosses),
            Point(3, Key.Minions), Point(4, Key.Teammates), Point(5, Key.Keys) };
        row.Sort(Marker.Compare);
        layout.Compass(row, 640, 20, true);
        check(!layout.Markers[0].Covered && layout.Markers.Skip(1).All(m => m.Covered),
            "only the top icon remains undimmed in a stack");
        var pair = new List<Marker> {
            Point(11, Key.Items) with { Bearing = Bearing.From(default, new(0, 0, 9), 0) },
            Point(12, Key.Items) with { Bearing = Bearing.From(default, new(0, 0, 3), 0) }
        };
        pair.Sort(Marker.Compare);
        layout.Compass(pair, 640, 20, false);
        check(layout.Markers[0].Marker.Id == 12 && !layout.Markers[0].Covered && layout.Markers[1].Covered,
            "same category retains the nearer item above the farther one");
        layout.Compass(row, 640, 20, true);
        check(row.Select(m => m.Id).SequenceEqual([2, 3, 1, 4, 5]) &&
            layout.Markers.Select(m => m.Marker.Id).SequenceEqual([2, 3, 1, 4, 5]), "keep all coincident targets in priority order");
        layout.Compass([Point(1, Key.Items), Point(2, Key.Items, 3), Point(3, Key.Items, 4, height: 3, arrow: 1)], 640, 20, true);
        check(layout.Markers.Select(m => m.Marker.Id).SequenceEqual([1, 2, 3]), "compass never groups nearby items");
        foreach (int angle in new[] { -160, 0, 160 })
        {
            var stack = Enumerable.Range(1, 128).Select(i => Point(i, Key.Items, angle)).ToList();
            layout.Compass(stack, 640, 20, true);
            check(layout.Markers.Select(m => m.Marker).SequenceEqual(stack) &&
                layout.Markers.All(m => m.X == Math.Sign(angle) * 320 && m.Y == 0),
                "dense compass stack retains every marker at its bearing");
            foreach (bool asDots in new[] { false, true })
            {
                layout.Radar(stack, 100, 20, 20, false, asDots, 1);
                check(layout.Markers.Select(m => m.Marker).SequenceEqual(stack) &&
                    !layout.Markers[0].Covered && layout.Markers.Skip(1).All(m => m.Covered),
                    "radar keeps every identical item and fades only covered markers");
            }
        }
        foreach (int angle in new[] { -179, -91, -90, 0, 90, 91, 179 })
        {
            layout.Compass([Point(1, Key.Bosses, angle)], 640, 20, true);
            check(layout.Markers.Single().Edge == (Math.Abs(angle) > 90 ? Math.Sign(angle) : 0),
                "unique rear cue " + angle);
        }
        var close = Point(1, Key.Bosses, 0) with { Warning = Danger.Immediate };
        var beside = Point(2, Key.Minions, 15, arrow: 1);
        layout.Compass([close, beside], 640, 20, true);
        check(layout.Markers.All(m => m.Y == 0) && layout.Markers[1].X > layout.Markers[0].X,
            "blood and height arrows never move compass icons off their single row");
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
        foreach (float size in new[] { 15f, 19f })
        {
            var far = Point(1, Key.Offerings) with { Bearing = east with { Distance = 80 } };
            check(NavigationArt.MarkerSize(far, size, 80, true) == size * .5f &&
                NavigationArt.MarkerSize(far, size, 80, false) == size,
                "offerings use the same endpoint and respect disabled scaling");
        }
        var owner = player.Owner;
        using (var art = new NavigationArt())
        {
            foreach (var glyph in Enum.GetValues<Glyph>())
            {
                var sprite = art.Get(glyph);
                check(sprite.hideFlags == HideFlags.HideAndDontSave &&
                    sprite.texture.hideFlags == HideFlags.HideAndDontSave, "retain native assets " + glyph);
                var mask = sprite.texture.Pixels;
                check(sprite == art.Get(glyph) && mask.All(c => c.a is >= 0 and <= 1) &&
                    mask.Any(c => c.a == 0) && mask.Any(c => c.a > .6f),
                    "bounded, non-rectangular cached mask " + glyph);
            }
        }
        var before = Time.unscaledTime;
        mod.Reset();
        void Set(Key k, float v) => settings.Set(Option.All[(int)k], v);
        foreach (var key in Settings.Categories)
        {
            Set(key, 0);
            var mode = key is Key.Teammates or Key.Bosses or Key.Minions ? IndicatorMode.Unobstructed : IndicatorMode.Off;
            check(settings.CompassView.Mode(key) == mode, "compass default " + key);
        }
        check(!settings.AnyItems && !settings.AnyActors && settings.CompassView.Enabled &&
            settings.CompassView.Range == 20 && settings.Discovery.Has(Key.Bosses), "compass without outlines");
        var page = mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.compass").Child;
        var basic = page.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.basic").Child;
        var threshold = basic.Items.OfType<SliderSetting>().Single(s => s.Visible);
        check(threshold.Count == 45 && threshold.Tick == 19 && settings.CompassStyle.Height == 2.4f, "height default");
        for (int tick = 0; tick <= threshold.Count; tick++)
        {
            threshold.Change(tick);
            check(Math.Abs(settings.CompassStyle.Height - (5 + tick) / 10f) < .0001f, "height grid");
        }
        threshold.Reset();
        var danger = page.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.danger").Child;
        var markRange = (SliderSetting)danger.Items.Single(s => s.Visible && s.Label.Key == "view.warningRange");
        var dripRange = (SliderSetting)danger.Items.Single(s => s.Visible && s.Label.Key == "view.bloodRange");
        check(danger.Items.Count(s => s.Visible) == 2 && settings.WarningRange == 10 && settings.BloodRange == 5, "only thresholds");

        GameObject Rect(string name) => new(name, typeof(RectTransform));
        var canvas = Rect("test canvas");
        ((RectTransform)canvas.transform).sizeDelta = new(1280, 720);
        var nativeCanvas = canvas.AddComponent<Canvas>();
        nativeCanvas.sortingOrder = 12;
        nativeCanvas.sortingLayerID = 9;
        var prompt = Rect("message monitor");
        prompt.transform.SetParent(canvas.transform, false);
        var monitor = prompt.AddComponent<SurvivalMessageMonitor>();
        var group = prompt.AddComponent<CanvasGroup>();
        group.Component = monitor;
        var ui = owner.gameUI = new GameUI { messageMonitorCanvasGroup = group };
        monitor.m_Text = Rect("caption").AddComponent<Text>();
        monitor.m_Text.font = new Font();
        monitor.m_Text.fontStyle = FontStyle.Bold;
        var boss = new SurvivalAzazelBehaviour();
        boss.transform.position = new(0, 0, 4);
        var minion = new GhostBehaviour();
        minion.transform.position = new(-3, 0, -4);
        Object.Scene = [boss, minion];
        UnityEngine.SceneManagement.SceneManager.Current++;
        LocalizationApi.Publish("chinese");
        using var hud = new NavigationHud(player, settings);
        GameObject Root() => GameObject.Widgets.Single(g => g.Name == "Tactical compass" && g);
        IEnumerable<GameObject> Active(string name) => GameObject.Widgets.Where(o =>
            o.Name == name && o.activeInHierarchy && o.transform.IsChildOf(Root().transform));
        IEnumerable<Image> Icons() => Active("Symbol").Where(o => o.transform.Parent.gameObject.Name == "Markers")
            .Select(o => o.GetComponent<Image>());
        IEnumerable<Image> Graduations() => Active("Symbol").Where(o => o.transform.Parent.gameObject.Name == "Background")
            .Select(o => o.GetComponent<Image>());
        void Tick()
        {
            Time.unscaledTime += .05f;
            Time.frameCount++;
            hud.Tick();
            Camera.onPreRender.Invoke(player.Camera);
        }
        hud.Tick();
        Camera.onPreRender.Invoke(new Camera());
        check(!GameObject.Widgets.Any(o => o.Name == "Tactical compass" && o), "ignore other cameras");
        Tick();
        check(Root().activeInHierarchy && Active("Label").Any(o => o.GetComponent<Text>().text == "北") &&
            Active("Label").Any(o => o.GetComponent<Text>().text == "4 米"), "localized direction and range");
        check(Active("Label").All(o => o.GetComponent<Text>().fontStyle == FontStyle.Bold),
            "direction and range labels follow native prompt styling");
        var marks = Graduations().ToArray();
        check(marks.Length == 41 && marks.All(i => i.sprite && !i.raycastTarget) &&
            marks.Skip(2).Select(i => i.sprite).Distinct().Count() == 1 &&
            marks.Skip(2).Select(i => i.rectTransform.localEulerAngles.z).Distinct().Count() > 1,
            "two strokes, 37 scale ticks and two entity ticks sharing one tally mask");
        var lostTexture = marks[0].sprite;
        var lostSprite = marks[2].sprite;
        lostTexture.texture.Alive = false;
        lostSprite.Alive = false;
        Tick();
        check(!lostTexture && !lostSprite.texture && marks.All(m => m.sprite && m.sprite.texture) &&
            marks.Skip(2).Select(m => m.sprite).Distinct().Count() == 1,
            "rebuild unloaded masks and rebind unchanged pooled icons");
        foreach (var brush in marks.Take(2).Select(i => i.sprite.texture))
            check(brush.Width > brush.Height && brush.Pixels.Where((_, index) => index % brush.Width == 0 ||
                index % brush.Width == brush.Width - 1).All(c => c.a < .01f), "no hard ends on compass strokes");
        var icons = Icons().ToList();
        check(icons.Count == 8 && icons.All(i => !i.raycastTarget && i.sprite.texture.Pixels.Any(c => c.a > .9f) &&
            i.sprite.texture.Pixels.Any(c => c.a == 0)), "two icons, rear edge, center tick, stain, exclamation and two drops");
        void CheckBearingTicks()
        {
            var ticks = Graduations().Skip(39).ToArray();
            var symbols = Icons().ToArray();
            var ranges = Active("Label").Select(o => o.GetComponent<Text>())
                .Where(t => t.text.EndsWith(" 米")).ToArray();
            check(ranges.Length == 2 && ranges[0].color == symbols[1].color && ranges[1].color == symbols[3].color,
                "rear and front distances inherit their respective icon colors and opacity");
            check(ticks.Length == 2 && ticks.Zip(new[] { symbols[1], symbols[3] }).All(pair =>
                pair.First.color == pair.Second.color &&
                pair.First.rectTransform.anchoredPosition.x == pair.Second.rectTransform.anchoredPosition.x &&
                pair.First.rectTransform.sizeDelta.x < pair.Second.rectTransform.sizeDelta.x / 4),
                "front and rear bearing ticks share exact icon position and tint");
        }
        CheckBearingTicks();
        int widgets = GameObject.Widgets.Count;
        // Pointer, rear item and its chevron precede the higher-priority boss.
        const int bossIndex = 3;
        var primary = icons[bossIndex + 1];
        var drop = primary.rectTransform.anchoredPosition;
        Tick();
        check(GameObject.Widgets.Count == widgets && primary.rectTransform.anchoredPosition != drop,
            "animated blood without allocating nodes");
        var secondary = icons[bossIndex + 2];
        var stain = icons[bossIndex + 3];
        var warning = icons[bossIndex + 4];
        float first = float.NegativeInfinity, last = float.PositiveInfinity, widest = 0;
        for (int frame = 0; frame < 60; frame++)
        {
            Time.unscaledTime = before + frame / 60f;
            Tick();
            var pos = primary.rectTransform.anchoredPosition;
            first = Math.Max(first, pos.y);
            last = Math.Min(last, pos.y);
            widest = Math.Max(widest, primary.rectTransform.sizeDelta.x);
            check(stain.color.a == 1 && stain.color.r > .85f && stain.rectTransform.sizeDelta.x == 15 &&
                warning.color == Color.white && Math.Max(primary.color.a, secondary.color.a) == 1 &&
                GameObject.Widgets.Count == widgets, "persistent alert across the full drip cycle " + frame);
        }
        check(first - last > 10.5f && widest >= 7 && primary.sprite == secondary.sprite,
            "distinct, elongated drops with a shared texture and sufficient travel");
        minion.transform.position = new(.045f, 0, 3);
        Tick();
        var nearby = Graduations().Skip(39).ToArray();
        float separation = Math.Abs(nearby[0].rectTransform.anchoredPosition.x - nearby[1].rectTransform.anchoredPosition.x);
        check(separation > nearby[0].rectTransform.sizeDelta.x && separation < Icons().ElementAt(1).rectTransform.sizeDelta.x,
            "nearby bearings stay distinct even when their icons overlap");
        var overlapping = Active("Label").Select(o => o.GetComponent<Text>())
            .Where(t => t.text.EndsWith(" 米")).ToArray();
        check(overlapping.Length == 2 && overlapping[0].text == "3 米" &&
            overlapping[0].color == Icons().ElementAt(1).color &&
            Math.Abs(overlapping[0].color.a - nearby[0].color.a * .4f) < .001f &&
            overlapping[1].text == "4 米" && overlapping[1].color == nearby[1].color &&
            Icons().ElementAt(2).color == nearby[1].color,
            "existing boss priority dims only the covered minion and its distance, even if nearer");
        minion.transform.position = new(-3, 0, -4);
        Tick();
        CheckBearingTicks();
        dripRange.Change(2);
        Tick();
        check(Icons().Count() == 5, "shorter drip range leaves exclamation");
        markRange.Change(1);
        Tick();
        check(Icons().Count() == 4 && settings.BloodRange == 2, "blood cannot start outside alert range");
        markRange.Reset();
        dripRange.Reset();
        boss.transform.position = new(0, 0, 10.01f);
        Tick();
        check(Icons().Count() == 4 && Active("Label").Any(o => o.GetComponent<Text>().text == "11 米"),
            "no premature ten-metre label or alert");
        boss.transform.position = new(0, 0, 10);
        Tick();
        check(Icons().Count() == 5 && Icons().ElementAt(bossIndex + 1).color.g < .2f, "red warning only at ten metres");
        boss.transform.position = new(0, 0, 5.4f);
        Tick();
        check(Icons().Count() == 5 && Active("Label").Any(o => o.GetComponent<Text>().text == "6 米"),
            "no premature five-metre label or blood");
        boss.transform.position = new(0, 0, 5);
        Tick();
        check(Icons().Count() == 8 && Icons().ElementAt(bossIndex + 4).color == Color.white &&
            Active("Label").Count(o => o.GetComponent<Text>().text == "5 米") == 2, "blood at 5 m");
        foreach (int direction in new[] { -1, 1 })
        {
            boss.transform.position = new(direction, 2.5f, -3);
            Tick();
            var skull = Icons().ElementAt(bossIndex).rectTransform.anchoredPosition;
            var mark = Icons().ElementAt(bossIndex + 3).rectTransform.anchoredPosition;
            check(mark.x > skull.x && mark.y < skull.y, "rear stain stays right " + direction);
        }
        boss.transform.position = new(0, 0, 5);
        boss.transform.position = new(0, 3, -19);
        Tick();
        var farRear = Icons().Skip(bossIndex).ToArray();
        float arrowRatio = farRear[0].rectTransform.sizeDelta.x / 19;
        check(arrowRatio < 1 && farRear[1].rectTransform.sizeDelta.x == 14 * arrowRatio &&
            farRear[2].rectTransform.sizeDelta.y == 10 * arrowRatio, "rear and height arrows follow the smaller skull");
        boss.transform.position = new(0, 0, 5);
        Set(Key.CompassBosses, 0);
        Tick();
        check(Icons().Count() == 3 && Graduations().Count() == 40, "disabled category removes marker and tick in same frame");
        var ticks = basic.Items.OfType<ToggleSetting>().Single(s => s.Visible && s.Label.Key == "view.Ticks");
        var degrees = basic.Items.OfType<ToggleSetting>().Single(s => s.Visible && s.Label.Key == "view.Degrees");
        var directions = basic.Items.OfType<ToggleSetting>().Single(s => s.Visible && s.Label.Key == "view.Directions");
        bool HasLabel(string caption) => Active("Label").Any(o => o.GetComponent<Text>().text == caption);
        var bounds = (RectTransform)canvas.transform;
        bounds.sizeDelta = new(480, 270);
        monitor.m_Text.fontStyle = FontStyle.Normal;
        Tick();
        check(HasLabel("北") && HasLabel("45°") && !HasLabel("东北") &&
            Active("Label").All(o => o.GetComponent<Text>().fontStyle == FontStyle.Normal),
            "compact scale keeps both directions and degrees while following changes in font weight");
        ticks.Advance();
        degrees.Advance();
        Tick();
        check(!Graduations().Any() && HasLabel("东北") && !HasLabel("45°"), "directions only, no hidden backing bar");
        directions.Advance();
        Tick();
        check(!HasLabel("北") && Icons().Count() == 2 && !Graduations().Any(), "markers alone, no dangling pointer");
        degrees.Reset();
        Tick();
        check(!HasLabel("北") && HasLabel("0°") && HasLabel("45°"), "only numbers on a narrow compass");
        bounds.sizeDelta = new(1280, 720);
        ticks.Reset();
        directions.Reset();
        Tick();
        check(HasLabel("东北") && HasLabel("30°") && Graduations().Select(i => i.sprite)
            .SequenceEqual(marks.Take(40).Select(i => i.sprite)), "regular scale restores the direction and degree layout");
        ui.Open = true;
        Tick();
        check(!Root().activeInHierarchy, "menu hides compass");
        ui.Open = false;
        owner.jumpScareActive = true;
        Tick();
        check(!Root().activeInHierarchy, "jumpscare hides compass");
        owner.jumpScareActive = false;
        owner.m_Survival = new Survival { m_startingToPlayFailEnding = true };
        Tick();
        check(!Root().activeInHierarchy, "no markers during the transition to defeat");
        owner.m_Survival.m_startingToPlayFailEnding = false;
        owner.m_Survival.m_endingPlaying = true;
        Tick();
        check(!Root().activeInHierarchy, "no markers over endings");
        owner.m_Survival = null;
        ui.introModalCanvasGroup = new CanvasGroup { alpha = 1 };
        Tick();
        check(!Root().activeInHierarchy, "no markers over the intro");
        ui.introModalCanvasGroup.alpha = 0;
        ui.loadingMenuCanvasGroup = new CanvasGroup { alpha = .5f };
        Tick();
        check(!Root().activeInHierarchy, "no markers while loading");
        ui.loadingMenuCanvasGroup.gameObject.SetActive(false);
        prompt.SetActive(false);
        Tick();
        check(Root().activeInHierarchy, "hidden prompts do not suppress a visible HUD");
        prompt.SetActive(true);
        LocalizationApi.Publish("english");
        Tick();
        check(Active("Label").Any(o => o.GetComponent<Text>().text == "N"), "live HUD translation");
        var top = Root();
        check(!settings.RadarView.Enabled && settings.Position == Settings.Corner.TopRight && !settings.NorthUp &&
            !GameObject.Widgets.Any(g => g.Name == "Radar"), "no radar cost until enabled");
        mod.Reset();
        Set(Key.Radar, 1);
        foreach (var key in Settings.Categories)
            check(settings.RadarView.Mode(key) == (key == Key.Collectables ? IndicatorMode.Off : IndicatorMode.Unobstructed),
                "radar category default " + key);
        var radar = mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.radar").Child;
        var mapRadius = radar.Items.OfType<SliderSetting>().Single(s => s.Visible && s.Label.Key == "radar.mapRadius");
        var mapBasic = radar.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.basic").Child;
        check(radar.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.danger").Child.Items.Count(s => s.Visible) == 2,
            "radar shares the two alert thresholds");
        var mapThreshold = (SliderSetting)mapBasic.Items.Single(s => s.Visible && s.Label.Key == "view.height");
        mapThreshold.Change(32);
        check(settings.CompassView.Height == 2.4f && settings.RadarView.Height == 3.7f, "independent height settings");
        var north = (ChoiceSetting)mapBasic.Items.Single(s => s.Visible && s.Label.Key == "radar.orientation");
        var corner = (ChoiceSetting)mapBasic.Items.Single(s => s.Visible && s.Label.Key == "radar.position");
        player.Camera.transform.forward = new(1, 0, 0);
        boss.transform.position = new(5, 0, 0);
        minion.gameObject.SetActive(false);
        Tick();
        var map = GameObject.Widgets.Single(g => g.Name == "Radar");
        IEnumerable<Image> MapIcons() => GameObject.Widgets.Where(o => o.Name == "Symbol" && o.activeInHierarchy &&
            o.transform.IsChildOf(map.transform) && o.transform.Parent.gameObject.Name == "Markers").Select(o => o.GetComponent<Image>());
        check(top.activeInHierarchy && map.activeInHierarchy && MapIcons().Count() == 6 &&
            MapIcons().First().rectTransform.anchoredPosition.x > 0 && MapIcons().First().rectTransform.anchoredPosition.y > 0 &&
            MapIcons().ElementAt(1).rectTransform.anchoredPosition.y - MapIcons().First().rectTransform.anchoredPosition.y == 25,
            "radar includes proximity alerts");
        var dots = mapBasic.Items.OfType<ToggleSetting>().Single(s => s.Visible && s.Label.Key == "radar.dots");
        check(!mapBasic.Items.Any(s => s.Label.Key is "view.Scale" or "view.Fade"),
            "radar has no distance styling toggles");
        var skullSprite = MapIcons().ElementAt(1).sprite;
        var bossColor = MapIcons().ElementAt(1).color;
        var playerSprite = MapIcons().First().sprite;
        int topCount = Icons().Count();
        dots.Advance();
        Tick();
        var dot = MapIcons().ElementAt(1);
        check(MapIcons().Count() == 2 && MapIcons().First().sprite == playerSprite &&
            dot.sprite != skullSprite && dot.color == bossColor && Icons().Count() == topCount &&
            NavigationArt.Shape(Glyph.Dot, 0, 0) < 0 && NavigationArt.Shape(Glyph.Dot, .8f, .8f) > 0,
            "radar dot replaces skull and warning, retaining color, player and compass");
        var nearSize = dot.rectTransform.sizeDelta;
        boss.transform.position = new(19, 0, 0);
        Tick();
        check(dot.color == bossColor && dot.rectTransform.sizeDelta == nearSize, "radar dot stays bright at range");
        mapRadius.Change(1);
        Tick();
        check(settings.MapRadius == 10 && settings.RadarView.Range == 20 &&
            dot.rectTransform.anchoredPosition.y - MapIcons().First().rectTransform.anchoredPosition.y > 110 &&
            Math.Abs(dot.rectTransform.sizeDelta.x - nearSize.x * .6f) <= 1 && Math.Abs(dot.color.a - bossColor.a * .6f) < .001f,
            "outer dot clears rim at sixty percent size and opacity");
        boss.transform.position = new(19, -4, 0);
        Tick();
        var inward = MapIcons().Last().rectTransform;
        check(inward.sizeDelta.y == 6 && inward.sizeDelta.x == 6 &&
            inward.anchoredPosition.y - inward.sizeDelta.y / 2 > MapIcons().First().rectTransform.anchoredPosition.y + 100,
            "sixty-percent inward arrow stays outside the radar ring");
        boss.transform.position = new(19, 0, 0);
        mapRadius.Reset();
        Tick();
        minion.transform.position = new(19, 0, 0);
        minion.gameObject.SetActive(true);
        Time.unscaledTime += .8f; // Let the entity index rediscover the enabled minion.
        Tick();
        check(MapIcons().Count() == 3 && MapIcons().Last().color == bossColor &&
            Math.Abs(MapIcons().ElementAt(1).color.a - bossColor.a * .4f) < .001f, "only covered radar dot fades");
        dots.Reset();
        Tick();
        check(MapIcons().Count() == 3 && MapIcons().Last().color == bossColor &&
            MapIcons().Last().rectTransform.sizeDelta.x == 15 &&
            Math.Abs(MapIcons().ElementAt(1).color.a - bossColor.a * .4f) < .001f,
            "fixed radar icons retain the covered target at reduced opacity");
        dots.Advance();
        minion.gameObject.SetActive(false);
        foreach (int sign in new[] { -1, 1 })
        {
            boss.transform.position = new(5, sign * 4, .27f);
            Tick();
            var arrow = MapIcons().Last().rectTransform;
            check(MapIcons().Count() == 3 && arrow.anchoredPosition.x == dot.rectTransform.anchoredPosition.x &&
                sign * (arrow.anchoredPosition.y - dot.rectTransform.anchoredPosition.y) == nearSize.y / 2 + 4.5f,
                "dot keeps a close centered arrow " + sign);
            check(arrow.anchoredPosition.x == MathF.Round(arrow.anchoredPosition.x) &&
                arrow.sizeDelta.x % 2 == 0 && dot.rectTransform.sizeDelta.x % 2 == 0,
                "fractional radar bearings keep dot and arrow edges on the same pixel grid");
        }
        boss.transform.position = new(5, 0, 0);
        dots.Reset();
        Tick();
        check(MapIcons().Count() == 6 && MapIcons().ElementAt(1).sprite == skullSprite, "reset restores radar badges");
        foreach (var state in new[] { "knockout", "crawl", "purgatory", "returned", "revived" })
        {
            owner.Knockout = state == "knockout";
            owner.Crawling = state is "crawl" or "purgatory" or "returned";
            owner.purgatoryState.Active = state == "purgatory";
            Tick();
            if (state == "purgatory")
                check(!top.activeInHierarchy && !map.activeInHierarchy, "purgatory overrides crawling");
            else
                check(top.activeInHierarchy && map.activeInHierarchy && Icons().Any() && MapIcons().Any(),
                    "compass and radar retain markers during " + state);
        }
        var pingPage = mod.Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.pings").Child;
        ToggleSetting PingToggle(string key) => pingPage.Items.OfType<ToggleSetting>().Single(t => t.Visible && t.Label.Key == "ping." + key);
        var pingDuration = pingPage.Items.OfType<SliderSetting>().Single(x => x.Visible && x.Label.Key == "ping.duration");
        check(settings.PingDuration == 15 && pingDuration.Count == 120 && pingDuration.Display(14) == "15 s",
            "ping duration defaults and slider scale");
        pingDuration.Change(119);
        check(settings.PingDuration == 120 && pingDuration.Display(119) == "120 s", "two minute finite option");
        pingDuration.Change(120);
        check(settings.PingDuration == NavigationPings.Unlimited && pingDuration.Display(120) == "∞", "unlimited endpoint");
        pingDuration.Change(0);
        check(settings.PingDuration == 1, "one second minimum");
        pingDuration.Reset();
        check(settings.PingDuration == 15, "restore ping duration");
        var surface = new Collider();
        var self = new Collider();
        self.transform.Parent = owner.transform;
        var location = player.Camera.transform.position + new Vector3(.45f, .5f, 8);
        var savedRays = Physics.Rays;
        Physics.Rays = _ => [
            new() { collider = self, point = default, distance = .1f },
            new() { collider = surface, point = location + Vector3.up, distance = 9 },
            new() { collider = surface, point = location, distance = 8.03f }];
        void Click()
        {
            Input.Digit = KeyCode.Mouse2;
            Tick();
            Input.Digit = KeyCode.None;
        }
        bool World() => GameObject.Widgets.Any(g => g.Name == "World pings" && g && g.activeInHierarchy);
        int priorCompass = Icons().Count(), priorRadar = MapIcons().Count();
        ui.Open = true;
        Click();
        ui.Open = false;
        Tick();
        check(!World(), "middle mouse ignored over menus");
        Click();
        check(World() && Icons().Count() == priorCompass + 1 && MapIcons().Count() == priorRadar + 1,
            "center ray ping appears in all views");
        PingToggle("radar").Advance();
        Tick();
        check(World() && Icons().Count() == priorCompass + 1 && MapIcons().Count() == priorRadar, "independent radar ping");
        PingToggle("compass").Advance();
        Tick();
        check(World() && Icons().Count() == priorCompass, "independent compass ping");
        PingToggle("walls").Advance();
        var wall = new Collider();
        Physics.Rays = _ => [new() { collider = wall, distance = 2, point = new(0, 0, 2) }];
        Tick();
        check(!World(), "solid wall hides ping");
        PingToggle("walls").Reset();
        Tick();
        check(World(), "wall setting applies to an existing ping");
        Set(Key.Compass, 0);
        Set(Key.Radar, 0);
        Click();
        check(World(), "world ping independent of both navigation layers");
        Click();
        check(!World(), "second click cancels ping");
        Set(Key.Compass, 1);
        Set(Key.Radar, 1);
        PingToggle("compass").Reset();
        PingToggle("radar").Reset();
        Physics.Rays = savedRays;
        Tick();
        var originalRadar = MapIcons().First().rectTransform.anchoredPosition;
        var supplyUI = SupplyTests.Interface();
        supplyUI.heldItemCanvasGroup.transform.SetParent(bounds, false);
        var pack = new SupplyInventory();
        pack.Load(0, new SupplyItem("SurvivalPig", 1));
        pack.Load(1, new SupplyItem("SurvivalGasoline", 5));
        pack.Load(9, new SupplyItem("SurvivalBone", 5));
        pack.Finish("SurvivalFirstAid", -1, 1);
        var supplies = new SupplyBar();
        var priorFont = LocalizationApi.LanguageFont;
        LocalizationApi.LanguageFont = monitor.m_Text.font;
        supplies.Show(supplyUI, pack, 10);
        Tick();
        check(SupplyBar.Bottom == 195 && MapIcons().First().rectTransform.anchoredPosition == originalRadar,
            "full-height inventory leaves the default upper-right radar in place");
        for (int i = 0; i < 3; i++) corner.Advance();
        Tick();
        var leftRadar = MapIcons().First().rectTransform.anchoredPosition;
        check(settings.Position == Settings.Corner.TopLeft && leftRadar.x < 0 &&
            bounds.rect.height / 2 - leftRadar.y - settings.RadarScalePercent - 24 >= SupplyBar.Bottom,
            "a manually placed left radar keeps its heading outside the inventory quantities");
        corner.Reset();
        Tick();
        check(MapIcons().First().rectTransform.anchoredPosition == originalRadar,
            "the radar immediately returns to the fixed upper right on reset");
        supplies.Clear();
        LocalizationApi.LanguageFont = priorFont;
        IEnumerable<Image> Backdrop() => GameObject.Widgets.Where(g => g.Name == "Symbol" &&
            g.activeInHierarchy && g.transform.IsChildOf(map.transform) && g.transform.Parent.gameObject.Name == "Background")
            .Select(o => o.GetComponent<Image>());
        var backdrop = Backdrop().ToArray();
        check(backdrop.Length == 5 && backdrop.All(i => i.sprite && !i.raycastTarget) &&
            backdrop.Select(i => (int)MathF.Round(i.rectTransform.sizeDelta.x * NavigationBrush.Radius / 2))
                .SequenceEqual([100, 100, 25, 50, 75]), "soft shade, calibrated rim and three measured arcs without a crosshair");
        var rings = mapBasic.Items.OfType<ToggleSetting>().Single(s => s.Visible && s.Label.Key == "view.Rings");
        rings.Advance();
        Tick();
        check(Backdrop().SequenceEqual(backdrop.Take(2)) && MapIcons().Count() == 6,
            "toggling measurement rings leaves the rim, player and target");
        rings.Reset();
        Set(Key.Compass, 0);
        var zoom = mapBasic.Items.OfType<SliderSetting>().Single(s => s.Visible && s.Label.Key == "radar.scalePercent");
        check(zoom.Count == 45 && zoom.Display(0) == "25%" && zoom.Display(zoom.Count) == "250%" &&
            zoom.Display(zoom.Tick) == "100%", "radar size uses 5 percent increments with a 100 percent default");
        boss.transform.position = new(5, 4, 0);
        for (int i = 0; i <= zoom.Count; i++)
        {
            zoom.Change(i);
            float factor = (25 + 5 * i) / 100f;
            Tick();
            var rendered = MapIcons().ToArray();
            check(zoom.Display(i) == $"{25 + 5 * i}%" &&
                Math.Abs(Backdrop().First().rectTransform.sizeDelta.x * NavigationBrush.Radius - 200 * factor) < .001f &&
                Math.Abs(rendered[1].rectTransform.sizeDelta.x - 15 * factor) < .001f &&
                Math.Abs(rendered.Last().rectTransform.sizeDelta.y - 10 * factor) < .001f,
                "radar disc, entity icon and height arrow scale together");
            dots.Advance();
            Tick();
            check(Math.Abs(MapIcons().ElementAt(1).rectTransform.sizeDelta.x - 7.5f * factor) <= 1 &&
                Math.Abs(MapIcons().Last().rectTransform.sizeDelta.y - 10 * factor) < .001f,
                "scaled dots stay on the pixel grid");
            dots.Reset();
        }
        zoom.Reset();
        boss.transform.position = new(5, 0, 0);
        Tick();
        var captions = GameObject.Widgets.Where(g => g.Name == "Label" && g.activeInHierarchy &&
            g.transform.IsChildOf(map.transform)).ToArray();
        var scale = (RectTransform)captions.Single(g => g.GetComponent<Text>().text == "20" + Settings.Metres).transform;
        var headings = captions.Select(o => (RectTransform)o.transform).Where(t => t != scale).ToArray();
        bool InBounds(RectTransform t) =>
            Math.Abs(t.anchoredPosition.x) * 2 + t.sizeDelta.x <= bounds.sizeDelta.x &&
            Math.Abs(t.anchoredPosition.y) * 2 + t.sizeDelta.y <= bounds.sizeDelta.y;
        bool ClearOfScale(RectTransform t) =>
            Math.Abs(t.anchoredPosition.x - scale.anchoredPosition.x) * 2 >= t.sizeDelta.x + scale.sizeDelta.x ||
            Math.Abs(t.anchoredPosition.y - scale.anchoredPosition.y) * 2 >= t.sizeDelta.y + scale.sizeDelta.y;
        check(headings.Length == 4, "four moving headings and one stationary range label");
        foreach (int size in new[] { 0, zoom.Tick, zoom.Count })
        {
            zoom.Change(size);
            for (int quadrant = 0; quadrant < 4; quadrant++)
            {
                for (int angle = 0; angle < 360; angle++)
                {
                    var (x, z) = NavigationLayout.Polar(angle, 1);
                    player.Camera.transform.forward = new(x, 0, z);
                    Tick();
                    check(InBounds(scale) && headings.All(t => InBounds(t) && ClearOfScale(t)),
                        $"radar caption clearance at size {size}, corner {quadrant}, heading {angle}");
                }
                corner.Advance();
            }
        }
        zoom.Reset();
        player.Camera.transform.forward = new(1, 0, 0);
        corner.Advance();
        check(settings.Position == Settings.Corner.BottomLeft, "manual radar position remains independent");
        corner.Reset();
        check(settings.Position == Settings.Corner.TopRight, "reset returns the radar to the upper right");
        north.Advance();
        Tick();
        check(!top.activeInHierarchy && map.activeInHierarchy && MapIcons().Count() == 6 &&
            MapIcons().First().rectTransform.localEulerAngles.z == -90 &&
            MapIcons().ElementAt(1).rectTransform.anchoredPosition.x - MapIcons().First().rectTransform.anchoredPosition.x == 25 &&
            MapIcons().First().rectTransform.anchoredPosition.x > 0, "radar only, north up, upper right");
        boss.transform.position = new(20.1f, 0, 0);
        Tick();
        check(MapIcons().Count() == 1, "instant range exit");
        player.Camera.transform.forward = new(0, 0, 1);
        // Exercise both render paths and the HUD against the same Carnival scene.
        mod.Reset();
        Set(Key.Radar, 1);
        Set(Key.CompassOfferings, (int)IndicatorMode.Unobstructed);
        Set(Key.Offerings, (int)HighlightMode.ThroughWalls);
        var doll = new DollBehaviour();
        var torso = new SkinnedMeshRenderer();
        var head = new SkinnedMeshRenderer { enabled = false };
        torso.transform.SetParent(doll.transform, false);
        head.transform.SetParent(doll.transform, false);
        doll.transform.position = new(3, 0, 3);
        var line = new Outline();
        var loose = new SurvivalInteractable { Component = new DollHeadBehaviour(), Children = [line] };
        loose.transform.position = new(-3, 0, 3);
        Object.Scene = [doll, torso, head, loose];
        UnityEngine.SceneManagement.SceneManager.Current++;
        using (var props = new ItemHighlights(player, settings))
        using (var actors = new ActorHighlights(player, settings))
        {
            var purple = settings.Tint(Key.Offerings);
            bool Offering(Image icon) => icon.color.r == purple.r && icon.color.g == purple.g && icon.color.b == purple.b;
            void Frame()
            {
                Camera.onPreCull.Invoke(player.Camera);
                Tick();
            }
            void Restore() => Camera.onPostRender.Invoke(player.Camera);
            Frame();
            var calls = player.Camera.Buffer.Calls;
            check(calls.Count == 2 && calls.Last().Material.Tint == purple &&
                line.OutlineColor == purple && line.OutlineMode == Outline.Mode.OutlineAll &&
                Icons().Count(Offering) == 2 && MapIcons().Count(Offering) == 2,
                "loose head and headless doll share both HUD colors and both outline paths");
            check(Icons().Where(Offering).Concat(MapIcons().Where(Offering)).Select(i => i.sprite)
                .Distinct().Single().texture.GeneratedMips, "one shared mipmapped ritual circle on both displays");
            Restore();
            head.enabled = true;
            loose.startingCarry = true;
            Frame();
            check(calls.Count == 4 && calls.Any(c => c.Mesh.Source == head && c.Material.Tint == purple) &&
                line.OutlineColor == default && Icons().Count(Offering) == 1 && MapIcons().Count(Offering) == 1,
                "attached head adds a mesh but no duplicate marker in either view");
            Restore();
            head.enabled = loose.startingCarry = false;
            Set(Key.Offerings, 0);
            Set(Key.CompassOfferings, 0);
            Set(Key.Items, (int)HighlightMode.ThroughWalls);
            Set(Key.CompassItems, (int)IndicatorMode.ThroughWalls);
            Set(Key.RadarItems, (int)IndicatorMode.ThroughWalls);
            Frame();
            check(player.Camera.Buffer == null && line.OutlineColor == default && Icons().Count() == 1 &&
                MapIcons().Count(Offering) == 2 && MapIcons().Count() == 3,
                "only radar sees the offerings even with ordinary items enabled everywhere");
            Restore();
        }
        mod.Reset();
        PursuitTests.Run(player, settings, Tick, check);
        hud.Dispose();
        check(!top && !map && icons.All(i => !i.sprite && !i.sprite.texture) && Camera.onPreRender == null, "dispose layers, art and event");
        owner.gameUI = null;
        Time.unscaledTime = before;
        Object.Scene = [];
        mod.Reset();
    }
}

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
        var owner = player.Owner;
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
        var page = mod.Pages[3].Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.compass").Child;
        var basic = page.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.basic").Child;
        var threshold = basic.Items.OfType<SliderSetting>().Single();
        check(threshold.Count == 45 && threshold.Tick == 19 && settings.CompassStyle.Height == 2.4f, "height default");
        for (int tick = 0; tick <= threshold.Count; tick++)
        {
            threshold.Change(tick);
            check(Math.Abs(settings.CompassStyle.Height - (5 + tick) / 10f) < .0001f, "height grid");
        }
        threshold.Reset();
        var danger = page.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.danger").Child;
        var blood = (ToggleSetting)danger.Items.Single(s => s.Label.Key == "view.Blood");
        var pulses = (ToggleSetting)danger.Items.Single(s => s.Label.Key == "view.Pulse");
        var exclamation = (ToggleSetting)danger.Items.Single(s => s.Label.Key == "view.Exclamation");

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
        check(marks.Length == 39 && marks.All(i => i.sprite && !i.raycastTarget) &&
            marks.Skip(2).Select(i => i.sprite).Distinct().Count() == 1 &&
            marks.Skip(2).Select(i => i.rectTransform.localEulerAngles.z).Distinct().Count() > 1,
            "two feathered strokes and 37 textured marks sharing one tally mask");
        foreach (var brush in marks.Take(2).Select(i => i.sprite.texture))
            check(brush.Width > brush.Height && brush.Pixels.Where((_, index) => index % brush.Width == 0 ||
                index % brush.Width == brush.Width - 1).All(c => c.a < .01f), "no hard ends on compass strokes");
        var icons = Icons().ToList();
        check(icons.Count == 8 && icons.All(i => !i.raycastTarget && i.sprite.texture.Pixels.Any(c => c.a > .9f) &&
            i.sprite.texture.Pixels.Any(c => c.a == 0)), "two icons, rear edge, center tick, stain, exclamation and two drops");
        int widgets = GameObject.Widgets.Count;
        var drop = icons[2].rectTransform.anchoredPosition;
        Tick();
        check(GameObject.Widgets.Count == widgets && icons[2].rectTransform.anchoredPosition != drop,
            "animated blood without allocating nodes");
        var primary = icons[2];
        var secondary = icons[3];
        var stain = icons[4];
        var warning = icons[5];
        float first = float.NegativeInfinity, last = float.PositiveInfinity, widest = 0;
        for (int frame = 0; frame < 60; frame++)
        {
            Time.unscaledTime = before + frame / 60f;
            Tick();
            var pos = primary.rectTransform.anchoredPosition;
            first = Math.Max(first, pos.y);
            last = Math.Min(last, pos.y);
            widest = Math.Max(widest, primary.rectTransform.sizeDelta.x);
            check(stain.color.a == 1 && stain.color.r > .85f && stain.rectTransform.sizeDelta.x >= 28 &&
                warning.color == Color.white && Math.Max(primary.color.a, secondary.color.a) == 1 &&
                GameObject.Widgets.Count == widgets, "persistent alert across the full drip cycle " + frame);
        }
        check(first - last > 21 && widest >= 14 && primary.sprite == secondary.sprite,
            "distinct, elongated drops with a shared texture and sufficient travel");
        exclamation.Advance();
        Tick();
        check(Icons().Count() == 7 && Icons().Contains(stain) && stain.color.a == 1,
            "blood remains visible without exclamation");
        blood.Advance();
        Tick();
        check(Icons().Count() == 4, "no remnants when both alert components are off");
        exclamation.Reset();
        pulses.Advance();
        Tick();
        check(Icons().Count() == 5 && Icons().ElementAt(2).rectTransform.sizeDelta.y == 22 &&
            Icons().ElementAt(2).color.g < .2f,
            "disable blood and pulse independently of warning");
        blood.Reset();
        boss.transform.position = new(0, 0, 10.01f);
        Tick();
        check(Icons().Count() == 4 && Active("Label").Any(o => o.GetComponent<Text>().text == "11 米"),
            "no premature ten-metre label or alert");
        boss.transform.position = new(0, 0, 10);
        Tick();
        check(Icons().Count() == 5 && Icons().ElementAt(2).color.g < .2f, "red warning only at ten metres");
        boss.transform.position = new(0, 0, 5.4f);
        Tick();
        check(Icons().Count() == 5 && Active("Label").Any(o => o.GetComponent<Text>().text == "6 米"),
            "no premature five-metre label or blood");
        boss.transform.position = new(0, 0, 5);
        Tick();
        check(Icons().Count() == 8 && Icons().ElementAt(5).color == Color.white &&
            Active("Label").Count(o => o.GetComponent<Text>().text == "5 米") == 2, "blood at 5 m");
        foreach (int direction in new[] { -1, 1 })
        {
            boss.transform.position = new(direction, 2.5f, -3);
            Tick();
            var skull = Icons().ElementAt(1).rectTransform.anchoredPosition;
            var mark = Icons().Single(i => i.rectTransform.sizeDelta.x == 30).rectTransform.anchoredPosition;
            check((skull.x - mark.x) * direction == 26, "rear stain faces inward " + direction);
        }
        boss.transform.position = new(0, 0, 5);
        Set(Key.CompassWarnings, 0);
        Tick();
        check(Icons().Count() == 4, "warnings disabled but marker remains");
        Set(Key.CompassBosses, 0);
        Tick();
        check(Icons().Count() == 3, "disabled category removes marker in same frame");
        var ticks = basic.Items.OfType<ToggleSetting>().Single(s => s.Label.Key == "view.Ticks");
        var degrees = basic.Items.OfType<ToggleSetting>().Single(s => s.Label.Key == "view.Degrees");
        var directions = basic.Items.OfType<ToggleSetting>().Single(s => s.Label.Key == "view.Directions");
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
            .SequenceEqual(marks.Select(i => i.sprite)), "regular scale restores the direction and degree layout");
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
            check(settings.RadarView.Mode(key) == (key is Key.Items or Key.Collectables ? IndicatorMode.Off : IndicatorMode.Unobstructed),
                "radar category default " + key);
        var radar = mod.Pages[3].Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.radar").Child;
        var mapBasic = radar.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.basic").Child;
        check(radar.Items.All(s => s.Label.Key != "page.danger") &&
            mapBasic.Items.All(s => s.Label.Key is not ("view.Blood" or "view.Exclamation" or "view.Pulse")),
            "no radar warning options");
        var mapThreshold = (SliderSetting)mapBasic.Items.Single(s => s.Label.Key == "view.height");
        mapThreshold.Change(32);
        check(settings.CompassView.Height == 2.4f && settings.RadarView.Height == 3.7f, "independent height settings");
        var north = (ChoiceSetting)mapBasic.Items.Single(s => s.Label.Key == "radar.orientation");
        var corner = (ChoiceSetting)mapBasic.Items.Single(s => s.Label.Key == "radar.position");
        player.Camera.transform.forward = new(1, 0, 0);
        boss.transform.position = new(5, 0, 0);
        minion.gameObject.SetActive(false);
        Tick();
        var map = GameObject.Widgets.Single(g => g.Name == "Radar");
        IEnumerable<Image> MapIcons() => GameObject.Widgets.Where(o => o.Name == "Symbol" && o.activeInHierarchy &&
            o.transform.IsChildOf(map.transform) && o.transform.Parent.gameObject.Name == "Markers").Select(o => o.GetComponent<Image>());
        check(top.activeInHierarchy && map.activeInHierarchy && MapIcons().Count() == 2 &&
            MapIcons().First().rectTransform.anchoredPosition.x > 0 && MapIcons().First().rectTransform.anchoredPosition.y > 0 &&
            MapIcons().Last().rectTransform.anchoredPosition.y - MapIcons().First().rectTransform.anchoredPosition.y == 25,
            "radar has only center and target, no extra threat effects");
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
            bounds.rect.height / 2 - leftRadar.y - settings.Diameter / 2 - 24 >= SupplyBar.Bottom,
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
        var rings = mapBasic.Items.OfType<ToggleSetting>().Single(s => s.Label.Key == "view.Rings");
        rings.Advance();
        Tick();
        check(Backdrop().SequenceEqual(backdrop.Take(2)) && MapIcons().Count() == 2,
            "toggling measurement rings leaves the rim, player and target");
        rings.Reset();
        Set(Key.Compass, 0);
        var diameter = mapBasic.Items.OfType<SliderSetting>().Single(s => s.Label.Key == "radar.size");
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
        foreach (int size in new[] { 0, diameter.Tick, diameter.Count })
        {
            diameter.Change(size);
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
        diameter.Reset();
        player.Camera.transform.forward = new(1, 0, 0);
        corner.Advance();
        check(settings.Position == Settings.Corner.BottomLeft, "manual radar position remains independent");
        corner.Reset();
        check(settings.Position == Settings.Corner.TopRight, "reset returns the radar to the upper right");
        north.Advance();
        Tick();
        check(!top.activeInHierarchy && map.activeInHierarchy && MapIcons().Count() == 2 &&
            MapIcons().First().rectTransform.localEulerAngles.z == -90 &&
            MapIcons().Last().rectTransform.anchoredPosition.x - MapIcons().First().rectTransform.anchoredPosition.x == 25 &&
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

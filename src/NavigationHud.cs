// SPDX-License-Identifier: AGPL-3.0-only
using Devour.LocalizationAPI;
using Opsive.UltimateCharacterController.UI;
using UnityEngine;
using Callback = UnityEngine.Camera.CameraCallback;
using Delegate = Il2CppSystem.Delegate;
using Detail = Devour.Enhancements.Settings.Detail;

namespace Devour.Enhancements;

// Keep the native HUD coordinate space independently of prompt visibility.
internal sealed partial class NavigationHud : IDisposable
{
    private const float CoveredOpacity = .4f;
    private readonly Player player;
    private readonly Settings settings;
    private readonly Callback render;
    private readonly NavigationTracker tracker = new();
    private readonly NavigationPursuit pursuit;
    private NavigationWorldRoutes world;
    private readonly NavigationLayout layout = new();
    private readonly NavigationArt art = new();
    private readonly string[] directions = new string[8];
    private readonly string[] metres = new string[101];
    private static readonly string[] Numbers = Enumerable.Range(0, 360).Select(i => i.ToString()).ToArray();
    private static readonly string[] Degrees = Numbers.Select(n => n + "°").ToArray();
    private readonly NavigationPings pings = new();
    private NavigationLayer compass, radar, pins;
    private SurvivalMessageMonitor monitor;
    private int lastRender, language = -1;
    private bool failed;
    private static readonly Color Ivory = new(1, .965f, .88f, 1);
    private static readonly Color Brass = new(1, .79f, .48f, 1);

    internal NavigationHud(Player player, Settings settings)
    {
        this.player = player;
        this.settings = settings;
        pursuit = new NavigationPursuit(settings);
        render = (Action<Camera>)Draw;
        Camera.onPreRender = Delegate.Combine(Camera.onPreRender, render).Cast<Callback>();
    }

    private bool Ready()
    {
        var owner = player.Owner;
        if (!player.CanDisplayIndicators || !player.Camera ||
            !player.Camera.isActiveAndEnabled || string.IsNullOrEmpty(LocalizationApi.CurrentLanguage)) return false;
        var match = owner.m_Survival;
        if (match && (match.m_endingPlaying || match.m_startingToPlayFailEnding)) return false;
        var ui = owner.gameUI;
        if (!ui || ui.UIOpen() || !ui.messageMonitorCanvasGroup || Visible(ui.introModalCanvasGroup) ||
            Visible(ui.introTextModalCanvasGroup) || Visible(ui.loadingMenuCanvasGroup)) return false;
        // Prompts may be hidden independently. Our layers are siblings of the prompt.
        var parent = ui.messageMonitorCanvasGroup.transform.parent;
        return parent && parent.gameObject.activeInHierarchy;
    }

    private static bool Visible(CanvasGroup group) => group && group.gameObject.activeInHierarchy && group.alpha > .01f;

    internal void Tick()
    {
        bool hud = !failed && (settings.Pings || settings.CenterAllowed || settings.Flag(Key.Compass) || settings.Flag(Key.Radar));
        bool scene = settings.SceneEnabled;
        bool visible = (hud || scene) && Ready();
        pings.Tick(settings.Pings, settings.SharePings, visible, player.Owner);
        pursuit.Diagnostics.Begin(player.Owner, scene && settings.Flag(Key.ScenePursuitRoute), visible);
        pursuit.Tick(player, visible, Time.unscaledTime);
        if (scene && visible)
            world ??= new NavigationWorldRoutes(player, settings, pursuit, Ready);
        if (!scene && world != null)
        {
            world.Dispose();
            world = null;
        }
        world?.Restore();
        if (!visible || !hud) { Hide(); return; }
        var group = player.Owner.gameUI.messageMonitorCanvasGroup;
        if (!monitor || monitor.gameObject != group.gameObject)
        {
            ReleaseLayers();
            monitor = group.GetComponent<SurvivalMessageMonitor>();
        }
        if (!monitor || Time.frameCount - lastRender > 1) Hide();
    }

    private void Draw(Camera camera)
    {
        if (failed || camera != player.Camera) return;
        try
        {
            if (!monitor || !Ready() || !monitor.transform.parent || !monitor.m_Text || !monitor.m_Text.font)
            {
                Hide();
                return;
            }
            art.BeginDraw();
            var top = settings.CompassView;
            var map = settings.RadarView;
            ulong me = NavigationSampler.Id(player.Owner.entity);
            ulong pursuer = pursuit.Pursuer(me);
            bool drawTop = top.Enabled || pursuer != 0;
            pings.Read(camera, player.Owner, settings.PingWalls, settings.PingDuration);
            bool drawPins = pings.Visible.Count > 0;
            if (!drawTop && !map.Enabled && !drawPins) { Hide(); return; }
            if (!top.Enabled) top = new(default, 0, settings.CompassStyle.Height, settings.WarningRange, settings.BloodRange);
            var parent = monitor.transform.parent;
            if (compass != null && (!compass.Root || compass.Root.parent != parent) ||
                radar != null && (!radar.Root || radar.Root.parent != parent) ||
                pins != null && (!pins.Root || pins.Root.parent != parent)) ReleaseLayers();
            if (drawPins && pins == null) pins = new NavigationLayer(parent, art, "World pings");
            if (drawTop && compass == null)
                compass = new NavigationLayer(parent, art, "Tactical compass");
            if (map.Enabled && radar == null)
                radar = new NavigationLayer(parent, art, "Radar", alignSymbols: true);
            lastRender = Time.frameCount;
            var rect = (drawTop ? compass : map.Enabled ? radar : pins).Root.rect;
            if (rect.width < 320 || rect.height < 200) { Hide(); return; }
            if (language != LocalizationApi.Revision)
            {
                language = LocalizationApi.Revision;
                for (int i = 0; i < directions.Length; i++) directions[i] = Settings.Direction(i);
                string suffix = Settings.Metres;
                for (int i = 0; i < metres.Length; i++) metres[i] = Numbers[i] + suffix;
            }
            var face = LocalizationApi.LanguageFont;
            if (!face) face = monitor.m_Text.font;
            var entities = player.Entities;
            entities.Update(player.Owner, settings.Discovery);
            float now = Time.unscaledTime;
            tracker.Read(entities, player.Owner, camera, top, map, settings.CompassStyle[Detail.Rear], now, pursuer);
            if (tracker.Center is { } center)
                tracker.SetWatching(pursuit.Watching(center.ActorId, me));
            pursuit.Mark(tracker.Compass, player.Owner, true);
            pursuit.Mark(tracker.Radar, player.Owner, false);
            float unit = Math.Clamp(Math.Min(rect.width / 1280, rect.height / 720), .65f, 1.55f);
            if (drawPins) DrawPins(face, rect.width, rect.height, unit);
            else pins?.Hide();
            if (top.Enabled || tracker.Center.HasValue) DrawCompass(face, rect.width, rect.height, unit, now);
            else compass?.Hide();
            if (map.Enabled) DrawRadar(face, rect.width, rect.height, unit, now, map.Range, top.Enabled);
            else radar?.Hide();
        }
        catch (Exception error)
        {
            failed = true;
            ReleaseLayers();
            Plugin.LogError(error);
        }
    }

    private void DrawCompass(Font face, float width, float height, float unit, float now)
    {
        var style = settings.CompassStyle;
        float range = settings[Key.CompassDistance];
        float span = Math.Min(720, width * .57f / unit);
        float origin = height * .5f - 33 * unit;
        compass.Begin(face, monitor.m_Text.fontStyle, 0, origin, unit);
        bool ticks = style[Detail.Ticks], names = style[Detail.Directions], degrees = style[Detail.Degrees];
        if (settings.Flag(Key.Compass) && (ticks || names || degrees))
        {
            if (ticks)
            {
                compass.Image(Glyph.Smudge, 0, 0, span + 64, 27, new Color(.04f, .03f, .02f, .69f), background: true);
                compass.Image(Glyph.Streak, 0, -3, span + 48, 8, new Color(.96f, .91f, .8f, .84f), background: true);
            }
            // On narrow canvases put numbers in the diagonal slots.
            // Otherwise direction labels would replace every degree label.
            bool compact = span < 510;
            int first = (int)MathF.Ceiling((tracker.Yaw - 90) / 5);
            for (int i = first; i <= first + 36; i++)
            {
                float angle = i * 5 - tracker.Yaw;
                if (angle > 90) break;
                int heading = (i * 5 + 360) % 360;
                float x = angle * (span / 180);
                bool cardinal = heading % 45 == 0;
                float fade = Math.Clamp((100 - Math.Abs(angle)) / 18, 0, 1);
                if (ticks)
                {
                    // Vary the cut, never the bearing. Tie each mark to its
                    // compass heading so it cannot flicker when crossing north.
                    int cut = heading / 5 % 4;
                    bool major = heading % 15 == 0;
                    float size = (cardinal ? 11 : major ? 8 : 4.5f) + .5f * cut;
                    float weight = cardinal ? 4.5f : major ? 3.3f : 2.3f;
                    float opacity = (cardinal ? 1 : major ? .85f : .63f) * fade;
                    compass.Image(Glyph.Tick, x, -4 + size * .5f, weight, size,
                        new Color(1, .95f, .84f, opacity), cut * 4 - 6, background: true);
                }
                if (names && cardinal && (!compact || !degrees || heading % 90 == 0))
                    compass.Label(directions[heading / 45], x, 16, 44, 16, new Color(1, .965f, .88f, fade));
                else if (degrees && heading % (compact ? 45 : 30) == 0)
                    compass.Label(Degrees[heading], x, 14, 39, 12, new Color(.94f, .9f, .82f, .82f * fade));
            }
            compass.Image(Glyph.Pointer, 0, -5, 14, 13, Brass);
        }
        bool distances = style[Detail.Distances];
        const float rowY = -44;
        if (settings.PingCompass && settings.Flag(Key.Compass))
            foreach (var ping in pings.Visible)
            {
                var b = Bearing.From(player.Owner.transform.position, ping.Point, tracker.Yaw);
                float x = Math.Clamp(b.Angle / 180, -.5f, .5f) * span;
                compass.Image(Glyph.Ping, x, rowY, 14, 17, ping.Color);
                if (Math.Abs(b.Angle) > 90)
                    compass.Image(Glyph.Chevron, x + Math.Sign(b.Angle) * 12, rowY, 9, 9,
                        ping.Color, -90 * Math.Sign(b.Angle));
            }
        layout.Compass(tracker.Compass, span, range, style[Detail.Scale]);
        // Later siblings render on top, so draw high-priority targets last.
        for (int i = layout.Markers.Count - 1; i >= 0; i--)
        {
            var item = layout.Markers[i];
            var marker = item.Marker;
            float x = item.X, y = rowY;
            var tint = MarkerColor(marker, style, now, range);
            // Extend below the scale so nearby bearings remain readable under the center pointer.
            if (ticks) compass.Image(Glyph.Tick, x, -10, 3, 14, tint, background: true);
            float size = item.IconSize;
            if (item.Covered) tint = new Color(tint.r, tint.g, tint.b, tint.a * CoveredOpacity);
            float side = marker.Kind == Key.Bosses || item.Edge > 0 ? -1 : 1;
            bool dripping = marker.Warning == Danger.Immediate;
            Symbol(compass, marker, x, y, size, tint, side, now);
            float arrowScale = Math.Min(1, size / 19);
            float margin = (marker.Kind == Key.Bosses ? 41 : 36) - (1 - arrowScale) * 14;
            if (item.Edge != 0)
                compass.Image(Glyph.Chevron, x + margin * item.Edge, y, 14 * arrowScale, 15 * arrowScale, tint, -90 * item.Edge);
            HeightArrow(compass, marker, x, y, size, tint, arrowScale);
            float below = marker.Arrow < 0 ? 15 * arrowScale : 0;
            if (distances)
                compass.Label(metres[Math.Clamp(marker.DisplayMetres, 0, metres.Length - 1)],
                    x, y - 21 - below, 46, 12, tint);
            if (marker.ChasedName != null)
                compass.Label(marker.ChasedName, x, y - (dripping ? 54 : (distances ? 35 : 21) + below),
                    106, 13, new Color(1, .82f, .75f, tint.a));

        }
        if (tracker.Center is { } center)
        {
            float size = NavigationArt.MarkerSize(center, 19, range, style[Detail.Scale]);
            var color = MarkerColor(center, style, now, range);
            Symbol(compass, center, 0, -origin / unit, size, color, 1, now);
            HeightArrow(compass, center, 0, -origin / unit, size, color, Math.Min(1, size / 19));
        }
        compass.End();
    }

    private static void HeightArrow(NavigationLayer layer, Marker marker, float x, float y,
        float size, Color tint, float scale, float width = 12, float arrowOffset = 7)
    {
        if (marker.Arrow == 0) return;
        layer.Image(Glyph.Chevron, x, y + (size * .5f + arrowOffset * scale) * marker.Arrow, width * scale, 10 * scale, tint,
            marker.Arrow > 0 ? 0 : 180);
    }

    private static void Symbol(NavigationLayer layer, Marker marker, float x, float y, float size,
        Color tint, float side, float now, float teammateScale = 1)
    {
        layer.Image(NavigationArt.For(marker), x, y, size, size, tint);
        if (marker.Targeted)
            layer.Image(Glyph.Reticle, x + side * 25 * teammateScale, y, 17 * teammateScale, 17 * teammateScale, new Color(1, .08f, .1f, tint.a));
        if (marker.Kind != Key.Bosses) return;
        const float scale = .5f, rise = 8;
        float badgeX = x + size * .5f + 9;
        if (marker.Watching || marker.ChasingMe)
        {
            float eyeY = y + rise;
            if (marker.ChasingMe)
                layer.Image(Glyph.PursuitReticle, badgeX, eyeY, 30 * scale, 30 * scale, new Color(1, .08f, .1f, tint.a));
            if (marker.Watching)
                layer.Image(Glyph.Eye, badgeX, eyeY, 18 * scale, 16 * scale, new Color(1, .79f, .35f, tint.a));
        }
        if (marker.Warning != Danger.None)
            Alert(layer, marker.Warning == Danger.Immediate, badgeX, y - rise, scale, now);
    }

    private Color MarkerColor(Marker marker, Settings.ViewStyle style, float now, float range)
    {
        var tint = settings.Tint(marker.Kind);
        float alpha = style[Detail.Fade] ? marker.Bearing.Weight(range).Alpha : 1;
        if (marker.Down) alpha *= .76f + .24f * MathF.Cos(now * 6);
        return new Color(tint.r, tint.g, tint.b, alpha);
    }

    private static void Alert(NavigationLayer layer, bool dripping, float x, float y, float scale, float now)
    {
        if (dripping)
        {
            // Draw the stain over the two necks so that they meet the wet edge
            // without an outline cutting across the join.
            float phase = now % 1;
            Drip(layer, x + 1.35f * scale, y - 8 * scale, phase, scale);
            Drip(layer, x - 5.7f * scale, y - 6 * scale, (phase + .46f) % 1, .70f * scale);
            layer.Image(Glyph.Bloodstain, x, y, 30 * scale, 30 * scale, new Color(.91f, .025f, .06f, 1));
        }
        float pulse = MathF.Sin(now * 8);
        float size = dripping ? 17 + 2 * pulse : 22 + 3 * pulse;
        layer.Image(Glyph.Warning, x, dripping ? y : y + 2 * scale, size * scale, size * scale,
            dripping ? Color.white : new Color(1, .14f, .12f, 1));
    }

    private static void Drip(NavigationLayer layer, float x, float y, float phase, float scale)
    {
        // Build up, stretch, then detach and accelerate. Keep full contrast
        // until the end of the fall.
        float grow = Math.Min(phase / .58f, 1);
        float fall = Math.Max(0, (phase - .58f) / .42f);
        float length = (7 + 14 * grow) * scale;
        float width = (7 + 7.5f * grow) * scale;
        float height = length - 8 * fall * scale;
        float center = y - length + height * .5f - (4 * fall + 10 * fall * fall) * scale;
        float alpha = Math.Clamp((1 - phase) / .15f, 0, 1);
        layer.Image(Glyph.Drop, x, center, width, height, new Color(1, .055f, .07f, alpha));
    }

    private void DrawPins(Font face, float width, float height, float unit)
    {
        pins.Begin(face, monitor.m_Text.fontStyle, 0, 0, unit);
        foreach (var ping in pings.Visible)
        {
            var screen = player.Camera.WorldToViewportPoint(ping.Point);
            if (screen.z <= 0 || screen.x is < 0 or > 1 || screen.y is < 0 or > 1) continue;
            float x = (screen.x - .5f) * width / unit;
            float y = (screen.y - .5f) * height / unit;
            pins.Image(Glyph.Ping, x, y + 14, 24, 29, ping.Color);
            int distance = (int)MathF.Round(MathF.Sqrt((ping.Point - player.Owner.transform.position).sqrMagnitude));
            pins.Label(distance is >= 0 and <= 100 ? metres[distance] : distance + Settings.Metres,
                x, y + 39, 80, 14, ping.Color);
        }
        pins.End();
    }

    private void Hide()
    {
        pins?.Hide();
        compass?.Hide();
        radar?.Hide();
        tracker.Clear();
    }

    private void ReleaseLayers()
    {
        pins?.Dispose();
        pins = null;
        compass?.Dispose();
        radar?.Dispose();
        radar = null;
        compass = null;
        tracker.Clear();
    }

    public void Dispose()
    {
        Camera.onPreRender = Delegate.Remove(Camera.onPreRender, render)?.Cast<Callback>();
        world?.Dispose();
        world = null;
        pings.Dispose();
        pursuit.Dispose();
        ReleaseLayers();
        art.Dispose();
    }
}

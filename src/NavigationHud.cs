// SPDX-License-Identifier: AGPL-3.0-only
using Devour.LocalizationAPI;
using Opsive.UltimateCharacterController.UI;
using UnityEngine;
using Callback = UnityEngine.Camera.CameraCallback;
using Delegate = Il2CppSystem.Delegate;
using Detail = Devour.Enhancements.Settings.Detail;

namespace Devour.Enhancements;

// The normal HUD owns the coordinate space, not an extra camera or canvas.
internal sealed partial class NavigationHud : IDisposable
{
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
    private NavigationLayer compass, radar;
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
        if (!ProgressSource.Ready(owner) || owner.purgatoryState?.Active == true || !player.Camera ||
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
        bool hud = !failed && (settings.Flag(Key.Compass) || settings.Flag(Key.Radar));
        bool scene = settings.SceneEnabled;
        bool visible = (hud || scene) && Ready();
        pursuit.Diagnostics.Begin(player.Owner, scene && settings.Flag(Key.ScenePursuitRoute), visible);
        pursuit.Tick(visible, Time.unscaledTime);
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
            var top = settings.CompassView;
            var map = settings.RadarView;
            if (!top.Enabled && !map.Enabled) { Hide(); return; }
            var parent = monitor.transform.parent;
            if (compass != null && (!compass.Root || compass.Root.parent != parent) ||
                radar != null && (!radar.Root || radar.Root.parent != parent)) ReleaseLayers();
            if (top.Enabled && compass == null)
            {
                compass = new NavigationLayer(parent, art, "Tactical compass");
                compass.Root.SetSiblingIndex(monitor.transform.GetSiblingIndex());
            }
            if (map.Enabled && radar == null)
            {
                radar = new NavigationLayer(parent, art, "Radar");
                radar.Root.SetSiblingIndex(monitor.transform.GetSiblingIndex());
            }
            lastRender = Time.frameCount;
            var rect = (top.Enabled ? compass : radar).Root.rect;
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
            tracker.Read(entities, player.Owner, camera, top, map, settings.CompassStyle[Detail.Rear], now);
            pursuit.Mark(tracker.Compass, player.Owner, true);
            pursuit.Mark(tracker.Radar, player.Owner, false);
            float unit = Math.Clamp(Math.Min(rect.width / 1280, rect.height / 720), .65f, 1.55f);
            if (top.Enabled) DrawCompass(face, rect.width, rect.height, unit, now);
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
        float span = Math.Min(720, width * .57f / unit);
        float origin = height * .5f - 33 * unit;
        var banner = player.Owner.gameUI.goatCountCanvasGroup;
        if (Visible(banner))
        {
            var rect = banner.transform.TryCast<RectTransform>();
            // The top-anchored 128-unit banner includes a 180-unit glow.
            if (rect)
                origin -= Math.Max(0, rect.rect.height * rect.localScale.y * (180f / 128) - rect.anchoredPosition.y);
        }
        compass.Begin(face, monitor.m_Text.fontStyle, 0, origin, unit);
        bool ticks = style[Detail.Ticks], names = style[Detail.Directions], degrees = style[Detail.Degrees];
        if (ticks || names || degrees)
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
        bool blood = style[Detail.Blood], exclamation = style[Detail.Exclamation];
        bool center = settings.Flag(Key.CompassCenterWarning);
        bool pursuitMarks = settings.Flag(Key.CompassPursuit);
        layout.Compass(tracker.Compass, span, distances, blood);
        foreach (var item in layout.Markers)
        {
            var marker = item.Marker;
            float x = item.X, y = item.Y - 26;
            var tint = MarkerColor(marker, style, now);
            float size = NavigationArt.MarkerSize(marker, 19, unit, style[Detail.Scale]);
            float side = item.Edge > 0 ? -1 : 1;
            bool dripping = blood && marker.Warning == Danger.Immediate;
            bool showAlert = dripping || exclamation && marker.Warning != Danger.None;
            bool claws = marker.ChasingMe && pursuitMarks;
            float offset = side * (dripping ? (claws ? 39 : 26) : (claws ? 29 : 18));
            Symbol(x, y, claws);
            if (center && marker.ChasingMe && showAlert)
            {
                // Same glyphs, size, side and animation phase. The group, not
                // the skull alone, is centred in the game's HUD coordinates.
                Symbol(-offset * .5f, -origin / unit, claws);
                center = false;
            }
            if (marker.Targeted) Reticle(compass, x, y, size, tint.a);
            float margin = claws ? 28 : marker.Targeted ? 24 : 17;
            if (item.Edge != 0)
                compass.Image(Glyph.Chevron, x + margin * item.Edge, y, 14, 15, tint, -90 * item.Edge);
            if (style[Detail.Arrows] && marker.Arrow != 0)
            {
                bool paired = item.Edge != 0 && (showAlert || item.Count > 1);
                float arrowX = item.Edge == 0 ? 2 - margin : paired ? 0 : side * (margin - 2);
                compass.Image(Glyph.Chevron, x + arrowX, y + (paired ? 15 : 2) * marker.Arrow,
                    12, 10, tint, marker.Arrow > 0 ? 0 : 180);
            }
            if (distances)
                compass.Label(metres[Math.Clamp(marker.DisplayMetres, 0, metres.Length - 1)],
                    x, y - 21, 46, 12, new Color(.97f, .95f, .89f, tint.a));
            if (item.Count > 1 && style[Detail.Counts])
                compass.Label(Numbers[Math.Min(item.Count, 359)], x + 14 * side, y + 6, 20, 12, Ivory);
            if (marker.ChasedName != null)
                compass.Label(marker.ChasedName, x, y - (dripping ? 49 : distances ? 35 : 21),
                    106, 13, new Color(1, .82f, .75f, tint.a));

            void Symbol(float left, float top, bool pursuitClaws)
            {
                compass.Image(NavigationArt.For(marker), left, top, size, size, tint);
                if (pursuitClaws)
                    compass.Image(Glyph.Claws, left, top, size * 2, size * 1.46f, new Color(1, .06f, .09f, tint.a));
                if (showAlert) Alert(style, dripping, left + offset, top, now);
            }
        }
        compass.End();
    }

    private static void Reticle(NavigationLayer layer, float x, float y, float size, float alpha)
    {
        float diameter = Math.Max(20, size * 1.58f);
        layer.Image(Glyph.Reticle, x, y, diameter, diameter, new Color(1, .08f, .1f, alpha));
    }

    private Color MarkerColor(Marker marker, Settings.ViewStyle style, float now)
    {
        var tint = settings.Tint(marker.Kind);
        float alpha = style[Detail.Fade] ? marker.Bearing.Weight().Alpha : 1;
        if (marker.Down && style[Detail.Down]) alpha *= .76f + .24f * MathF.Cos(now * 6);
        return new Color(tint.r, tint.g, tint.b, alpha);
    }

    private void Alert(Settings.ViewStyle style, bool dripping, float x, float y, float now)
    {
        if (dripping)
        {
            // Draw the stain over the two necks so that they meet the wet edge
            // without an outline cutting across the join.
            float phase = now % 1;
            Drip(x + 1.35f, y - 8, phase, 1);
            Drip(x - 5.7f, y - 6, (phase + .46f) % 1, .70f);
            compass.Image(Glyph.Bloodstain, x, y, 30, 30, new Color(.91f, .025f, .06f, 1));
        }
        if (!style[Detail.Exclamation]) return;
        float pulse = style[Detail.Pulse] ? MathF.Sin(now * 8) : 0;
        float size = dripping ? 17 + 2 * pulse : 22 + 3 * pulse;
        compass.Image(Glyph.Warning, x, dripping ? y : y + 2, size, size,
            dripping ? Color.white : new Color(1, .14f, .12f, 1));
    }

    private void Drip(float x, float y, float phase, float scale)
    {
        // Build up, stretch, then detach and accelerate. Keep full contrast
        // until the end of the fall, including when the warning mark is off.
        float grow = Math.Min(phase / .58f, 1);
        float fall = Math.Max(0, (phase - .58f) / .42f);
        float length = (7 + 14 * grow) * scale;
        float width = (7 + 7.5f * grow) * scale;
        float height = length - 8 * fall * scale;
        float center = y - length + height * .5f - (4 * fall + 10 * fall * fall) * scale;
        float alpha = Math.Clamp((1 - phase) / .15f, 0, 1);
        compass.Image(Glyph.Drop, x, center, width, height, new Color(1, .055f, .07f, alpha));
    }

    private void Hide()
    {
        compass?.Hide();
        radar?.Hide();
        tracker.Clear();
    }

    private void ReleaseLayers()
    {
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
        pursuit.Dispose();
        ReleaseLayers();
        art.Dispose();
    }
}

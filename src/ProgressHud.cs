// SPDX-License-Identifier: AGPL-3.0-only
using Devour.LocalizationAPI;
using Il2CppInterop.Runtime;
using Opsive.UltimateCharacterController.UI;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Callback = UnityEngine.Camera.CameraCallback;
using Delegate = Il2CppSystem.Delegate;

namespace Devour.Enhancements;

// A sibling of Message Monitor. Its fade, visibility and fill values belong to
// the game. Only the two Image objects are copied, never the monitor script.
internal sealed class ProgressHud : IDisposable
{
    private readonly Player player;
    private readonly Settings settings;
    private readonly ProgressSource source;
    private readonly ProgressLayout layout = new();
    private readonly ProgressBodies bodies = new();
    private readonly List<Ring> rings = new();
    private readonly List<Pending> pending = new();
    private enum Layer { Monster, Other, Self }
    private readonly record struct Pending(Vector2 Position, ProgressValue Value, Layer Layer, float DistanceSquared, int Id);
    private readonly Callback render;
    private SurvivalMessageMonitor monitor;
    private RectTransform root;
    private float nextRead;
    private int used, lastRender;
    private bool failed;

    internal ProgressHud(Player player, Settings settings)
    {
        this.player = player;
        this.settings = settings;
        Owner = player.Owner;
        source = new ProgressSource(settings);
        render = (Action<Camera>)Draw;
        // Project after the game's camera and any third-person pre-cull offset.
        Camera.onPreRender = Delegate.Combine(Camera.onPreRender, render).Cast<Callback>();
    }

    internal NolanBehaviour Owner { get; private set; }

    internal void Tick()
    {
        // A host can keep reporting its AI timers while its own menu is open
        // or its local HUD is disabled.
        if (Owner != player.Owner)
        {
            Owner = player.Owner;
            ReleaseCanvas();
            nextRead = 0;
        }
        if (!failed && Time.unscaledTime >= nextRead)
        {
            nextRead = Time.unscaledTime + 1f / 30;
            source.Read(Owner);
            if (source.Self.Count == 0 && source.Targets.Count == 0) Hide();
        }
        var ui = Owner ? Owner.gameUI : null;
        if (failed || (!settings.AnyProgress && !SurvivalTools.RescueProgress(Owner).HasValue)) { Hide(); return; }
        if (!ui) { Hidden("no-ui"); return; }
        if (!player.Camera || !player.Camera.isActiveAndEnabled) { Hidden("camera-inactive"); return; }
        if (!player.CanDisplayIndicators) { Hidden("player-unavailable"); return; }
        if (ui.UIOpen()) { Hidden("menu-open"); return; }
        if (!ui.messageMonitorCanvasGroup || string.IsNullOrEmpty(LocalizationApi.CurrentLanguage))
        {
            Hidden("ui-not-ready");
            return;
        }
        if (!monitor || monitor.gameObject != ui.messageMonitorCanvasGroup.gameObject)
        {
            ReleaseCanvas();
            monitor = ui.messageMonitorCanvasGroup.GetComponent<SurvivalMessageMonitor>();
        }
        if (!monitor || !monitor.m_LongInteractIcon || !monitor.m_LongInteractIconBG || !monitor.m_Text ||
            !monitor.m_Text.font || !monitor.transform.parent) Hidden("monitor-unavailable");
        else if (Time.frameCount - lastRender > 1) Hidden("no-camera-render");
    }

    private void Hidden(string reason)
    {
        foreach (var target in source.Targets) target.Trace?.Hud(reason);
        Hide();
    }

    private void Draw(Camera camera)
    {
        if (failed || (!settings.AnyProgress && !SurvivalTools.RescueProgress(Owner).HasValue) || camera != player.Camera || !monitor || !Owner ||
            (source.Self.Count == 0 && source.Targets.Count == 0)) return;
        try
        {
            var ui = Owner.gameUI;
            if (!ui || !player.CanDisplayIndicators || ui.UIOpen() || !monitor.m_LongInteractIcon ||
                !monitor.m_LongInteractIconBG || !monitor.m_Text || !monitor.m_Text.font ||
                !monitor.transform.parent || string.IsNullOrEmpty(LocalizationApi.CurrentLanguage))
            {
                Hide();
                return;
            }
            if (!root)
            {
                rings.Clear();
                used = 0;
                root = Rect(monitor.transform.parent, "Action progress");
                HudOrder.Progress.Attach(root);
                root.anchorMin = Vector2.zero;
                root.anchorMax = Vector2.one;
                root.sizeDelta = root.anchoredPosition = Vector2.zero;
            }
            lastRender = Time.frameCount;
            var rect = root.rect;
            if (rect.width < 2 * ProgressLayout.Width || rect.height < 3 * ProgressLayout.Height) { Hidden("canvas-too-small"); return; }
            layout.Begin(rect.width, rect.height);
            pending.Clear();
            for (int i = 0; i < source.Self.Count; i++)
                pending.Add(new(layout.Self(i, source.Self.Count), source.Self[i], Layer.Self, 0, i));
            foreach (var target in source.Targets)
            {
                if (!target.Project(camera, Owner.obstaclesLayerMask, bodies, out var viewport, out float distanceSquared)) continue;
                if (!layout.Place(viewport, out var position, target.Monster)) { target.Trace?.Hud("no-space"); continue; }
                pending.Add(new(position, target.Value, target.Monster ? Layer.Monster : Layer.Other,
                    distanceSquared, target.Root.GetInstanceID()));
                target.Trace?.Hud("shown");
            }
            // Pool order is canvas order. Draw distant monsters first, then nearby
            // monsters, teammates/obstacles and finally the local player.
            pending.Sort(static (a, b) =>
            {
                int layer = (int)a.Layer - (int)b.Layer;
                if (layer != 0) return layer;
                int distance = b.DistanceSquared.CompareTo(a.DistanceSquared);
                return distance != 0 ? distance : a.Id.CompareTo(b.Id);
            });
            for (int i = 0; i < pending.Count; i++)
            {
                var item = pending[i];
                Show(i, item.Position, item.Value, item.Layer == Layer.Self);
            }
            Hide(pending.Count);
        }
        catch (Exception ex)
        {
            failed = true;
            ReleaseCanvas();
            source.Dispose();
            Plugin.LogError(ex);
        }
    }

    private void Show(int index, Vector2 position, ProgressValue value, bool self)
    {
        if (index == rings.Count) rings.Add(new Ring(root, monitor));
        var ring = rings[index];
        ring.Display(monitor, position, value, self);
        if (index >= used)
        {
            ring.Root.gameObject.SetActive(true);
            used = index + 1;
        }
    }

    private void Hide(int keep = 0)
    {
        while (used > keep)
        {
            var bar = rings[--used].Root;
            if (bar) bar.gameObject.SetActive(false);
        }
    }

    private static RectTransform Rect(Transform parent, string name)
    {
        var rect = new GameObject(name, Il2CppType.Of<RectTransform>()).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.gameObject.layer = parent.gameObject.layer;
        return rect;
    }

    private sealed class Ring
    {
        internal readonly RectTransform Root;
        private readonly Image fill;
        private readonly Text percent, caption;
        private int revision = -1, shownPercent = -1;
        private ProgressValue last;
        private bool local;

        internal Ring(Transform parent, SurvivalMessageMonitor template)
        {
            Root = Rect(parent, "Progress");
            Root.anchorMin = Root.anchorMax = Vector2.zero;
            Root.sizeDelta = template.m_LongInteractIcon.rectTransform.sizeDelta;
            var bg = ImageCopy(template.m_LongInteractIconBG);
            bg.fillAmount = 1;
            fill = ImageCopy(template.m_LongInteractIcon);
            percent = Label("Amount", 52, 19, 0);
            caption = Label("Action", 152, 18, -42);
        }

        private Image ImageCopy(Image original)
        {
            var copy = Object.Instantiate(original, Root, false);
            copy.gameObject.SetActive(true);
            copy.enabled = true;
            copy.raycastTarget = false;
            return copy;
        }

        private Text Label(string name, int width, int size, int y)
        {
            var rect = Rect(Root, name);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(width, 26);
            rect.anchoredPosition = new Vector2(0, y);
            var text = rect.gameObject.AddComponent<Text>();
            text.raycastTarget = false;
            text.supportRichText = false;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.fontSize = size;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = size;
            text.resizeTextForBestFit = true;
            var edge = rect.gameObject.AddComponent<UnityEngine.UI.Outline>();
            edge.effectColor = new Color(0, 0, 0, .95f);
            edge.effectDistance = new Vector2(1, -1);
            return text;
        }

        internal void Display(SurvivalMessageMonitor template, Vector2 position, ProgressValue value, bool self)
        {
            Root.anchoredPosition = position;
            fill.fillAmount = value.Fraction;
            bool translated = revision != LocalizationApi.Revision;
            if (translated)
            {
                revision = LocalizationApi.Revision;
                var font = LocalizationApi.LanguageFont;
                percent.font = caption.font = font ? font : template.m_Text.font;
            }
            if (translated || local != self)
            {
                local = self;
                Root.localScale = Vector3.one * (self ? 1 : .85f);
            }
            if (translated || value.Kind != last.Kind || value.Staggers != last.Staggers || value.Required != last.Required || value.Estimated != last.Estimated)
            {
                caption.text = value.Kind == ProgressKind.StaggerImmune && value.Required > 0
                    ? value.CountCaption : value.Hint ? "" : value.Caption;
                fill.color = value.Kind switch
                {
                    ProgressKind.Injury => new Color(1, .18f, .18f, 1),
                    ProgressKind.Restraint => new Color(1, .58f, .15f, 1),
                    ProgressKind.StaggerImmune or ProgressKind.CalmDisabled => new Color(1, .18f, .18f, 1),
                    ProgressKind.Peaceful or ProgressKind.Calming or ProgressKind.Rescue => new Color(.25f, 1, .48f, 1),
                    ProgressKind.Calm => new Color(.45f, .85f, 1, 1),
                    ProgressKind.Burn => template.m_LongInteractIcon.color,
                    ProgressKind.Break => new Color(.65f, 1, .55f, 1),
                    _ => throw new ArgumentOutOfRangeException()
                };
            }
            if (value.Hint)
            {
                if (translated || value.Kind != last.Kind) percent.text = value.Caption;
            }
            else if (last.Hint || shownPercent != value.Percent || last.Estimated != value.Estimated)
            {
                shownPercent = value.Percent;
                percent.text = (value.Estimated ? "≈" : "") + shownPercent + "%";
            }
            last = value;
        }
    }

    private void ReleaseCanvas()
    {
        bodies.Clear();
        if (root)
        {
            root.gameObject.SetActive(false);
            Object.Destroy(root.gameObject);
        }
        root = null;
        monitor = null;
        used = 0;
        rings.Clear();
    }

    public void Dispose()
    {
        Camera.onPreRender = Delegate.Remove(Camera.onPreRender, render)?.Cast<Callback>();
        source.Dispose();
        ReleaseCanvas();
    }
}

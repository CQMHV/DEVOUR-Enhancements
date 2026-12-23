// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

// Reuse canvas nodes, only writing changed values across the IL2CPP boundary.
internal sealed class NavigationLayer : IDisposable
{
    private sealed class Node
    {
        internal readonly RectTransform Rect;
        internal readonly Image Image;
        internal readonly Text Text;
        private readonly UnityEngine.UI.Outline edge;
        private bool active;
        private float x, y, width, height, rotation;
        private Color color;
        private Sprite symbol;
        private Font face;
        private FontStyle style;
        private string value;
        private int size;

        internal Node(Transform parent, bool text, bool outline)
        {
            Rect = MakeRect(parent, text ? "Label" : "Symbol");
            Rect.anchorMin = Rect.anchorMax = new Vector2(.5f, .5f);
            if (text)
            {
                Text = Rect.gameObject.AddComponent<Text>();
                Text.supportRichText = Text.raycastTarget = false;
                Text.alignment = TextAnchor.MiddleCenter;
                Text.resizeTextForBestFit = true;
                Text.resizeTextMinSize = 8;
            }
            else
            {
                Image = Rect.gameObject.AddComponent<Image>();
                Image.raycastTarget = false;
            }
            if (outline)
            {
                edge = Rect.gameObject.AddComponent<UnityEngine.UI.Outline>();
                edge.effectColor = new Color(0, 0, 0, .93f);
                edge.effectDistance = new Vector2(1, -1);
            }
        }

        internal void Place(float left, float top, float w, float h, Color tint, float turn = 0)
        {
            if (!active) { Rect.gameObject.SetActive(true); active = true; }
            if (x != left || y != top) Rect.anchoredPosition = new Vector2(x = left, y = top);
            if (width != w || height != h) Rect.sizeDelta = new Vector2(width = w, height = h);
            if (rotation != turn) Rect.localEulerAngles = new Vector3(0, 0, rotation = turn);
            if (color != tint)
            {
                if (Text is not null) Text.color = tint;
                else Image.color = tint;
                if (edge is not null && Dark(color) != Dark(tint))
                    edge.effectColor = Dark(tint) ? new Color(1, 1, 1, .8f) : new Color(0, 0, 0, .93f);
                color = tint;
            }
        }

        private static bool Dark(Color tint) => tint.a > 0 && Math.Max(tint.r, Math.Max(tint.g, tint.b)) < .32f;

        internal void SetSymbol(Glyph icon, NavigationArt art)
        {
            var sprite = art.Get(icon);
            if (ReferenceEquals(symbol, sprite)) return;
            Image.sprite = sprite;
            symbol = sprite;
        }

        internal void SetLabel(string caption, Font font, FontStyle weight, int pixels)
        {
            if (face != font) Text.font = face = font;
            if (style != weight) Text.fontStyle = style = weight;
            if (size != pixels) Text.fontSize = Text.resizeTextMaxSize = size = pixels;
            if (value != caption) Text.text = value = caption;
        }

        internal void Hide() { Rect.gameObject.SetActive(false); active = false; }
    }

    private sealed class Pool(Transform parent, bool text, bool outline)
    {
        private readonly List<Node> nodes = new();
        private int used, next;
        internal Node Take()
        {
            if (next == nodes.Count) nodes.Add(new Node(parent, text, outline));
            return nodes[next++];
        }
        internal void End()
        {
            while (used > next) nodes[--used].Hide();
            used = next;
            next = 0;
        }
    }

    internal readonly RectTransform Root;
    private readonly Pool backdrop, symbols, labels;
    private readonly NavigationArt art;
    private float unit, labelUnit, originX, originY;
    private Font face;
    private FontStyle style;
    private bool visible;
    private readonly bool alignSymbols;

    internal NavigationLayer(Transform parent, NavigationArt art, string name, bool alignSymbols = false)
    {
        this.art = art;
        this.alignSymbols = alignSymbols;
        Root = MakeRect(parent, name);
        HudOrder.Navigation.Attach(Root);
        backdrop = new(MakeRect(Root, "Background"), false, false);
        symbols = new(MakeRect(Root, "Markers"), false, true);
        labels = new(MakeRect(Root, "Labels"), true, true);
        Root.gameObject.SetActive(false);
    }

    private static RectTransform MakeRect(Transform parent, string name)
    {
        var rect = new GameObject(name, Il2CppType.Of<RectTransform>()).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.gameObject.layer = parent.gameObject.layer;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.anchoredPosition = rect.sizeDelta = Vector2.zero;
        return rect;
    }

    internal void Begin(Font font, FontStyle weight, float x, float y, float scale, float? textScale = null)
    {
        if (!visible) { Root.gameObject.SetActive(true); visible = true; }
        face = font;
        style = weight;
        originX = x;
        originY = y;
        unit = scale;
        labelUnit = textScale ?? scale;
    }

    internal float DotSize(float size) => EvenPixels(size * unit) / unit;

    internal static float EvenPixels(float pixels) =>
        2 * MathF.Max(1, MathF.Round(pixels / 2, MidpointRounding.AwayFromZero));

    internal void Image(Glyph icon, float x, float y, float w, float h, Color color, float turn = 0, bool background = false)
    {
        var node = (background ? backdrop : symbols).Take();
        node.SetSymbol(icon, art);
        // Align after canvas scaling so even and odd sprite widths share a symmetry axis.
        float center = originX + x * unit;
        float width = w * unit, height = h * unit;
        if (alignSymbols && !background)
        {
            center = MathF.Round(center);
            if (icon is Glyph.Dot or Glyph.Chevron)
            {
                width = EvenPixels(width);
                if (icon == Glyph.Dot) height = width;
            }
        }
        node.Place(center, originY + y * unit, width, height, color, turn);
    }

    internal void Label(string text, float x, float y, float width, int size, Color color)
    {
        var node = labels.Take();
        node.SetLabel(text, face, style, Math.Max(9, (int)MathF.Round(size * labelUnit)));
        node.Place(originX + x * unit, originY + y * unit, width * labelUnit, (size + 6) * labelUnit, color);
    }

    internal void End()
    {
        backdrop.End();
        symbols.End();
        labels.End();
    }

    internal void Hide()
    {
        if (visible && Root) Root.gameObject.SetActive(false);
        visible = false;
    }

    public void Dispose()
    {
        Hide();
        if (Root) Object.Destroy(Root.gameObject);
    }
}

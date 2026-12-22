// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;
using static System.MathF;

namespace Devour.Enhancements;

internal enum Glyph
{
    Skull, LockedSkull, Horns, Person, Cross, InvertedPentagram, Key, Satchel, Star,
    Chevron, Warning, Bloodstain, Drop, Player, Tick, Pointer,
    Smudge, Streak, Shade, Rim, RangeArc, Eye, PursuitReticle, Reticle, RouteStroke, SearchGoal, Ping
}

// Small alpha masks. Symbols remain distinguishable in monochrome and use
// the same geometry in both displays, independent of language font coverage.
internal sealed class NavigationArt : IDisposable
{
    private readonly Dictionary<Glyph, (Sprite Sprite, Texture2D Texture)> assets = new();

    // Unity can unload native assets while the HUD is detached between scenes.
    // Validate each glyph at most once per draw, even for repeated map symbols.
    private readonly HashSet<Glyph> checkedGlyphs = new();
    internal void BeginDraw() => checkedGlyphs.Clear();

    internal static Glyph For(Marker marker) => marker.Kind switch
    {
        Key.Bosses => marker.ChasingMe ? Glyph.LockedSkull : Glyph.Skull, Key.Minions => Glyph.Horns,
        Key.Teammates => marker.Down ? Glyph.Cross : Glyph.Person,
        Key.Offerings => Glyph.InvertedPentagram, Key.Keys => Glyph.Key,
        Key.Items => Glyph.Satchel, _ => Glyph.Star
    };

    internal static float MarkerSize(Marker marker, float nominal, float unit, bool scale)
    {
        float size = scale ? nominal * marker.Bearing.Weight().Scale : nominal;
        // At smaller sizes the crossing lines merge with the outer circle.
        return marker.Kind == Key.Offerings ? Max(size, 14 / unit) : size;
    }

    internal Sprite Get(Glyph icon)
    {
        if (assets.TryGetValue(icon, out var saved))
        {
            if (!checkedGlyphs.Add(icon) || (saved.Sprite && saved.Texture)) return saved.Sprite;
            assets.Remove(icon);
            if (saved.Sprite) Object.Destroy(saved.Sprite);
            if (saved.Texture) Object.Destroy(saved.Texture);
        }
        var (width, height) = icon switch
        {
            Glyph.Smudge or Glyph.Streak => (1024, 16),
            Glyph.Shade or Glyph.Rim or Glyph.RangeArc => (256, 256),
            Glyph.Tick => (16, 64),
            Glyph.RouteStroke => (16, 16),
            _ => (64, 64)
        };
        var pixels = new Color[width * height];
        bool brush = icon is Glyph.Smudge or Glyph.Streak or Glyph.Shade or Glyph.Rim or Glyph.RangeArc;
        bool worn = icon is Glyph.Skull or Glyph.Horns or Glyph.Person or Glyph.Cross or Glyph.Satchel
            or Glyph.Star or Glyph.Key or Glyph.Player;
        uint seed = 31;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float u = (x + .5f) * 2 / width - 1;
                float v = (y + .5f) * 2 / height - 1;
                seed = unchecked(1664525 * seed + 1013904223);
                float grain = (seed >> 24) / 255f;
                float alpha = brush ? NavigationBrush.Coverage(icon, u, v, grain)
                    : Math.Clamp(.5f - Shape(icon, u, v) * width * .5f, 0, 1);
                if (worn && alpha > 0)
                {
                    // Short dry-brush scratches, kept out of the ritual circle
                    // and warning marks so even the smaller strokes stay solid.
                    float scrape = Max(0, Sin(31 * v - 13 * u) + .45f * Cos(17 * u + 5 * v) - .85f);
                    alpha *= .86f + .14f * grain - .72f * scrape;
                }
                pixels[y * width + x] = new Color(1, 1, 1, alpha);
            }
        bool mips = icon is not (Glyph.Smudge or Glyph.Streak);
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, mips);
        try
        {
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.SetPixels(new Il2CppStructArray<Color>(pixels));
            texture.Apply(mips, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f),
                100, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            assets.Add(icon, (sprite, texture));
            return sprite;
        }
        catch
        {
            Object.Destroy(texture);
            throw;
        }
    }

    internal static float Shape(Glyph icon, float x, float y)
    {
        static float Disk(float u, float v, float radius) => Sqrt(u * u + v * v) - radius;
        static float Box(float u, float v, float w, float h) => Max(Abs(u) - w, Abs(v) - h);
        static float Stroke(float u, float v, float x0, float y0, float x1, float y1)
        {
            float dx = x1 - x0, dy = y1 - y0;
            u -= x0;
            v -= y0;
            float t = Math.Clamp((u * dx + v * dy) / (dx * dx + dy * dy), 0, 1);
            return Disk(u - t * dx, v - t * dy, 0);
        }
        float a = Abs(x);
        switch (icon)
        {
            case Glyph.Ping:
                float bulb = Disk(x, y - .29f, .61f);
                float taper = Max(y - .06f, a - .55f * (y + .94f));
                return Max(Min(bulb, taper), -Disk(x, y - .29f, .26f));
            case Glyph.LockedSkull:
                // Keep all four sight brackets inside the existing boss slot.
                float vertical = Box(a - .89f, Abs(y) - .72f, .095f, .265f);
                float horizontal = Box(a - .72f, Abs(y) - .89f, .265f, .095f);
                return Min(Min(vertical, horizontal), .80f * Shape(Glyph.Skull, x / .80f, y / .80f));
            case Glyph.Skull:
                float head = Disk(x + .04f * y, (y - .20f) * 1.15f, .78f);
                float cheek = Max(a - .65f + .08f * x, Abs(y + .29f) - .18f);
                float teeth = Max(a - .45f, Abs(y + .64f - .05f * x) - .24f);
                float cuts = Box(a - .15f + x * .06f, y + .82f, .056f, .22f);
                float eye = Disk(a - .34f, y - .14f * a, .219f);
                float nose = Max(a + .42f * y, -y - .46f);
                float split = Min(Stroke(x, y, -.34f, .88f, -.16f, .58f),
                    Stroke(x, y, -.16f, .58f, -.27f, .43f)) - .046f;
                return Max(Min(head, Min(cheek, teeth)), -Min(Min(cuts, eye), Min(nose, split)));
            case Glyph.Horns:
                // Curled horns flare out above a narrow, elongated muzzle.
                float horn = Max(Abs(Disk(a - .28f, y - .61f, .50f)) - .18f + .14f * y,
                    Max(.29f - a, Max(-y - .1f, y - .90f)));
                float snout = Max(a - .52f - .43f * y, Max(y - .27f + a * .16f, -y - .92f + .5f * a));
                float sockets = Box(a - .30f, y - .58f * a + .32f, .18f, .113f);
                return Max(Min(snout, horn), -sockets);
            case Glyph.Person:
                float brow = Disk(x - .04f, (y - .45f) * .82f, .35f);
                float collar = Box(x, y, .19f, .30f);
                float shoulders = Max(a + .33f * y - .56f, Max(y + .47f * a, -y - .79f + .15f * x));
                return Min(brow, Min(collar, shoulders));
            case Glyph.Cross:
                return Min(Box(x - y * .05f, y - x * .17f, .26f, .83f),
                    Box(x + .14f * y, y + .04f * x, .83f, .25f));
            case Glyph.InvertedPentagram:
                // Join all five tips on the same circle, one pointing down.
                // Mirroring the two pairs of diagonal strokes keeps the interior open.
                const float radius = .90f;
                const float hiX = .529f, hiY = .728f, loX = .856f, loY = -.278f;
                float leg = Stroke(a, y, 0, -radius, hiX, hiY);
                float diagonal = Min(Stroke(a, y, hiX, hiY, -loX, loY),
                    Stroke(a, y, -hiX, hiY, loX, loY));
                float bar = Stroke(a, y, 0, loY, loX, loY);
                float star = Min(leg, Min(diagonal, bar)) - .073f;
                return Min(star, Abs(Disk(x, y, radius)) - .064f);
            case Glyph.Key:
                float u = (x + y) * .7071f, v = (y - x) * .7071f;
                float ring = Abs(Disk(u - .55f, v, .35f)) - .14f;
                float shaft = Min(Box(u + .42f, v, .57f, .124f), Box(u + .04f, v, .075f, .23f));
                float wards = Min(Box(u + .83f, v - .18f, .115f, .22f), Box(u + .5f, v - .2f, .075f, .14f));
                return Min(ring, Min(shaft, wards));
            case Glyph.Satchel:
                float handle = Max(Box(x, y - .54f, .42f, .26f), -Box(x, y - .52f, .24f, .11f));
                float bag = Max(Box(x, y + .15f - x * .035f, .8f, .59f), a - y - 1.40f);
                float flap = Max(Abs(y - .27f * a + .18f) - .078f, .115f - a);
                return Min(handle, Max(bag, -flap));
            case Glyph.Star:
                float b = Abs(y + .08f * x);
                return Min(Abs(x - .05f * y) + .34f * b - .325f, b + .43f * a - .355f);
            case Glyph.Eye:
                float lid = Abs(Abs(y) + .64f * a * a - .6f) - .093f;
                return Min(Max(lid, a - .98f), Disk(x, y, .29f));
            case Glyph.PursuitReticle:
                float marks = Min(Box(a - .86f, y, .14f, .058f), Box(x, Abs(y) - .86f, .058f, .14f));
                return Min(marks, Abs(Disk(x, y, .78f)) - .054f);
            case Glyph.Reticle:
                float ticks = Min(Box(a - .73f, y, .25f, .068f), Box(x, Abs(y) - .73f, .068f, .25f));
                return Min(ticks, Abs(Disk(x, y, .703f)) - .066f);
            case Glyph.SearchGoal:
                return Abs(Disk(x, y, .72f)) - .155f;
            case Glyph.RouteStroke:
                return Box(x, y, 1, .64f);
            case Glyph.Chevron:
                return Max(Abs(y + .91f * a - .38f + .05f * x) - .33f + .22f * a, a - .89f);
            case Glyph.Warning:
                return Min(Max(Abs(x - .07f * y) - .17f - y * .11f, Abs(y - .31f - x * .24f) - .57f),
                    Disk(x + .04f, y + .64f, .215f));
            case Glyph.Bloodstain:
                // Leave a dense centre behind the warning. Ragged edges and two
                // uneven runs stay visible throughout the falling drops' cycle.
                float angle = Atan2(y, x);
                float rough = .052f * Sin(7 * angle) + .036f * Sin(13 * angle + .4f) + .026f * Cos(23 * angle);
                float stain = Disk(x, (y - .02f) * .95f, .64f + rough);
                stain = Min(stain, Stroke(x, y, .09f, -.36f, .09f, -.84f) - .11f);
                stain = Min(stain, Stroke(x, y, -.38f, -.32f, -.38f, -.65f) - .078f);
                stain = Min(stain, Stroke(x, y, .39f, .35f, .72f, .71f) - .054f);
                stain = Min(stain, Stroke(x, y, -.41f, .12f, -.85f, .32f) - .049f);
                stain = Min(stain, Disk(x + .55f, y - .69f, .095f));
                stain = Min(stain, Disk(x - .82f, y + .14f, .082f));
                return Min(stain, Disk(x + .74f, y + .47f, .062f));
            case Glyph.Drop:
                float neck = Math.Clamp(.76f - y, 0, 1);
                return Min(Disk(x, y + .27f, .64f),
                    Max(a - .126f - .49f * neck * neck, Max(y - .94f, -y - .27f)));
            case Glyph.Player:
                return Max(a + y * .46f - .425f, -y - .12f - .88f * a);
            case Glyph.Tick:
                return Max(Abs(x + .08f * Sin(y * 6)) + y * .17f - .61f, Abs(y + .19f * x) - .84f);
            case Glyph.Pointer:
                return Max(a - .43f * y - .40f, y - .43f - .53f * a);
            default: throw new ArgumentOutOfRangeException(nameof(icon));
        }
    }

    public void Dispose()
    {
        foreach (var asset in assets.Values)
        {
            if (asset.Sprite) Object.Destroy(asset.Sprite);
            if (asset.Texture) Object.Destroy(asset.Texture);
        }
        assets.Clear();
    }
}

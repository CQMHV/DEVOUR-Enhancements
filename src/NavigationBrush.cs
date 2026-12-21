// SPDX-License-Identifier: AGPL-3.0-only
using static System.MathF;

namespace Devour.Enhancements;

// Bake the dry edges once in texture space. The brushwork stays fixed when
// the camera turns. Only the marks and their captions move with the heading.
internal static class NavigationBrush
{
    // Leave space beyond the measured radius for the second pass of the brush.
    internal const float Radius = .92f;

    internal static float Coverage(Glyph glyph, float x, float y, float grain)
    {
        float fade = Math.Clamp((1 - Abs(x)) * 6, 0, 1);
        switch (glyph)
        {
            case Glyph.Smudge:
                float wash = 1 - Abs(y + .08f * Sin(13 * x) - .05f * Cos(31 * x));
                return fade * Max(0, wash) * (.8f + .2f * grain);
            case Glyph.Streak:
                float path = .10f * Sin(4 * x) - .055f * Cos(15 * x) + .025f * Sin(33 * x);
                float edge = .22f + .069f * Sin(12 * x) + .05f * Sin(27 * x);
                float chalk = Math.Clamp((edge - Abs(y - path)) * 12 + .5f, 0, 1);
                float trace = Max(0, 1 - Abs(y - path + .39f - .22f * Cos(8 * x)) * 9);
                return fade * Max(chalk, .53f * trace) * (.45f + .55f * grain);
        }

        float r = Sqrt(x * x + y * y);
        if (glyph == Glyph.Shade)
        {
            // Light at the centre, darker immediately beneath the rim.
            return Math.Clamp((1 - r) * 14, 0, 1) * (.54f + .46f * r * r) * (.92f + .08f * grain);
        }
        if (Abs(r - Radius) > .08f) return 0;

        float a = Atan2(y, x);
        float wobble = .006f * Sin(3 * a) + .004f * Cos(7 * a + 1) + .002f * Sin(21 * a);
        float distance = r - Radius - wobble;
        if (glyph == Glyph.RangeArc)
        {
            float gaps = Math.Clamp(.90f + .62f * Sin(4 * a) - .32f * Cos(13 * a), 0, 1);
            return gaps * Max(0, 1 - Abs(distance) * 48) * (.72f + .28f * grain);
        }

        // Two overlapping arcs have different centres and tapered ends.
        float pressure = .72f + .29f * Cos(3 * a + 1) - .22f * Sin(8 * a);
        float thick = Math.Clamp((.014f * pressure - Abs(distance)) * 100 + .5f, 0, 1);
        float fine = Max(0, 1 - Abs(r - Radius - .032f * Sin(2 * a + 1) + .017f * Cos(a)) * 85);
        float tail = Math.Clamp(.43f + .67f * Sin(3 * a + 2), 0, 1);
        return Max(thick * Min(1, pressure + .28f), fine * tail) * (.58f + .42f * grain);
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.Enhancements;

internal enum ProgressKind { Injury, Restraint, Calm, Burn, Break, Peaceful, Immune, Calming }

internal readonly record struct ProgressValue(ProgressKind Kind, float Fraction, int Staggers = 0, int Required = 0, bool Estimated = false)
{
    // A partly filled circle must never report completion, even at 99.99%.
    internal int Percent => Fraction > 0
        ? Math.Clamp((int)MathF.Round(Fraction * 100, MidpointRounding.AwayFromZero), 1, !Estimated && Fraction >= 1 ? 100 : 99)
        : 0;

    internal bool Hint => Kind is ProgressKind.Peaceful or ProgressKind.Immune or ProgressKind.Calming;
    internal string Caption => Kind switch
    {
        ProgressKind.Peaceful => Settings.Caption("peaceful"),
        ProgressKind.Immune => Settings.Caption("immune"),
        ProgressKind.Calming => Settings.Caption("calming"),
        ProgressKind.Injury => Settings.Caption("risk"),
        ProgressKind.Restraint => Settings.Caption("held"),
        ProgressKind.Calm => $"{Settings.Caption("calm")} {Staggers}/{Required}",
        ProgressKind.Burn => Settings.Caption("burn"),
        ProgressKind.Break => Settings.Caption("break"),
        _ => throw new ArgumentOutOfRangeException()
    };
}

internal static class Progress
{
    // NolanBehaviour.OnPoison checks 100. This is accumulated damage, not seconds.
    internal static float Injury(float poison) => float.IsFinite(poison) ? Math.Clamp(poison / 100, 0, 1) : 0;

    internal static float Elapsed(float elapsed, float duration) =>
        float.IsFinite(elapsed) && float.IsFinite(duration) && duration > 0
            ? Math.Clamp(elapsed / duration, 0, 1) : 0;

    internal static float Burn(float remaining, float duration) => Elapsed(duration - remaining, duration);

    // PlayersFocusingMeWait.OnStart uses the size of the task's player list.
    // The multiplayer focus bonus is already reflected in waitDuration.
    internal static float Focus(float remaining, float duration, int players) =>
        players > 0 ? Burn(remaining, players == 1 ? duration * .67f : duration) : 0;

    // ShouldCalmDown tests completed staggers after incrementing the count.
    // Single player doubles each stagger, including the last one of an odd target.
    internal static ProgressValue Calm(int completed, float current, int threshold, bool solo)
    {
        if (threshold < 1 || completed < 0 || !float.IsFinite(current)) return default;
        int needed = solo ? 1 + (threshold - 1) / 2 : threshold;
        if (completed >= needed) return default;
        float amount = (completed + Math.Clamp(current, 0, 1)) / needed;
        return new(ProgressKind.Calm, amount, completed, needed);
    }
}

// Coordinates are in the game's scaled canvas, with (0,0) at bottom left.
// Reserve the native prompt and the local risk indicators before world targets.
internal sealed class ProgressLayout
{
    internal const float Width = 144, Height = 76;
    private readonly List<Vector2> placed = new();
    private float width, height;
    private bool interacting;

    internal void Begin(float canvasWidth, float canvasHeight, bool action)
    {
        width = canvasWidth;
        height = canvasHeight;
        interacting = action;
        placed.Clear();
    }

    internal Vector2 Self(int index, int count)
    {
        var position = new Vector2(width * .5f + (index - (count - 1) * .5f) * Width, Math.Max(58, height * .13f));
        placed.Add(position);
        return position;
    }

    internal bool Place(Vector3 viewport, out Vector2 position, bool monster = false)
    {
        position = default;
        if (!(viewport.z > 0 && viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1) ||
            width < Width || height < Height) return false;

        float x = Math.Clamp(viewport.x * width, Width / 2, width - Width / 2);
        float y = viewport.y * height;
        if (monster)
        {
            float origin = viewport.x * width;
            // Keep nearby rings beside the body. Never stack them far above or below it.
            float side = origin + 96 <= width - Width / 2 ? 96 : -96;
            foreach (var dy in MonsterRows)
            {
                float offset = dy == 0 ? side : Math.Sign(side) * 74;
                if (Beside(origin + offset, dy, out position) || Beside(origin - offset, dy, out position)) return true;
            }
            return Beside(x, 52, out position) || Beside(x, -40, out position);

            bool Beside(float candidate, float dy, out Vector2 result)
            {
                float left = Math.Clamp(candidate, Width / 2, width - Width / 2);
                float top = Math.Clamp(y + dy, 48, height - 28);
                float dx = left - origin;
                result = default;
                return dx * dx + (top - y) * (top - y) <= 128 * 128 && Try(left, top, out result);
            }
        }
        // Keep the label clear of the target, then try the nearest free row.
        for (int row = 0; row < 4; row++)
        {
            if (Try(x, y + 52 + row * Height, out position) ||
                Try(x, y - 36 - row * Height, out position)) return true;
        }
        return false;
    }

    private static readonly float[] MonsterRows = [0, 80, -80, -100];

    private bool Try(float x, float y, out Vector2 position)
    {
        position = default;
        if (y < 48 || y > height - 28) return false;
        float dx = Math.Abs(x - width * .5f), dy = y - height * .5f;
        if (interacting ? dx < 224 && dy is > -100 and < 80 : dx < 82 && dy is > -38 and < 52)
            return false;
        foreach (var other in placed)
            if (Math.Abs(other.x - x) < Width && Math.Abs(other.y - y) < Height) return false;
        position = new Vector2(x, y);
        placed.Add(position);
        return true;
    }
}

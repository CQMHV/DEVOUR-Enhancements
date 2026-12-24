// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.Enhancements;

internal delegate bool RouteProbe(Vector3 expected, out Vector3 position, out Vector3 normal);

// A single world-space ribbon. Texture coordinates measure metres across and
// along the path, including the arc length before a corner or a break.
internal sealed class RouteStrip
{
    // Cover a full 200 m diameter even at the 0.18 m slope spacing, with room for stair probes.
    internal const int SampleLimit = 1280;
    private const float Step = .28f;
    private const int Sides = 36;
    private readonly Vector3[] centers = new Vector3[SampleLimit];
    private readonly Vector3[] normals = new Vector3[SampleLimit];
    private readonly float[] along = new float[SampleLimit];
    internal readonly Vector3[] Positions = new Vector3[2 * SampleLimit];
    internal readonly Vector2[] Metres = new Vector2[2 * SampleLimit];
    internal readonly int[] Indices = new int[6 * SampleLimit];
    internal int Vertices { get; private set; }
    internal int Triangles { get; private set; }
    internal int Samples { get; private set; }
    internal float Length { get; private set; }
    private int run;
    private float extent;

    internal static float Pitch(Intent kind, bool self, bool arrows) =>
        !arrows || kind == Intent.Search ? 0 : kind == Intent.Wander ? 3 : self ? 1 : 2;

    internal void Build(Vector3 origin, BossPlan plan, float width, RouteProbe ground, Vector3 viewer, float range)
    {
        Vertices = Triangles = Samples = run = 0;
        Length = 0;
        if (plan.Count == 0 || !BossPlan.Valid(origin) || !BossPlan.Valid(viewer)) return;
        extent = Math.Max(.14f, 1.55f * width) + .035f;
        if (plan.Kind == Intent.Search)
        {
            var goal = plan.Points[0];
            if ((goal - viewer).sqrMagnitude > range * range || !ground(goal, out var center, out _)) return;
            const float radius = .43f;
            extent = width * .5f + .04f;
            for (int i = 0; i <= Sides; i++)
            {
                float angle = i * (2 * MathF.PI / Sides);
                var spot = new Vector3(center.x + radius * MathF.Cos(angle), center.y, center.z + radius * MathF.Sin(angle));
                Length = angle * radius;
                Sample(spot, Length, ground);
            }
            Flush();
            return;
        }

        var start = origin;
        float reach = (range + 1) * (range + 1);
        if ((start - viewer).sqrMagnitude <= reach) Sample(start, 0, ground);
        for (int i = 0; i < plan.Count && Samples < SampleLimit; i++)
        {
            var end = plan.Points[i];
            var delta = end - start;
            float length = MathF.Sqrt(delta.sqrMagnitude);
            if (length <= .001f) continue;
            float flat = MathF.Sqrt(delta.x * delta.x + delta.z * delta.z);
            // Do not bridge elevators, jumps or vertical links. The next
            // supported section may still be visible on its own floor.
            if (flat < .01f || Math.Abs(delta.y) > .32f + flat * 1.35f)
            {
                Flush();
                Length += length;
                if ((end - viewer).sqrMagnitude <= reach) Sample(end, Length, ground);
                start = end;
                continue;
            }
            // Work from the fixed corner back towards the actor. As the boss
            // advances, the same floor locations are sampled along a straight.
            float stride = Math.Abs(delta.y) > .12f ? .18f : Step;
            var toEnd = end - viewer;
            float nearest = (toEnd.x * delta.x + toEnd.y * delta.y + toEnd.z * delta.z) / length;
            var perpendicular = toEnd - delta * (nearest / length);
            float extentSquared = reach - perpendicular.sqrMagnitude;
            if (extentSquared <= 0)
            {
                Flush();
                Length += length;
                start = end;
                continue;
            }
            float half = MathF.Sqrt(extentSquared);
            float first = Math.Min(length, nearest + half);
            float last = Math.Max(0, nearest - half);
            if (first < length - .001f) Flush();
            for (int j = (int)MathF.Floor(first / stride); j >= 0 && j * stride >= last && Samples < SampleLimit; j--)
            {
                float back = j * stride;
                if (j != 0 && length - back < .02f) continue;
                var point = end - delta * (back / length);
                Sample(point, Length + length - back, ground);
            }
            if (last > 0) Flush();
            Length += length;
            start = end;
        }
        Flush();
    }

    private void Sample(Vector3 point, float arc, RouteProbe probe)
    {
        Samples++;
        if (!probe(point, out var position, out var normal))
        {
            Flush();
            return;
        }
        if (run > 0)
        {
            var delta = position - centers[run - 1];
            float flat = MathF.Sqrt(delta.x * delta.x + delta.z * delta.z);
            float rise = Math.Abs(delta.y);
            if (rise > .25f + flat * .88f || flat < .001f) Flush();
            else if (rise > .065f && normal.y > .96f && normals[run - 1].y > .96f)
            {
                // Two level treads separated by a riser. A diagonal from one
                // hit to the other can run inside the higher step.
                if (rise > .33f || Samples + 4 > SampleLimit ||
                    !StepEdge(ref position, normal, arc, flat, probe)) Flush();
            }
        }
        Append(position, normal, arc);
    }

    private bool StepEdge(ref Vector3 end, Vector3 normal, float arc, float flat, RouteProbe probe)
    {
        int last = run - 1;
        var start = centers[last];
        var delta = end - start;
        float left = 0, right = 1;
        for (int i = 0; i < 4; i++)
        {
            float middle = (left + right) * .5f;
            Samples++;
            if (!probe(end - delta * (1 - middle), out var hit, out _)) return false;
            if (Math.Abs(hit.y - start.y) <= Math.Abs(hit.y - end.y)) left = middle;
            else right = middle;
        }
        // Fold the strip just outside the solid face on the lower tread.
        bool up = end.y > start.y;
        float offset = up ? left * flat - .035f : right * flat + .035f;
        float dx = delta.x / flat, dz = delta.z / flat;
        var edge = new Vector3(start.x + dx * offset, Math.Max(start.y, end.y), start.z + dz * offset);
        // A hit exactly under a tread's lip still needs room to turn up
        // outside the face. Do the same in reverse when descending.
        if (up && offset < .045f)
            centers[last] = new Vector3(edge.x - dx * .045f, start.y, edge.z - dz * .045f);
        if (!up && flat - offset < .045f)
            end = new Vector3(edge.x + dx * .045f, end.y, edge.z + dz * .045f);
        float t = Math.Clamp(offset / flat, .2f, .8f);
        Append(edge, up ? normal : normals[last], along[last] + (arc - along[last]) * t);
        return true;
    }

    private void Append(Vector3 position, Vector3 normal, float arc)
    {
        centers[run] = position;
        normals[run] = normal;
        along[run++] = arc;
    }

    private void Flush()
    {
        // Share the cross-section at a turn. Limit the miter at very sharp
        // corners so a narrow line cannot produce a long spike through a wall.
        if (run < 2) { run = 0; return; }
        var previous = Side(centers[1] - centers[0]);
        for (int i = 0; i < run; i++)
        {
            var next = i + 1 < run ? Side(centers[i + 1] - centers[i]) : previous;
            float dot = previous.x * next.x + previous.z * next.z;
            float weight = extent / Math.Max(.65f, 1 + dot);
            float dx = (previous.x + next.x) * weight;
            float dz = (previous.z + next.z) * weight;
            var normal = normals[i];
            float dy = -(dx * normal.x + dz * normal.z) / Math.Max(.5f, normal.y);
            var point = centers[i];
            int index = Vertices;
            Positions[index] = new Vector3(point.x - dx, point.y - dy + .035f, point.z - dz);
            Positions[index + 1] = new Vector3(point.x + dx, point.y + dy + .035f, point.z + dz);
            Metres[index] = new Vector2(-extent, along[i]);
            Metres[index + 1] = new Vector2(extent, along[i]);
            Vertices += 2;
            if (i != 0)
            {
                int offset = 3 * Triangles;
                Indices[offset] = index - 2;
                Indices[offset + 1] = index;
                Indices[offset + 2] = index - 1;
                Indices[offset + 3] = index - 1;
                Indices[offset + 4] = index;
                Indices[offset + 5] = index + 1;
                Triangles += 2;
            }
            previous = next;
        }
        run = 0;

        static Vector3 Side(Vector3 d)
        {
            float inverse = 1 / MathF.Sqrt(Math.Max(.00000001f, d.x * d.x + d.z * d.z));
            return new Vector3(d.z * inverse, 0, -d.x * inverse);
        }
    }
}

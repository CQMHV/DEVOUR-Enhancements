// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using UnityEngine;

internal static class WorldRouteTests
{
    private static RaycastHit Hit(Collider ground, float x, float y, float z) =>
        new() { collider = ground, normal = new(0, 1, 0), point = new(x, y, z) };

    internal static void Geometry(Action<bool, string> check)
    {
        var surface = new NavigationSurface();
        var slope = new BoxCollider { gameObject = new GameObject("slope") { layer = 21 } };
        var tread = new BoxCollider { gameObject = new GameObject("tread") { layer = 22 } };
        var trigger = new BoxCollider { isTrigger = true };
        var before = Physics.GroundRays;
        Physics.GroundRays = (_, _, _) => [Hit(slope, 0, 3.02f, 0), Hit(tread, 0, 3.08f, 0),
            Hit(trigger, 0, 3, 0), Hit(tread, 0, 0, 0)];
        check(surface.Probe(new(0, 3, 0), out var foot, out _) && foot.y == 3.08f,
            "use the correct floor and prefer physical steps");
        var tile = new BoxCollider();
        Physics.GroundRays = (_, _, _) => [Hit(tile, 0, 0, 0), Hit(tile, 0, .18f, 0)];
        check(surface.Probe(default, out foot, out _) && foot.y == .18f, "bottom tread covers overlapping floor");
        Physics.GroundRays = (_, _, _) => [Hit(tile, 0, .18f, 0), Hit(tile, 0, 0, 0)];
        check(surface.Probe(default, out foot, out _) && foot.y == .18f, "hit order does not affect bottom tread");
        Physics.GroundRays = (_, _, _) => [Hit(slope, 0, 0, 0), Hit(trigger, 0, 3, 0),
            Hit(tread, 0, 3, 0) with { normal = new(1, .05f, 0) }];
        check(!surface.Probe(new(0, 3, 0), out _, out _), "no floor jumping, triggers or walls");
        Physics.GroundRays = (_, _, _) => Enumerable.Repeat(Hit(tread, 0, 0, 0), 12).ToArray();
        check(!surface.Probe(default, out _, out _), "uncertain full hit buffer breaks the strip");
        Physics.GroundRays = before;

        var route = new RouteStrip();
        var plan = new BossPlan { Kind = Intent.Chase, Count = 2 };
        plan.Points[0] = new(0, 0, 4);
        plan.Points[1] = new(4, 0, 4);
        bool Gap(Vector3 p, out Vector3 hit, out Vector3 normal)
        {
            hit = p;
            normal = new(0, 1, 0);
            return p.z <= 1 || p.z >= 2;
        }
        route.Build(default, plan, .08f, Gap, default, 20);
        check(route.Length == 8 && route.Vertices > 10 && route.Triangles == route.Vertices - 4,
            "a void splits the mesh into separate ribbons");
        for (int i = 0; i < route.Triangles * 3; i += 3)
        {
            var a = route.Metres[route.Indices[i]].y;
            var b = route.Metres[route.Indices[i + 1]].y;
            check(Math.Abs(a - b) <= .281f, "no bridging a missing surface");
        }
        check(route.Metres[route.Vertices - 1].y == 8 && route.Metres.Take(route.Vertices).Any(v => v.y == 4),
            "arc distance survives corner and gap");
        Stairs(check, surface, tile);
        bool Slope(Vector3 p, out Vector3 hit, out Vector3 normal)
        {
            hit = p;
            normal = new(.4f, .9165f, 0);
            return true;
        }
        plan.Points[0] = new(0, 3, 0);
        plan.Points[1] = new(0, 3, 4);
        route.Build(default, plan, .08f, Slope, default, 20);
        check(route.Metres[0].y == 3 && route.Positions[0].y > 3 && route.Positions[1].y < 3 &&
            route.Positions.Take(route.Vertices).All(p => p.y > 2.8f), "no vertical bridges and cross-slope tilt");
        plan.Points[0] = new(0, 0, 9000);
        plan.Points[1] = new(0, 0, -9000);
        route.Build(default, plan, .08f, Slope, default, 20);
        check(route.Samples < 250 && route.Positions.Take(route.Vertices).Min(v => v.z) < -19 &&
            route.Positions.Take(route.Vertices).Max(v => v.z) < 22, "bound work on long crossing segments");
        plan.Count = BossPlan.Capacity;
        for (int i = 0; i < plan.Count; i++) plan.Points[i] = new(0, 0, (i % 2 == 0 ? -1 : 1) * 90);
        route.Build(default, plan, .2f, Slope, default, 100);
        check(route.Samples == RouteStrip.SampleLimit && route.Vertices <= route.Positions.Length &&
            route.Triangles * 3 <= route.Indices.Length, "strict upper bound on probes and dynamic mesh data");
        plan.Count = 1;
        plan.Points[0] = new(.21f, 0, 0);
        route.Build(default, plan, .08f, Slope, default, 20);
        check(route.Triangles == 2 && route.Length == .21f, "short route still supports an arrow");
        plan.Count = 0;
        route.Build(default, plan, .08f, Slope, default, 20);
        check(route.Triangles == 0 && route.Samples == 0, "old mesh data never survives an empty plan");
    }

    private static void Stairs(Action<bool, string> check, NavigationSurface surface, BoxCollider tile)
    {
        // Same eight risers and continuous subfloor as the Unity rendering test.
        static float Top(float z) => Math.Clamp(MathF.Floor((z - 1) / .4f) + 1, 0, 8) * .18f;
        var before = Physics.GroundRays;
        Physics.GroundRays = (p, _, _) => [Hit(tile, p.x, 0, p.z), Hit(tile, p.x, Top(p.z), p.z)];
        Vector3[] turns = [default, new(0, 0, 1), new(0, 1.44f, 4.2f), new(0, 1.44f, 5.55f)];
        var plan = new BossPlan { Kind = Intent.Chase, Count = turns.Length - 1 };
        var strip = new RouteStrip();
        for (int direction = 0; direction < 2; direction++)
        {
            Array.Copy(turns, 1, plan.Points, 0, plan.Count);
            strip.Build(turns[0], plan, .08f, surface.Probe, default, 20);
            check(strip.Vertices > 45 && strip.Triangles == strip.Vertices - 2 &&
                Math.Abs(strip.Positions[strip.Vertices - 2].z - turns[^1].z) < .001f, "continuous stair strip");
            for (int i = 2; i < strip.Vertices; i += 2)
            {
                var start = strip.Positions[i - 2];
                var end = strip.Positions[i];
                bool above = true;
                for (int j = 0; j <= 20; j++)
                {
                    var p = start - (start - end) * (j / 20f);
                    above &= p.y >= Top(p.z);
                }
                check(above && strip.Metres[i].y > strip.Metres[i - 2].y,
                    "ascending and descending arrows stay outside the risers");
            }
            Array.Reverse(turns);
        }
        Physics.GroundRays = before;
    }
}

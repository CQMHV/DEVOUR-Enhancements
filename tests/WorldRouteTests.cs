// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject;
using Pathfinding;
using UnityEngine;
using UnityEngine.Rendering;

internal static class WorldRouteTests
{
    internal static void Run(Player player, Settings settings, SurvivalAzazelBehaviour boss, RichAI agent,
        Action tick, Action<int> activate, AnnaPursue chase, GameObject me, GameObject teammate,
        Action<bool, string> check)
    {
        Geometry(check);
        var original = (agent.Corners, boss.transform.position, Physics.GroundRays);
        var camera = player.Camera;
        void Set(Key key, float value) => settings.Set(Option.All[(int)key], value);
        var floor = new BoxCollider();
        int probes = 0;
        Physics.GroundRays = (start, span, mask) =>
        {
            probes++;
            if ((mask & 1) == 0 || span >= 2 || (mask & ((1 << 31) | (1 << 15) | (1 << 24))) != 0)
                throw new Exception("Invalid route surface query");
            return [Hit(floor, start.x, 0, start.z)];
        };

        CommandBuffer Render()
        {
            tick();
            Camera.onPreCull?.Invoke(camera);
            var result = camera.Buffer;
            Camera.onPostRender?.Invoke(camera);
            if (camera.Buffer != null) throw new Exception("Route buffer leaked across camera renders");
            return result;
        }

        Set(Key.Compass, 0);
        Set(Key.Radar, 0);
        Set(Key.Bosses, 0);
        activate(0);
        chase.target.Value = me;
        boss.transform.position = new(0, 0, 6);
        agent.Corners = [boss.transform.position, new(0, 0, 3), new(4, 0, 3)];
        check(Render() == null && probes == 0, "disabled routes never probe or draw");
        Set(Key.SceneMode, 1);
        check(settings.SceneEnabled && settings.Discovery.Has(Key.Bosses) &&
            settings.RouteWidth == .08f && settings.RouteOpacity == .7f, "default route style, no other display required");
        int reports = Plugin.Messages.Count;
        var commands = Render();
        var (mesh, matrix, material, _) = commands.Calls.Single();
        var numbers = material.Numbers;
        check(material.Tint.a == .7f, "chase uses regular opacity");
        check(matrix == Matrix4x4.identity && mesh.Dynamic && mesh.RouteVertices.Length > 10 &&
            mesh.RouteIndices.Length == 3 * (mesh.vertexCount - 2) && numbers["_Pitch"] == 1 &&
            numbers["_Width"] == .08f && numbers["_ZTest"] == (int)CompareFunction.LessEqual &&
            numbers["_Length"] == 7 && material.Tint.a == .7f && material.Viewer.w == 20,
            "world space route, single draw, width, tint, range, depth and self density");
        int samples = probes;
        float pulse = numbers["_Pulse"];
        boss.transform.position = new(0, 0, 5.8f);
        check(Render() == commands && probes == samples && Math.Abs(numbers["_Travel"] - .2f) < .0001f &&
            numbers["_Pulse"] != pulse, "exact displacement on cached route and independent pulse");
        float travel = numbers["_Travel"];
        check(Render() == commands && probes == samples && numbers["_Travel"] == travel, "stationary arrows do not drift");
        Set(Key.ScenePulse, 0);
        Set(Key.SceneMode, 2);
        Render();
        check(numbers["_Pulse"] == 0 && numbers["_Pitch"] == 1 && numbers["_ZTest"] == (int)CompareFunction.Always,
            "pulse and through-wall switches are independent of arrow density");
        Set(Key.ScenePulse, 1);
        agent.pathPending = true;
        for (int i = 1; i <= 40; i++)
        {
            agent.seeker.prevPath.pathID++;
            agent.Corners[2] = new(4 + i * .06f, 0, 3);
            check(Render() == commands && numbers["_Style"] == 0 && numbers["_Pitch"] == 1 &&
                Math.Abs(numbers["_Length"] - (6.8f + i * .06f)) < .001f,
                "continuously repathing chase draws fresh ground geometry");
        }
        agent.pathPending = false;
        check(Plugin.Messages.Skip(reports).Count(s => s.StartsWith("[Pursuit]") && s.Contains("world=queued")) is 2 or 3,
            "steady two-second chase confirms drawing periodically without logging every replan");
        var ground = Physics.GroundRays;
        Physics.GroundRays = (_, _, _) => [];
        Time.unscaledTime += 6;
        check(Render() == null && Plugin.Messages.Skip(reports).Any(s =>
            s.StartsWith("[Pursuit]") && s.Contains("world=no-ground-strip") && s.Contains("triangles=0")),
            "missing ground is reported separately from missing path data");
        Physics.GroundRays = ground;
        Time.unscaledTime += 1;
        chase.target.Value = teammate;
        Render();
        check(numbers["_Pitch"] == 2 && numbers["_Pulse"] == 0, "teammate chase has half as many arrows");
        PursuitDiagnosticsTests.Run(player, boss, chase, me, activate, Render, tick, check);
        Set(Key.ScenePursuitRoute, 0);
        check(Render() == null && !NavigationDiagnostics.Watching, "no drawing or tracing with pursuit route disabled");
        activate(1);
        Render();
        check(material.Tint.a == .4f && numbers["_Style"] == 1 && numbers["_Pitch"] == 3, "patrol spacing and style");
        Set(Key.SceneArrows, 0);
        check(Render() == commands && numbers["_Pitch"] == 0, "plain dashed patrol");
        Set(Key.SceneWanderRoute, 0);
        check(Render() == null, "hide patrol");
        activate(2);
        check(Render() == commands && material.Tint.a == .7f && numbers["_Style"] == 2 && numbers["_Pitch"] == 0 && mesh.vertexCount == 74,
            "search goal only, hollow ring");
        Set(Key.SceneSearchPoint, 0);
        check(!settings.SceneEnabled && Render() == null && commands.Released && !mesh && !material,
            "disable all three actions releases the shader and resources");
        Set(Key.ScenePursuitRoute, 1);
        Set(Key.SceneWanderRoute, 1);
        Set(Key.SceneSearchPoint, 1);
        Set(Key.SceneArrows, 1);
        Set(Key.SceneDistance, 5);
        activate(0);
        chase.target.Value = me;
        check(Render() != null, "an out-of-range boss can have an in-range path");
        Set(Key.SceneDistance, 20);
        check(Render() != null, "route returns at own distance");
        player.Owner.gameUI.Open = true;
        check(Render() == null, "no world route over menus");
        player.Owner.gameUI.Open = false;
        agent.Stale = true;
        check(Render() == null, "stale AI path removed");
        agent.Stale = false;
        tick();
        var other = new Camera();
        Camera.onPreCull.Invoke(other);
        check(other.Buffer == null && camera.Buffer == null, "no secondary camera route");
        Camera.onPreCull.Invoke(camera);
        check(camera.Buffer != null, "attached for active camera");
        Set(Key.SceneMode, 0);
        tick();
        check(camera.Buffer == null && Camera.onPreCull == null && Camera.onPostRender == null, "cleanup even without post-render");
        Set(Key.Compass, 1);
        Set(Key.Radar, 1);
        Set(Key.Bosses, 1);
        (agent.Corners, boss.transform.position, Physics.GroundRays) = original;
    }

    private static RaycastHit Hit(Collider ground, float x, float y, float z) =>
        new() { collider = ground, normal = new(0, 1, 0), point = new(x, y, z) };

    private static void Geometry(Action<bool, string> check)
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
        plan.Count = 1;
        plan.Points[0] = new(0, 0, 200);
        route.Build(new(0, 0, -200), plan, .08f, Slope, default, 100);
        check(route.Vertices > 0 && route.Positions.Take(route.Vertices).Min(p => p.z) <= -100 &&
            route.Positions.Take(route.Vertices).Max(p => p.z) >= 100, "both ends outside, full diameter covered");
        route.Build(new(0, 0, 150), plan, .08f, Slope, default, 100);
        check(route.Triangles == 0 && route.Samples == 0, "disjoint path requires no ground probes");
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

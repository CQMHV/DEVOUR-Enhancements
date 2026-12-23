// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class NavigationTests
{
    internal static void Run(Action<bool, string> check)
    {
        var all = new IndicatorModes().Set(Key.Bosses, IndicatorMode.Unobstructed);
        var top = new ViewLimits(all, 20, 2.4f);
        var wall = top with { Modes = all.Set(Key.Bosses, IndicatorMode.ThroughWalls) };
        var screen = top with { Modes = all.Set(Key.Bosses, IndicatorMode.InView) };
        var stairs = Bearing.From(default, new Vector3(0, 2.4f, -3.2f), 0);
        check(stairs.Distance == 4 && stairs.Radius == 3.2f && stairs.Arrow(2.4f) == 1 &&
            stairs.Arrow(2.5f) == 0 && Math.Abs(stairs.Angle) == 180, "rear stairs and independent threshold");
        check(Bearing.From(new(0, 4, 0), new(0, 1.6f, 1), 0).Arrow(2.4f) == -1,
            "down arrow inclusive at threshold");
        check(Bearing.Wrap(359) == -1 && Bearing.Wrap(-359) == 1 && Bearing.Wrap(721) == 1,
            "north wrap without full sweep");
        var state = new IndicatorState();
        state.Decide(Key.Bosses, stairs, top, screen, false, true, Sight.Clear, 0);
        check(state.Compass && !state.Radar && state.Warning == Danger.Immediate, "rear warning on clear stairs");
        state.Decide(Key.Bosses, stairs, top, screen, false, false, Sight.Clear, 0);
        check(!state.Compass && !state.Radar && state.Warning == Danger.None, "rear cues disabled");
        state.Decide(Key.Bosses, stairs, screen, top, false, true, Sight.Unknown, 0);
        check(!state.Compass && state.Radar && state.Warning == Danger.None, "viewport overrides uncertain sight");
        state.Decide(Key.Bosses, stairs, wall, top, false, true, Sight.Blocked, 0);
        check(state.Compass && state.Warning == Danger.None, "first sight through ceiling has no warning");
        state.Decide(Key.Bosses, stairs, wall, top, false, true, Sight.Unknown, .1f);
        check(state.Compass && state.Warning == Danger.Immediate, "uncertain occlusion restores warning");
        state.Decide(Key.Bosses, stairs, wall, top, false, true, Sight.Blocked, 1);
        state.Decide(Key.Bosses, stairs, wall, top, false, true, Sight.Blocked, 1.29f);
        check(state.Compass && state.Radar && state.Warning == Danger.Immediate, "0.29 s grace period");
        state.Decide(Key.Bosses, stairs, wall, top, false, true, Sight.Blocked, 1.30f);
        check(state.Compass && !state.Radar && state.Warning == Danger.None, "0.30 s independently hidden");
        state.Decide(Key.Bosses, stairs with { Rise = 2.39f }, wall, top, false, true, Sight.Blocked, 1.31f);
        check(state.Warning == Danger.Immediate, "same level through-wall threat");
        state.Decide(Key.Bosses, stairs, top, top, false, true, Sight.Blocked, 1.32f);
        check(!state.Compass && state.Warning == Danger.None, "immediate tightening through-wall to unobstructed");
        state.Decide(Key.Bosses, stairs, top, top, false, true, Sight.Unknown, 2);
        state.Decide(Key.Bosses, stairs, top, top, false, true, Sight.Blocked, 2.01f);
        state.Decide(Key.Bosses, stairs, top, top, false, true, Sight.Clear, 2.25f);
        state.Decide(Key.Bosses, stairs, top, top, false, true, Sight.Blocked, 2.26f);
        state.Decide(Key.Bosses, stairs, top, top, false, true, Sight.Blocked, 2.5f);
        check(state.Compass && state.Radar && state.Warning == Danger.Immediate, "clear restarts countdown");
        state.Decide(Key.Bosses, stairs, default, top with { Range = 3 }, false, true, Sight.Blocked, 2.51f);
        check(!state.Compass && !state.Radar && state.Warning == Danger.None, "off and radius remove instantly");
        foreach (var category in Settings.Categories)
        foreach (var mode in Enum.GetValues<IndicatorMode>())
        foreach (var sight in Enum.GetValues<Sight>())
        foreach (bool inside in new[] { true, false })
        {
            var rules = top with { Modes = new IndicatorModes().Set(category, mode) };
            state = default;
            state.Decide(category, stairs, rules, rules, inside, true, sight, 1);
            bool visible = mode == IndicatorMode.ThroughWalls || mode != IndicatorMode.Off &&
                (inside || mode != IndicatorMode.InView) && sight != Sight.Blocked;
            check(state.Compass == visible && state.Radar == visible &&
                (state.Warning != Danger.None) == (visible && category == Key.Bosses && sight != Sight.Blocked),
                $"first observation {category}/{mode}/{sight}/{inside}");
        }

        foreach (var (distance, expected) in new[] { (0f, Danger.Immediate), (5f, Danger.Immediate),
            (5.001f, Danger.Near), (10f, Danger.Near), (10.001f, Danger.None) })
            check((stairs with { Distance = distance }).Threat(top) == expected, "warning boundary " + distance);
        foreach (float range in new[] { 5f, 10f, 20f, 45f, 100f })
        {
            var previous = (stairs with { Distance = 0 }).Weight(range);
            check(previous == (1.5f, 1f) && (stairs with { Distance = 5 }).Weight(range) == previous,
                "full near weight including minimum range");
            if (range == 5) continue;
            check((stairs with { Distance = (range + 5) / 2 }).Weight(range) == (1f, .8f) &&
                (stairs with { Distance = range }).Weight(range) == (.5f, .6f) &&
                (stairs with { Distance = range + 1 }).Weight(range) == (.5f, .6f), "relative midpoint and endpoint");

            for (int i = 0; i <= 1000; i++)
            {
                var weight = (stairs with { Distance = i * range / 1000f }).Weight(range);
                check(weight.Scale <= previous.Scale + .0001f && weight.Alpha <= previous.Alpha + .0001f &&
                    previous.Scale - weight.Scale < .005f && previous.Alpha - weight.Alpha < .005f, "continuous fade " + i);
                previous = weight;
            }
        }

        var probe = new NavigationSight();
        var owner = new NolanBehaviour();
        var boss = new SurvivalAzazelBehaviour();
        boss.transform.position = new(0, 0, 4);
        var shape = new Bounds(new(0, 1, 4), new(.8f, 2, .8f));
        BoxCollider Box(string name, int layer = 0) => new()
        {
            gameObject = new GameObject(name) { layer = layer }, bounds = new(default, new(3, 3, .1f))
        };
        var solid = Box("SM_Abattoir_Wall_4x4_LOD0");
        var fence = Box("SteelFence");
        var body = Box("HangingBody");
        RaycastHit Hit(Collider c) => new() { collider = c, distance = 2 };
        Sight Trace() => probe.Trace(new(0, 1, 0), shape, boss.transform, owner.transform, 1);
        foreach (var obstacle in new[] { fence, body, Box("Chair"), Box("WallWindow"), Box("Wall", 12),
            Box("ShojiDoorGlass"), Box("Wall_Door"), Box("CeilingGrate"), Box("Floor_Broken") })
        {
            Physics.Rays = _ => [Hit(obstacle)];
            check(Trace() == Sight.Unknown, "uncertain " + obstacle.gameObject.name);
        }
        Physics.Rays = _ => [Hit(fence), Hit(body), Hit(solid)];
        check(Trace() == Sight.Blocked, "confirmed wall behind openwork");
        Physics.Rays = d => d.x > 0 && d.y > 0 ? [] : [Hit(solid)];
        check(Trace() == Sight.Clear, "visible corner");
        var second = Box("ManorWall");
        Physics.Rays = d => [Hit(d.x > 0 ? second : solid)];
        check(Trace() == Sight.Unknown, "different blockers do not prove full occlusion");
        Physics.Rays = _ => Enumerable.Repeat(Hit(solid), 18).ToArray();
        check(Trace() == Sight.Unknown, "full ray buffer");
        Physics.Rays = _ => [Hit(solid)];
        for (int i = 0; i < 24; i++) Trace();
        check(probe.Rays <= NavigationSight.Budget && Trace() == Sight.Unknown, "limited queries fail open");
        var tracker = new NavigationTracker();
        var camera = new Camera();
        var index = new EntityIndex();
        Object.Scene = [boss];
        index.Update(owner, all.Mask);
        tracker.Read(index, owner, camera, top, top, true, 0);
        check(tracker.Rays == 9 && tracker.Compass.Count == 0 && tracker.Radar.Count == 0, "one shared nine-point scan");
        Physics.Rays = null;
        tracker.Read(index, owner, camera, top, top, true, .1f);
        check(tracker.Compass.Count == 1 && tracker.Radar.Single().Warning == Danger.Immediate &&
            tracker.Compass.Single().Warning == Danger.Immediate && tracker.Rays == 1, "one clear ray for both alerts");
        tracker.Read(index, owner, camera, top, top, true, .11f);
        check(tracker.Rays == 0, "short cache hit");
        camera.transform.position = new(5, 0, -4);
        tracker.Read(index, owner, camera, top, top, true, .12f);
        check(tracker.Compass[0].Bearing.Distance == 4 && tracker.Rays == 1, "third-person camera changes sight only");
        boss.gameObject.SetActive(false);
        tracker.Read(index, owner, camera, top, top, true, .13f);
        check(tracker.Compass.Count == 0 && tracker.Radar.Count == 0, "despawn bypasses occlusion timer");
        boss.gameObject.SetActive(true);
        tracker.Read(index, owner, camera, top, top, true, .14f);
        var replacement = new SurvivalAzazelBehaviour { gameObject = boss.gameObject };
        Object.Scene = [replacement];
        UnityEngine.SceneManagement.SceneManager.Current++;
        index.Update(owner, all.Mask);
        Physics.Rays = _ => [Hit(solid)];
        tracker.Read(index, owner, camera, top, top, true, .15f);
        check(tracker.Rays == 9 && tracker.Compass.Count == 0 && tracker.Radar.Count == 0,
            "new controller on a reused object does not inherit the previous sight or grace period");
        var crowded = top with { Modes = all.Set(Key.Items, IndicatorMode.Unobstructed) };
        var supplies = Enumerable.Range(0, 30).Select(_ => new SurvivalInteractable()).ToArray();
        foreach (var source in supplies) source.transform.position = new(0, 0, 4);
        Object.Scene = [.. supplies, replacement];
        index.Update(owner, crowded.Modes.Mask);
        tracker.Clear();
        tracker.Read(index, owner, camera, crowded, crowded, true, 1);
        check(tracker.Rays == NavigationSight.Budget && tracker.Compass.Count == 15 &&
            tracker.Compass.All(m => m.Kind == Key.Items) && tracker.Compass.SequenceEqual(tracker.Radar),
            "boss queried ahead of dense pickups, untested targets visible in both views");
        tracker.Read(index, owner, camera, crowded, crowded, true, 1.01f);
        check(tracker.Rays == 15 * 9 && tracker.Compass.Count == 15 && tracker.Radar.Count == 15,
            "deferred queries use the next frame and honor the hide delay");
        Physics.Rays = null;
        tracker.Clear();
        Object.Scene = [];
    }
}

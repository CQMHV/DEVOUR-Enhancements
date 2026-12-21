using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using Devour.Enhancements;
using Devour.LocalizationAPI;
using Opsive.UltimateCharacterController.UI;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Tree = BehaviorDesigner.Runtime.BehaviorManager.BehaviorTree;

internal static class ProgressTests
{
    internal static BoltEntity Entity(ulong id) => new() { IsAttached = true, NetworkId = new(id) };
    internal static bool Near(float a, float b) => Math.Abs(a - b) < .0001f;

    internal static void Run(Player player, Settings settings, BoltEntity entity, Action<bool, string> check)
    {
        var start = Time.unscaledTime;
        var owner = player.Owner;
        owner.entity = entity;
        entity.NetworkId = new(3);
        var position = player.Camera.transform.position;
        player.Camera.transform.position = default;
        MathAndLayout(check);
        Bodies(check);
        Time.unscaledTime = start;
        player.Camera.transform.position = position;
        Object.Scene = [];
        foreach (var option in Option.All.Where(o => o.Progress)) settings.Set(option, option.Default);
    }

    private static void MathAndLayout(Action<bool, string> check)
    {
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0, -1 })
            check(Progress.Injury(invalid) == 0 && Progress.Elapsed(1, invalid) == 0 &&
                Progress.Burn(invalid, 4) == (invalid == -1 ? 1 : invalid == 0 ? 1 : 0), "invalid timers and injury");
        for (int damage = 0; damage <= 100; damage++)
            check(new ProgressValue(ProgressKind.Injury, Progress.Injury(damage)).Percent == damage,
                "exact integer damage " + damage);
        check(Progress.Injury(101) == 1 && Progress.Injury(25) == .25f, "knockout at one hundred");
        check(Progress.Burn(1, 4) == .75f && Progress.Burn(1, 0) == 0 && Progress.Burn(4, 4) == 0,
            "destruction and recovery");
        check(new ProgressValue(ProgressKind.Injury, .999999f).Percent == 99 &&
            new ProgressValue(ProgressKind.Injury, 1).Percent == 100 &&
            new ProgressValue(ProgressKind.Burn, 1, Estimated: true).Percent == 99, "no early completion");
        check(Progress.Focus(.67f, 2, 1) == .5f && Progress.Focus(1, 2, 2) == .5f && Progress.Focus(1, 2, 0) == 0,
            "per-task solo and party duration");
        foreach (bool solo in new[] { true, false })
            for (int threshold = 1; threshold <= 12; threshold++)
            {
                int required = solo ? (threshold + 1) / 2 : threshold;
                for (int completed = 0; completed < required; completed++)
                {
                    var value = Progress.Calm(completed, .5f, threshold, solo);
                    check(value.Required == required && value.Staggers == completed &&
                        Near(value.Fraction, (completed + .5f) / required), "whole and fractional staggers");
                }
                check(Progress.Calm(required, .7f, threshold, solo).Fraction == 0, "complete calm hidden");
            }

        var layout = new ProgressLayout();
        foreach (int width in new[] { 800, 1280, 1920, 3440 })
        {
            layout.Begin(width, 720, true);
            var self = layout.Self(0, 2);
            var other = layout.Self(1, 2);
            check(self.x + other.x == width && self.y < 110 && self.y == other.y &&
                other.x - self.x >= ProgressLayout.Width, "bottom self rings");
            var placed = new List<Vector2>();
            for (int i = 0; i < 4; i++)
            {
                check(layout.Place(new(.5f, .5f, 1), out var p) && Math.Abs(p.y - 360) >= 80 &&
                    placed.All(q => Math.Abs(q.y - p.y) >= ProgressLayout.Height), "overlapping targets clear the prompt");
                placed.Add(p);
            }
            foreach (float x in new[] { .01f, .99f })
                foreach (float y in new[] { .01f, .99f })
                    check(layout.Place(new(x, y, 1), out var p) && p.y >= 48 && p.y <= 692 &&
                        p.x >= 72 && p.x <= width - 72, "viewport edge clamp");
            foreach (var v in new[] { new Vector3(0, 0, -1), new(-1, 0, 1), new(.5f, 2, 1), new(float.NaN, 0, 1) })
                check(!layout.Place(v, out _), "behind or outside camera");
        }
    }

    private static Tree Focus(float remaining, float total, int players)
    {
        var task = new PlayersFocusingMeWait { waitDuration = remaining };
        task.waitTime.Value = total;
        task.numPlayersFocusingMe.Value = 1;
        task.players.Value = Enumerable.Range(0, players).Select(i => new GameObject("player")).ToList();
        return new Tree { taskList = [task], activeStack = [new Stack<int>([0])] };
    }

    private static SkinnedMeshRenderer Skin(Transform root, Vector3 center)
    {
        var skin = new SkinnedMeshRenderer { bounds = new(center, Vector3.one) };
        skin.transform.Parent = root;
        root.Children = [..root.Children, skin];
        return skin;
    }

    private static void Bodies(Action<bool, string> check)
    {
        var camera = new Camera();
        var bodies = new ProgressBodies();
        var root = new GameObject("enemy").transform;
        var skin = Skin(root, new(.2f, .7f, 3));
        var shape = new Collider { bounds = new(new(.5f, 0, 2), Vector3.one) };
        var target = new ProgressTarget(root, root, shape, new(ProgressKind.Burn, .3f));
        bool At(Vector3 point) => target.Project(camera, 1, bodies, out var v) && v == point;
        check(At(skin.bounds.center), "flying enemy tracks mesh instead of ground collider");
        skin.bounds = new(new(.4f, .3f, 1), Vector3.one);
        check(At(skin.bounds.center), "body follows landing without rescan");
        var bone = new GameObject("torso").transform;
        bone.Parent = root;
        bone.position = new(.5f, .6f, 4);
        var rig = new Animator { Chest = bone };
        rig.transform.Parent = root;
        rig.gameObject.Component = rig;
        skin.transform.Parent = rig.transform;
        var captive = Skin(root, new(.9f, .1f, 3));
        var nested = new BoltEntity { gameObject = captive.gameObject };
        captive.gameObject.Component = nested;
        captive.bounds = new(new(.9f, .1f, 3), new(5, 5, 5));
        bodies.Clear();
        check(At(bone.position), "human chest");
        bone.position = new(.6f, .2f, 1);
        check(At(bone.position), "attack pose");
        var replacement = new GameObject("DEVOUR-VRMAvatarMod").transform;
        replacement.Parent = rig.transform;
        var chest = new GameObject("Chest").transform;
        chest.Parent = replacement;
        chest.position = new(.65f, .4f, 2);
        replacement.Children = [chest];
        var avatar = Skin(root, default);
        avatar.transform.Parent = replacement;
        skin.forceRenderingOff = true;
        Time.unscaledTime += .6f;
        check(At(chest.position), "VRM chest on original rig");
        avatar.enabled = false;
        check(!target.Project(camera, 1, bodies, out _), "no captive or ground marker");
        skin.forceRenderingOff = false;
        check(At(bone.position), "native restored");
        var layout = new ProgressLayout();
        foreach (bool action in new[] { false, true })
        {
            layout.Begin(1280, 720, action);
            var occupied = new List<Vector2>();
            for (int i = 0; i < 4; i++)
            {
                check(layout.Place(new(.5f, .5f, 1), out var p, true) &&
                    Math.Pow(p.x - 640, 2) + Math.Pow(p.y - 360, 2) <= 128 * 128 &&
                    occupied.All(q => Math.Abs(p.x - q.x) >= ProgressLayout.Width ||
                        Math.Abs(p.y - q.y) >= ProgressLayout.Height), "bounded crowd layout");
                occupied.Add(p);
            }
            check(occupied[0].x != occupied[1].x, "separate sideways");
        }
    }

}

// SPDX-License-Identifier: AGPL-3.0-only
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
        Sources(owner, settings, check);
        Display(player, settings, check);
        ProgressNetworkTests.Run(owner, settings, check);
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
            layout.Begin(width, 720);
            var self = layout.Self(0, 2);
            var other = layout.Self(1, 2);
            check(self.x + other.x == width && self.y < 110 && self.y == other.y &&
                other.x - self.x >= ProgressLayout.Width, "bottom self rings");
            var placed = new List<Vector2>();
            for (int i = 0; i < 4; i++)
            {
                check(layout.Place(new(.5f, .5f, 1), out var p) && (i != 0 || p.y == 412) &&
                    placed.All(q => Math.Abs(q.y - p.y) >= ProgressLayout.Height), "targets only clear each other");
                placed.Add(p);
            }
            foreach (float x in new[] { .01f, .99f })
                foreach (float y in new[] { .01f, .99f })
                    check(layout.Place(new(x, y, 1), out var p) && p.y >= 48 && p.y <= 692 &&
                        p.x >= 72 && p.x <= width - 72, "viewport edge clamp");
            foreach (var v in new[] { new Vector3(0, 0, -1), new(-1, 0, 1), new(.5f, 2, 1), new(float.NaN, 0, 1) })
                check(!layout.Place(v, out _) && !layout.Place(v, out _, true), "behind or outside camera");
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
        var layout = new ProgressLayout();
        layout.Begin(1280, 720);
        bool At(Vector3 point) => target.Project(camera, 1, bodies, out var v, out _) && v == point &&
            layout.Place(v, out var position, target.Monster) && position == new Vector2(point.x * 1280, point.y * 720);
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
        check(!target.Project(camera, 1, bodies, out _, out _), "no captive or ground marker");
        skin.forceRenderingOff = false;
        check(At(bone.position), "native restored");
        foreach (int width in new[] { 800, 1280, 1920, 3440 })
        {
            layout.Begin(width, 720);
            var self = layout.Self(0, 1);
            for (int i = 0; i < 12; i++)
                check(layout.Place(new(.5f, .5f, i + 1), out var p, true) && p == new Vector2(width / 2, 360),
                    "coincident monsters stay centered even under the native prompt");
            check(layout.Place(new(.5f, .13f, 1), out var low, true) && low == self,
                "self progress cannot displace a monster");
            foreach (float x in new[] { 0, .01f, .498f, .502f, .99f, 1 })
            foreach (float y in new[] { 0, .02f, .5f, .98f, 1 })
                check(layout.Place(new(x, y, 1), out var p, true) && p == new Vector2(width * x, 720 * y),
                    "keep the exact body projection at edges and beside another monster");
        }
    }

    private static void Sources(NolanBehaviour owner, Settings settings, Action<bool, string> check)
    {
        void Set(Key key, bool enabled) => settings.Set(Option.All[(int)key], enabled ? 1 : 0);
        Time.unscaledTime = Time.time = 12;
        BoltNetwork.IsSinglePlayer = true;
        owner.poisonAttribute.Value = 37;
        var teammate = new CharacterLoader { entity = Entity(6), behaviour = new NolanBehaviour(), hipsTransform = new Transform() };
        teammate.state.Poison = 59;
        var web = new InnWebController { entity = Entity(10), fryDuration = 3, timeToFry = 4 };
        var lump = new ManorLumpController { entity = Entity(11), fryDuration = 1, timeToFry = 4, TIME_TO_KNOCKOUT = 4 };
        var timer = new ManorLumpController._WaitToKnockout_d__68
            { __4__this = lump, player = owner.entity, _duration_5__2 = 3 };
        lump.state.HoldingPlayer = owner.entity;
        Object.Scene = [teammate, web, lump];
        var manager = BehaviorManager.instance = new();
        var boss = new SurvivalAzazelBehaviour { entity = Entity(12) };
        var tree = Focus(1.005f, 3, 1);
        tree.behavior.gameObject.Component = boss;
        var focus = (PlayersFocusingMeWait)tree.taskList[0];
        focus.Owner = tree.behavior;
        tree.activeStack.Clear(); // Kai's parallel branch is absent at the HUD sample.
        var calm = new ShouldCalmDown { mapController = new() { Progress = 1 }, burnController = new() { Burnt = 0 } };
        calm.disableCalmDown.Value = false;
        calm.staggerCount.Value = 1;
        calm.staggersToCalmDown.Value = [1, 5];
        tree.taskList.Add(calm);
        var first = Focus(.5f, 2, 2);
        var second = Focus(1, 2, 3);
        var wait = new Wait { waitDuration = 5, startTime = 10 };
        wait.waitTime.Name = "DemonKnockoutDelay";
        var demon = new SurvivalDemonBehaviour { entity = Entity(15), victim = owner.entity };
        var grip = new Tree { taskList = [wait], activeStack = [new Stack<int>([0])] };
        grip.behavior.Component = demon;
        manager.BehaviorTrees = [first, second, tree, grip];
        Plugin.Messages.Clear();
        using var data = new ProgressSource(settings);
        data.Read(owner);
        void Read()
        {
            ProgressSource.AfterFocusTick(focus);
            data.Read(owner);
        }
        Plugin.Messages.Clear();
        IEnumerable<ProgressValue> Values(ProgressKind kind) => data.Targets.Select(t => t.Value).Where(v => v.Kind == kind);
        Read();
        check(data.Self.Count == 2 && data.Self[0].Percent == 37 && data.Self[1].Percent == 40, "direct injury and grip");
        check(!Values(ProgressKind.Injury).Any(), "stale replicated poison is never treated as live injury");
        check(Values(ProgressKind.Break).Select(v => v.Percent).SequenceEqual(new[] { 25, 75 }), "two objects");
        check(Values(ProgressKind.Burn).Select(v => v.Percent).SequenceEqual(new[] { 75, 50 }), "two enemies");
        check(Values(ProgressKind.Calm).Single() is { Required: 3, Staggers: 1, Percent: 50 }, "map and solo calculation");
        check(Plugin.Messages.Any(s => s.Contains("[Calm]") && s.Contains("source=active") &&
            s.Contains("remaining=") && s.Contains("stage=1 staggers=1 threshold=5 required=3 progress=50%")), "calm sample");
        int logged = Plugin.Messages.Count;
        Read();
        check(Plugin.Messages.Count == logged, "no frame spam");
        var target = data.Targets.Single(t => t.Value.Kind == ProgressKind.Calm);
        boss.transform.position = new(.5f, .5f, 2);
        Physics.Obstacle = _ => new Collider();
        Skin(boss.transform, boss.transform.position);
        check(!target.Project(new Camera(), 1, new ProgressBodies(), out _, out _) && Plugin.Messages.Last().Contains("hud=occluded"), "occlusion logged");
        Physics.Obstacle = null;
        Time.unscaledTime += .51f;
        Read();
        check(Plugin.Messages.Count == logged + 2 && Plugin.Messages.Last().Contains("source=active"), "sample sustained focus");
        tree.behavior.isPaused = true;
        Time.unscaledTime += .2f;
        Read();
        check(Plugin.Messages.Last().Contains("no-active-focus-task"), "missing task logged");
        tree.behavior.isPaused = false;
        Time.unscaledTime += .2f;
        Read();
        ProgressSource.AfterLumpTick(timer, true);
        Read();
        check(data.Self[1].Percent == 40, "most imminent restraint wins");
        timer._duration_5__2 = 1;
        Read();
        check(data.Self[1].Percent == 75, "manor timer advances from actual coroutine");
        ProgressSource.AfterLumpTick(timer, false);
        wait.waitTime.Name = "DemonFocusTolerance";
        Read();
        check(data.Self.Count == 1, "released and unrelated wait ignored");
        wait.waitTime.Name = "DemonKnockoutDelay";
        demon.victim = teammate.entity;
        Read();
        check(Values(ProgressKind.Restraint).Single().Percent == 40, "teammate caught");
        teammate.behaviour.Knockout = true;
        owner.poisonAttribute.Value = 12;
        web.fryDuration = 3.5f;
        lump.state.On = false;
        Time.unscaledTime += .2f;
        boss.Immune = true;
        first.behavior.isPaused = true;
        ((PlayersFocusingMeWait)second.taskList[0]).numPlayersFocusingMe.Value = 0;
        Read();
        check(data.Self.Single().Percent == 12 && data.Targets.Single().Value.Percent == 13, "recovery, immunity and release");
        check(Plugin.Messages.Last().Contains("source=enraged-eyes"), "red eyes reason");
        first.behavior.isPaused = false;
        first.destroyBehavior = true;
        boss.Immune = false;
        boss.Calming = true;
        owner.Crawling = true;
        web.state.On = false;
        Read();
        check(data.Targets.Count == 0 && data.Self.Count == 0, "down, destroyed, calming");
        boss.Calming = false;
        calm.mapController = null;
        calm.burnController.Burnt = 95;
        BoltNetwork.IsSinglePlayer = false;
        owner.Crawling = false;
        Read();
        check(Values(ProgressKind.Calm).Single().Required == 5, "last threshold and burn counter");
        calm.disableCalmDown.Value = true;
        Read();
        check(!Values(ProgressKind.Calm).Any(), "calming disabled");
        owner.Carried = true;
        check(!ProgressSource.Ready(owner), "being carried");
        owner.Carried = false;
        owner.jumpScareActive = true;
        check(!ProgressSource.Ready(owner), "execution");
        owner.jumpScareActive = false;
        owner.poisonAttribute.Value = 0;
        teammate.behaviour.Knockout = false;
        teammate.entity.HasControl = true;
        Read();
        check(data.Self.Count == 0 && data.Targets.Count == 0, "no duplicate local loader");
        teammate.entity.HasControl = false;
        teammate.entity.IsAttached = false;
        Read();
        check(data.Targets.Count == 0, "teammate detached");
        first.destroyBehavior = false;
        Set(Key.MinionProgress, false);
        Read();
        check(data.Targets.Count == 0, "minion setting");
        Set(Key.MinionProgress, true);
        Read();
        check(data.Targets.Single().Value.Kind == ProgressKind.Burn, "minion setting restored");
        Object.Scene = [];
        BehaviorManager.instance = null;
    }

    private static void Display(Player player, Settings settings, Action<bool, string> check)
    {
        var owner = player.Owner;
        GameObject Rect(string name) => new(name, typeof(RectTransform));
        var canvas = Rect("canvas");
        ((RectTransform)canvas.transform).sizeDelta = new(1280, 720);
        var nativeCanvas = canvas.AddComponent<Canvas>();
        nativeCanvas.sortingOrder = 12;
        nativeCanvas.sortingLayerID = 9;
        var prompt = Rect("prompt");
        prompt.transform.SetParent(canvas.transform, false);
        var monitor = prompt.AddComponent<SurvivalMessageMonitor>();
        var group = prompt.AddComponent<CanvasGroup>();
        group.Component = monitor;
        var ui = owner.gameUI = new GameUI { messageMonitorCanvasGroup = group };
        var fill = monitor.m_LongInteractIcon = Rect("fill").AddComponent<Image>();
        fill.fillAmount = .38f;
        fill.rectTransform.sizeDelta = new(60, 60);
        var bg = monitor.m_LongInteractIconBG = Rect("bg").AddComponent<Image>();
        bg.fillAmount = 0;
        var nativeText = monitor.m_Text = Rect("label").AddComponent<Text>();
        nativeText.font = new Font();
        var web = new InnWebController { timeToFry = 4, fryDuration = 3, entity = Entity(120) };
        web.playerBlockingCollider.bounds = new(new(.2f, .5f, 1), default);
        web.playerBlockingCollider.transform.SetParent(web.transform, false);
        Object.Scene = [web];
        owner.poisonAttribute.Value = 36;
        LocalizationApi.Publish("chinese");
        using var hud = new ProgressHud(player, settings);
        GameObject[] Active() => GameObject.Widgets.Where(o => o.Name == "Progress" && o.activeInHierarchy).ToArray();
        Text Label(GameObject ring, string name) => GameObject.Widgets.Single(o =>
            o.Name == name && o.transform.Parent == ring.transform).GetComponent<Text>();
        void Tick()
        {
            Time.unscaledTime += .1f;
            Time.frameCount++;
            hud.Tick();
            Camera.onPreRender.Invoke(player.Camera);
        }
        hud.Tick();
        Camera.onPreRender.Invoke(new Camera());
        check(Active().Length == 0, "only gameplay camera");
        Tick();
        var bars = Active();
        check(bars.Length == 2 && Label(bars[1], "Action").text == "倒地风险" && Label(bars[1], "Amount").text == "36%" &&
            Label(bars[0], "Amount").text == "25%", "two rings in native canvas");
        check(fill.fillAmount == .38f && bg.fillAmount == 0 && fill.raycastTarget &&
            !GameObject.Widgets.Where(o => o.Name == "Image copy").Any(o => o.GetComponent<Image>().raycastTarget) &&
            !Label(bars[1], "Amount").raycastTarget, "native fill and input unaffected");
        var self = (RectTransform)bars[1].transform;
        var world = (RectTransform)bars[0].transform;
        var p = world.anchoredPosition;
        var selfBefore = self.anchoredPosition;
        fill.fillAmount = 0;
        Camera.onPreRender.Invoke(player.Camera);
        check(world.anchoredPosition == p && self.anchoredPosition == selfBefore,
            "native interaction progress cannot relocate the world or self rings");
        fill.fillAmount = .38f;
        player.Camera.transform.position = new(.1f, 0, 0);
        Tick();
        check(world.anchoredPosition.x < p.x && self.anchoredPosition.x == 640, "third person projects after motion");
        Physics.Obstacle = _ => new Collider();
        Tick();
        check(Active().Length == 1, "wall occludes world target");
        Physics.Obstacle = _ => web.playerBlockingCollider;
        Tick();
        check(Active().Length == 2, "web can be the obstruction");
        Physics.Obstacle = null;
        player.Camera.transform.position = default;
        int allocated = GameObject.Widgets.Count;
        var special = LocalizationApi.LanguageFont = new Font();
        LocalizationApi.Publish("english", true);
        Tick();
        check(Label(bars[1], "Action").text == "Knockout risk" && Label(bars[0], "Action").font == special,
            "live HUD translation and font change");
        LocalizationApi.LanguageFont = null;
        LocalizationApi.Publish("chinese", true);
        ui.Open = true;
        Tick();
        check(Active().Length == 0, "menu hides progress");
        ui.Open = false;
        Tick();
        check(Active().Length == 2 && GameObject.Widgets.Count == allocated &&
            Label(bars[0], "Action").font == nativeText.font, "pool and native font restored");
        owner.Crawling = true;
        Tick();
        check(Active().Length == 1 && Label(Active()[0], "Amount").text == "25%",
            "downed player still sees the web but no personal injury ring");
        owner.purgatoryState.Active = true;
        Tick();
        check(Active().Length == 0, "hide target rings in purgatory");
        owner.purgatoryState.Active = false;
        Tick();
        check(Active().Length == 1, "resume target rings when returning downed");
        owner.Crawling = false;
        web.entity.IsAttached = false;
        owner.poisonAttribute.Value = 0;
        Tick();
        check(Active().Length == 0, "removed and healed");
        var oldGlobals = GlobalVariables.Instance;
        var globals = GlobalVariables.Instance = new GlobalVariables();
        globals.Values["FryingDistance"] = new SharedFloat { Value = 8 };
        var shape = new Collider { bounds = new(new(.5f, .5f, 1), default), Aimed = true };
        var boss = new SurvivalAzazelBehaviour { entity = Entity(301), m_CapsuleCollider = shape };
        Skin(boss.transform, shape.bounds.center);
        Object.Scene = [boss];
        owner.UV = false;
        Time.unscaledTime += 1;
        Tick();
        string Amount() => Label(Active().Single(), "Amount").text;
        check(Amount() == "无需镇静", "idle on aim without UV");
        Vector2 RingAt(string amount) => ((RectTransform)Active()
            .Single(ring => Label(ring, "Amount").text == amount).transform).anchoredPosition;
        var first = Focus(1, 4, 2);
        var second = Focus(3, 4, 2);
        var left = Skin(first.behavior.transform, new(.49f, .5f, 1));
        var right = Skin(second.behavior.transform, new(.51f, .5f, 1));
        var previous = BehaviorManager.instance;
        BehaviorManager.instance = new() { BehaviorTrees = [first, second] };
        Tick();
        check(Active().Length == 3 && RingAt("无需镇静") == new Vector2(640, 360) &&
            RingAt("75%") == new Vector2(.49f * 1280, 360) && RingAt("25%") == new Vector2(.51f * 1280, 360),
            "two minion percentages and a boss hint follow their own bodies under the native action");
        (left.bounds, right.bounds) = (right.bounds, left.bounds);
        BehaviorManager.instance.BehaviorTrees.Reverse();
        Tick();
        check(RingAt("75%") == new Vector2(.51f * 1280, 360) && RingAt("25%") == new Vector2(.49f * 1280, 360),
            "crossing minions retain their own percentages after a change in draw order");
        var layer = Active()[0].transform.parent;
        var overlay = layer.gameObject.GetComponent<Canvas>();
        check(overlay.overrideSorting && overlay.sortingOrder == 13 && overlay.sortingLayerID == 9 &&
            !nativeCanvas.overrideSorting, "progress above native HUD, below navigation");
        layer.SetSiblingIndex(5);
        left.bounds = new(new(.5f, .5f, 3), Vector3.one);
        right.bounds = new(new(.5f, .5f, .5f), Vector3.one);
        owner.poisonAttribute.Value = 36;
        Tick();
        string[] Order() => Active().Select(o => Label(o, "Amount").text).ToArray();
        check(layer.GetSiblingIndex() == 5 && overlay.sortingOrder == 13 && Order().SequenceEqual(new[] { "75%", "无需镇静", "25%", "36%" }),
            "far to near then self, even after another HUD moves the layer");
        BehaviorManager.instance.BehaviorTrees.Reverse();
        Tick();
        check(Order().SequenceEqual(new[] { "75%", "无需镇静", "25%", "36%" }), "discovery order ignored");
        (left.bounds, right.bounds) = (right.bounds, left.bounds);
        Camera.onPreRender.Invoke(player.Camera);
        check(Order().SequenceEqual(new[] { "25%", "无需镇静", "75%", "36%" }), "change depth between samples");
        owner.poisonAttribute.Value = 0;
        left.bounds = new(new(.51f, .5f, 1), Vector3.one);
        right.bounds = new(new(.49f, .5f, 1), Vector3.one);
        Tick();
        player.Camera.transform.position = new(.25f, .25f, 0);
        Camera.onPreRender.Invoke(player.Camera);
        check(RingAt("无需镇静") == new Vector2(320, 180) &&
            RingAt("75%") == new Vector2((.51f - .25f) * 1280, 180) && fill.fillAmount == .38f,
            "camera motion reprojects each ring before the next timer read and leaves the original prompt intact");
        player.Camera.transform.position = default;
        var bossTree = Focus(2, 4, 2);
        bossTree.behavior.gameObject = boss.gameObject;
        boss.gameObject.Component = boss;
        var calm = new ShouldCalmDown();
        calm.staggersToCalmDown.Value = [1];
        bossTree.taskList.Add(calm);
        BehaviorManager.instance.BehaviorTrees.Add(bossTree);
        var timer = (PlayersFocusingMeWait)bossTree.taskList[0];
        timer.Owner = bossTree.behavior;
        ProgressSource.AfterFocusTick(timer);
        Tick();
        check(Active().Length == 3 && RingAt("50%") == new Vector2(640, 360),
            "real calming progress replaces the boss hint at exactly the same point");
        boss.Immune = true;
        calm.staggersToCalmDown.Value = [BoltNetwork.IsSinglePlayer ? 5 : 3];
        calm.staggerCount.Value = 1;
        Tick();
        string RedCount() => Label(Active().Single(o => Label(o, "Amount").text == "无法硬直"), "Action").text;
        check(RedCount() == "镇静 1/3", "red eyes keep count after focus stops");
        calm.staggerCount.Value = 2;
        Tick();
        check(RedCount() == "镇静 2/3", "red eyes refresh count");
        calm.disableCalmDown.Value = true;
        Tick();
        bool DisabledWithoutCount() => Label(Active().Single(o => Label(o, "Amount").text == "无法镇静"), "Action").text == "";
        check(DisabledWithoutCount(), "disabled calming beats red eyes and clears count");
        boss.Immune = false;
        ProgressSource.AfterFocusTick(timer);
        Tick();
        check(DisabledWithoutCount(), "disabled calming replaces focus timer without red eyes");
        calm.disableCalmDown.Value = false;
        boss.Immune = true;
        Tick();
        check(RedCount() == "镇静 2/3", "count returns after calming is enabled");
        boss.Immune = false;
        BehaviorManager.instance = previous;
        shape.Aimed = false;
        Tick();
        check(Active().Length == 0, "crosshair missed");
        shape.Aimed = true;
        boss.m_IsEnraged = true;
        Tick();
        check(Active().Length == 0, "missing timer does not mean calm");
        boss.Immune = true;
        Tick();
        check(Amount() == "无法硬直" && Label(Active().Single(), "Action").text == "", "red eyes");
        Physics.Obstacle = _ => new Collider();
        Tick();
        check(Active().Length == 0, "no status through wall");
        Physics.Obstacle = null;
        boss.Calming = true;
        Tick();
        check(Amount() == "正在镇静", "calming");
        var hint = Option.All[(int)Key.CalmHint];
        settings.Set(hint, 1);
        Tick();
        check(Active().Length == 0, "UV required");
        owner.UV = true;
        owner.Hits.Add(boss.transform);
        shape.Aimed = false;
        Tick();
        check(Amount() == "正在镇静", "UV hit");
        boss.transform.position = new(0, 0, 9);
        Tick();
        check(Active().Length == 0, "out of range");
        boss.transform.position = default;
        settings.Set(hint, 0);
        Tick();
        check(Active().Length == 0, "hint disabled");
        owner.Hits.Clear();
        owner.UV = false;
        settings.Set(hint, hint.Default);
        GlobalVariables.Instance = oldGlobals;
        hud.Dispose();
        check(!GameObject.Widgets.Single(o => o.Name == "Action progress").Alive &&
            Camera.onPreRender == null && fill && bg && prompt, "only owned UI destroyed");
        owner.gameUI = null;
        Object.Scene = [];
    }
}

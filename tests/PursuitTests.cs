// SPDX-License-Identifier: AGPL-3.0-only
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject;
using Devour.Enhancements;
using Pathfinding;
using Photon.Bolt;
using UdpKit.Platform.Photon;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

internal static class PursuitTests
{
    internal static void Run(Player player, Settings settings, Action tick, Action<bool, string> check)
    {
        var owner = player.Owner;
        var prior = (owner.entity, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer,
            BehaviorManager.instance, player.Camera.transform.forward);
        BoltNetwork.IsRunning = BoltNetwork.IsServer = BoltNetwork.IsSinglePlayer = true;
        player.Camera.transform.forward = new(0, 0, 1);
        void Set(Key key, float value) => settings.Set(Option.All[(int)key], value);
        var boss = new AzazelZaraBehaviour { entity = Entity(1) };
        var agent = new RichAI { Corners = [new(0, 0, 5), new(-3, 0, 5), new(-3, 0, 0), default] };
        boss.transform.position = agent.Corners[0];
        boss.gameObject.Component = boss;
        boss.Children = [agent, boss.entity];
        var me = Loader(owner, 2);
        var ally = Loader(new NolanBehaviour(), 3);
        ally.transform.position = new(8, 0, 6);
        ally.state.PlayerName = "江\n南";
        Object.Scene = [boss, ally, ally.entity, owner.entity, boss.entity];
        UnityEngine.SceneManagement.SceneManager.Current++;

        var chase = new AnnaPursue { azazelBehaviour = boss, richAI = agent };
        chase.target.Value = me.gameObject;
        var wander = new AnnaWander();
        var seek = new AdvancedSeek();
        var stack = new Stack<int>([0]);
        var tree = new BehaviorManager.BehaviorTree { taskList = [chase, wander, seek], activeStack = [stack] };
        tree.behavior.gameObject = boss.gameObject;
        BehaviorManager.instance = new BehaviorManager { BehaviorTrees = [tree] };
        chase.Owner = tree.behavior;
        void Task(int index)
        {
            stack.Clear();
            stack.Push(index);
            NavigationSampler.Observe(chase, index == 0);
        }
        Task(0);
        var advance = tick;
        tick = () =>
        {
            if (stack.Count > 0 && stack.Peek() == 0) NavigationSampler.Observe(chase, true);
            advance();
        };

        var sampler = new NavigationSampler();
        var frame = new BossFrame();
        BossPlan Sample(PursuitInfo info = PursuitInfo.All)
        {
            sampler.Read(frame, info);
            return frame.Find(1);
        }
        check(Sample(PursuitInfo.Target) is { Count: 0, Target: 2, Kind: Intent.Chase } && agent.Queries == 0,
            "target-only sampling never asks the game to calculate a path");
        var plan = Sample();
        check(plan.Count == 3 && plan.Points[0] == new Vector3(-3, 0, 5) && plan.Points[2] == default,
            "the path starts at the displayed actor and excludes the sampled origin");
        agent.Stale = true;
        check(Sample() is { Count: 0, Target: 2 }, "stale corners are not drawn, active lock remains");
        agent.Stale = false;
        agent.traversingOffMeshLink = true;
        check(Sample().Count == 0, "do not interpolate off-mesh links");
        agent.traversingOffMeshLink = false;
        agent.pathPending = true;
        var child = new GameObject("Character target");
        child.transform.SetParent(me.gameObject.transform, false);
        chase.target.Value = child;
        check(Sample() is { Count: 3, Target: 2 }, "target child resolves while the chase is repathing");
        chase.target.Value = ally.gameObject;
        check(Sample() is { Count: 0, Target: 3 } && Sample().Count == 0, "no previous victim's route on retarget");
        agent.seeker.prevPath.pathID++;
        check(Sample() is { Count: 3, Target: 3 }, "new completed route even during the next path request");
        agent.Stale = true;
        check(Sample() is { Count: 0, Target: 3 }, "repath cannot revive stale corners");
        agent.Stale = false;
        chase.target.Value = me.gameObject;
        agent.pathPending = false;
        agent.isStopped = true;
        check(Sample().Count == 0, "stopped agent");
        agent.isStopped = false;
        agent.reachedEndOfPath = true;
        check(Sample().Count == 0, "path complete");
        agent.reachedEndOfPath = false;
        agent.hasPath = false;
        check(Sample().Count == 0, "no straight line invented when the AI has no path");
        agent.hasPath = true;
        var savedPath = agent.Corners;
        agent.Corners = [default, new(5, 0, 4), new(float.NaN, 0, 8)];
        check(Sample().Count == 0, "invalid corner clears the entire line");
        agent.Corners = Enumerable.Range(0, 49).Select(i => new Vector3(i, 0, i)).ToArray();
        check(Sample().Count == BossPlan.Capacity && plan.Points[^1].x == BossPlan.Capacity, "truncate without shortcuts");
        chase.isSeekingUnreachablePlayer.Value = true;
        check(Sample() is { Kind: Intent.Search, Count: 1, Target: 0 } && plan.Points[0].x == 48, "actual search goal");
        chase.isSeekingUnreachablePlayer.Value = false;
        Task(1);
        check(Sample() is { Kind: Intent.Wander, Target: 0 }, "stale target variables cannot retain a lock");
        wander.isSeekingHidingSpot.Value = true;
        check(Sample() is { Kind: Intent.Search, Count: 1 }, "wander searching hiding place");
        wander.isSeekingHidingSpot.Value = false;
        Task(2);
        foreach (string name in new[] { "HeadbangSpotPos", "EggSpawnPoint", "NearestHolePosition", "ExitHolePosition", "CalmDownPoint" })
        {
            seek.targetPosition.Name = name;
            check(Sample() == null, "special destination is not player search " + name);
        }
        seek.targetPosition.Name = "HidingSpotPoint";
        check(Sample() is { Kind: Intent.Search, Count: 1 }, "hiding spot");
        seek.targetPosition.Name = null;
        seek.target.Name = "UnreachableSeekPoint";
        check(Sample() is { Kind: Intent.Search, Count: 1 }, "unreachable seek point");
        NavigationSampler.Observe(chase, true);
        tree.activeStack.Add(new Stack<int>([0]));
        check(Sample().Kind == Intent.Chase && frame.Count == 1, "chase wins over parallel search for one actor");
        tree.activeStack.RemoveAt(1);
        Task(0);
        var replacement = new AnnaPursue { Owner = tree.behavior, azazelBehaviour = boss, richAI = agent };
        replacement.target.Value = ally.gameObject;
        NavigationSampler.Observe(replacement, true);
        NavigationSampler.Observe(chase, false);
        check(Sample()?.Target == 3, "late end of previous task cannot erase new pursuit");
        NavigationSampler.Observe(replacement, false);
        check(Sample() == null, "ended chase cannot survive through a stale stack entry");
        Task(0);
        Time.frameCount += 4;
        check(Sample() == null, "missing end cannot preserve a stale pursuit");
        Task(0);
        agent.Corners = savedPath;
        tree.behavior.gameObject = new GameObject("nested behavior");
        tree.activeStack.Clear();
        check(Sample() is { Target: 2, Count: 3 }, "running nested pursuit uses the agent on the task without a stack");
        chase.azazelBehaviour = null;
        check(Sample() == null, "tasks without a boss cannot report pursuit");
        chase.azazelBehaviour = boss;
        tree.activeStack.Add(stack);
        tree.behavior.gameObject = boss.gameObject;
        Task(0);
        boss.state.AbilityIntData = 911;
        check(Sample() == null, "stagger releases pursuit");
        boss.state.AbilityIntData = 0;
        boss.Calming = true;
        check(Sample() == null, "calming releases pursuit");
        boss.Calming = false;
        boss.state.IsHidden = true;
        check(Sample() == null, "hidden boss");
        boss.state.IsHidden = false;
        tree.behavior.isPaused = true;
        check(Sample() == null, "paused tree");
        tree.behavior.isPaused = false;
        tree.destroyBehavior = true;
        check(Sample() == null, "destroyed tree");
        tree.destroyBehavior = false;
        Task(-1);
        check(Sample() == null, "popped task");
        Task(0);
        agent.Corners = savedPath;
        Set(Key.Radar, 1);
        TestHud();
        WorldRouteTests.Run(player, settings, boss, agent, tick, Task, chase,
            me.gameObject, ally.gameObject, check);

        (owner.entity, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer,
            BehaviorManager.instance, player.Camera.transform.forward) = prior;
        Projection(check);
        PursuitNetworkTests.Run(check);

        void TestHud()
        {
            IEnumerable<GameObject> Nodes(string root, string layer) => GameObject.Widgets.Where(o =>
                o && o.activeInHierarchy && o.transform.parent?.gameObject.Name == layer &&
                o.transform.parent.parent.gameObject.Name == root && o.transform.parent.parent.gameObject.activeInHierarchy);
            const string top = "Tactical compass", map = "Radar";
            Image[] Icons(string root) => Nodes(root, "Markers").Select(o => o.GetComponent<Image>()).ToArray();
            Image[] Lines() => Nodes(map, "Background").Skip(5).Select(o => o.GetComponent<Image>()).ToArray();
            Image[] Center() => Icons(top).Where(i => Math.Abs(i.rectTransform.anchoredPosition.y) < 60).ToArray();
            bool HasName() => Nodes(top, "Labels").Any(o => o.GetComponent<Text>().text == "江南");
            Image[] CompassBoss(int count) => Icons(top)
                .Where(i => Math.Abs(i.rectTransform.anchoredPosition.y) >= 60).TakeLast(count).ToArray();
            void Mirrored(int count)
            {
                var originals = CompassBoss(count);
                var copies = Center();
                check(originals.Length == count && copies.Length == count && originals.Zip(copies).All(pair =>
                    pair.First.sprite == pair.Second.sprite && pair.First.color == pair.Second.color &&
                    pair.First.rectTransform.sizeDelta == pair.Second.rectTransform.sizeDelta &&
                    Math.Abs(pair.First.rectTransform.anchoredPosition.y - pair.Second.rectTransform.anchoredPosition.y - 283) < .0001f),
                    "screen center uses the compass skull and complete alert at the same size and phase, " +
                    $"copies={copies.Length}, offsets=" + string.Join(",", originals.Zip(copies)
                        .Select(pair => pair.First.rectTransform.anchoredPosition.y - pair.Second.rectTransform.anchoredPosition.y)));
                check(Math.Abs(copies[0].rectTransform.anchoredPosition.x) < .001f, "boss centered on reticle");
            }

            tick();
            Mirrored(6);
            var locked = Center()[0].sprite;
            var pursuitRing = Center()[1].sprite;
            check(Icons(map).Any(i => i.sprite == pursuitRing) && NavigationArt.Shape(Glyph.PursuitReticle, 0, 0) > 0 &&
                NavigationArt.Shape(Glyph.PursuitReticle, .78f, 0) < 0, "pursuit alone shows a hollow reticle");
            check(Icons(map).Any(i => i.sprite == locked) &&
                NavigationArt.Shape(Glyph.LockedSkull, .9f, .9f) < 0 &&
                NavigationArt.Shape(Glyph.Skull, .9f, .9f) > 0, "self pursuit adds lock corners in all views");
            void SightResult(BehaviorDesigner.Runtime.Tasks.TaskStatus result) =>
                NavigationVision.Observe(71, result, boss.gameObject, me.gameObject);
            SightResult(BehaviorDesigner.Runtime.Tasks.TaskStatus.Success);
            tick();
            Mirrored(7);
            check(Icons(map).Length == 9 && Center()[2].sprite == Icons(map)[^5].sprite,
                "confirmed sight is shared with radar");
            var eye = Center()[2].sprite;
            foreach (var group in new[] { Center(), Icons(map), Icons(top) })
            {
                var ring = group.First(i => i.sprite == pursuitRing).rectTransform;
                var sight = group.First(i => i.sprite == eye).rectTransform;
                check(ring.anchoredPosition == sight.anchoredPosition && sight.sizeDelta.x < ring.sizeDelta.x * .7f,
                    "pursuit ring encloses confirmed sight");
            }
            foreach (var direction in new[] { -1, 1 })
            {
                boss.transform.position = new(direction, 2.5f, -3);
                SightResult(BehaviorDesigner.Runtime.Tasks.TaskStatus.Success);
                tick();
                var rear = CompassBoss(9);
                check(rear[8].rectTransform.anchoredPosition.x == rear[0].rectTransform.anchoredPosition.x &&
                    rear[8].rectTransform.anchoredPosition.y > rear[0].rectTransform.anchoredPosition.y, "height stays above rear marker");
                check(rear[1].rectTransform.anchoredPosition.x == rear[5].rectTransform.anchoredPosition.x &&
                    rear[1].rectTransform.anchoredPosition.y > rear[0].rectTransform.anchoredPosition.y &&
                    rear[5].rectTransform.anchoredPosition.y < rear[0].rectTransform.anchoredPosition.y,
                    "pursuit above warning at compass edge");
                var middle = Center();
                foreach (int index in new[] { 1, 2, 5, 6 })
                    check(Math.Abs(rear[index].rectTransform.anchoredPosition.x - rear[0].rectTransform.anchoredPosition.x -
                        middle[index].rectTransform.anchoredPosition.x) < .001f, "same compass and center badge order");
                var mapBoss = Icons(map).Skip(2).ToArray();
                var origin = mapBoss[0].rectTransform.anchoredPosition;
                var upper = mapBoss[1].rectTransform.anchoredPosition;
                var lower = mapBoss[5].rectTransform.anchoredPosition;
                check(upper.x - origin.x > (mapBoss[0].rectTransform.sizeDelta.x + mapBoss[1].rectTransform.sizeDelta.x) / 2 &&
                    upper.x == lower.x && upper.y > origin.y && lower.y < origin.y &&
                    upper.y - lower.y >= mapBoss[1].rectTransform.sizeDelta.y, "separate right radar badges");
                var offsets = new[] { 0, 1, 5, 7 };
                for (int i = 0; i < offsets.Length; i++)
                for (int j = 0; j < i; j++)
                {
                    var a = rear[offsets[i]].rectTransform;
                    var b = rear[offsets[j]].rectTransform;
                    check(Math.Abs(a.anchoredPosition.x - b.anchoredPosition.x) >=
                        (a.sizeDelta.x + b.sizeDelta.x) / 2 || Math.Abs(a.anchoredPosition.y - b.anchoredPosition.y) >=
                        (a.sizeDelta.y + b.sizeDelta.y) / 2, "skull, pursuit reticle, stain and edge have separate slots");
                }
            }
            boss.transform.position = new(0, 3, 19);
            tick();
            var farCenter = Center();
            check(farCenter.Length >= 2 && farCenter[0].rectTransform.sizeDelta.x < 19 &&
                Math.Abs(farCenter[^1].rectTransform.sizeDelta.y - 10 * (farCenter[0].rectTransform.sizeDelta.x / 19)) < .001f,
                "central pursuit height arrow scales down with its icon");
            boss.transform.position = new(0, 0, 5);
            SightResult(BehaviorDesigner.Runtime.Tasks.TaskStatus.Failure);
            tick();
            Mirrored(6);
            Task(1);
            SightResult(BehaviorDesigner.Runtime.Tasks.TaskStatus.Success);
            tick();
            check(Center().Length == 0 && Icons(map).Length == 8, "sight without chase never creates a central boss");
            check(!Icons(map).Concat(Icons(top)).Any(i => i.sprite == locked || i.sprite == pursuitRing), "sight alone has no lock corners");
            Time.unscaledTime += .4f;
            tick();
            check(Icons(map).Length == 7, "unrefreshed sight expires during wander");
            Task(0);
            tick();
            Vector2[] Positions(string root) => Icons(root).Select(i => i.rectTransform.anchoredPosition).ToArray();
            var before = Positions(top);
            var radarBefore = Positions(map);
            var bannerObject = new GameObject("Goat Count", typeof(RectTransform));
            var banner = owner.gameUI.goatCountCanvasGroup = bannerObject.AddComponent<CanvasGroup>();
            var rect = (RectTransform)bannerObject.transform;
            rect.SetParent(owner.gameUI.messageMonitorCanvasGroup.transform.parent, false);
            rect.SetSiblingIndex(20);
            rect.sizeDelta = new(256, 128);
            rect.localScale = Vector3.one * .7f;
            foreach (var alpha in new[] { .3f, 1, 0 })
            {
                banner.alpha = alpha;
                // Freeze the animation clock while comparing the moving blood drops.
                Camera.onPreRender.Invoke(player.Camera);
                Mirrored(6);
                check(Positions(top).SequenceEqual(before) && Positions(map).SequenceEqual(radarBefore),
                    "fading banner cannot move compass, center or radar");
                foreach (string name in new[] { top, map })
                {
                    var canvas = Icons(name)[0].transform.parent.parent.gameObject.GetComponent<Canvas>();
                    check(canvas.overrideSorting && canvas.sortingOrder == 14 && canvas.sortingLayerID == 9 &&
                        banner.alpha == alpha && rect.GetSiblingIndex() == 20, "overlay above untouched native banner");
                }
            }
            owner.gameUI.goatCountCanvasGroup = null;
            var first = Lines();
            check(first.Length == 6 && Icons(map).Length == 8, "pulse and solid chase strokes, radar alert");
            float opacity = first[0].color.a;
            tick();
            check(Lines()[0].color.a != opacity, "red pulse moves independently of the boss color");
            int allocated = GameObject.Widgets.Count;
            for (int i = 0; i < 25; i++) tick();
            check(GameObject.Widgets.Count == allocated, "stable path and two animated alerts reuse canvas nodes");
            boss.transform.position = new(0, 0, 5.01f);
            tick();
            Mirrored(3);
            boss.transform.position = new(0, 0, 10);
            tick();
            Mirrored(3);
            boss.transform.position = new(0, 0, 10.01f);
            tick();
            Mirrored(2);
            boss.transform.position = new(0, 0, 35);
            tick();
            check(Center().Length == 2, "center survives compass range exit");
            boss.transform.position = new(0, 0, 5);
            tick();

            var solid = new BoxCollider { gameObject = new GameObject("SM_Abattoir_Wall_4x4_LOD0"),
                bounds = new Bounds(default, new(3, 3, .1f)) };
            boss.transform.position = new(0, 3, 3);
            Set(Key.CompassBosses, (int)IndicatorMode.ThroughWalls);
            Physics.Rays = _ => [new RaycastHit { collider = solid, distance = 2 }];
            for (int i = 0; i < 10; i++) tick();
            check(Center().Length == 3 && Lines().Length == 0, "cross-floor obstruction suppresses only alerts and hidden radar route");
            Physics.Rays = null;
            tick();
            check(Center().Length == 7 && Center()[^1].rectTransform.anchoredPosition.x == 0 && Center()[^1].rectTransform.anchoredPosition.y > 0,
                "unobstructed high chase restores warning alongside height cue");
            boss.transform.position = new(0, -3, 3);
            tick();
            Mirrored(7);
            check(Center()[^1].rectTransform.anchoredPosition.x == 0 && Center()[^1].rectTransform.anchoredPosition.y < 0,
                "lower target places arrow directly below skull");
            Set(Key.CompassBosses, (int)IndicatorMode.Unobstructed);
            boss.transform.position = new(0, 0, 5);
            chase.target.Value = ally.gameObject;
            tick();
            check(Center().Length == 0 && HasName() && Icons(top).Length == 8 && Lines().Length == 3 &&
                Icons(map).Length == 8, "switch to teammate shows name and reticles, stops pulse");
            check(!Icons(map).Concat(Icons(top)).Any(i => i.sprite == locked), "teammate pursuit clears personal lock");
            var reticle = Icons(top)[2];
            check(reticle.color.g < .1f && Icons(map).Any(i => i.sprite == reticle.sprite) &&
                reticle.rectTransform.anchoredPosition != Icons(top)[1].rectTransform.anchoredPosition,
                "one red crosshair sits beside the currently targeted teammate in both views");
            Set(Key.RadarBosses, 0);
            tick();
            check(HasName() && Icons(map).Length == 2 && Lines().Length == 0, "no radar pursuit when radar boss is off");
            Set(Key.RadarBosses, 2);
            ally.behaviour.Crawling = true;
            tick();
            check(!HasName() && Icons(map).Length == 7 && Lines().Length == 0, "downing clears lock and routes");
            ally.behaviour.Crawling = false;
            ally.entity.IsAttached = false;
            tick();
            check(!HasName() && Icons(map).Length == 6 && Lines().Length == 0, "departed player never leaves a target");
            ally.entity.IsAttached = true;
            Task(1);
            tick();
            check(!HasName() && Lines().Length > 3 && Lines().All(line => line.color.a < .55f &&
                line.rectTransform.sizeDelta.x <= 6.01f), "low opacity dashed wander without a target");
            Task(2);
            tick();
            check(Lines().Length == 1 && Lines()[0].rectTransform.sizeDelta == new Vector2(13, 13) &&
                NavigationArt.Shape(Glyph.SearchGoal, 0, 0) > 0, "search only shows a hollow destination");
            agent.Corners = [default, new(21, 0, 0)];
            tick();
            check(Lines().Length == 0, "search outside radar is not clamped onto the edge");
            agent.Corners = savedPath;
            stack.Clear();
            tick();
            check(Center().Length == 0 && !HasName() && Icons(top).Length == 7 && Lines().Length == 0,
                "no active task, no pursuit effects, distance alerts intact");
            Task(0);
            chase.target.Value = me.gameObject;
            var savedPoller = PhotonPoller._instance;
            var room = new Photon.Realtime.Room(81) { Players = { [1] = new(1), [2] = new(2) } };
            var server = new Photon.Realtime.LoadBalancingClient { CurrentRoom = room, LocalPlayer = room.Players[1] };
            var client = new Photon.Realtime.LoadBalancingClient { CurrentRoom = room, LocalPlayer = room.Players[2] };
            var poller = PhotonPoller._instance = new PhotonPoller { LoadBalancerClient = client };
            BoltNetwork.IsSinglePlayer = BoltNetwork.IsServer = false;
            tick();
            check(Center().Length == 0 && !HasName() && Lines().Length == 0 && Icons(top).Length == 7,
                "guest never infers pursuit from local AI or proximity when the host has no mod");
            boss.entity.IsOwner = true;
            tick();
            check(Center().Length > 0 && Lines().Length > 0, "a locally owned boss uses the actual running native task without a publisher");
            boss.entity.IsOwner = false;
            tick();
            check(Center().Length == 0 && Lines().Length == 0, "a proxy cannot reuse a previously owned route");
            using (var publisher = new NavigationChannel())
            {
                void Server()
                {
                    BoltNetwork.IsServer = true;
                    poller.LoadBalancerClient = server;
                    publisher.Poll(Time.unscaledTime, 0);
                }
                void Client()
                {
                    BoltNetwork.IsServer = false;
                    poller.LoadBalancerClient = client;
                }
                Server();
                Client();
                Time.unscaledTime += .4f;
                tick();
                Server();
                chase.target.Value = ally.gameObject;
                Sample();
                publisher.Send(frame, PursuitInfo.All, Time.unscaledTime);
                Client();
                SnapshotEvents.OnEvent(poller, server.Sent.Single().Event);
                tick();
                check(HasName() && Lines().Length == 3 && Icons(map).Length == 8 && Center().Length == 0,
                    "real HUD consumes the host's active task, local character name and route");
                ally.behaviour.Crawling = true;
                tick();
                check(!HasName() && Lines().Length == 0 && Icons(map).Length == 7,
                    "local knockout cancels remote pursuit before the next snapshot");
                ally.behaviour.Crawling = false;
                tick();
                check(!HasName() && Lines().Length == 0,
                    "a teammate returning to play cannot restore a pre-knockout chase");
                Time.unscaledTime += .12f;
                Server();
                Sample();
                publisher.Send(frame, PursuitInfo.All, Time.unscaledTime);
                Client();
                SnapshotEvents.OnEvent(poller, server.Sent.Last().Event);
                tick();
                check(HasName() && Lines().Length == 3, "a fresh chase of the same teammate is allowed");
                Time.unscaledTime += .1f;
                Server();
                chase.target.Value = me.gameObject;
                Sample();
                publisher.Send(frame, PursuitInfo.All, Time.unscaledTime);
                Client();
                SnapshotEvents.OnEvent(poller, server.Sent.Last().Event);
                tick();
                Mirrored(6);
                boss.state.AbilityIntData = 911;
                tick();
                check(Center().Length == 0 && Lines().Length == 0, "native stagger cancels guest pursuit immediately");
                boss.state.AbilityIntData = 0;
                tick();
                check(Center().Length == 0 && Lines().Length == 0, "an old route cannot return after the stagger");
                Time.unscaledTime += .12f;
                Server();
                Sample();
                publisher.Send(frame, PursuitInfo.All, Time.unscaledTime);
                Client();
                SnapshotEvents.OnEvent(poller, server.Sent.Last().Event);
                tick();
                check(Center().Length > 0 && Lines().Length > 0, "a fresh native chase after stagger is displayed");
                owner.Crawling = true;
                tick();
                check(Center().Length == 0 && Lines().Length == 0, "local knockout also cancels a chase of oneself");
                owner.Crawling = false;
                Time.unscaledTime += .51f;
                tick();
                check(Lines().Length == 0 && Center().Length == 0 && Icons(top).Length == 7,
                    "lost host data removes all pursuit effects while preserving original proximity warnings");
                Set(Key.Compass, 0);
                Set(Key.Radar, 0);
                Set(Key.SceneMode, 1);
                Set(Key.SceneWanderRoute, 0);
                Set(Key.SceneSearchPoint, 0);
                Time.unscaledTime += .4f;
                tick();
                Server();
                check(publisher.Demand == (byte)(PursuitInfo.ChasePath | PursuitInfo.Target), "center and world-only guest subscribes to chase and target");
                agent.Corners = [boss.transform.position, new(-3, 1.5f, 5), new(-3, 1.5f, 1)];
                Sample();
                publisher.Send(frame, PursuitInfo.All, Time.unscaledTime);
                Client();
                SnapshotEvents.OnEvent(poller, server.Sent.Last().Event);
                var ground = Physics.GroundRays;
                var floor = new BoxCollider();
                Physics.GroundRays = (p, _, _) => [new RaycastHit { collider = floor, normal = new(0, 1, 0),
                    point = new(p.x, Math.Min(1.5f, -p.x * .5f), p.z) }];
                UnityEngine.Rendering.CommandBuffer Draw()
                {
                    tick();
                    Camera.onPreCull?.Invoke(player.Camera);
                    var result = player.Camera.Buffer;
                    Camera.onPostRender?.Invoke(player.Camera);
                    return result;
                }
                var (mesh, _, material, _) = Draw().Calls.Single();
                check(mesh.RouteVertices.Max(p => p.y) > 1.5f && material.Numbers["_Pitch"] == 1 &&
                    Icons(map).Length == 0 && Center().Length > 0, "guest draws host height without a compass or radar");
                boss.transform.position = new(-.2f, .1f, 5);
                check(Draw() != null && Math.Abs(material.Numbers["_Travel"] - MathF.Sqrt(.05f)) < .001f,
                    "guest arrows follow the observed boss between snapshots");
                Time.unscaledTime += .51f;
                check(Draw() == null, "no cached world route after a lost host snapshot");
                boss.transform.position = savedPath[0];
                agent.Corners = savedPath;
                Physics.GroundRays = ground;
                Set(Key.SceneMode, 0);
                Set(Key.SceneWanderRoute, 1);
                Set(Key.SceneSearchPoint, 1);
                Set(Key.Compass, 1);
                Set(Key.Radar, 1);
                tick();
            }
            BoltNetwork.IsSinglePlayer = BoltNetwork.IsServer = true;
            PhotonPoller._instance = savedPoller;
            tick();
            check(NavigationPursuit.ShortName("\t \r") == null && NavigationPursuit.ShortName("一二三四五六七八") == "一二三四五六…" &&
                NavigationPursuit.ShortName("abcd👨‍👩‍👧‍👦efghijkl") == "abcd👨‍👩‍👧‍👦efghij…", "single-line, grapheme-safe name labels");
        }
    }

    private static BoltEntity Entity(ulong id) => new() { NetworkId = new(id), IsAttached = true };
    private static CharacterLoader Loader(NolanBehaviour owner, ulong id)
    {
        var value = owner.entity = Entity(id);
        var loader = new CharacterLoader { behaviour = owner, entity = value, Component = value };
        value.Component = loader.gameObject.Component = loader;
        loader.gameObject.Children = [owner];
        return loader;
    }

    private static void Projection(Action<bool, string> check)
    {
        for (int yaw = 0; yaw < 360; yaw++)
        {
            var origin = new Vector3(17, 2, -33);
            var p = new RadarProjection(origin, yaw, 5).Project(new(20, 9, -29));
            var expected = NavigationLayout.Polar(Bearing.From(origin, new(20, 9, -29), yaw).Angle, 25);
            check(Math.Abs(p.x - expected.X) < .0001f && Math.Abs(p.y - expected.Y) < .0001f,
                "path rotates with radar bearing " + yaw);
        }
        check(RadarProjection.Clip(new(-30, 0), new(30, 0), 10, out var start, out var end) &&
            start == new Vector2(-10, 0) && end == new Vector2(10, 0), "both ends clipped");
        check(RadarProjection.Clip(new(0, 6), new(20, 6), 10, out start, out end) &&
            start == new Vector2(0, 6) && end == new Vector2(8, 6), "path leaves radar");
        check(!RadarProjection.Clip(new(-30, 15), new(30, 15), 10, out _, out _) &&
            !RadarProjection.Clip(default, default, 10, out _, out _), "outside segment and coincident corners");
    }
}

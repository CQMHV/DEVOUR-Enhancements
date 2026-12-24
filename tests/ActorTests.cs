// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using SliderSetting = Devour.ModSettingsMenu.SliderSetting;

internal static class ActorTests
{
    public static void Run(Player player, Settings settings, Action<bool, string> check)
    {
        var camera = player.Camera;
        void Set(Key key, float value) => settings.Set(Option.All[(int)key], value);
        void Mode(Key key, HighlightMode value) => Set(key, (int)value);
        void Draw() => Camera.onPreCull.Invoke(camera);
        void End() => Camera.onPostRender.Invoke(camera);
        SliderSetting Slider(Key key) => (SliderSetting)Devour.ModSettingsMenu.SettingsMenu.Mods.Single()
            .Pages.Single(p => p.Title.Key == "page.indicators").Items.OfType<Devour.ModSettingsMenu.SubpageSetting>().First().Child.Items.Single(item => item.Visible && item.Label.Key == "option." + key);
        var scene = new List<Object>();
        BoltEntity Actor(MonoBehaviour behaviour)
        {
            var entity = new GameObject("actor").AddComponent<BoltEntity>();
            entity.IsAttached = true;
            entity.Component = behaviour;
            behaviour.gameObject = entity.gameObject;
            if (behaviour is CharacterLoader playerLoader) playerLoader.entity = entity;
            scene.Add(behaviour);
            return entity;
        }
        SkinnedMeshRenderer Skin(Transform parent, int parts = 1)
        {
            var s = new SkinnedMeshRenderer();
            s.sharedMesh.subMeshCount = parts;
            s.transform.SetParent(parent, false);
            scene.Add(s);
            return s;
        }
        var offering = Skin(Actor(new GoatBehaviour()).transform);
        var self = Actor(new CharacterLoader { behaviour = player.Owner });
        var mine = Skin(self.transform);
        var boss = Actor(new SurvivalAzazelBehaviour());
        boss.IsAttached = false;
        var bossBody = Skin(boss.transform);
        var lod = Skin(boss.transform);
        var group = new LODGroup(new LOD([bossBody], .70f), new LOD([lod], .049f));
        var spiderForm = Skin(boss.transform);
        var spiderGroup = new LODGroup(new LOD([spiderForm], .047f));
        spiderForm.gameObject.SetActive(false);
        spiderGroup.gameObject.SetActive(false);
        boss.Component.Children = [group, spiderGroup];
        bossBody.isVisible = lod.isVisible = false;
        bossBody.sharedMesh.isReadable = false;
        bossBody.transform.position = new(1, 2, 3);
        bossBody.transform.lossyScale = new(.1f, .1f, .1f);
        var hidden = Skin(boss.transform);
        hidden.forceRenderingOff = true;
        var shadow = Skin(boss.transform);
        shadow.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        var inactive = Skin(boss.transform);
        inactive.gameObject.SetActive(false);
        var gear = new Transform();
        var loader = new CharacterLoader { behaviour = new NolanBehaviour(), hipsTransform = gear };
        var remote = Actor(loader);
        remote.IsOwner = remote.IsControlled = true;
        remote.transform.SetParent(boss.transform, false);
        gear.SetParent(remote.transform, false);
        var carried = Skin(gear);
        var original = Skin(remote.transform);
        loader.skinnedMeshRenderers = [original];
        original.forceRenderingOff = true;
        var replacement = Skin(remote.transform, 2);
        replacement.transform.lossyScale = new(.82f, .82f, .82f);
        var exception = Skin(Actor(new MonoBehaviour()).transform);
        MonoBehaviour[] types = [new SurvivalDemonBehaviour(), new GhostBehaviour(), new BoarBehaviour(),
            new SpiderBehaviour(), new MonkeyBehaviour(), new CorpseBehaviour(), new CrowBehaviour()];
        var minions = types.Select(t => Skin(Actor(t).transform)).ToArray();
        minions[0].transform.lossyScale = new(.7f, .7f, .8f);
        minions[2].transform.lossyScale = new(70, 70, 70);
        minions[3].transform.lossyScale = new(.2f, .2f, .2f);
        minions[4].transform.lossyScale = new(130, 130, 130);
        minions[0].allowOcclusionWhenDynamic = false;
        Object.Scene = scene.ToArray();
        Plugin.Messages.Clear();
        using var actors = new ActorHighlights(player, settings);
        Draw();
        check(camera.Buffer == null, "no camera work by default");
        End();
        Mode(Key.Offerings, HighlightMode.VisibleOnly);
        Draw();
        check(camera.Buffer.Calls.Any(c => c.Mesh.Source == offering), "animal offering outline without interactable");
        End();
        Mode(Key.Offerings, HighlightMode.GameDefault);
        Mode(Key.Teammates, HighlightMode.ThroughWalls);
        Camera.onPreCull.Invoke(new Camera());
        check(camera.Buffer == null, "other camera");
        Draw();
        var buffer = camera.Buffer;
        var calls = buffer.Calls;
        void CheckAlignment(SkinnedMeshRenderer part, string scenario)
        {
            var expected = part.transform.TransformPoint(part.sharedMesh.Sample);
            var passes = camera.Buffer.Calls.Where(c => c.Mesh.Source == part).ToArray();
            check(passes.Length == part.sharedMesh.subMeshCount * 2 && passes.All(c =>
                (c.Matrix.MultiplyPoint3x4(c.Mesh.Sample) - expected).sqrMagnitude < 1e-8f),
                "mask and fill must match the posed world vertex: " + scenario);
        }
        CheckAlignment(replacement, "scaled remote outfit");
        check(calls.Count == 4 && calls.All(c => c.Mesh.Source == replacement) && calls[1].Part == 1,
            "only current teammate outfit through capture, without props or self");
        check(calls[0].Material.Source == "Materials/OutlineMask" &&
            calls[2].Material.Source == "Materials/OutlineFill" &&
            calls.All(c => c.Material.Numbers["_ZTest"] == 8) &&
            calls[2].Material.Tint.b == 1 && calls[2].Material.Numbers["_MaxVisDistance"] == 10,
            "native masks, two submeshes, depth mode, cyan");
        check(replacement.allowOcclusionWhenDynamic && mine.allowOcclusionWhenDynamic &&
            carried.allowOcclusionWhenDynamic && original.forceRenderingOff, "do not change occlusion or hidden states");
        Camera.onPostRender.Invoke(new Camera());
        check(camera.Buffer == buffer, "foreign render cannot detach");
        End();
        check(camera.Buffer == null && calls.Count == 0 && replacement.allowOcclusionWhenDynamic,
            "clear draw list, leave culling intact");
        remote.HasControl = true;
        Draw();
        check(camera.Buffer == null, "controlled locally");
        End();
        remote.HasControl = false;
        remote.IsControlled = false;
        Draw();
        check(camera.Buffer == null, "owner without delegation");
        End();
        remote.IsOwner = false;
        loader.hasLoadedOutfit = false;
        Draw();
        check(camera.Buffer == null, "waiting for remote outfit");
        End();
        loader.hasLoadedOutfit = true;
        remote.IsAttached = false;
        Draw();
        check(camera.Buffer == null, "detached");
        End();
        remote.IsAttached = true;
        Mode(Key.Teammates, HighlightMode.GameDefault);
        Mode(Key.Bosses, HighlightMode.ThroughWalls);
        Draw();
        check(calls.Count == 2 && calls.All(c => c.Mesh.Source == bossBody) && calls.Last().Material.Tint.r == 1 &&
            calls.Last().Material.Tint.g < .2f && calls.Last().Material.Numbers["_MinVisDistance"] == 9,
            "unattached boss in red, single LOD, no nested player, fade only at range edge");
        check(Plugin.Messages.Count == 2 && Plugin.Messages[0].Contains("Boss found") &&
            Plugin.Messages[1].Contains("Boss submitted"), "separate discovery and submission signals");
        End();
        bossBody.isVisible = true;
        Draw();
        check(calls.Count == 2 && calls[0].Mesh.Source == bossBody && calls.Last().Material.Tint.g < .2f,
            "direct view keeps boss outline when in front of the camera");
        End();
        bossBody.isVisible = false;
        Draw();
        check(camera.Buffers.ContainsKey(CameraEvent.AfterForwardAlpha) && !bossBody.isVisible &&
            bossBody.Bakes == 3 && lod.Bakes == 0 && !bossBody.sharedMesh.isReadable &&
            calls[0].Matrix == bossBody.transform.localToWorldMatrix && calls[0].Mesh != bossBody.sharedMesh,
            "bake an occluded, non-readable boss before image effects with its scale applied once");
        var closePose = calls[0].Mesh;
        CheckAlignment(bossBody, "occluded boss with small import scale");
        End();
        group.transform.position = new(4, 0, 0);
        Draw();
        check(calls.Count == 2 && calls.All(c => c.Mesh.Source == lod) && !lod.isVisible &&
            lod.Bakes == 1 && bossBody.Bakes == 3, "one lower LOD behind a wall");
        End();
        group.transform.lossyScale = new(1, 3, 1);
        Draw();
        check(calls.Count == 2 && calls[0].Mesh == closePose && bossBody.Bakes == 4,
            "screen height accounts for world scale and reuses pose");
        End();
        group.transform.lossyScale = new(1, 1, 1);
        QualitySettings.lodBias = 3;
        Draw();
        check(calls.Count == 2 && calls[0].Mesh == closePose, "quality bias affects level selection");
        End();
        QualitySettings.lodBias = 1;
        group.transform.position = default;
        bossBody.forceRenderingOff = true;
        Draw();
        check(calls.Count == 2 && calls[0].Mesh.Source == lod, "never revive a hidden high LOD");
        End();
        bossBody.forceRenderingOff = false;
        int closeBakes = bossBody.Bakes;
        group.transform.position = new(0, 0, -5);
        int lowBakes = lod.Bakes;
        Draw();
        check(camera.Buffer == null && bossBody.Bakes == closeBakes && lod.Bakes == lowBakes,
            "skip out-of-frustum groups before baking");
        End();
        group.transform.position = default;
        bossBody.bounds = new(new(0, 0, -5), new(1, 2, 1));
        Draw();
        check(calls.Count == 2 && calls[0].Mesh == closePose,
            "live group position supersedes stale bounds on an occluded skin");
        End();
        bossBody.bounds = new(default, new(1, 2, 1));
        group.gameObject.SetActive(false);
        spiderForm.gameObject.SetActive(true);
        spiderGroup.gameObject.SetActive(true);
        Draw();
        check(calls.Count == 2 && calls[0].Mesh.Source == spiderForm,
            "activate second boss form between scans without the inactive body");
        End();
        group.gameObject.SetActive(true);
        spiderForm.gameObject.SetActive(false);
        spiderGroup.gameObject.SetActive(false);
        var start = Time.unscaledTime;
        Set(Key.HighlightDistance, 100);
        group.transform.position = boss.transform.position = new(80, 0, 0);
        Time.unscaledTime += .2f;
        Draw();
        check(calls.Count == 2 && calls[0].Mesh.Source == lod &&
            calls.Last().Material.Numbers["_MaxVisDistance"] == 100 &&
            calls.Last().Material.Numbers["_MinVisDistance"] == 99,
            "boss survives automatic LOD culling inside selected radius");
        var distant = calls[0].Mesh;
        var farFill = calls.Last().Material;
        check(farFill.Numbers["_OutlineWidth"] == 6, "no extra outline width at 80m");
        int bakes = lod.Bakes;
        End();
        Slider(Key.BossOutlineWidth).Change(9);
        lod.transform.position = new(79, 0, 0);
        lod.transform.lossyScale = new(1.1f, 1.1f, 1.1f);
        Time.unscaledTime += .02f;
        Draw();
        check(lod.Bakes == bakes && calls[0].Mesh == distant && calls[0].Matrix.Origin == lod.transform.position,
            "updates distant transform while reusing sampled pose");
        CheckAlignment(lod, "live scale and translation while reusing distant pose");
        check(calls.Last().Material == farFill && farFill.Numbers["_OutlineWidth"] == 10 &&
            farFill.Numbers["_MinVisDistance"] == 99, "live width on cached mesh with unchanged radius and mode");
        End();
        Slider(Key.BossOutlineWidth).Reset();
        Time.unscaledTime += .06f;
        Draw();
        check(lod.Bakes == bakes + 1 && calls[0].Mesh == distant, "refresh distant pose");
        End();
        lod.sharedMesh = new Mesh { indexFormat = 1, subMeshCount = 2, vertexCount = 80000 };
        Draw();
        check(lod.Bakes == bakes + 2 && calls.Count == 4 && calls[0].Mesh.indexFormat == 1 &&
            calls[0].Mesh.vertexCount == 80000 && calls[1].Part == 1, "mesh change invalidates sampled pose");
        End();
        Set(Key.HighlightDistance, 10);
        group.transform.position = boss.transform.position = new Vector3(12, 0, 0);
        Time.unscaledTime += .8f;
        Draw();
        check(camera.Buffer == null && !distant && !closePose && lod.sharedMesh && bossBody.sharedMesh,
            "outside configured radius releases stale poses and keeps original meshes");
        End();
        lod.sharedMesh = new Mesh();
        Set(Key.HighlightDistance, 15);
        var modes = Enum.GetValues<HighlightMode>();
        foreach (var mateMode in modes)
        foreach (var bossMode in modes)
        foreach (var minionMode in modes)
        {
            Mode(Key.Teammates, mateMode);
            Mode(Key.Bosses, bossMode);
            Mode(Key.Minions, minionMode);
            Draw();
            void Verify(SkinnedMeshRenderer skin, HighlightMode mode, int parts, int width)
            {
                var drawn = calls.Where(c => c.Mesh.Source == skin).ToArray();
                if (mode == HighlightMode.GameDefault)
                {
                    check(drawn.Length == 0, "default role has no added pass");
                    return;
                }
                var depth = mode == HighlightMode.VisibleOnly ? CompareFunction.LessEqual : CompareFunction.Always;
                CheckAlignment(skin, mode + " across categories");
                check(drawn.Take(parts).All(c => !c.Material.Numbers.ContainsKey("_OutlineWidth")) &&
                    drawn.Skip(parts).All(c => c.Material.Numbers["_OutlineWidth"] == width),
                    $"only outline fill receives width {width} in {mode}");
                check(drawn.Length == parts * 2 && drawn.All(c => c.Material.Numbers["_ZTest"] == (float)depth) &&
                    drawn.Take(parts).All(c => c.Material.Source == "Materials/OutlineMask") &&
                    drawn.Skip(parts).All(c => c.Material.Source == "Materials/OutlineFill"),
                    $"depth for both passes of {mode} among {mateMode}/{bossMode}/{minionMode}");
            }
            Verify(replacement, mateMode, 2, 3);
            Verify(lod, bossMode, 1, 6);
            foreach (var part in minions) Verify(part, minionMode, 1, 5);
            check((camera.Buffer == null) == (calls.Count == 0) && !calls.Any(c => c.Mesh.Source == mine),
                "disable the buffer with all categories off and always exclude self");
            End();
        }
        Mode(Key.Minions, HighlightMode.ThroughWalls);
        Mode(Key.Teammates, HighlightMode.ThroughWalls);
        Mode(Key.Bosses, HighlightMode.ThroughWalls);
        Draw();
        check(calls.Count == 20 && minions.All(m => calls.Count(c => c.Mesh.Source == m) == 2) &&
            !calls.Any(c => c.Mesh.Source == exception), "all enemy groups and no unrelated actors");
        check(calls.Take(10).All(c => c.Material.Source == "Materials/OutlineMask") &&
            calls.Skip(10).All(c => c.Material.Numbers["_MaxVisDistance"] == 15) &&
            calls.Last(c => c.Mesh.Source == minions[0]).Material.Tint.g > .5f, "all masks first, live radius, orange");
        var activeMeshes = calls.Select(c => c.Mesh).Distinct().ToArray();
        var styles = calls.Select(c => c.Material).Distinct().ToArray();
        check(styles.Length == 6, "separate mask and fill for each actor category");
        Material Fill(SkinnedMeshRenderer part) => calls.Last(c => c.Mesh.Source == part).Material;
        var fills = new[] { Fill(lod), Fill(minions[0]), Fill(replacement) };
        int writes = fills.Sum(f => f.WidthWrites);
        void CheckWidths(float bossWidth, float minionWidth, float mateWidth, int changes)
        {
            End();
            Draw();
            check(Fill(lod) == fills[0] && Fill(lod).Numbers["_OutlineWidth"] == bossWidth &&
                minions.All(m => Fill(m) == fills[1] && Fill(m).Numbers["_OutlineWidth"] == minionWidth) &&
                Fill(replacement) == fills[2] && Fill(replacement).Numbers["_OutlineWidth"] == mateWidth &&
                fills.All(f => f.Numbers["_MaxVisDistance"] == 15 && f.Numbers["_ZTest"] == 8),
                "independent live slider changes without rebuilding materials or changing depth and distance");
            check(fills.Sum(f => f.WidthWrites) == writes + changes, "skip redundant native width updates");
        }
        CheckWidths(6, 5, 3, 0);
        Slider(Key.BossOutlineWidth).Change(0);
        CheckWidths(1, 5, 3, 1);
        Slider(Key.MinionOutlineWidth).Change(9);
        Slider(Key.TeammateOutlineWidth).Change(7);
        CheckWidths(1, 10, 8, 3);
        Slider(Key.MinionOutlineWidth).Reset();
        CheckWidths(1, 5, 8, 4);
        Slider(Key.BossOutlineWidth).Reset();
        Slider(Key.TeammateOutlineWidth).Reset();
        CheckWidths(6, 5, 3, 6);
        actors.Restore();
        check(camera.Buffer == null && !minions[0].allowOcclusionWhenDynamic &&
            minions[1].allowOcclusionWhenDynamic, "missing post-render preserves original state");
        player.Owner.Crawling = true;
        Draw();
        check(camera.Buffer != null && calls.Any(c => c.Mesh.Source == lod) &&
            calls.Any(c => c.Mesh.Source == minions[0]) && calls.Any(c => c.Mesh.Source == replacement),
            "retain boss, minion and teammate outlines while crawling");
        End();
        player.Owner.purgatoryState.Active = true;
        Draw();
        check(camera.Buffer == null && activeMeshes.All(mesh => !mesh), "release actor outlines in purgatory");
        End();
        player.Owner.purgatoryState.Active = false;
        Draw();
        check(camera.Buffer != null, "resume actor outlines when returning downed");
        End();
        player.Owner.Carried = true;
        Draw();
        check(camera.Buffer == null && activeMeshes.All(mesh => !mesh), "release outlines during carry");
        player.Owner.Carried = false;
        End();
        player.Owner.Crawling = false;
        var respawned = Skin(remote.transform);
        replacement.gameObject.SetActive(false);
        Object.Scene = scene.ToArray();
        Mode(Key.Minions, HighlightMode.GameDefault);
        Mode(Key.Bosses, HighlightMode.GameDefault);
        Draw();
        check(calls.Count == 2 && calls[0].Mesh.Source == respawned, "new costume after revive");
        End();
        respawned.bounds = new(new(0, 0, -6), new(1, 1, 1));
        Draw();
        check(camera.Buffer == null && respawned.Bakes == 1, "out-of-frustum outfit without a LOD group");
        End();
        respawned.bounds = new(default, new(1, 1, 1));
        Draw();
        var material = calls.Last().Material;
        var lastPose = calls[0].Mesh;
        actors.Dispose();
        check(buffer.Released && !material && styles.All(style => !style) && !lastPose && respawned.sharedMesh && camera.Buffer == null &&
            respawned.allowOcclusionWhenDynamic,
            "release during render");
        // The Town boss has null slots, static attachments and a beard
        // shared by two of its three detail levels.
        scene.Clear();
        UnityEngine.SceneManagement.SceneManager.Current++;
        Mode(Key.Teammates, HighlightMode.GameDefault);
        Mode(Key.Bosses, HighlightMode.ThroughWalls);
        Set(Key.HighlightDistance, 100);
        check(Plugin.Messages.Count == 2, "no repeated boss log on subsequent frames and scans");
        var town = new SurvivalAzazelBehaviour();
        scene.Add(town);
        var beard = Skin(town.transform);
        var body = Skin(town.transform);
        var jacket = Skin(town.transform);
        var mid = Skin(town.transform);
        var far = Skin(town.transform);
        foreach (var part in new[] { body, mid, far, jacket })
        {
            part.transform.lossyScale = new(110, 110, 110);
            part.sharedMesh.Sample = new(.002f, .017f, -.002f);
        }
        beard.transform.lossyScale = new(1.21f, 1.21f, 1.21f);
        var townGroup = new LODGroup(
            new LOD([null, body, beard, new MeshRenderer(), jacket], .7014f),
            new LOD([null, mid, beard, new MeshRenderer()], .3452f),
            new LOD([null, far, new MeshRenderer()], .049f));
        town.Children = [townGroup];
        Object.Scene = scene.ToArray();
        using (var townHighlights = new ActorHighlights(player, settings))
        {
            void ExpectLevel(float range, params SkinnedMeshRenderer[] parts)
            {
                town.transform.position = townGroup.transform.position = new(0, 0, range);
                foreach (var part in parts) part.transform.position = town.transform.position;
                Draw();
                var rendered = camera.Buffer.Calls;
                foreach (var part in parts) CheckAlignment(part, $"Town shared attachments at {range}m");
                check(rendered.Count == parts.Length * 2 &&
                    parts.All(p => rendered.Count(c => c.Mesh.Source == p) == 2),
                    $"one level for boss without a Bolt entity at {range}m ignoring null and non-skinned slots");
                End();
            }
            ExpectLevel(1, body, beard, jacket);
            ExpectLevel(2, mid, beard);
            ExpectLevel(10, far);
            ExpectLevel(100, far);
            ExpectLevel(1, body, beard, jacket);
        }
        Mode(Key.Bosses, HighlightMode.GameDefault);
        Set(Key.HighlightDistance, 10);
        Object.Scene = [];
        Time.unscaledTime = start;
    }
}

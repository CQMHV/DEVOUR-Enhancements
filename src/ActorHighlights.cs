// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

// Draw a second, outline-only pass. Never append materials to animated
// characters or rewrite their shared meshes, bones or outfits.
internal sealed class ActorHighlights(Player player, Settings settings) : CameraEffect(player)
{
    // Draw into the camera's scene target before image effects can replace
    // its depth/stencil attachment. OutlineMask and OutlineFill share stencil.
    private const CameraEvent Stage = CameraEvent.AfterForwardAlpha;
    private sealed record Actor(MonoBehaviour Root, Key Kind, CharacterLoader Loader)
    {
        internal readonly Dictionary<int, SkinnedMeshRenderer> Parts = new();
        internal readonly List<DetailGroup> Groups = new();
    }

    private sealed record Level(float Height, List<SkinnedMeshRenderer> Parts);
    private sealed record DetailGroup(LODGroup Group, List<Level> Levels);

    private sealed class Pose
    {
        internal Mesh Source;
        internal readonly Mesh Baked = new();
        internal float NextBake, LastSeen;

        internal Pose() => Baked.MarkDynamic();
    }

    private sealed class OutlineStyle(Material mask, Material fill, Key widthKey)
    {
        internal readonly Material Mask = mask, Fill = fill;
        private HighlightMode mode;
        private float width;

        internal void Update(Settings settings, Key category)
        {
            float nextWidth = category == Key.Items ? 3 : settings[widthKey];
            if (width != nextWidth)
            {
                Fill.SetFloat("_OutlineWidth", nextWidth);
                width = nextWidth;
            }
            var next = settings.Mode(category);
            if (mode == next) return;
            float depth = next == HighlightMode.ThroughWalls
                ? (float)CompareFunction.Always : (float)CompareFunction.LessEqual;
            // A hidden visible-only actor must not write a stencil mask over
            // another category that is allowed to show through the wall.
            Mask.SetFloat("_ZTest", depth);
            Fill.SetFloat("_ZTest", depth);
            mode = next;
        }
    }

    private readonly record struct Draw(Mesh Mesh, Matrix4x4 Matrix, OutlineStyle Style, int Submeshes);
    private readonly List<Actor> actors = new();
    private readonly List<Draw> draws = new();
    private readonly Dictionary<int, Pose> poses = new();
    private readonly Il2CppStructArray<Plane> planes = new(6);
    private readonly Dictionary<Key, OutlineStyle> styles = new();
    private CommandBuffer commands;
    private Camera attached;
    private NolanBehaviour owner;
    private float nextScan, lastDistance;

    private (bool Teammates, bool Bosses, bool Minions, bool Items) selected;
    private bool reportedSearch, reportedBoss, reportedDraw;

    private void Collect<T>(Key kind) where T : MonoBehaviour
    {
        // The active gameplay component owns the model. Monster rendering
        // does not require an attached, locally controlled network entity.
        foreach (var root in Object.FindObjectsOfType<T>())
        {
            if (!root || !root.gameObject.activeInHierarchy) continue;
            var loader = kind == Key.Teammates ? root.TryCast<CharacterLoader>() : null;
            var actor = new Actor(root, kind, loader);
            var parent = root.transform;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin) continue;
                // A carried player and held props can have their own entity
                // below this root. Never transfer their outline to the carrier.
                var nested = skin.GetComponentInParent<BoltEntity>(true);
                if (nested && nested.transform != parent && nested.transform.IsChildOf(parent)) continue;
                if (loader && loader.hipsTransform && skin.transform.IsChildOf(loader.hipsTransform) &&
                    loader.skinnedMeshRenderers?.Contains(skin) != true) continue;
                actor.Parts.Add(skin.GetInstanceID(), skin);
            }
            int skins = actor.Parts.Count;
            ReadLevels(actor);
            actors.Add(actor);
            if (kind == Key.Bosses && !reportedBoss && skins > 0)
            {
                Plugin.LogInfo($"[Highlights] Boss found: {skins} skinned parts, {actor.Groups.Count} LOD groups.");
                reportedBoss = true;
            }
        }
    }

    private static void ReadLevels(Actor actor)
    {
        // Only consider parts already attributed to this entity. A carried
        // player's LODs can be nested anywhere in the monster hierarchy.
        var grouped = new HashSet<int>();
        foreach (var group in actor.Root.GetComponentsInChildren<LODGroup>(true))
        {
            if (!group || !group.enabled) continue;
            var levels = new List<Level>();
            foreach (var lod in group.GetLODs())
            {
                var parts = new List<SkinnedMeshRenderer>();
                foreach (var renderer in lod.renderers)
                    if (renderer && actor.Parts.TryGetValue(renderer.GetInstanceID(), out var skin))
                    {
                        parts.Add(skin);
                        grouped.Add(renderer.GetInstanceID());
                    }
                if (parts.Count != 0) levels.Add(new Level(lod.screenRelativeTransitionHeight, parts));
            }
            if (levels.Count != 0) actor.Groups.Add(new DetailGroup(group, levels));
        }
        foreach (int id in grouped) actor.Parts.Remove(id);
    }

    private void Scan()
    {
        actors.Clear();
        if (selected.Items) Collect<GoatBehaviour>(Key.Items);
        if (selected.Bosses)
        {
            Collect<SurvivalAzazelBehaviour>(Key.Bosses);
            if (!reportedSearch && !reportedBoss)
            {
                Plugin.LogInfo($"[Highlights] Initial boss scan: {actors.Count} controller(s), no skinned parts yet.");
                reportedSearch = true;
            }
        }
        if (selected.Teammates) Collect<CharacterLoader>(Key.Teammates);
        if (selected.Minions)
        {
            Collect<SurvivalDemonBehaviour>(Key.Minions);
            Collect<GhostBehaviour>(Key.Minions);
            Collect<PurgatoryGhostBehaviour>(Key.Minions);
            Collect<PurgatoryCorpseBehaviour>(Key.Minions);
            Collect<SpiderBehaviour>(Key.Minions);
            Collect<BoarBehaviour>(Key.Minions);
            Collect<CorpseBehaviour>(Key.Minions);
            Collect<CrowBehaviour>(Key.Minions);
            Collect<MonkeyBehaviour>(Key.Minions);
        }
        foreach (var (id, pose) in poses)
            if (Time.unscaledTime - pose.LastSeen >= .75f)
            {
                if (pose.Baked) Object.Destroy(pose.Baked);
                poses.Remove(id);
            }
        nextScan = Time.unscaledTime + .75f;
    }

    private static bool Remote(Actor actor, NolanBehaviour local)
    {
        var loader = actor.Loader;
        var entity = loader ? loader.entity : null;
        return entity && entity.IsAttached && loader.behaviour && loader.behaviour != local && loader.hasLoadedOutfit &&
            !Rules.Local(entity.HasControl, entity.IsOwner, entity.IsControlled);
    }

    private void Prepare(float distance)
    {
        if (commands == null)
        {
            commands = new CommandBuffer { name = "DEVOUR character outlines" };
            var mask = Resources.Load<Material>("Materials/OutlineMask");
            var fill = Resources.Load<Material>("Materials/OutlineFill");
            AddStyle(mask, fill, Key.Items, Key.Items, new Color(.4f, 1f, .45f, 1f));
            AddStyle(mask, fill, Key.Teammates, Key.TeammateOutlineWidth, new Color(.1f, .9f, 1f, 1f));
            AddStyle(mask, fill, Key.Bosses, Key.BossOutlineWidth, new Color(1f, .12f, .16f, 1f));
            AddStyle(mask, fill, Key.Minions, Key.MinionOutlineWidth, new Color(1f, .58f, .08f, 1f));
        }
        foreach (var (key, style) in styles)
        {
            style.Update(settings, key);
            if (lastDistance == distance) continue;
            // The native shader fades from minimum to maximum. Keep the
            // configured outline color at full strength until the last metre.
            style.Fill.SetFloat("_MinVisDistance", distance - 1);
            style.Fill.SetFloat("_MaxVisDistance", distance);
        }
        lastDistance = distance;
    }

    private void AddStyle(Material mask, Material source, Key key, Key widthKey, Color color)
    {
        var fill = new Material(source);
        styles.Add(key, new OutlineStyle(new Material(mask), fill, widthKey));
        fill.SetColor("_OutlineColor", color);
    }

    private static bool Eligible(Actor actor, SkinnedMeshRenderer skin, int layers) =>
        skin && skin.enabled && !skin.forceRenderingOff && skin.gameObject.activeInHierarchy &&
        skin.shadowCastingMode != ShadowCastingMode.ShadowsOnly &&
        (layers & (1 << skin.gameObject.layer)) != 0 && skin.transform.IsChildOf(actor.Root.transform);

    private Level SelectLevel(Actor actor, DetailGroup detail, Vector3 origin, float projection, int layers)
    {
        var group = detail.Group;
        if (!group || !group.gameObject.activeInHierarchy) return null;
        var transform = group.transform;
        var scale = transform.lossyScale;
        float size = group.size * Math.Max(Math.Abs(scale.x), Math.Max(Math.Abs(scale.y), Math.Abs(scale.z)));
        var center = transform.TransformPoint(group.localReferencePoint);
        // A culled skin may still report the previous frame's bounds. Use
        // the live group transform to test the entire outfit once.
        if (size > 0 && !GeometryUtility.TestPlanesAABB(planes, new Bounds(center, new Vector3(size, size, size))))
            return null;
        float height = size * projection / Math.Max(.01f, MathF.Sqrt((center - origin).sqrMagnitude));
        Level selected = null;
        foreach (var level in detail.Levels)
        {
            foreach (var part in level.Parts)
            {
                if (!Eligible(actor, part, layers)) continue;
                selected = level;
                break;
            }
            if (selected == level && height >= level.Height) break;
        }
        // Keep one representation up to the user's radius even beyond the
        // group's final automatic culling threshold.
        return selected;
    }

    private void Queue(Actor actor, SkinnedMeshRenderer skin, int layers, float distance, float rangeSquared)
    {
        if (!Eligible(actor, skin, layers)) return;
        var source = skin.sharedMesh;
        if (!source || source.subMeshCount == 0 || source.vertexCount == 0) return;
        int id = skin.GetInstanceID();
        if (!poses.TryGetValue(id, out var pose)) poses.Add(id, pose = new Pose());
        float now = Time.unscaledTime;
        // A culled skinned renderer may have no draw-ready vertex buffer.
        // Bake only the visible frustum, reusing the private pose mesh. Far
        // actors need fewer pose samples, but their world transform is live.
        if (pose.Source != source || now >= pose.NextBake || now - pose.LastSeen > .1f)
        {
            if (pose.Source != source)
            {
                pose.Baked.Clear(false);
                pose.Baked.indexFormat = source.indexFormat;
                pose.Source = source;
            }
            // Compensate for the renderer's scale during baking. DrawMesh
            // applies it once via localToWorldMatrix, also on cached poses.
            skin.BakeMesh(pose.Baked, useScale: true);
            pose.NextBake = now + (rangeSquared > 900 ? 1f / 15 : rangeSquared > 100 ? 1f / 30 : 0);
        }
        pose.LastSeen = now;
        if (pose.Baked.vertexCount == 0 || pose.Baked.subMeshCount == 0) return;
        if (draws.Count == 0) Prepare(distance);
        draws.Add(new Draw(pose.Baked, skin.transform.localToWorldMatrix, styles[actor.Kind], pose.Baked.subMeshCount));
    }

    protected override void Apply(Camera camera)
    {
        if (!settings.AnyActors || !CanHighlight)
        {
            ClearActors();
            return;
        }
        if (owner != Player.Owner)
        {
            ClearActors();
            owner = Player.Owner;
        }
        var categories = (settings.Highlighted(Key.Teammates), settings.Highlighted(Key.Bosses), settings.Highlighted(Key.Minions), settings.Highlighted(Key.Items));
        if (selected != categories || Time.unscaledTime >= nextScan)
        {
            selected = categories;
            Scan();
        }
        float distance = settings[Key.HighlightDistance];
        var origin = camera.transform.position;
        int layers = camera.cullingMask;
        GeometryUtility.CalculateFrustumPlanes(camera, planes);
        float projection = Math.Abs(camera.projectionMatrix.m11) * .5f * QualitySettings.lodBias;
        int bossParts = 0;
        foreach (var actor in actors)
        {
            if (!actor.Root || !actor.Root.gameObject.activeInHierarchy ||
                (actor.Kind == Key.Teammates && !Remote(actor, owner))) continue;
            float rangeSquared = (actor.Root.transform.position - origin).sqrMagnitude;
            if (rangeSquared > distance * distance) continue;
            int start = draws.Count;
            foreach (var skin in actor.Parts.Values)
            {
                if (!skin) continue;
                var bounds = skin.bounds;
                if (bounds.size.sqrMagnitude == 0 || GeometryUtility.TestPlanesAABB(planes, bounds))
                    Queue(actor, skin, layers, distance, rangeSquared);
            }
            foreach (var detail in actor.Groups)
            {
                var level = SelectLevel(actor, detail, origin, projection, layers);
                if (level != null)
                    foreach (var skin in level.Parts) Queue(actor, skin, layers, distance, rangeSquared);
            }
            if (actor.Kind == Key.Bosses) bossParts += draws.Count - start;
        }
        if (draws.Count == 0) return;
        // Mask every submesh before filling so layered outfits have one edge.
        foreach (var draw in draws)
            for (int i = 0; i < draw.Submeshes; i++)
                commands.DrawMesh(draw.Mesh, draw.Matrix, draw.Style.Mask, i);
        foreach (var draw in draws)
            for (int i = 0; i < draw.Submeshes; i++)
                commands.DrawMesh(draw.Mesh, draw.Matrix, draw.Style.Fill, i);
        camera.AddCommandBuffer(Stage, commands);
        attached = camera;
        if (bossParts > 0 && !reportedDraw)
        {
            var boss = styles[Key.Bosses];
            Plugin.LogInfo($"[Highlights] Boss submitted: {bossParts} parts, {distance} m, {Stage}, " +
                $"{commands.sizeInBytes} bytes, supported shaders: {boss.Mask.shader.isSupported}/{boss.Fill.shader.isSupported}.");
            reportedDraw = true;
        }
    }

    protected override void Revert()
    {
        if (attached) attached.RemoveCommandBuffer(Stage, commands);
        attached = null;
        commands?.Clear();
        draws.Clear();
    }

    private void ClearActors()
    {
        owner = null;
        nextScan = 0;
        foreach (var pose in poses.Values)
            if (pose.Baked) Object.Destroy(pose.Baked);
        poses.Clear();
        actors.Clear();
    }

    protected override void Release()
    {
        ClearActors();
        commands?.Release();
        commands = null;
        foreach (var style in styles.Values)
        {
            if (style.Mask) Object.Destroy(style.Mask);
            if (style.Fill) Object.Destroy(style.Fill);
        }
        styles.Clear();
    }
}

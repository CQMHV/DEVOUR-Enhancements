// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

// One command buffer for the player's gameplay camera and one dynamic draw per
// active boss. Nothing is added to the game scene, AI or replicated entities.
internal sealed class NavigationWorldRoutes(Player player, Settings settings, NavigationPursuit pursuit,
    Func<bool> ready) : CameraEffect(player)
{
    private const CameraEvent Stage = CameraEvent.AfterForwardAlpha;
    private readonly Trail[] trails = new Trail[BossFrame.Capacity];
    private readonly RouteProbe ground = new NavigationSurface().Probe;
    private AssetBundle bundle;
    private Shader shader;
    private CommandBuffer commands;
    private Camera attached;

    private sealed class Trail
    {
        private readonly RouteStrip strip = new();
        internal RouteStrip Strip => strip;
        private readonly Mesh mesh = new() { name = "DEVOUR boss route" };
        private readonly Material material;
        private readonly Il2CppStructArray<Vector3> vertices;
        private readonly Il2CppStructArray<Vector2> uv;
        private readonly Il2CppStructArray<int> indices;
        private readonly Vector3[] path = new Vector3[BossPlan.Capacity];
        private int count;
        private ulong boss;
        private Intent kind;
        private Vector3 anchor, eye;
        private float last, width, range;

        internal Trail(Shader shader)
        {
            vertices = new(strip.Positions.Length);
            uv = new(strip.Metres.Length);
            indices = new(strip.Indices.Length);
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
        }

        // The cached ribbon is fixed to the floor. Project observed movement
        // onto its first leg until the next rebuild. At rebuild the new origin
        // already includes that travel, keeping exactly one source of motion.
        private bool Reuse(BossPlan plan, Vector3 origin, Vector3 viewer, float size, float radius, float now,
            out float travel)
        {
            travel = 0;
            if (boss != plan.Boss || kind != plan.Kind || count != plan.Count || size != width || radius != range ||
                now < last || now >= last + .3f || (viewer - eye).sqrMagnitude > .36f) return false;
            for (int i = 0; i < count; i++)
                if ((path[i] - plan.Points[i]).sqrMagnitude > .0009f) return false;
            if (kind == Intent.Search) return true;
            var moved = origin - anchor;
            if (moved.sqrMagnitude < .000001f) return true;
            var axis = path[0] - anchor;
            float length = MathF.Sqrt(axis.sqrMagnitude);
            if (length < .01f) return false;
            travel = (moved.x * axis.x + moved.y * axis.y + moved.z * axis.z) / length;
            return travel >= 0 && travel < Math.Min(length, .8f) &&
                (moved - axis * (travel / length)).sqrMagnitude < .0064f;
        }

        internal bool Queue(CommandBuffer buffer, BossPlan plan, bool self, Vector3 origin, Vector3 viewer,
            RouteProbe ground, Settings options, float now)
        {
            float size = options.RouteWidth;
            float radius = options[Key.SceneDistance];
            if (!Reuse(plan, origin, viewer, size, radius, now, out float travel))
            {
                boss = plan.Boss;
                kind = plan.Kind;
                anchor = origin;
                eye = viewer;
                width = size;
                range = radius;
                count = plan.Count;
                Array.Copy(plan.Points, path, count);
                last = now;
                travel = 0;
                strip.Build(origin, plan, width, ground, viewer, range);
                if (strip.Triangles > 0)
                {
                    int points = strip.Vertices, elements = strip.Triangles * 3;
                    strip.Positions.AsSpan(0, points).CopyTo(vertices.AsSpan());
                    strip.Metres.AsSpan(0, points).CopyTo(uv.AsSpan());
                    strip.Indices.AsSpan(0, elements).CopyTo(indices.AsSpan());
                    mesh.Clear(true);
                    mesh.SetVertices(vertices, 0, points);
                    mesh.SetUVs(0, uv, 0, points);
                    mesh.SetTriangles(indices, 0, elements, 0, true, 0);
                }
            }
            if (strip.Triangles == 0) return false;
            var tint = options.Tint(Key.Bosses);
            float opacity = kind == Intent.Wander ? options.WanderOpacity : options.RouteOpacity;
            material.SetColor("_Tint", new Color(tint.r, tint.g, tint.b, opacity));
            material.SetVector("_Viewer", new Vector4(viewer.x, viewer.y, viewer.z, range));
            material.SetFloat("_ZTest", (float)(options.Routes == RouteMode.ThroughWalls ?
                CompareFunction.Always : CompareFunction.LessEqual));
            material.SetFloat("_Width", width);
            material.SetFloat("_Style", kind == Intent.Chase ? 0 : kind == Intent.Wander ? 1 : 2);
            material.SetFloat("_Pitch", RouteStrip.Pitch(kind, self, options.Flag(Key.SceneArrows)));
            material.SetFloat("_Travel", travel);
            material.SetFloat("_Length", strip.Length);
            material.SetFloat("_Pulse", self && options.Flag(Key.ScenePulse) ? .5f + .5f * MathF.Sin(now * 7) : 0);
            buffer.DrawMesh(mesh, Matrix4x4.identity, material, 0);
            return true;
        }

        internal void Release()
        {
            if (mesh) Object.Destroy(mesh);
            if (material) Object.Destroy(material);
        }
    }

    private void Initialize()
    {
        using var source = typeof(NavigationWorldRoutes).Assembly.GetManifestResourceStream("devour.route")
            ?? throw new InvalidOperationException("Missing embedded route shader");
        using var reader = new BinaryReader(source);
        bundle = AssetBundle.LoadFromMemory(reader.ReadBytes((int)source.Length));
        if (!bundle) throw new InvalidOperationException("Cannot load route bundle");
        shader = bundle.LoadAsset<Shader>("Assets/Route.shader");
        if (!shader || !shader.isSupported) throw new InvalidOperationException("Unsupported route shader");
        commands = new CommandBuffer { name = "DEVOUR boss routes" };
    }

    protected override void Apply(Camera camera)
    {
        if (!settings.SceneEnabled || !ready()) return;
        var owner = Player.Owner;
        var viewer = owner.transform.position;
        float range = settings[Key.SceneDistance];
        ulong me = NavigationSampler.Id(owner.entity);
        var entities = Player.Entities;
        entities.Update(owner, settings.Discovery);
        commands?.Clear();
        pursuit.Diagnostics.BeginDraw();
        int drawn = 0;
        foreach (var actor in entities.Actors)
        {
            if (actor.Kind != Key.Bosses) continue;
            var trace = pursuit.Diagnostics.For(actor.Root as SurvivalAzazelBehaviour);
            if (!actor.Available(owner) || !actor.Anchor || !actor.Root.isActiveAndEnabled)
            {
                trace?.Draw("unavailable");
                continue;
            }
            var origin = actor.Anchor.position;
            if ((origin - viewer).sqrMagnitude > range * range) { trace?.Draw("out-of-range"); continue; }
            var plan = pursuit.Active(actor.ActorId, me, out bool self, out _);
            if (plan == null) { trace?.Draw("no-plan"); continue; }
            if (plan.Count == 0) { trace?.Draw("empty-path"); continue; }
            var key = plan.Kind switch
            {
                Intent.Chase => Key.ScenePursuitRoute,
                Intent.Wander => Key.SceneWanderRoute,
                _ => Key.SceneSearchPoint
            };
            if (!settings.Flag(key)) { trace?.Draw("mode-off"); continue; }
            if (commands == null) Initialize();
            var trail = trails[drawn] ??= new Trail(shader);
            float now = Time.unscaledTime;
            bool queued = trail.Queue(commands, plan, self, origin, viewer, ground, settings, now);
            trace?.Draw(queued ? "queued" : "no-ground-strip", trail.Strip);
            if (!queued) continue;
            if (++drawn == trails.Length) break;
        }
        if (drawn > 0)
        {
            camera.AddCommandBuffer(Stage, commands);
            attached = camera;
        }
        pursuit.Diagnostics.Report(camera: camera);
    }

    protected override void Revert()
    {
        if (attached) attached.RemoveCommandBuffer(Stage, commands);
        attached = null;
    }

    protected override void Release()
    {
        commands?.Release();
        foreach (var trail in trails) trail?.Release();
        if (bundle) bundle.Unload(true);
    }
}

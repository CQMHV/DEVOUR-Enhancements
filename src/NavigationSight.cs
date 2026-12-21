// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace Devour.Enhancements;

// A partial silhouette, a full hit buffer, or an unclassified object is
// inconclusive. All projected corners and the center must agree on a solid.
internal sealed class NavigationSight
{
    private const int Capacity = 16;
    private readonly Il2CppStructArray<RaycastHit> hits = new(Capacity);
    private readonly int[] common = new int[Capacity];
    private readonly Dictionary<int, (Collider Collider, bool Solid)> solids = new();
    internal const int Budget = 144;
    internal int Rays { get; private set; }

    internal void Begin() => Rays = 0;
    internal void Clear() => solids.Clear();

    // Layers alone cannot separate fences, props and walls on DEVOUR's maps.
    private static readonly string[] Openwork =
    [
        "fence", "grate", "grill", "meshwire", "wire", "cage", "lattice", "rail", "slat", "bars",
        "gate", "glass", "window", "screen", "curtain", "drape", "hanging", "corpse", "body",
        "chain", "carcass", "hook", "vent", "hole", "broken", "crack", "gap", "opening", "frame",
        "jamb", "trim", "stair", "fake", "invisible", "lamp", "mirror", "pillar", "archway", "decal"
    ];

    private static bool Uncertain(string name)
    {
        foreach (var part in Openwork)
            if (name.Contains(part, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    internal static bool Structural(string name, int layer)
    {
        if (layer is not (0 or 18) || string.IsNullOrEmpty(name) || Uncertain(name)) return false;
        bool door = name.Contains("door", StringComparison.OrdinalIgnoreCase);
        bool wall = name.Contains("wall", StringComparison.OrdinalIgnoreCase);
        if (door && wall) return false; // a wall with a doorway
        return wall || door || name.Contains("ceiling", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("floor", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("roof", StringComparison.OrdinalIgnoreCase);
    }

    private bool Solid(Collider collider)
    {
        if (!collider || collider.isTrigger || collider.attachedRigidbody) return false;
        int id = collider.GetInstanceID();
        if (solids.TryGetValue(id, out var cached) && cached.Collider && cached.Collider == collider)
            return cached.Solid;
        var go = collider.gameObject;
        bool solid = Structural(go.name, go.layer);
        if (solid)
        {
            var parent = collider.transform.parent;
            if (parent && Uncertain(parent.gameObject.name)) solid = false;
            var mesh = collider.TryCast<MeshCollider>();
            if (mesh)
            {
                var geometry = mesh.sharedMesh;
                solid &= geometry && !Uncertain(geometry.name);
            }
            else if (!collider.TryCast<BoxCollider>()) solid = false;
            var size = collider.bounds.size;
            // Reject thin posts, door handles and isolated planks.
            solid &= size.x >= .7f && size.z >= .7f || size.y >= 1.6f && (size.x >= .65f || size.z >= .65f);
        }
        if (solids.Count >= 1024) solids.Clear();
        solids[id] = (collider, solid);
        return solid;
    }

    internal Sight Trace(Vector3 eye, Bounds shape, Transform target, Transform player, int layers)
    {
        if (Rays + 9 > Budget) return Sight.Unknown;
        int candidates = 0;
        var half = shape.size * .5f;
        for (int i = -1; i < 8; i++)
        {
            var point = shape.center;
            if (i >= 0) point = new Vector3(point.x + ((i & 1) == 0 ? half.x : -half.x),
                point.y + ((i & 2) == 0 ? half.y : -half.y), point.z + ((i & 4) == 0 ? half.z : -half.z));
            var delta = point - eye;
            float distance = MathF.Sqrt(delta.sqrMagnitude);
            if (distance <= .08f || !float.IsFinite(distance)) return Sight.Unknown;
            Rays++;
            int count = Physics.RaycastNonAlloc(eye, delta * (1 / distance), hits, distance - .04f,
                layers | 1 | (1 << 18), QueryTriggerInteraction.Ignore);
            if (count == Capacity) return Sight.Unknown;
            if (count == 0) return Sight.Clear;
            // NonAlloc is unordered. A fence in front of a wall must not mask it.
            int keep = 0;
            for (int j = 0; j < count; j++)
            {
                var hit = hits[j];
                var collider = hit.collider;
                if (!collider || hit.distance < .025f || hit.distance >= distance - .04f) continue;
                if (i < 0)
                {
                    if (!Solid(collider)) continue;
                    var transform = collider.transform;
                    if (transform.IsChildOf(target) || transform.IsChildOf(player)) continue;
                    common[candidates++] = collider.GetInstanceID();
                }
                else
                {
                    int id = collider.GetInstanceID();
                    for (int k = 0; k < candidates; k++)
                        if (common[k] == id) { keep |= 1 << k; break; }
                }
            }
            if (i >= 0)
            {
                int next = 0;
                for (int k = 0; k < candidates; k++)
                    if ((keep & (1 << k)) != 0) common[next++] = common[k];
                candidates = next;
            }
            if (candidates == 0) return Sight.Unknown;
        }
        return Sight.Blocked;
    }
}

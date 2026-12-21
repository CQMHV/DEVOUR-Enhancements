// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace Devour.Enhancements;

// Probe around the navigation height, never from the top of the scene.
// DEVOUR uses both a smooth walking collider and individual stair treads.
internal sealed class NavigationSurface
{
    private readonly Il2CppStructArray<RaycastHit> hits = new(12);
    private readonly int mask = LayerMask.GetMask(new[] { "Default", "Water", "DoorFrame",
        "TranslucentObstacle", "IgnoreAudioOcclusion", "StairsSlope", "StairsStep", "MovingPlatform" });
    private readonly int tread = LayerMask.NameToLayer("StairsStep");
    private static readonly Vector3 Down = new(0, -1, 0);

    internal bool Probe(Vector3 expected, out Vector3 position, out Vector3 normal)
    {
        position = normal = default;
        const float above = .62f, below = .78f;
        var from = new Vector3(expected.x, expected.y + above, expected.z);
        int count = Physics.RaycastNonAlloc(from, Down, hits, above + below, mask, QueryTriggerInteraction.Ignore);
        if (count == hits.Length) return false;
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            var axis = hit.normal;
            if (axis.y < .48f || !float.IsFinite(axis.sqrMagnitude)) continue;
            var surface = hit.point;
            float step = surface.y - expected.y;
            if (step > above || step < -below || !BossPlan.Valid(surface)) continue;
            var collider = hit.collider;
            if (!collider || collider.isTrigger) continue;
            // A step box can sit directly on an unbroken floor collider. The
            // lower hit is inside the step even if closer to the AI's ramp.
            // Within a normal step height prefer the highest walkable top.
            float score = Math.Abs(step) <= .24f ? -step : Math.Abs(step) + .25f;
            // Prefer a physical tread to a coincident invisible stair ramp.
            if (count > 1 && collider.gameObject.layer == tread) score -= .13f;
            if (score >= best) continue;
            best = score;
            position = surface;
            normal = axis;
        }
        return float.IsFinite(best);
    }
}

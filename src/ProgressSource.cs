using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;
using LumpTimer = ManorLumpController._WaitToKnockout_d__68;

namespace Devour.Enhancements;

internal readonly record struct ProgressTarget(Transform Root, Transform Anchor, Collider Shape, ProgressValue Value, BossTrace Trace = null, float AimRange = 0)
{
    internal bool Monster => Value.Hint || Value.Kind is ProgressKind.Burn or ProgressKind.Calm;

    internal bool Project(Camera camera, int obstacles, ProgressBodies bodies, out Vector3 viewport)
    {
        viewport = default;
        if (!Root || !Root.gameObject.activeInHierarchy || !Anchor) { Trace?.Hud("inactive"); return false; }
        if (AimRange > 0)
        {
            if (!Shape || !Shape.enabled || !Shape.gameObject.activeInHierarchy) return false;
            var ray = camera.ViewportPointToRay(new Vector3(.5f, .5f, 0));
            if (!Shape.Raycast(ray, out var aim, AimRange)) return false;
            if (Physics.Linecast(camera.transform.position, aim.point, out var block, obstacles, QueryTriggerInteraction.Ignore)
                && (!block.collider || !block.collider.transform.IsChildOf(Root))) return false;
        }
        Vector3 center;
        if (Monster)
        {
            if (!bodies.Center(Root, camera.cullingMask, out center)) { Trace?.Hud("no-body"); return false; }
        }
        else center = Shape && Shape.enabled && Shape.gameObject.activeInHierarchy ? Shape.bounds.center : Anchor.position;
        viewport = camera.WorldToViewportPoint(center);
        if (viewport.z <= 0 || viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1)
        {
            Trace?.Hud(viewport.z <= 0 ? "behind-camera" : "offscreen");
            return false;
        }
        // Occlusion is independent of the outline modes. A web can itself block the ray.
        bool visible = !Physics.Linecast(camera.transform.position, center, out var hit, obstacles, QueryTriggerInteraction.Ignore) ||
            (hit.collider && hit.collider.transform.IsChildOf(Root));
        if (!visible) Trace?.Hud("occluded");
        return visible;
    }
}

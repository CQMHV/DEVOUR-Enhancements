// SPDX-License-Identifier: AGPL-3.0-only
using Photon.Bolt;
using UnityEngine;
using UnityEngine.Rendering;

namespace Devour.Enhancements;

// Cache rig membership, never the world-space position. Projection runs after animation.
internal sealed class ProgressBodies
{
    private sealed record Part(SkinnedMeshRenderer Skin, Transform Chest, bool Replacement);
    private sealed class Body(Transform root)
    {
        internal readonly Transform Root = root;
        internal readonly List<Part> Parts = new();
        internal float Refresh;

        internal void Scan(float now)
        {
            Refresh = now + .5f;
            Parts.Clear();
            Transform replacement = null, torso = null;
            foreach (var skin in Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin || !skin.sharedMesh) continue;
                var nested = skin.GetComponentInParent<BoltEntity>(true);
                if (nested && nested.transform != Root && nested.transform.IsChildOf(Root)) continue;
                // The VRM rig is driven by HumanPoseHandler and has no Animator of its own.
                var node = skin.transform;
                while (node && node != Root && node.gameObject.name != "DEVOUR-VRMAvatarMod")
                    node = node.parent;
                if (node && node != Root)
                {
                    if (replacement != node)
                    {
                        replacement = node;
                        torso = null;
                        foreach (var bone in node.GetComponentsInChildren<Transform>(true))
                        {
                            if (bone.gameObject.name == "Chest") { torso = bone; break; }
                            if (bone.gameObject.name == "UpperChest") torso = bone;
                        }
                    }
                    Parts.Add(new(skin, torso, true));
                    continue;
                }
                var rig = skin.GetComponentInParent<Animator>(true);
                var chest = rig && rig.avatar && rig.avatar.isValid && rig.isHuman && rig.transform.IsChildOf(Root)
                    ? rig.GetBoneTransform(HumanBodyBones.Chest) : null;
                Parts.Add(new(skin, chest, false));
            }
        }

        internal bool Center(int layers, out Vector3 position)
        {
            position = default;
            int best = -1;
            float size = 0;
            foreach (var part in Parts)
            {
                var skin = part.Skin;
                if (!skin || !skin.enabled || skin.forceRenderingOff || !skin.gameObject.activeInHierarchy ||
                    skin.shadowCastingMode == ShadowCastingMode.ShadowsOnly || (layers & (1 << skin.gameObject.layer)) == 0 ||
                    !skin.transform.IsChildOf(Root)) continue;
                bool chest = part.Chest && part.Chest.gameObject.activeInHierarchy && part.Chest.IsChildOf(Root);
                int rank = (part.Replacement ? 2 : 0) + (chest ? 1 : 0);
                if (rank < best || (rank == best && chest)) continue;
                var bounds = skin.bounds;
                float extent = bounds.size.sqrMagnitude;
                if (!chest && (!(extent > 0) || !float.IsFinite(extent) || (rank == best && extent <= size))) continue;
                var point = chest ? part.Chest.position : bounds.center;
                if (!float.IsFinite(point.sqrMagnitude)) continue;
                best = rank;
                position = point;
                size = extent;
            }
            return best >= 0;
        }
    }

    private readonly Dictionary<int, Body> bodies = new();
    internal void Clear() => bodies.Clear();

    internal bool Center(Transform root, int layers, out Vector3 position)
    {
        int id = root.GetInstanceID();
        if (!bodies.TryGetValue(id, out var body) || body.Root != root)
        {
            foreach (var (key, item) in bodies)
                if (!item.Root) bodies.Remove(key);
            bodies[id] = body = new Body(root);
        }
        if (Time.unscaledTime >= body.Refresh) body.Scan(Time.unscaledTime);
        return body.Center(layers, out position);
    }
}

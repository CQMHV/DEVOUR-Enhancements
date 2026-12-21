// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

// The Inn uses AmplifyOutline on the collectable itself. Its surface shader
// has no configurable depth test. Only the outline passes go on this child.
internal sealed class PetalOutlines : IDisposable
{
    private readonly record struct Copy(CollectableInteractable Source, AmplifyOutline Original,
        MeshRenderer Surface, MeshRenderer Lines, Outline Outline);
    private readonly Dictionary<int, Copy> copies = new();
    private readonly Dictionary<int, Mesh> meshes = new();
    private readonly List<MeshRenderer> visible = new();

    internal void Include(CollectableInteractable source, AmplifyOutline original)
    {
        int id = source.GetInstanceID();
        if (copies.TryGetValue(id, out var existing) && existing.Source == source && existing.Lines) return;
        var filter = original.GetComponent<MeshFilter>();
        var surface = original.GetComponent<MeshRenderer>();
        if (!filter || !surface || surface.isPartOfStaticBatch) return;
        var mesh = filter.sharedMesh;
        if (!mesh || !mesh.isReadable || mesh.subMeshCount != 1) return;

        // Outline.Setup writes smooth normals into UV4. Never pass it the
        // game's shared mesh. Identical instances use one private mesh copy.
        int meshId = mesh.GetInstanceID();
        if (!meshes.TryGetValue(meshId, out var copy))
        {
            copy = Object.Instantiate(mesh);
            meshes.Add(meshId, copy);
        }
        var go = new GameObject("Item highlight");
        try
        {
            go.SetActive(false);
            go.layer = original.gameObject.layer;
            go.transform.SetParent(original.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = copy;
            var lines = go.AddComponent<MeshRenderer>();
            lines.enabled = false;
            lines.sharedMaterials = Array.Empty<Material>();
            lines.receiveShadows = false;
            lines.shadowCastingMode = ShadowCastingMode.Off;
            var outline = go.AddComponent<Outline>();
            outline.useInteractEvents = false;
            // In DEVOUR false selects normal Awake/OnEnable initialization.
            // Explicit Setup/SetMaterials here would install both passes twice.
            outline.instantiateInSetup = false;
            outline.enableOnSetup = false;
            go.SetActive(true);
            outline.OutlineWidth = 3;
            outline.OutlineColor = original.outlineColor;
            outline.Update();
            copies[id] = new Copy(source, original, surface, lines, outline);
        }
        catch
        {
            Object.Destroy(go);
            throw;
        }
    }

    internal void Show(Vector3 origin, float distance, int distanceProperty, Outline.Mode mode, Color tint)
    {
        foreach (var (_, data) in copies)
        {
            var (source, original, surface, lines, outline) = data;
            if (!source || !source.isActiveAndEnabled || !original || !original.isActiveAndEnabled ||
                !surface || !surface.enabled || surface.forceRenderingOff || !lines || !outline ||
                (original.transform.position - origin).sqrMagnitude > distance * distance ||
                !outline.IsSetup()) continue;
            if (outline.OutlineMode != mode || outline.OutlineColor != tint)
            {
                outline.OutlineMode = mode;
                outline.OutlineColor = tint;
                outline.Update();
            }
            lines.allowOcclusionWhenDynamic = mode == Outline.Mode.OutlineVisible;
            outline.outlineFillMaterial.SetFloat(distanceProperty, distance);
            visible.Add(lines);
            lines.enabled = true;
        }
    }

    internal void Hide()
    {
        foreach (var lines in visible)
            if (lines) lines.enabled = false;
        visible.Clear();
    }

    public void Dispose()
    {
        Hide();
        foreach (var data in copies.Values)
            if (data.Lines) Object.Destroy(data.Lines.gameObject);
        copies.Clear();
        foreach (var mesh in meshes.Values)
            if (mesh)
            {
                Outline.registeredMeshes?.Remove(mesh);
                Object.Destroy(mesh);
            }
        meshes.Clear();
    }
}

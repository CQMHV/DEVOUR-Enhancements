// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.Enhancements;

internal sealed class ItemHighlights(Player player, Settings settings) : CameraEffect(player)
{
    private readonly record struct Edit(Outline Outline, Outline.Mode Previous, Outline.Mode Applied,
        Material Fill, float Distance, Color PreviousColor, Color AppliedColor);
    private readonly List<Edit> edits = new();
    private readonly List<Renderer> occluded = new();
    private readonly PetalOutlines petals = new();
    private static readonly int MaxDistance = Shader.PropertyToID("_MaxVisDistance");
    private float appliedDistance;
    private int petalRevision = -1;
    private NolanBehaviour owner;

    private static Outline.Mode NativeMode(HighlightMode mode) => mode switch
    {
        HighlightMode.VisibleOnly => Outline.Mode.OutlineVisible,
        HighlightMode.ThroughWalls => Outline.Mode.OutlineAll,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    protected override void Apply(Camera camera)
    {
        var local = Player.Owner;
        if (!settings.AnyItems || !CanHighlight)
        {
            ClearPetals();
            return;
        }
        var index = Player.Entities;
        index.Update(local, settings.Discovery);
        var origin = camera.transform.position;
        appliedDistance = settings[Key.HighlightDistance];
        var collectables = settings.Mode(Key.Collectables);
        if (local != owner || collectables == HighlightMode.GameDefault) ClearPetals();
        owner = local;
        if (collectables != HighlightMode.GameDefault)
        {
            if (petalRevision != index.ItemRevision)
            {
                foreach (var t in index.Items)
                    if (t.Petal && t.Root) petals.Include(t.Root.TryCast<CollectableInteractable>(), t.Petal);
                petalRevision = index.ItemRevision;
            }
            petals.Show(origin, appliedDistance, MaxDistance, NativeMode(collectables), settings.Tint(Key.Collectables));
        }
        float limit = appliedDistance * appliedDistance;
        foreach (var target in index.Items)
        {
            var mode = settings.Mode(target.Kind);
            if (mode == HighlightMode.GameDefault || target.Petal || !target.Available(local)) continue;
            foreach (var outline in target.Outlines)
            {
                if (!outline || !outline.isActiveAndEnabled ||
                    (outline.transform.position - origin).sqrMagnitude > limit || !outline.IsSetup()) continue;
                Show(outline, NativeMode(mode), settings.Tint(target.Kind));
            }
        }
    }

    private void Show(Outline outline, Outline.Mode desired, Color tint)
    {
        var fill = outline.outlineFillMaterial;
        if (!fill || !fill.HasProperty(MaxDistance)) return;
        var mode = outline.OutlineMode;
        var color = outline.OutlineColor;
        float distance = fill.GetFloat(MaxDistance);
        edits.Add(new Edit(outline, mode, desired, fill, distance, color, tint));
        if (mode != desired || color != tint)
        {
            outline.OutlineMode = desired;
            outline.OutlineColor = tint;
            outline.Update();
        }
        if (distance < appliedDistance) fill.SetFloat(MaxDistance, appliedDistance);
        if (desired != Outline.Mode.OutlineAll) return;
        foreach (var renderer in outline.renderers)
        {
            if (!renderer || !renderer.enabled || renderer.forceRenderingOff ||
                !renderer.allowOcclusionWhenDynamic) continue;
            occluded.Add(renderer);
            renderer.allowOcclusionWhenDynamic = false;
        }
    }

    private void ClearPetals()
    {
        if (petalRevision >= 0) petals.Dispose();
        petalRevision = -1;
        owner = null;
    }

    protected override void Release() => petals.Dispose();

    protected override void Revert()
    {
        petals.Hide();
        foreach (var renderer in occluded)
            if (renderer) renderer.allowOcclusionWhenDynamic = true;
        occluded.Clear();
        foreach (var (outline, mode, applied, fill, distance, color, tint) in edits)
        {
            if (fill && distance < appliedDistance && fill.GetFloat(MaxDistance) == appliedDistance)
                fill.SetFloat(MaxDistance, distance);
            if (!outline || outline.outlineFillMaterial != fill || !outline.IsSetup()) continue;
            bool restoreMode = mode != applied && outline.OutlineMode == applied;
            bool restoreColor = color != tint && outline.OutlineColor == tint;
            if (restoreMode) outline.OutlineMode = mode;
            if (restoreColor) outline.OutlineColor = color;
            if (restoreMode || restoreColor) outline.Update();
        }
        edits.Clear();
    }
}

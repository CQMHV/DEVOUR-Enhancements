// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

internal sealed class ItemHighlights(Player player, Settings settings) : CameraEffect(player)
{
    private readonly record struct Target(MonoBehaviour Source, SurvivalInteractable Item, Outline Outline, Outline.Mode Desired);
    private readonly record struct Edit(Outline Outline, Outline.Mode Previous, Outline.Mode Applied, Material Fill, float Distance);
    private readonly List<Target> targets = new();
    private readonly HashSet<int> seen = new();
    private readonly List<Edit> edits = new();
    private readonly List<Renderer> occluded = new();
    private readonly PetalOutlines petals = new();
    private static readonly int MaxDistance = Shader.PropertyToID("_MaxVisDistance");
    private float nextScan, appliedDistance;
    private NolanBehaviour owner;
    private (HighlightMode Items, HighlightMode Keys, HighlightMode Collectables) selected;

    private static Outline.Mode NativeMode(HighlightMode mode) => mode switch
    {
        HighlightMode.VisibleOnly => Outline.Mode.OutlineVisible,
        HighlightMode.ThroughWalls => Outline.Mode.OutlineAll,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    private void Add(MonoBehaviour source, Outline outline, HighlightMode mode, SurvivalInteractable item = null)
    {
        if (outline && seen.Add(outline.GetInstanceID()))
            targets.Add(new Target(source, item, outline, NativeMode(mode)));
    }

    private void Scan()
    {
        targets.Clear();
        seen.Clear();
        // Include child meshes (e.g. fuses) and explicit collectable references.
        // World triggers, players, carried props and enemies have no such source.
        if (selected.Items != HighlightMode.GameDefault)
        {
            foreach (var book in Object.FindObjectsOfType<SurvivalRitualBookController>())
                if (book) Add(book, book.outline, selected.Items);
            foreach (var egg in Object.FindObjectsOfType<SurvivalEggController>())
                if (egg) Add(egg, egg.outline, selected.Items);
            foreach (var item in Object.FindObjectsOfType<SurvivalInteractable>())
                if (item && item.isActiveAndEnabled)
                    foreach (var outline in item.GetComponentsInChildren<Outline>(true))
                        Add(item, outline, selected.Items, item);
        }
        if (selected.Keys != HighlightMode.GameDefault)
            foreach (var key in Object.FindObjectsOfType<KeyInteractable>())
                if (key && key.isActiveAndEnabled) Add(key, key.outline, selected.Keys);
        if (selected.Collectables != HighlightMode.GameDefault)
            foreach (var collectable in Object.FindObjectsOfType<CollectableInteractable>())
            {
                if (!collectable || !collectable.isActiveAndEnabled) continue;
                var amplified = collectable.GetComponent<AmplifyOutline>();
                if (amplified)
                {
                    petals.Include(collectable, amplified);
                    continue;
                }
                Add(collectable, collectable.outlineOverride, selected.Collectables);
                if (collectable.presentMesh) Add(collectable, collectable.presentMesh.outline, selected.Collectables);
                foreach (var outline in collectable.GetComponentsInChildren<Outline>(true))
                    Add(collectable, outline, selected.Collectables);
            }
        nextScan = Time.unscaledTime + .75f;
    }

    protected override void Apply(Camera camera)
    {
        var local = Player.Owner;
        if (!settings.AnyItems || !CanHighlight)
        {
            targets.Clear();
            petals.Dispose();
            owner = null;
            return;
        }
        var categories = (Items: settings.Mode(Key.Items), Keys: settings.Mode(Key.Keys),
            Collectables: settings.Mode(Key.Collectables));
        if (owner != local || selected != categories || Time.unscaledTime >= nextScan)
        {
            if (owner != local || categories.Collectables == HighlightMode.GameDefault) petals.Dispose();
            selected = categories;
            owner = local;
            Scan();
        }

        var origin = camera.transform.position;
        appliedDistance = settings[Key.HighlightDistance];
        if (selected.Collectables != HighlightMode.GameDefault)
            petals.Show(origin, appliedDistance, MaxDistance, NativeMode(selected.Collectables));
        float limit = appliedDistance * appliedDistance;
        foreach (var (source, item, outline, desired) in targets)
        {
            if (!source || !source.isActiveAndEnabled || !outline || !outline.isActiveAndEnabled ||
                (outline.transform.position - origin).sqrMagnitude > limit ||
                (item && (item.startingCarry || !item.IsInteractable())) || !outline.IsSetup()) continue;

            var fill = outline.outlineFillMaterial;
            if (!fill || !fill.HasProperty(MaxDistance)) continue;
            var mode = outline.OutlineMode;
            float distance = fill.GetFloat(MaxDistance);
            edits.Add(new Edit(outline, mode, desired, fill, distance));

            if (mode != desired)
            {
                outline.OutlineMode = desired;
                outline.Update();
            }
            if (distance < appliedDistance) fill.SetFloat(MaxDistance, appliedDistance);
            // Only a through-wall pass needs to override the game's occlusion culling.
            if (desired != Outline.Mode.OutlineAll) continue;
            foreach (var renderer in outline.renderers)
            {
                if (!renderer || !renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.allowOcclusionWhenDynamic) continue;
                occluded.Add(renderer);
                renderer.allowOcclusionWhenDynamic = false;
            }
        }
    }

    protected override void Release() => petals.Dispose();

    protected override void Revert()
    {
        petals.Hide();
        foreach (var renderer in occluded)
            if (renderer) renderer.allowOcclusionWhenDynamic = true;
        occluded.Clear();
        foreach (var (outline, mode, applied, fill, distance) in edits)
        {
            if (fill && distance < appliedDistance && fill.GetFloat(MaxDistance) == appliedDistance)
                fill.SetFloat(MaxDistance, distance);
            if (outline && mode != applied && outline.OutlineMode == applied &&
                outline.outlineFillMaterial == fill && outline.IsSetup())
            {
                outline.OutlineMode = mode;
                outline.Update();
            }
        }
        edits.Clear();
    }
}

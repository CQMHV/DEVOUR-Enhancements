// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class HighlightTests
{
    internal static void Run(Player player, Settings settings, Action<bool, string> check)
    {
        var owner = player.Owner;
        float initialTime = Time.unscaledTime;
        var camera = player.Camera;
        var otherCamera = new Camera();
        void Set(Key key, float value) => settings.Set(Option.All[(int)key], value);
        void Mode(Key key, HighlightMode value) => Set(key, (int)value);
        void Draw() => Camera.onPreCull.Invoke(camera);
        void End() => Camera.onPostRender.Invoke(camera);
        bool Highlighted(Outline o) => o.Rendered == Outline.Mode.OutlineAll;

        var near = new Outline();
        var dropped = new Outline();
        var other = new Outline();
        var far = new Outline();
        far.transform.position = new Vector3(6, 0, 9);
        var inactive = new Outline { isActiveAndEnabled = false };
        var unavailable = new Outline { Ready = false };
        var noDistance = new Outline { outlineFillMaterial = new Material { HasDistance = false } };
        var permanent = new Renderer { allowOcclusionWhenDynamic = false };
        var invisible = new Renderer { forceRenderingOff = true };
        near.renderers = [new Renderer(), permanent, invisible];
        var item = new SurvivalInteractable { Children = [near, near, far, inactive, unavailable, noDistance] };
        var key = new KeyInteractable();
        var present = new PresentMesh();
        var collectible = new CollectableInteractable { outlineOverride = new Outline(), presentMesh = present };
        var mesh = new Mesh();
        var petals = new MeshRenderer();
        var blossom = new AmplifyOutline { Children = [new MeshFilter { sharedMesh = mesh }, petals] };
        var flower = new CollectableInteractable { Component = blossom };
        var second = new CollectableInteractable { Component = new AmplifyOutline
        {
            Children = [new MeshFilter { sharedMesh = mesh }, new MeshRenderer()]
        } };
        var book = new SurvivalRitualBookController();
        var egg = new SurvivalEggController();
        Object.Scene = [item, key, collectible, other, flower, second, book, egg];
        using var beam = new Beam(player, settings);
        using (var highlights = new ItemHighlights(player, settings))
        {
            Draw();
            check(!Highlighted(near) && GameObject.Created.Count == 0, "opt-in only");
            End();
            Mode(Key.Items, HighlightMode.VisibleOnly);
            Mode(Key.Offerings, HighlightMode.ThroughWalls);
            near.OutlineMode = Outline.Mode.OutlineHidden;
            near.Update();
            Draw();
            check(Highlighted(book.outline) && Highlighted(egg.outline) &&
                book.outline.OutlineColor == settings.Tint(Key.Offerings) && near.OutlineColor == settings.Tint(Key.Items),
                "dedicated offering controllers");
            check(near.Rendered == Outline.Mode.OutlineVisible && near.outlineFillMaterial.Distance == 10 &&
                near.renderers[0].allowOcclusionWhenDynamic && !permanent.allowOcclusionWhenDynamic &&
                far.outlineFillMaterial.Distance == 2, "extend visible items while preserving native occlusion and radius");
            Mode(Key.Offerings, HighlightMode.GameDefault);
            Mode(Key.Items, HighlightMode.ThroughWalls);
            End();
            check(near.Rendered == Outline.Mode.OutlineHidden && near.outlineFillMaterial.Distance == 2 &&
                book.outline.OutlineColor == default && near.OutlineColor == default,
                "restore exact native mode after mid-pass setting change");
            near.OutlineMode = Outline.Mode.OutlineVisible;
            near.Update();
            check(!settings.AnyEffects && !settings.AnyLight, "independent settings");
            Camera.onPreCull.Invoke(otherCamera);
            check(!Highlighted(near), "ignore unrelated camera");
            Set(Key.Brightness, 2);
            owner.UV = false;
            var spot = owner.flashlightSpot;
            float original = spot.intensity = 3;
            Draw();
            check(Highlighted(near) && near.outlineFillMaterial.Distance == 10 &&
                !near.renderers[0].allowOcclusionWhenDynamic, "native mode, distance and occlusion");
            check(spot.intensity == original * 2, "flashlight and highlights together");
            check(!Highlighted(other) && !Highlighted(far) && !Highlighted(key.outline) &&
                !Highlighted(inactive) && !Highlighted(unavailable) && !Highlighted(noDistance),
                "filter unrelated, disabled, distant and uninitialized outlines");
            check(invisible.allowOcclusionWhenDynamic, "do not enable hidden renderers");
            Camera.onPostRender.Invoke(otherCamera);
            check(Highlighted(near), "unrelated camera cannot end the pass");
            End();
            check(!Highlighted(near) && near.outlineFillMaterial.Distance == 2 &&
                near.renderers[0].allowOcclusionWhenDynamic && !permanent.allowOcclusionWhenDynamic &&
                spot.intensity == original, "restore both effects");
            Set(Key.HighlightDistance, 15);
            Draw();
            check(Highlighted(far), "increased radius");
            near.outlineFillMaterial.Distance = 27;
            near.OutlineMode = Outline.Mode.OutlineHidden;
            near.Update();
            End();
            check(near.OutlineMode == Outline.Mode.OutlineHidden && near.outlineFillMaterial.Distance == 27,
                "respect game-side changes mid-render");
            Draw();
            check(Highlighted(near) && near.outlineFillMaterial.Distance == 27, "do not shorten perk distance");
            highlights.Restore();
            check(near.Rendered == Outline.Mode.OutlineHidden && near.renderers[0].allowOcclusionWhenDynamic,
                "restore missing post-render");
            End();
            item.startingCarry = true;
            Draw();
            check(!Highlighted(near), "pickup in progress");
            End();
            item.startingCarry = false;
            item.Available = false;
            Draw();
            check(!Highlighted(near), "picked up");
            End();
            item.Available = true;
            foreach (var condition in new[] { "crawl", "knockout", "purgatory" })
            {
                owner.Crawling = condition == "crawl";
                owner.Knockout = condition == "knockout";
                owner.purgatoryState.Active = condition == "purgatory";
                Draw();
                bool visible = condition != "purgatory";
                check(Highlighted(near) == visible && Highlighted(far) == visible, "item outlines during " + condition);
                End();
            }
            owner.purgatoryState.Active = false;
            Draw();
            check(Highlighted(near), "immediate refresh after revive");
            End();
            item.Children = [dropped];
            near.Alive = false;
            Time.unscaledTime += 1;
            Draw();
            check(Highlighted(dropped), "detect changed mesh");
            End();
            Mode(Key.Items, HighlightMode.GameDefault);
            Mode(Key.Keys, HighlightMode.ThroughWalls);
            Draw();
            check(Highlighted(key.outline) && !Highlighted(dropped) && !Highlighted(collectible.outlineOverride),
                "keys only");
            End();
            Mode(Key.Keys, HighlightMode.VisibleOnly);
            key.outline.OutlineMode = Outline.Mode.OutlineAll;
            key.outline.Update();
            Mode(Key.Items, HighlightMode.ThroughWalls);
            Draw();
            check(key.outline.Rendered == Outline.Mode.OutlineVisible && key.outline.renderers[0].allowOcclusionWhenDynamic &&
                key.outline.outlineFillMaterial.Distance == 15 && Highlighted(dropped) &&
                !dropped.renderers[0].allowOcclusionWhenDynamic, "visible keys and through-wall items in the same pass");
            End();
            check(Highlighted(key.outline) && key.outline.outlineFillMaterial.Distance == 2,
                "restore native key that previously showed through walls");
            key.outline.OutlineMode = Outline.Mode.OutlineVisible;
            key.outline.Update();
            Mode(Key.Keys, HighlightMode.GameDefault);
            Mode(Key.Items, HighlightMode.GameDefault);
            Mode(Key.Collectables, HighlightMode.ThroughWalls);
            Draw();
            check(Highlighted(collectible.outlineOverride) && Highlighted(present.outline) && !Highlighted(key.outline),
                "collectable references");
            check(GameObject.Created.Count == 2 && Outline.registeredMeshes.Count == 1 &&
                !Outline.registeredMeshes.Contains(mesh), "one private shared mesh");
            var copy = GameObject.Created[0];
            var lines = copy.GetComponent<MeshRenderer>();
            check(copy.GetComponent<Outline>() is { Setups: 1, MaterialInstalls: 1, useInteractEvents: false },
                "one native initialization without interaction events");
            check(lines.enabled && !lines.allowOcclusionWhenDynamic && lines.sharedMaterials.Length == 0 &&
                copy.transform.Parent == blossom.transform && petals.allowOcclusionWhenDynamic,
                "separate child, untouched surface");
            End();
            check(!lines.enabled && petals.enabled, "petals hidden after local rendering");
            Mode(Key.Collectables, HighlightMode.VisibleOnly);
            collectible.outlineOverride.OutlineMode = Outline.Mode.OutlineHidden;
            collectible.outlineOverride.Update();
            Draw();
            check(lines.enabled && lines.allowOcclusionWhenDynamic && GameObject.Created.Count == 2 &&
                copy.GetComponent<Outline>().Rendered == Outline.Mode.OutlineVisible &&
                collectible.outlineOverride.Rendered == Outline.Mode.OutlineVisible &&
                collectible.outlineOverride.outlineFillMaterial.Distance == 15 &&
                present.outline.outlineFillMaterial.Distance == 15 && !Highlighted(present.outline),
                "visible collectables including petals and presents, reuse existing private meshes");
            collectible.outlineOverride.OutlineMode = Outline.Mode.OutlineAll;
            collectible.outlineOverride.Update();
            End();
            check(!lines.enabled && Highlighted(collectible.outlineOverride) && present.outline.outlineFillMaterial.Distance == 2,
                "preserve a game change during the visible-only pass");
            Mode(Key.Collectables, HighlightMode.ThroughWalls);
            Draw();
            check(lines.enabled && !lines.allowOcclusionWhenDynamic && Highlighted(copy.GetComponent<Outline>()) &&
                copy.GetComponent<Outline>().Setups == 1 && GameObject.Created.Count == 2,
                "switch petals back without duplicate setup");
            End();
            petals.enabled = false;
            Time.unscaledTime += 1;
            Draw();
            check(!lines.enabled && GameObject.Created.Count == 2, "disabled petal and no duplicate clones");
            End();
            Mode(Key.Collectables, HighlightMode.GameDefault);
            Mode(Key.Items, HighlightMode.ThroughWalls);
            Draw();
            check(GameObject.Created.All(o => !o) && mesh.Alive && Outline.registeredMeshes.Count == 0,
                "remove copies when category is disabled");
            check(Highlighted(dropped), "active at unload");
        }
        check(!Highlighted(dropped) && Camera.onPreCull != null, "dispose only highlights");
        End();
        Set(Key.Brightness, 1);
        Mode(Key.Items, HighlightMode.GameDefault);
        Set(Key.HighlightDistance, 10);
        Time.unscaledTime = initialTime;
        Object.Scene = [];
    }
}

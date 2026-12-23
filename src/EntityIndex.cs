// SPDX-License-Identifier: AGPL-3.0-only
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

internal readonly record struct EntityMask(int Bits)
{
    private static int Bit(Key key) => 1 << (key - Key.Items);
    internal bool Has(Key key) => (Bits & Bit(key)) != 0;
    internal EntityMask With(Key key) => new(Bits | Bit(key));
    internal static EntityMask Union(EntityMask outlines, EntityMask compass, EntityMask radar) =>
        new(outlines.Bits | compass.Bits | radar.Bits);
}

internal sealed partial class Settings
{
    internal EntityMask OutlineMask
    {
        get
        {
            var mask = new EntityMask();
            foreach (var key in Categories)
                if (Highlighted(key)) mask = mask.With(key);
            return mask;
        }
    }

    internal EntityMask Discovery
    {
        get
        {
            var mask = EntityMask.Union(OutlineMask, CompassView.Modes.Mask, RadarView.Modes.Mask);
            return SceneEnabled || CenterAllowed ? mask.With(Key.Bosses) : mask;
        }
    }
}

// One scan for the union of active features. Runtime state is checked again
// when consuming a target, so a pickup or knockout never waits for a rescan.
internal sealed class EntityIndex
{
    internal readonly List<WorldTarget> Actors = new();
    internal readonly List<WorldTarget> Items = new();
    private readonly Dictionary<int, WorldTarget> known = new();
    private readonly HashSet<int> outlines = new();
    private readonly List<(DollBehaviour Doll, WorldTarget Target)> dolls = new();
    private int dollFrame;

    private void RefreshDolls()
    {
        if (dolls.Count == 0 || dollFrame == Time.frameCount) return;
        dollFrame = Time.frameCount;
        bool changed = false;
        foreach (var (doll, target) in dolls)
        {
            if (!doll || !doll.gameObject.activeInHierarchy) continue;
            var before = target.Kind;
            target.ClassifyDoll(doll);
            if (target.Kind == before) continue;
            if (!selected.Has(target.Kind)) Actors.Remove(target);
            else if (!selected.Has(before)) Actors.Add(target);
            changed = true;
        }
        if (changed) Revision++;
    }

    private NolanBehaviour owner;
    private EntityMask selected;
    private int scene;
    private float nextScan;
    internal int Revision { get; private set; }
    internal int ItemRevision { get; private set; }

    internal void Clear()
    {
        owner = null;
        Actors.Clear();
        Items.Clear();
        known.Clear();
        outlines.Clear();
        dolls.Clear();
        nextScan = 0;
    }

    internal void Update(NolanBehaviour local, EntityMask mask)
    {
        int current = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
        if (owner == local && scene == current && selected == mask && Time.unscaledTime < nextScan)
        {
            RefreshDolls();
            return;
        }
        Clear();
        scene = current;
        owner = local;
        selected = mask;
        Revision++;
        ItemRevision++;
        dollFrame = Time.frameCount;
        nextScan = Time.unscaledTime + .75f;
        if (!local) return;
        EntityLife.Prune();
        if (mask.Has(Key.Bosses)) ActorsOf<SurvivalAzazelBehaviour>(Key.Bosses);
        if (mask.Has(Key.Minions))
        {
            ActorsOf<SurvivalDemonBehaviour>(Key.Minions);
            ActorsOf<GhostBehaviour>(Key.Minions);
            ActorsOf<PurgatoryGhostBehaviour>(Key.Minions);
            ActorsOf<PurgatoryCorpseBehaviour>(Key.Minions);
            ActorsOf<SpiderBehaviour>(Key.Minions);
            ActorsOf<BoarBehaviour>(Key.Minions);
            ActorsOf<CorpseBehaviour>(Key.Minions);
            ActorsOf<CrowBehaviour>(Key.Minions);
            ActorsOf<MonkeyBehaviour>(Key.Minions);
        }
        if (mask.Has(Key.Teammates)) ActorsOf<CharacterLoader>(Key.Teammates);
        if (mask.Has(Key.Offerings) || mask.Has(Key.Minions))
        {
            foreach (var animal in Object.FindObjectsOfType<GoatBehaviour>())
            {
                if (!animal) continue;
                var doll = animal.TryCast<DollBehaviour>();
                if (!doll)
                {
                    if (mask.Has(Key.Offerings)) Actor(animal, Key.Offerings);
                    continue;
                }
                // Keep the same identity even when only one of the two modes is enabled.
                var target = new WorldTarget(animal, Key.Offerings, animal.GetComponent<BoltEntity>(), true);
                if (!known.TryAdd(target.Id, target)) continue;
                target.ClassifyDoll(doll);
                dolls.Add((doll, target));
                if (mask.Has(target.Kind)) Actors.Add(target);
            }
        }
        if (mask.Has(Key.Offerings))
        {
            foreach (var book in Object.FindObjectsOfType<SurvivalRitualBookController>())
                if (book) Offering(book, book.outline);
            foreach (var egg in Object.FindObjectsOfType<SurvivalEggController>())
                if (egg) Offering(egg, egg.outline);
            foreach (var head in Object.FindObjectsOfType<ManorHeadController>())
                if (head) Offering(head, head.outline);
        }
        if (mask.Has(Key.Keys))
            foreach (var key in Object.FindObjectsOfType<KeyInteractable>())
                if (key && key.isActiveAndEnabled)
                    Item(key, Key.Keys, key.outline);
        if (mask.Has(Key.Collectables))
            foreach (var item in Object.FindObjectsOfType<CollectableInteractable>())
            {
                if (!item || !item.isActiveAndEnabled) continue;
                var petal = item.GetComponent<AmplifyOutline>();
                var target = Item(item, Key.Collectables, item.outlineOverride, petal: petal);
                if (item.presentMesh) AddOutline(target, item.presentMesh.outline);
            }
        if (mask.Has(Key.Items) || mask.Has(Key.Offerings))
            foreach (var pickup in Object.FindObjectsOfType<SurvivalInteractable>())
            {
                // All three stationary offerings also carry a metadata interactable.
                // Exclude them even if every offering view has been switched off.
                if (!pickup || !pickup.isActiveAndEnabled || pickup.GetComponent<SurvivalRitualBookController>() ||
                    pickup.GetComponent<SurvivalEggController>() || pickup.GetComponent<ManorHeadController>()) continue;
                // A loose doll head is a ritual component even while attracting
                // a headless doll. Installed heads belong to the doll actor.
                var kind = pickup.GetComponent<DollHeadBehaviour>() ? Key.Offerings : Key.Items;
                if (mask.Has(kind)) Item(pickup, kind, null, pickup);
            }
    }

    private void ActorsOf<T>(Key kind) where T : MonoBehaviour
    {
        foreach (var root in Object.FindObjectsOfType<T>())
            Actor(root, kind);
    }

    private void Actor(MonoBehaviour root, Key kind)
    {
        if (!root || !root.gameObject.activeInHierarchy) return;
        var target = new WorldTarget(root, kind, root.GetComponent<BoltEntity>(), true);
        if (known.TryAdd(target.Id, target)) Actors.Add(target);
    }

    private void Offering(MonoBehaviour root, Outline outline) =>
        Item(root, Key.Offerings, outline, root.GetComponent<SurvivalInteractable>());

    private WorldTarget Item(MonoBehaviour root, Key kind, Outline reference,
        SurvivalInteractable pickup = null, AmplifyOutline petal = null)
    {
        var target = new WorldTarget(root, kind, root.GetComponent<BoltEntity>(), false, pickup, petal);
        if (!known.TryAdd(target.Id, target)) return null;
        Items.Add(target);
        if (!petal)
        {
            AddOutline(target, reference);
            foreach (var outline in root.GetComponentsInChildren<Outline>(true))
                AddOutline(target, outline);
        }
        return target;
    }

    private void AddOutline(WorldTarget target, Outline outline)
    {
        if (target != null && outline && outlines.Add(outline.GetInstanceID()))
            target.Outlines.Add(outline);
    }
}

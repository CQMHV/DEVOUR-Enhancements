// SPDX-License-Identifier: AGPL-3.0-only
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

// The key is the gameplay entity, never an outfit, LOD, outline or VRM renderer.
internal sealed class WorldTarget
{
    internal readonly int Id;
    internal readonly Key Kind;
    internal readonly MonoBehaviour Root;
    internal readonly Transform Anchor;
    internal readonly CharacterLoader Loader;
    internal readonly SurvivalInteractable Pickup;
    internal readonly AmplifyOutline Petal;
    internal readonly List<Outline> Outlines;
    private readonly BoltEntity entity;
    private readonly Collider body;
    private readonly MeshRenderer petalSurface;
    private bool attached;

    internal WorldTarget(MonoBehaviour root, Key kind, BoltEntity owner, bool actor,
        SurvivalInteractable pickup = null, AmplifyOutline petal = null)
    {
        Id = owner ? owner.gameObject.GetInstanceID() : root.gameObject.GetInstanceID();
        Kind = kind;
        Root = root;
        Anchor = root.transform;
        entity = owner;
        body = root.GetComponent<Collider>();
        attached = owner && owner.IsAttached;
        if (kind == Key.Teammates) Loader = root.TryCast<CharacterLoader>();
        Pickup = pickup;
        Petal = petal;
        if (petal) petalSurface = petal.GetComponent<MeshRenderer>();
        if (!actor) Outlines = new();
    }

    internal bool Down => Loader && Loader.behaviour && Loader.behaviour.IsCrawling();
    internal ulong ActorId => Kind is Key.Bosses or Key.Teammates && entity && entity.IsAttached
        ? entity.NetworkId.PackedValue : 0;

    internal Bounds Shape(Vector3 foot)
    {
        // The original controller remains the anchor with a VRM equipped.
        // Ignore large interaction triggers and stale or degenerate bounds.
        if (body && body.enabled && !body.isTrigger)
        {
            var box = body.bounds;
            var size = box.size;
            if (size.x > .02f && size.y > .02f && size.z > .02f && size.sqrMagnitude < 40 &&
                (box.center - foot).sqrMagnitude < 9)
                return box;
        }
        bool human = Kind is Key.Bosses or Key.Teammates && !Down;
        float height = human ? 1.9f : Outlines == null ? 1.1f : .4f;
        float width = human ? .85f : Outlines == null ? 1.2f : .5f;
        var center = Outlines == null ? new Vector3(foot.x, foot.y + height * .5f, foot.z) : foot;
        return new Bounds(center, new Vector3(width, height, width));
    }

    internal bool Available(NolanBehaviour local)
    {
        if (!Root || !Root.gameObject.activeInHierarchy) return false;
        if (Kind == Key.Teammates)
        {
            var remote = Loader ? Loader.entity : null;
            return remote && remote.IsAttached && Loader.behaviour && Loader.behaviour != local &&
                Loader.hasLoadedOutfit && !Rules.Local(remote.HasControl, remote.IsOwner, remote.IsControlled);
        }
        if (entity && entity.IsAttached) attached = true;
        else if (attached) return false;
        if (Kind == Key.Minions && EntityLife.Gone(Root)) return false;
        if (Kind == Key.Bosses && Root is SurvivalAzazelBehaviour boss &&
            boss.entity && boss.entity.IsAttached && boss.state.IsHidden) return false;
        if (Outlines == null) return true;
        if (!Root.isActiveAndEnabled || Pickup is not null && (!Pickup || !Pickup.isActiveAndEnabled ||
            Pickup.startingCarry || Pickup.interactObjectState?.DisableInteract == true || !Pickup.IsInteractable())) return false;
        return Petal is null || Petal && Petal.isActiveAndEnabled && petalSurface &&
            petalSurface.enabled && !petalSurface.forceRenderingOff;
    }
}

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
    private readonly List<(DollBehaviour Doll, Key Kind)> dolls = new();

    // VRM suppresses native draw calls via forceRenderingOff, not the authored head state.
    private static Key DollKind(DollBehaviour doll) =>
        doll.HeadRenderers is { Length: > 0 } heads && !heads.Any(h => h && h.enabled && h.gameObject.activeInHierarchy)
            ? Key.Minions : Key.Offerings;

    private bool DollChanged()
    {
        foreach (var (doll, kind) in dolls)
            if (!doll || DollKind(doll) != kind) return true;
        return false;
    }
    private NolanBehaviour owner;
    private EntityMask selected;
    private int scene;
    private float nextScan;
    internal int Revision { get; private set; }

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
        if (owner == local && scene == current && selected == mask && Time.unscaledTime < nextScan && !DollChanged()) return;
        Clear();
        scene = current;
        owner = local;
        selected = mask;
        Revision++;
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
                var kind = doll ? DollKind(doll) : Key.Offerings;
                if (doll) dolls.Add((doll, kind));
                if (mask.Has(kind)) Actor(animal, kind);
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

// Death animations can keep their active GameObject for several seconds.
// Do not treat a later pooled spawn of that object as a corpse.
internal static class EntityLife
{
    private static readonly Dictionary<int, MonoBehaviour> dying = new();
    internal static void End(MonoBehaviour __instance)
    {
        if (__instance) dying[__instance.GetInstanceID()] = __instance;
    }
    internal static void Begin(MonoBehaviour __instance)
    {
        if (__instance) dying.Remove(__instance.GetInstanceID());
    }
    internal static bool Gone(MonoBehaviour root) =>
        dying.TryGetValue(root.GetInstanceID(), out var item) && item && item == root;
    internal static void Prune()
    {
        foreach (var pair in dying)
            if (!pair.Value) dying.Remove(pair.Key);
    }
    internal static void Clear() => dying.Clear();
}

// SPDX-License-Identifier: AGPL-3.0-only
using Photon.Bolt;
using UnityEngine;

namespace Devour.Enhancements;

// The key is the gameplay entity, never an outfit, LOD, outline or VRM renderer.
internal sealed class WorldTarget
{
    internal readonly int Id;
    internal Key Kind { get; private set; }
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

    // VRM suppresses draw calls via forceRenderingOff. Only native renderer
    // activation tells us whether a head is attached.
    internal void ClassifyDoll(DollBehaviour doll)
    {
        var heads = doll.HeadRenderers;
        Kind = Key.Offerings;
        if (heads == null || heads.Length == 0) return;
        foreach (var head in heads)
            if (head && head.enabled && head.gameObject.activeInHierarchy) return;
        Kind = Key.Minions;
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

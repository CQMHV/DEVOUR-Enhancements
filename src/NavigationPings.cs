// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Devour.Enhancements;

internal sealed partial class NavigationPings : IDisposable
{
    internal readonly record struct Mark(Vector3 Point, Color Color);
    internal readonly List<Mark> Visible = new();
    private readonly Il2CppStructArray<RaycastHit> hits = new(64);
    private int scene, click = -1;
    internal const float DefaultDuration = 15, MaxDuration = 120, Unlimited = MaxDuration + 1;
    private Pin? point;

    // Attached pins carry a vertical offset from the gameplay root. Changing
    // outfits, turning and playing skeletal animations do not move the anchor.
    private readonly record struct Pin(Vector3 Position, MonoBehaviour Actor = null, BoltEntity Entity = null, ulong Id = 0)
    {
        internal bool Moving => Actor is not null;
        internal bool Alive => !Moving || Actor && Actor.gameObject.activeInHierarchy && !EntityLife.Gone(Actor) &&
            (Id == 0 || Entity && Entity.IsAttached && Entity.NetworkId.PackedValue == Id) &&
            !(Actor is SurvivalAzazelBehaviour boss && boss.entity && boss.entity.IsAttached && boss.state.IsHidden);
        internal Vector3 World => Moving ? Actor.transform.position + Position : Position;
        internal bool Same(Pin other) => Moving || other.Moving
            ? Moving && other.Moving && Actor == other.Actor
            : (Position - other.Position).sqrMagnitude <= .75f * .75f;
    }

    private static MonoBehaviour ActorRoot(GameObject part)
    {
        MonoBehaviour Find<T>() where T : MonoBehaviour => part.GetComponentInParent<T>();
        return Find<CharacterLoader>() ?? Find<SurvivalAzazelBehaviour>() ?? Find<SurvivalDemonBehaviour>() ??
            Find<GhostBehaviour>() ?? Find<PurgatoryGhostBehaviour>() ?? Find<PurgatoryCorpseBehaviour>() ??
            Find<SpiderBehaviour>() ?? Find<BoarBehaviour>() ?? Find<CorpseBehaviour>() ??
            Find<CrowBehaviour>() ?? Find<MonkeyBehaviour>();
    }

    private static Pin Aim(RaycastHit hit)
    {
        var actor = ActorRoot(hit.collider.gameObject);
        if (!actor) return new(hit.point);
        var entity = actor.GetComponentInParent<BoltEntity>();
        var offset = Vector3.up * Math.Clamp(hit.point.y - actor.transform.position.y, -2, 6);
        return new(offset, actor, entity, NavigationSampler.Id(entity));
    }
    private float expires;
    private static readonly Color Gold = new(1, .76f, .19f, 1);

    internal void Tick(bool enabled, bool share, bool ready, NolanBehaviour owner)
    {
        int current = SceneManager.GetActiveScene().handle;
        if (!enabled || !owner || current != scene)
        {
            Dispose();
            scene = current;
        }
        if (!enabled || !owner) return;
        if (point is { } currentPin && (Time.unscaledTime >= expires || !currentPin.Alive))
        {
            point = null;
            changed = true;
        }
        Exchange(share, Time.unscaledTime);
        // Project only once, from the actual rendering camera (including F5).
        click = ready && Application.isFocused && Input.GetKeyDown(KeyCode.Mouse2) ? Time.frameCount : -1;
    }

    internal void Read(Camera camera, NolanBehaviour owner, bool throughWalls, float duration)
    {
        Visible.Clear();
        if (click == Time.frameCount)
        {
            click = -1;
            if (Cast(camera.transform.position, camera.transform.forward, owner.transform, 100, out var hit))
            {
                var next = Aim(hit);
                point = point is { } old && old.Same(next) ? null : next;
                sharedPoint = room != null;
                expires = duration == Unlimited ? float.PositiveInfinity : Time.unscaledTime + duration;
                changed = true;
            }
        }
        foreach (var (id, sample) in peers)
            if (sample.Until > Time.unscaledTime && sample.Session == Peer(room.GetPlayer(id, false)))
                Show(sample.Point, PeerColors[id % PeerColors.Length]);
        if (point is { } target) Show(target, Gold);

        void Show(Pin pin, Color tint)
        {
            if (!pin.Alive) return;
            var position = pin.World;
            var eye = camera.transform.position;
            var delta = position - eye;
            float distance = MathF.Sqrt(delta.sqrMagnitude);
            if (!throughWalls && distance > .08f &&
                Cast(eye, delta * (1 / distance), owner.transform, distance - .06f, out _, pin.Moving ? pin.Actor.transform : null)) return;
            Visible.Add(new(position, tint));
        }
    }

    private bool Cast(Vector3 origin, Vector3 direction, Transform self, float range, out RaycastHit nearest, Transform target = null)
    {
        nearest = default;
        int count = Physics.RaycastNonAlloc(origin, direction, hits, range, ~(1 << 2),
            QueryTriggerInteraction.Ignore);
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (!hit.collider || hit.collider.transform.IsChildOf(self) ||
                target && hit.collider.transform.IsChildOf(target) || !float.IsFinite(hit.distance) ||
                hit.distance <= .01f || hit.distance > range || found && hit.distance >= nearest.distance) continue;
            nearest = hit;
            found = true;
        }
        return found;
    }

    public void Dispose()
    {
        Leave();
        pointRoom = 0;
        sharedPoint = false;
        click = -1;
        point = null;
        Visible.Clear();
    }
}

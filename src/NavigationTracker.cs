// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace Devour.Enhancements;

internal sealed class NavigationTracker
{
    private sealed class Track(MonoBehaviour source)
    {
        internal readonly MonoBehaviour Source = source;
        internal IndicatorState State;
        internal int Sample;
        internal Vector3 Eye, Center;
        internal Sight Sight;
        internal float Next;
    }

    internal Marker? Center { get; private set; }
    internal void SetWatching(bool value)
    {
        if (Center is { } marker) Center = marker with { Watching = value };
    }
    internal readonly List<Marker> Compass = new();
    internal readonly List<Marker> Radar = new();
    private readonly Dictionary<int, Track> tracks = new();
    private readonly NavigationSight sight = new();
    private readonly Il2CppStructArray<Plane> frustum = new(6);
    private int sample;
    private NolanBehaviour owner;
    internal int Rays => sight.Rays;
    internal float Yaw { get; private set; }

    internal void Clear()
    {
        owner = null;
        Center = null;
        Compass.Clear();
        Radar.Clear();
        tracks.Clear();
        sight.Clear();
        sight.Begin();
    }

    internal void Read(EntityIndex index, NolanBehaviour local, Camera camera, ViewLimits top, ViewLimits map,
        bool rear, float now, ulong pursuedBy = 0)
    {
        if (owner != local) Clear();
        owner = local;
        sample++;
        Center = null;
        Compass.Clear();
        Radar.Clear();
        sight.Begin();
        var transform = camera.transform;
        var origin = local.transform.position;
        var eye = transform.position;
        var forward = transform.forward;
        if (forward.x * forward.x + forward.z * forward.z > .00001f) Yaw = Bearing.Heading(forward.x, forward.z);
        int layers = local.obstaclesLayerMask;
        GeometryUtility.CalculateFrustumPlanes(camera, frustum);
        Gather(index.Actors);
        Gather(index.Items);
        foreach (var pair in tracks)
            if (pair.Value.Sample != sample) tracks.Remove(pair.Key);
        Compass.Sort(Marker.Compare);
        Radar.Sort(Marker.Compare);

        void Gather(List<WorldTarget> targets)
        {
            foreach (var target in targets)
            {
                var kind = target.Kind;
                var c = top.Mode(kind);
                var r = map.Mode(kind);
                bool center = kind == Key.Bosses && pursuedBy != 0 && target.ActorId == pursuedBy;
                if (!center && c == IndicatorMode.Off && r == IndicatorMode.Off || !target.Root || !target.Anchor) continue;
                var position = target.Anchor.position;
                if (!float.IsFinite(position.sqrMagnitude)) continue;
                var b = Bearing.From(origin, position, Yaw);
                bool inTop = c != IndicatorMode.Off && b.Distance <= top.Range && (rear || Math.Abs(b.Angle) <= 90);
                bool inMap = r != IndicatorMode.Off && b.Radius <= map.Range;
                if (!center && !inTop && !inMap || !target.Available(local)) continue;

                var shape = target.Shape(position);
                bool onScreen = (c != IndicatorMode.InView && r != IndicatorMode.InView) ||
                    GeometryUtility.TestPlanesAABB(frustum, shape);
                if (!onScreen)
                {
                    inTop &= c != IndicatorMode.InView;
                    inMap &= r != IndicatorMode.InView;
                    if (!center && !inTop && !inMap) continue;
                }
                int id = target.Id;
                if (!tracks.TryGetValue(id, out var track) || !track.Source || track.Source != target.Root)
                    tracks[id] = track = new Track(target.Root);
                track.Sample = sample;
                bool need = IndicatorState.NeedsSight(c, inTop) || IndicatorState.NeedsSight(r, inMap) ||
                    kind == Key.Bosses && (((inTop || center) && b.Threat(top) != Danger.None && b.Arrow(top.Height) != 0) ||
                        inMap && b.Threat(map) != Danger.None && b.Arrow(map.Height) != 0);
                if (need)
                {
                    if (now >= track.Next || (track.Center - shape.center).sqrMagnitude > .04f ||
                        (track.Eye - eye).sqrMagnitude > .04f)
                    {
                        track.Sight = sight.Trace(eye, shape, target.Anchor, local.transform, layers);
                        track.Center = shape.center;
                        track.Eye = eye;
                        // Close threats get first use of the query budget on every pass.
                        track.Next = track.Sight == Sight.Unknown && sight.Rays + 9 > NavigationSight.Budget
                            ? now : now + (kind == Key.Bosses ? .04f : target.Outlines == null ? .08f : .15f);
                    }
                }
                else
                {
                    track.Sight = Sight.Unknown;
                    track.Next = 0;
                }
                track.State.Decide(kind, b, top, map, onScreen, rear, track.Sight, now, center);
                bool down = target.Down;
                ulong actorId = target.ActorId;
                if (center)
                {
                    var danger = track.State.CenterWarning;
                    Center = new Marker(id, kind, down, b, b.Arrow(top.Height), danger) { ActorId = actorId, ChasingMe = true };
                }
                if (track.State.Compass)
                    Compass.Add(new(id, kind, down, b, b.Arrow(top.Height), track.State.Warning) { ActorId = actorId });
                if (track.State.Radar)
                    Radar.Add(new(id, kind, down, b, b.Arrow(map.Height), track.State.MapWarning) { ActorId = actorId });
            }
        }
    }
}

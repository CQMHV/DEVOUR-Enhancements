// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using Photon.Bolt;
using UnityEngine;

namespace Devour.Enhancements;

internal sealed class NavigationPursuit(Settings settings) : IDisposable
{
    private readonly NavigationChannel channel = new();
    private readonly NavigationSampler sampler = new();
    internal NavigationDiagnostics Diagnostics => sampler.Diagnostics;
    private readonly BossFrame local = new();
    private BossFrame current;
    private readonly HashSet<ulong> liveBosses = new();
    private readonly Dictionary<ulong, float> interrupted = new();
    private bool guest, canBeTargeted;
    private int generation;
    private float downAt = float.NegativeInfinity;
    private PursuitInfo previous;
    private float nextSample;
    private bool warned;
    private string lastName, caption;

    internal PursuitInfo Interests(bool forGuests)
    {
        bool Enabled(Key key) => forGuests ? settings.Allowed(key, Option.All[(int)key].Max) > 0 : settings.Flag(key);
        var wanted = PursuitInfo.None;
        if (forGuests ? Enabled(Key.Compass) && Enabled(Key.CompassBosses) : settings.CenterAllowed)
            wanted |= PursuitInfo.Target;
        if (Enabled(Key.Radar) && Enabled(Key.RadarBosses))
        {
            wanted |= PursuitInfo.Target;
            if (Enabled(Key.RadarPursuitRoute)) wanted |= PursuitInfo.ChasePath;
            if (Enabled(Key.RadarWanderRoute)) wanted |= PursuitInfo.WanderPath;
            if (Enabled(Key.RadarSearchPoint)) wanted |= PursuitInfo.SearchPoint;
        }
        if (Enabled(Key.SceneMode))
        {
            if (Enabled(Key.ScenePursuitRoute)) wanted |= PursuitInfo.ChasePath;
            if (Enabled(Key.SceneWanderRoute)) wanted |= PursuitInfo.WanderPath;
            if (Enabled(Key.SceneSearchPoint)) wanted |= PursuitInfo.SearchPoint;
        }
        return wanted;
    }

    internal void Tick(Player player, bool visible, float now)
    {
        current = null;
        canBeTargeted = ProgressSource.Ready(player.Owner) && player.Owner.purgatoryState?.Active != true;
        var requested = visible ? Interests(false) : PursuitInfo.None;
        bool online = BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer;
        if (online) channel.Poll(now, (byte)requested);
        else channel.Dispose();
        if (online || BoltNetwork.IsSinglePlayer) guest = online && !BoltNetwork.IsServer;
        if (guest)
        {
            previous = 0;
            if (generation != channel.RoomGeneration)
            {
                generation = channel.RoomGeneration;
                interrupted.Clear();
                downAt = float.NegativeInfinity;
            }
            if (!canBeTargeted) downAt = now;
            if (requested != 0)
            {
                try { ReadGuest(player, requested, now); }
                catch (Exception error) { current = null; Report(error); }
            }
            return;
        }

        var publish = channel.Publishing ? (PursuitInfo)channel.Demand & Interests(true) : PursuitInfo.None;
        var needed = requested | publish;
        if (needed == 0) local.Clear();
        else if (needed != previous || now >= nextSample || now < nextSample - .05f)
        {
            nextSample = now + .05f;
            try { sampler.Read(local, needed); }
            catch (Exception error)
            {
                local.Clear();
                Report(error);
            }
        }
        previous = needed;
        if (requested != 0) current = local;
        channel.Send(local, publish, now);
    }

    // EnemyState replicates a look-at entity, not a chase target. Only an
    // actual controlling task or a fresh report can establish a route.
    private void ReadGuest(Player player, PursuitInfo requested, float now)
    {
        var remote = channel.Remote(now);
        if (remote != null && remote.SampledAt <= downAt) canBeTargeted = false;
        liveBosses.Clear();
        foreach (var (id, at) in interrupted)
            if (now - at is < 0 or >= RoomClock.MaxAge) interrupted.Remove(id);
        player.Entities.Update(player.Owner, settings.Discovery);
        foreach (var actor in player.Entities.Actors)
        {
            if (actor.Kind != Key.Bosses || actor.Root is not SurvivalAzazelBehaviour boss || !boss) continue;
            ulong id = actor.ActorId;
            if (id == 0) continue;
            if (!actor.Available(player.Owner) || !boss.isActiveAndEnabled ||
                boss.state.AbilityIntData is 911 or 912 || boss.IsCalmingDown())
            {
                interrupted[id] = now;
                continue;
            }
            if (remote == null)
            {
                if (boss.entity.IsOwner) liveBosses.Add(id);
            }
            else if (!interrupted.TryGetValue(id, out float ended) || remote.SampledAt > ended)
                liveBosses.Add(id);
        }
        if (liveBosses.Count == 0) return;
        if (remote != null) current = remote.Current;
        else
        {
            sampler.Read(local, requested);
            current = local;
        }
    }

    private bool Live(ulong boss) => !guest || liveBosses.Contains(boss);

    // Validate a chase against the local scene even between host snapshots.
    internal BossPlan Active(ulong actor, ulong me, out bool self, out CharacterLoader target)
    {
        target = null;
        self = false;
        if (actor == 0 || me == 0 || !Live(actor) || current?.Find(actor) is not { } plan) return null;
        if (plan.Kind != Intent.Chase) return plan;
        if (plan.Target == me)
        {
            if (!canBeTargeted) return null;
            self = true;
            return plan;
        }
        try
        {
            var entity = BoltNetwork.FindEntity(new NetworkId(plan.Target));
            if (!entity || !entity.IsAttached) return null;
            var other = entity.GetComponent<CharacterLoader>();
            if (!other || !other.behaviour) return null;
            if (!ProgressSource.Ready(other.behaviour) || other.behaviour.purgatoryState?.Active == true)
            {
                // A revived target needs a new chase observation. Invalidate
                // only the target, leaving the boss's independent gaze intact.
                if (guest) interrupted[plan.Target] = Time.unscaledTime;
                return null;
            }
            if (guest && interrupted.TryGetValue(plan.Target, out float ended) &&
                channel.Remote(Time.unscaledTime) is { } remote && remote.SampledAt <= ended) return null;
            target = other;
            return plan;
        }
        catch (Exception error)
        {
            Report(error);
            return null;
        }
    }

    internal ulong Pursuer(ulong me)
    {
        if (canBeTargeted && current != null && me != 0 && settings.CenterAllowed)
            for (int i = 0; i < current.Count; i++)
                if (Live(current[i].Boss) && current[i].Kind == Intent.Chase && current[i].Target == me) return current[i].Boss;
        return 0;
    }

    internal bool Watching(ulong boss, ulong me) => canBeTargeted && Live(boss) && current?.Seen.Contains((boss, me)) == true;

    // Work only on this view's eligible markers. This prevents a hidden boss
    // or a suppressed teammate marker from being disclosed by a reticle.
    internal void Mark(List<Marker> markers, NolanBehaviour owner, bool compass)
    {
        if (current == null || markers.Count == 0) return;
        ulong me = NavigationSampler.Id(owner.entity);
        if (me == 0) return;
        for (int i = 0; i < markers.Count; i++)
        {
            var boss = markers[i];
            if (boss.Kind != Key.Bosses) break;
            boss = markers[i] = boss with { Watching = Watching(boss.ActorId, me) };
            var plan = Active(boss.ActorId, me, out bool self, out var player);
            if (plan == null) continue;
            markers[i] = boss with { ChasingMe = self, Route = compass ? null : plan };
            if (!player) continue;
            try
            {
                if (compass)
                    markers[i] = boss with { ChasedName = Name(player.state?.PlayerName) };
                for (int j = i + 1; j < markers.Count; j++)
                {
                    var teammate = markers[j];
                    if (teammate.Kind == Key.Teammates && teammate.ActorId == plan.Target && !teammate.Down)
                    {
                        markers[j] = teammate with { Targeted = true };
                        break;
                    }
                }
            }
            catch (Exception error) { Report(error); }
        }
    }

    private string Name(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value == lastName) return caption;
        lastName = value;
        return caption = ShortName(value);
    }

    internal static string ShortName(string value)
    {
        string clean = new string(value.Where(c => !char.IsControl(c) && c is not ('\u2028' or '\u2029')).ToArray()).Trim();
        if (clean.Length == 0) return null;
        var elements = StringInfo.GetTextElementEnumerator(clean);
        int width = 0;
        while (elements.MoveNext())
        {
            width += clean[elements.ElementIndex] < 128 ? 1 : 2;
            if (width > 12) return clean[..elements.ElementIndex] + "…";
        }
        return clean;
    }

    private void Report(Exception error)
    {
        if (warned) return;
        warned = true;
        Plugin.LogError(error);
    }

    public void Dispose()
    {
        NavigationSampler.Clear();
        NavigationVision.Clear();
        Diagnostics.Dispose();
        channel.Dispose();
        current = null;
        local.Clear();
    }
}

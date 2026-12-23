// SPDX-License-Identifier: AGPL-3.0-only
using Photon.Bolt;

namespace Devour.Enhancements;

internal sealed class ClientFeatures : IDisposable
{
    private enum State { Off, Active, Restart }

    // Keep exceptions local to one feature, including failures in its activation check.
    private sealed class Feature<T>(Func<Player, Settings, T, State> state,
        Func<Player, Settings, T> create, Action<T> update) where T : class, IDisposable
    {
        private T current;
        private bool failed;

        internal void Tick(Player player, Settings settings)
        {
            if (failed) return;
            try
            {
                var next = state(player, settings, current);
                if (next != State.Active) Stop();
                if (failed || next == State.Off) return;
                current ??= create(player, settings);
                update(current);
            }
            catch (Exception e)
            {
                failed = true;
                Stop();
                Plugin.LogError(e);
            }
        }

        internal void Stop()
        {
            var old = current;
            current = null;
            try { old?.Dispose(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.LogError(e);
            }
        }
    }

    private static State When(bool enabled) => enabled ? State.Active : State.Off;

    private readonly Feature<Beam> beam = new(static (_, _, _) => State.Active,
        static (p, s) => new(p, s), static f => f.Restore());
    private readonly Feature<ItemHighlights> items = new(static (p, s, _) => When(s.AnyItems && p.Owner),
        static (p, s) => new(p, s), static f => f.Restore());
    private readonly Feature<ActorHighlights> actors = new(static (p, s, _) => When(s.AnyActors && p.Owner),
        static (p, s) => new(p, s), static f => f.Restore());
    private readonly Feature<NavigationHud> navigation = new(NavigationState,
        static (p, s) => new(p, s), static f => f.Tick());
    private readonly Feature<ProgressHud> progress = new(ProgressState,
        static (p, s) => new(p, s), static f => f.Tick());
    private readonly Feature<TonePass> tone = new(static (_, s, _) => When(s.AnyTone),
        static (p, s) => new(p, s), static f => f.Restore());
    private readonly Feature<Effects> effects = new(static (_, s, _) => When(s.AnyEffects),
        static (p, s) => new(p, s), static f => f.Restore());

    private static State NavigationState(Player player, Settings settings, NavigationHud current)
    {
        bool serving = (current != null || player.Owner) && BoltNetwork.IsRunning &&
            BoltNetwork.IsServer && !BoltNetwork.IsSinglePlayer;
        return When(serving || player.Owner && (settings.CenterAllowed || settings.Flag(Key.Compass) ||
            settings.Flag(Key.Radar) || settings.Pings || settings.SceneEnabled));
    }

    private static State ProgressState(Player player, Settings settings, ProgressHud current)
    {
        // Guests report injuries even with their HUD off. Hosts keep serving during camera changes.
        if (BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer &&
            (player.Owner || (current != null && BoltNetwork.IsServer))) return State.Active;
        if (!player.Owner || !settings.AnyProgress) return State.Off;
        return current != null && current.Owner != player.Owner ? State.Restart : State.Active;
    }

    internal void Tick(Player player, Settings settings, bool playerFailed)
    {
        if (!playerFailed)
        {
            beam.Tick(player, settings);
            items.Tick(player, settings);
            actors.Tick(player, settings);
            navigation.Tick(player, settings);
            progress.Tick(player, settings);
        }
        tone.Tick(player, settings);
        effects.Tick(player, settings);
    }

    internal void StopPlayerFeatures()
    {
        progress.Stop();
        navigation.Stop();
        actors.Stop();
        items.Stop();
        beam.Stop();
    }

    public void Dispose()
    {
        tone.Stop();
        StopPlayerFeatures();
        effects.Stop();
    }
}

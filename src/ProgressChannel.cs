// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal sealed class ProgressChannel() : SnapshotChannel<ProgressProtocol>("devour.enhancements.progress",
    178, ProgressProtocol.MaxBytes, static (actor, session, scope) => new(actor, session, scope))
{
    internal static ProgressInterest Interests(Settings settings, bool guests)
    {
        bool Enabled(Key key) => guests ? settings.Allowed(key, 1) > 0 : settings.Flag(key);
        var wanted = ProgressInterest.None;
        if (Enabled(Key.BossProgress)) wanted |= ProgressInterest.Boss;
        if (Enabled(Key.MinionProgress)) wanted |= ProgressInterest.Minion;
        if (Enabled(Key.ObstacleProgress)) wanted |= ProgressInterest.Obstacle;
        if (Enabled(Key.SelfProgress) || Enabled(Key.TeammateProgress)) wanted |= ProgressInterest.Restraint;
        return wanted;
    }

    internal void Send(IReadOnlyList<ProgressEntry> entries, float now)
    {
        if (!Publishing) return;
        var active = ProgressInterest.None;
        for (int i = 0; i < entries.Count; i++) active |= entries[i].Category;
        Send(entries, (byte)active, now, static (protocol, frame, mask, stamp) =>
            protocol.Encode(frame, stamp, (ProgressInterest)mask));
    }
}

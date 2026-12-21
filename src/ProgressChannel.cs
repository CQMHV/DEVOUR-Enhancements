// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal sealed class ProgressChannel() : SnapshotChannel<ProgressProtocol>("devour.enhancements.progress",
    178, ProgressProtocol.MaxBytes, static (actor, session, scope) => new(actor, session, scope))
{
    internal void Poll(float now, bool wantsRemote) => Poll(now, wantsRemote ? (byte)1 : (byte)0);

    internal void Send(IReadOnlyList<ProgressEntry> entries, float now) =>
        Send(entries, entries.Count == 0, now, static (protocol, frame, _) => protocol.Encode(frame));
}

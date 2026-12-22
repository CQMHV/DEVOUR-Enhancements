// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using Devour.ModSettingsMenu;
using Plugin = Devour.Enhancements.Plugin;
using Photon.Bolt;
using UnityEngine;

internal class LockedInteractable : MonoBehaviour
{
    public bool isLocked = true;
    public MonoBehaviour doorBehaviour, lockboxBehaviour;
}
internal class LockedFeedbackInteractable : MonoBehaviour
{
    public LockedInteractable lockedInteractable;
}
internal static class MatchTests
{
    internal static void Run(Settings settings, ToggleSetting doors,
        Action<bool, string> check)
    {
        var prior = (Plugin.Options, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer);
        Plugin.Options = settings;
        check(!settings.UnlockDoors, "doors require keys by default");
        var match = new Survival();
        var me = new NolanBehaviour { m_Survival = match, entity = new BoltEntity { IsAttached = true } };
        var door = new LockedInteractable { doorBehaviour = new MonoBehaviour() };
        var feedback = new LockedFeedbackInteractable { lockedInteractable = door };
        var peer = new GameObject("other player");
        void Query(GameObject actor, bool allowed)
        {
            bool result = false, denied = true;
            SurvivalTools.CheckDoor(door, actor, ref result);
            SurvivalTools.CheckLockedFeedback(feedback, actor, ref denied);
            check(result == allowed && denied != allowed && door.isLocked, "personal query with no shared lock mutation");
        }
        BoltNetwork.IsRunning = true;
        BoltNetwork.IsServer = BoltNetwork.IsSinglePlayer = false;
        SurvivalTools.Tick(me);
        Query(me.gameObject, false);
        doors.Advance();
        Query(me.gameObject, true);
        Query(peer, false);
        door.lockboxBehaviour = new MonoBehaviour();
        Query(me.gameObject, false);
        door.lockboxBehaviour = null;
        door.doorBehaviour = null;
        Query(me.gameObject, false);
        door.doorBehaviour = new MonoBehaviour();
        door.isLocked = false;
        bool nativeOpen = true, nativeFeedback = false;
        SurvivalTools.CheckDoor(door, me.gameObject, ref nativeOpen);
        SurvivalTools.CheckLockedFeedback(feedback, me.gameObject, ref nativeFeedback);
        check(nativeOpen && !nativeFeedback && !door.isLocked, "already unlocked doors keep native interaction");
        door.isLocked = true;
        BoltNetwork.IsServer = true;
        Query(me.gameObject, true);
        BoltNetwork.IsSinglePlayer = true;
        Query(me.gameObject, true);
        match.m_endingPlaying = true;
        Query(me.gameObject, false);
        match.m_endingPlaying = false;
        doors.Reset();
        Query(me.gameObject, false);
        SurvivalTools.Reset();
        (Plugin.Options, BoltNetwork.IsRunning, BoltNetwork.IsServer, BoltNetwork.IsSinglePlayer) = prior;
    }
}

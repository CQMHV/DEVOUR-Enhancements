// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Playables;

namespace Devour;

// Compiled privately into each mod. A null kind denotes a real ending camera
// whose outcome has not been assigned yet.
internal enum ShotKind { Gameplay, Intro, Attack, Downed, Victory, Defeat, Otherworld }

internal readonly record struct ViewContext(ShotKind? Kind, bool Staged = false)
{
    public bool Cinematic => Kind is null or ShotKind.Intro or ShotKind.Victory or ShotKind.Defeat;
    public bool Orbit => Kind is ShotKind.Attack or ShotKind.Downed;
    public static bool Intro(Survival game) => game && game.m_IntroDirector &&
        game.m_IntroDirector.state == PlayState.Playing;

    private static bool InstanceOf(GameObject current, GameObject prefab) =>
        current && prefab && (current == prefab || current.name == prefab.name + "(Clone)");

    private static ViewContext Ending(Survival game)
    {
        var actor = game.m_activeEnding;
        if (InstanceOf(actor, game.m_winEnding) || InstanceOf(actor, game.m_winEndingDialogue))
            return new(ShotKind.Victory);
        if (InstanceOf(actor, game.m_failEnding1) || InstanceOf(actor, game.m_failEnding2) ||
            InstanceOf(actor, game.m_failEnding3) || game.m_startingToPlayFailEnding)
            return new(ShotKind.Defeat);
        return new(null);
    }

    // Nathan owns a separate drop camera and grading layer. Its pivot can
    // move independently of the victim and the tagged gameplay camera.
    public static GameObject DropCamera(Survival game)
    {
        var boss = game ? game.m_Azazel : null;
        if (!boss) return null;
        var nathan = boss.GetComponent<AzazelNathanBehaviour>();
        if (nathan && nathan.dropPlayerCamera && nathan.dropPlayerCamera.activeInHierarchy)
            return nathan.dropPlayerCamera;
        var carrier = boss.GetComponent<SurvivalAzazelBehaviour>();
        var body = carrier ? carrier.knockoutRagdoll : null;
        return body ? body.ragdollCamera : null;
    }

    public static bool AttackCamera(GameObject root, Survival game) =>
        root.GetComponentInParent<JumpScare>() || root.GetComponentInParent<KnockoutRagdoll>() ||
        root.GetComponentInParent<SurvivalAzazelBehaviour>() || root == DropCamera(game);

    public static ViewContext Resolve(Camera camera, Survival game, NolanBehaviour owner)
    {
        // Resolve the actual render hierarchy before consulting player state.
        // Both the gameplay camera and a staged camera can render in one frame.
        if (camera)
        {
            if (game && (camera == game.m_endingCamera ||
                game.m_activeEnding && camera.transform.IsChildOf(game.m_activeEnding.transform)))
                return Ending(game);
            var root = camera.gameObject;
            if (root.GetComponentInParent<IntroDirectorController>()) return new(ShotKind.Intro);
            if (AttackCamera(root, game))
                return new(ShotKind.Attack, true);
        }

        // An ending request on its own does not own the camera.
        if (game && game.m_endingPlaying && game.m_activeEnding && game.m_activeEnding.activeInHierarchy)
            return Ending(game);
        if (Intro(game)) return new(ShotKind.Intro);
        if (game && game.IsJumpScarePlaying() ||
            owner && (owner.jumpScareActive || owner.IsBeingCarried() || owner.IsBeingHeld()))
            return new(ShotKind.Attack);
        if (owner && owner.purgatoryState?.Active == true ||
            game && game.ManorDeadRealmTrigger && game.ManorDeadRealmTrigger.IsInDeadRealm)
            return new(ShotKind.Otherworld);
        if (!owner) return new(ShotKind.Gameplay);

        // Do not use velocity, key presses or menu focus. A stationary crawler
        // still owns movement. The knockout input lock belongs to the animation.
        if (owner.inputDisabledFromKnockout) return new(ShotKind.Attack);
        if (owner.crawlAbility?.IsActive == true) return new(ShotKind.Downed);
        return new(ShotKind.Gameplay);
    }
}

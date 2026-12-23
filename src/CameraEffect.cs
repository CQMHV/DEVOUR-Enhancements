// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Callback = UnityEngine.Camera.CameraCallback;
using Delegate = Il2CppSystem.Delegate;

namespace Devour.Enhancements;

// Each effect owns its render interval, including cleanup if a camera goes
// away without sending onPostRender. Failures are isolated to that effect.
internal abstract class CameraEffect : IDisposable
{
    protected readonly Player Player;
    protected bool CanHighlight => Player.CanDisplayIndicators;
    private readonly Callback start, finish;
    private Camera active;
    private bool failed;

    protected CameraEffect(Player player)
    {
        Player = player;
        start = (Action<Camera>)Before;
        finish = (Action<Camera>)After;
        Camera.onPreCull = Delegate.Combine(Camera.onPreCull, start).Cast<Callback>();
        try { Camera.onPostRender = Delegate.Combine(Camera.onPostRender, finish).Cast<Callback>(); }
        catch
        {
            Camera.onPreCull = Delegate.Remove(Camera.onPreCull, start)?.Cast<Callback>();
            throw;
        }
    }

    protected virtual bool Accepts(Camera camera) => camera == Player.Camera && Player.Owner;

    private void Before(Camera camera)
    {
        if (failed || active is not null || !camera) return;
        try
        {
            if (!Accepts(camera)) return;
            active = camera;
            Apply(camera);
        }
        catch (Exception e)
        {
            failed = true;
            Restore();
            Plugin.LogError(e);
        }
    }

    private void After(Camera camera)
    {
        if (camera == active) Restore();
    }

    public void Restore()
    {
        if (active is null) return;
        active = null;
        try { Revert(); }
        catch (Exception e)
        {
            failed = true;
            Plugin.LogError(e);
        }
    }

    protected abstract void Apply(Camera camera);
    protected abstract void Revert();
    protected virtual void Release() { }

    public void Dispose()
    {
        Camera.onPreCull = Delegate.Remove(Camera.onPreCull, start)?.Cast<Callback>();
        Camera.onPostRender = Delegate.Remove(Camera.onPostRender, finish)?.Cast<Callback>();
        Restore();
        Release();
    }
}

internal abstract class SceneCameraEffect(Player player) : CameraEffect(player)
{
    private Survival match;
    private NolanBehaviour subject;
    // The gameplay controller detaches for staged shots. Retain only a rendering
    // subject, never input or locomotion authority, for the same match.
    protected NolanBehaviour Subject => Player?.Owner ? Player.Owner :
        subject && subject.m_Survival && subject.m_Survival == match ? subject : null;
    private int scene = int.MinValue;
    private float nextSearch;

    // The local character may not exist yet during the intro, and can be
    // detached before the ending camera starts rendering.
    protected Survival CurrentMatch()
    {
        int current = SceneManager.GetActiveScene().handle;
        if (current != scene)
        {
            scene = current;
            match = null;
            subject = null;
            nextSearch = 0;
        }
        if (Player?.Owner && Player.Owner.m_Survival)
        {
            subject = Player.Owner;
            match = subject.m_Survival;
        }
        if (match && match.isActiveAndEnabled) return match;
        if (Time.unscaledTime < nextSearch) return null;
        nextSearch = Time.unscaledTime + .25f;
        match = Object.FindObjectOfType<Survival>();
        return match && match.isActiveAndEnabled ? match : null;
    }

    protected override bool Accepts(Camera camera)
    {
        // Only direct scene renders. Preview and mirror cameras can also be
        // CameraType.Game, but render into their own textures.
        const int ui = 1 << 5;
        if (camera.cameraType != CameraType.Game || camera.targetTexture || camera.orthographic ||
            (camera.cullingMask & ~ui) == 0 || !camera.isActiveAndEnabled) return false;

        if (Player?.Owner && camera == Player.Camera) return true;
        var game = CurrentMatch();
        if (!game) return false;
        if (camera == game.m_mainCamera || camera == game.m_endingCamera) return true;

        var root = camera.gameObject;
        if (root.GetComponentInParent<OutfitPreviewLoader>() || root.GetComponentInParent<Horror.Menu>() ||
            root.GetComponentInParent<ManorMirrorController>() || root.GetComponentInParent<GameUI>()) return false;
        if (ViewContext.AttackCamera(root, game) || root.GetComponentInParent<IntroDirectorController>() ||
            game.m_activeEnding && camera.transform.IsChildOf(game.m_activeEnding.transform)) return true;

        // A timeline may drive a separate, untagged base camera outside its
        // hierarchy. Restrict these cuts to the match scene, never an overlay.
        if (camera.clearFlags == CameraClearFlags.Depth || camera.clearFlags == CameraClearFlags.Nothing)
            return false;
        return camera == Camera.main || root.scene.handle == game.gameObject.scene.handle &&
            (game.m_endingPlaying || game.IsJumpScarePlaying() || ViewContext.Intro(game));
    }
}

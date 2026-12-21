// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Callback = UnityEngine.Camera.CameraCallback;
using Delegate = Il2CppSystem.Delegate;

namespace Devour.Enhancements;

// Each effect owns its render interval, including cleanup if a camera goes
// away without sending onPostRender. Failures are isolated to that effect.
internal abstract class CameraEffect : IDisposable
{
    protected readonly Player Player;
    protected bool CanHighlight => !Player.Owner.IsCrawling() && !Player.Owner.IsBeingKnockedOut() &&
        Player.Owner.purgatoryState?.Active != true;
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

    private void Before(Camera camera)
    {
        if (failed || active is not null || camera != Player.Camera || !Player.Owner) return;
        active = camera;
        try { Apply(camera); }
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

// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Rendering;

namespace Devour.Enhancements;

// Protect shadows and highlights before grading. Finish the scene after image effects, before overlays.
internal sealed class TonePass(Player player, Settings settings) : SceneCameraEffect(player)
{
    private const CameraEvent Early = CameraEvent.AfterForwardAlpha;
    private const CameraEvent Late = CameraEvent.AfterImageEffects;
    private AssetBundle bundle;
    private Material material;
    private CommandBuffer hdr, graded;
    private bool earlyAttached, lateAttached;
    private Camera attached;

    private void Initialize()
    {
        using var stream = typeof(TonePass).Assembly.GetManifestResourceStream("devour.tone")
            ?? throw new InvalidOperationException("Missing embedded tone shader");
        using var reader = new BinaryReader(stream);
        bundle = AssetBundle.LoadFromMemory(reader.ReadBytes((int)stream.Length));
        if (!bundle) throw new InvalidOperationException("Cannot load tone bundle");
        var shader = bundle.LoadAsset<Shader>("Assets/Tone.shader");
        if (!shader || !shader.isSupported) throw new InvalidOperationException("Unsupported tone shader");
        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
    }

    private CommandBuffer CreatePass(int pass)
    {
        var buffer = new CommandBuffer { name = pass == 0 ? "DEVOUR HDR tone" : "DEVOUR graded scene" };
        int id = Shader.PropertyToID("_DevourEnhancementsToneSource");
        var source = new RenderTargetIdentifier(id);
        var target = new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
        buffer.GetTemporaryRT(id, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        buffer.Blit(target, source);
        buffer.Blit(source, target, material, pass);
        buffer.ReleaseTemporaryRT(id);
        return buffer;
    }

    protected override void Apply(Camera camera)
    {
        float shadows = settings[Key.ShadowLift], highlights = settings[Key.HighlightCompression];
        if (!settings.AnyTone) return;
        if (!material) Initialize();
        material.SetFloat("_Shadows", shadows / 100);
        material.SetFloat("_Highlights", highlights / 100);
        material.SetFloat("_Local", settings[Key.LocalAdaptation] / 100);
        material.SetFloat("_Detail", settings[Key.DetailProtection] / 100);
        attached = camera;
        if (shadows > 0 || highlights > 0)
        {
            camera.AddCommandBuffer(Early, hdr ??= CreatePass(0));
            earlyAttached = true;
        }
        // Every non-neutral combination now needs the post-grading pass.
        camera.AddCommandBuffer(Late, graded ??= CreatePass(1));
        lateAttached = true;
    }

    protected override void Revert()
    {
        var camera = attached;
        attached = null;
        bool early = earlyAttached, late = lateAttached;
        earlyAttached = lateAttached = false;
        if (!camera) return;
        try
        {
            if (early) camera.RemoveCommandBuffer(Early, hdr);
        }
        finally
        {
            if (late) camera.RemoveCommandBuffer(Late, graded);
        }
    }

    protected override void Release()
    {
        hdr?.Release();
        graded?.Release();
        if (material) UnityEngine.Object.Destroy(material);
        if (bundle) bundle.Unload(true);
    }
}

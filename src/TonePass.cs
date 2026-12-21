// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

// Run after scene transparency, before the game's image effects and final color grading.
internal sealed class TonePass(Player player, Settings settings) : CameraEffect(player)
{
    private const CameraEvent Stage = CameraEvent.AfterForwardAlpha;
    private AssetBundle bundle;
    private Material material;
    private CommandBuffer buffer;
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
        buffer = new CommandBuffer { name = "DEVOUR shadow lift and highlight compression" };
        int id = Shader.PropertyToID("_DevourEnhancementsToneSource");
        var source = new RenderTargetIdentifier(id);
        var target = new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
        buffer.GetTemporaryRT(id, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        buffer.Blit(target, source);
        buffer.Blit(source, target, material, 0);
        buffer.ReleaseTemporaryRT(id);
    }

    protected override void Apply(Camera camera)
    {
        float shadows = settings[Key.ShadowLift], highlights = settings[Key.HighlightCompression];
        if (shadows == 0 && highlights == 0) return;
        if (buffer == null) Initialize();
        material.SetFloat("_Shadows", shadows / 100);
        material.SetFloat("_Highlights", highlights / 100);
        camera.AddCommandBuffer(Stage, buffer);
        attached = camera;
    }

    protected override void Revert()
    {
        if (attached) attached.RemoveCommandBuffer(Stage, buffer);
        attached = null;
    }

    protected override void Release()
    {
        buffer?.Release();
        if (material) Object.Destroy(material);
        if (bundle) bundle.Unload(true);
    }
}

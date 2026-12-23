// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

internal sealed class Effects : SceneCameraEffect
{
    internal Effects(Player player, Settings settings) : base(player) => this.settings = settings;
    private readonly Settings settings;
    private readonly List<ColorGradingController> controllers = new();
    private static bool Fading(ColorGradingController c, PostProcessEffectSettings effect) =>
        c && c.isActiveAndEnabled && c.fadeExposureCo != null && (!effect || c.colorGrading == effect);

    private bool HasFade(NolanBehaviour owner, PostProcessEffectSettings effect = null)
    {
        if (owner && Fading(owner.colorGradingController, effect)) return true;
        foreach (var c in controllers)
            if (Fading(c, effect)) return true;
        return false;
    }

    private bool Suppress(ShotKind? shot) => shot.HasValue ? settings.Suppress(shot.Value) :
        settings.Suppress(ShotKind.Victory) && settings.Suppress(ShotKind.Defeat);

    private readonly List<(PostProcessEffectSettings Effect, Key? Key)> effects = new();
    private readonly List<PostProcessEffectSettings> muted = new();
    private ShotKind? scanned;
    private RadialBlur blurred;
    private float strength;
    private bool hadStatus;
    private float nextScan;
    private readonly Dictionary<int, (ShotKind? Shot, bool Suppress, bool Subject, int Muted, bool Fade, bool Layer)> traces = new();
    private PostProcessLayer masked;
    private LayerMask originalMask;

    private void Scan()
    {
        controllers.Clear();
        foreach (var c in Object.FindObjectsOfType<ColorGradingController>(true))
            if (c) controllers.Add(c);
        effects.Clear();
        var seen = new HashSet<int>();
        foreach (var volume in Object.FindObjectsOfType<PostProcessVolume>())
        {
            if (!volume || !volume.profileRef) continue;
            foreach (var effect in volume.profileRef.settings)
            {
                if (!effect || !seen.Add(effect.GetInstanceID())) continue;
                Key? key = effect.TryCast<Grain>() ? Key.Grain :
                    effect.TryCast<ChromaticAberration>() ? Key.Aberration :
                    effect.TryCast<DepthOfField>() ? Key.Depth :
                    effect.TryCast<LensDistortion>() ? Key.Distortion :
                    effect.TryCast<Vignette>() ? Key.Vignette :
                    effect.TryCast<Bloom>() ? Key.Bloom : null;
                effects.Add((effect, key));
            }
        }
        nextScan = Time.unscaledTime + .5f;
    }

    protected override void Apply(Camera camera)
    {
        var game = CurrentMatch();
        var owner = Subject;
        var shot = ViewContext.Resolve(camera, game, owner).Kind;
        bool suppress = Suppress(shot);
        bool status = (shot == ShotKind.Downed && !suppress) ||
            (shot == ShotKind.Gameplay && owner && owner.poisonAttribute?.Value > 0);
        if (scanned != shot || status != hadStatus || Time.unscaledTime >= nextScan)
        {
            Scan();
            scanned = shot;
            hadStatus = status;
        }
        // Direct the camera away from all scene volumes during full suppression,
        // including profiles instantiated after the scan. Keep native fade cues.
        bool fading = HasFade(owner);
        var layer = suppress && !status && !fading ? camera.gameObject.GetComponent<PostProcessLayer>() : null;
        if (layer && layer.isActiveAndEnabled)
        {
            originalMask = layer.volumeLayer;
            masked = layer;
            layer.volumeLayer = default;
        }
        else foreach (var (effect, key) in effects)
        {
            if (!suppress && !(key.HasValue && settings.Flag(key.Value))) continue;
            if (!effect || !effect.active) continue;
            // Native knock-out, damage and fade controllers animate these same settings.
            if (status && (key is Key.Aberration or Key.Vignette || effect.TryCast<ColorGrading>())) continue;
            if (fading && HasFade(owner, effect)) continue;
            muted.Add(effect);
            effect.active = false;
        }
        int id = camera.GetInstanceID();
        var trace = (shot, suppress, (bool)owner, muted.Count, fading, (bool)masked);
        if (!traces.TryGetValue(id, out var previous) || trace != previous)
        {
            if (traces.Count >= 64) traces.Clear();
            traces[id] = trace;
            Plugin.LogInfo($"[SceneFX] camera={camera.gameObject.name}#{id} shot={shot} disabled={suppress} subject={(bool)owner} muted={muted.Count} fade={fading} masked={(bool)masked}");
        }
        if (!settings.Flag(Key.RadialBlur)) return;
        var blur = camera.gameObject.GetComponent<RadialBlur>();
        if (!blur || blur.blurStrength == 0) return;
        blurred = blur;
        strength = blur.blurStrength;
        blur.blurStrength = 0;
    }

    protected override void Revert()
    {
        if (masked) masked.volumeLayer = originalMask;
        masked = null;
        foreach (var effect in muted)
            if (effect) effect.active = true;
        muted.Clear();
        if (blurred && blurred.blurStrength == 0) blurred.blurStrength = strength;
        blurred = null;
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

internal sealed class Effects(Settings settings)
{
    private readonly List<(PostProcessEffectSettings Effect, Key Key)> effects = new();
    private readonly List<PostProcessEffectSettings> muted = new();
    private RadialBlur[] radial = [];
    private readonly List<(RadialBlur Blur, float Strength)> blurred = new();
    private float nextScan;

    private void Scan()
    {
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
                    effect.TryCast<Bloom>() ? Key.Bloom :
                    effect.TryCast<MotionBlur>() ? Key.MotionBlur : null;
                if (key.HasValue) effects.Add((effect, key.Value));
            }
        }
        radial = Object.FindObjectsOfType<RadialBlur>().ToArray();
        nextScan = Time.unscaledTime + .5f;
    }

    public void Apply()
    {
        if (!settings.AnyEffects)
        {
            effects.Clear();
            radial = [];
            nextScan = 0;
            return;
        }
        if (Time.unscaledTime >= nextScan) Scan();
        foreach (var (effect, key) in effects)
        {
            if (!settings.Flag(key) || !effect || !effect.active) continue;
            muted.Add(effect);
            effect.active = false;
        }
        if (!settings.Flag(Key.RadialBlur)) return;
        foreach (var blur in radial)
        {
            if (!blur || blur.blurStrength == 0) continue;
            blurred.Add((blur, blur.blurStrength));
            blur.blurStrength = 0;
        }
    }

    // Give DEVOUR its original effect state back before its next gameplay update.
    public void Restore()
    {
        foreach (var effect in muted)
            if (effect) effect.active = true;
        muted.Clear();
        foreach (var (blur, strength) in blurred)
            if (blur && blur.blurStrength == 0) blur.blurStrength = strength;
        blurred.Clear();
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using System;
using UnityEditor;
using UnityEngine;

public static class BuildTone
{
    public static void Run()
    {
        const string path = "Assets/Tone.shader";
        var build = new AssetBundleBuild { assetBundleName = "devour.tone", assetNames = new[] { path } };
        if (!BuildPipeline.BuildAssetBundles("Bundles", new[] { build }, BuildAssetBundleOptions.StrictMode,
            BuildTarget.StandaloneWindows64)) throw new Exception("Tone bundle build failed");
        var bundle = AssetBundle.LoadFromFile("Bundles/devour.tone");
        var shader = bundle.LoadAsset<Shader>(path);
        if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader)) throw new Exception("Unsupported shader");
        var material = new Material(shader);
        const int n = 1024;
        var source = new Texture2D(n, 1, TextureFormat.RGBAFloat, false, true);
        var target = RenderTexture.GetTemporary(n, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        var result = new Texture2D(n, 1, TextureFormat.RGBAFloat, false, true);
        for (int i = 0; i < n; i++)
        {
            float x = i / 128f;
            source.SetPixel(i, 0, new Color(x, x / 2, x / 4, .75f));
        }
        source.Apply();
        foreach (float s in new[] { 0f, .5f, 1f })
        foreach (float h in new[] { 0f, .5f, 1f })
        {
            material.SetFloat("_Shadows", s);
            material.SetFloat("_Highlights", h);
            Graphics.Blit(source, target, material, 0);
            RenderTexture.active = target;
            result.ReadPixels(new Rect(0, 0, n, 1), 0, 0);
            float last = -1;
            for (int i = 0; i < n; i++)
            {
                float x = i / 128f;
                var c = result.GetPixel(i, 0);
                if (!(c.r > last) || Mathf.Abs(c.r - 2*c.g) > .0001f || Mathf.Abs(c.r - 4*c.b) > .0001f ||
                    Mathf.Abs(c.a - .75f) > .0001f ||
                    (s == 0 || x >= .2f || i == 0) && (h == 0 || x <= .35f) && Mathf.Abs(c.r-x) > .0001f ||
                    s > 0 && x > 0 && x < .19f && c.r <= x ||
                    h > 0 && x > .36f && c.r >= x || h == 1 && c.r >= .85f)
                    throw new Exception($"Tone mismatch {s}/{h} at {x}: {c}");
                last = c.r;
            }
        }
        RenderTexture.active = null;
        RenderTexture.ReleaseTemporary(target);
        Debug.Log("Tone GPU checks passed: 9 x 1024");
    }
}

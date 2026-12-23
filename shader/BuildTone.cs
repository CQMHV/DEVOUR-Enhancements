// SPDX-License-Identifier: AGPL-3.0-only
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildTone
{
    private static void CheckCamera(Material material)
    {
        var go = new GameObject("Tone test");
        var camera = go.AddComponent<Camera>();
        camera.enabled = false;
        camera.cullingMask = 0;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        var screen = RenderTexture.GetTemporary(32, 16, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        camera.targetTexture = screen;
        material.SetFloat("_Shadows", 1);
        material.SetFloat("_Highlights", 1);
        material.SetFloat("_Local", 0);
        material.SetFloat("_Detail", 0);
        var scene = new CommandBuffer();
        var original = new CommandBuffer();
        var finish = new CommandBuffer();
        var overlay = new CommandBuffer();
        var target = BuiltinRenderTextureType.CameraTarget;
        void Stage(CommandBuffer commands, int pass)
        {
            int temp = Shader.PropertyToID("_ToneTest");
            commands.GetTemporaryRT(temp, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            commands.Blit(target, temp);
            commands.Blit(temp, target, material, pass);
            commands.ReleaseTemporaryRT(temp);
        }
        var patch = new Texture2D(2, 1, TextureFormat.RGBAFloat, false, true);
        patch.SetPixel(0, 0, new Color(.04f, .04f, .04f, .75f));
        patch.SetPixel(1, 0, new Color(1, 1, 1, .75f));
        patch.Apply();
        scene.ClearRenderTarget(false, true, new Color(2, 2, 2, 1));
        Stage(scene, 0);
        // Simulate original grading in a strip and a same-colour HUD pixel after it.
        for (int y = 0; y < 16; y++)
        {
            original.CopyTexture(patch, 0, 0, 0, 0, 2, 1, target, 0, 0, 4, y);
            overlay.CopyTexture(patch, 0, 0, 0, 0, 2, 1, target, 0, 0, 8, y);
        }
        Stage(finish, 1);
        camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, scene);
        camera.AddCommandBuffer(CameraEvent.BeforeImageEffects, original);
        camera.AddCommandBuffer(CameraEvent.AfterImageEffects, finish);
        camera.AddCommandBuffer(CameraEvent.AfterEverything, overlay);
        camera.Render();
        RenderTexture.active = screen;
        var pixels = new Texture2D(32, 16, TextureFormat.RGBAFloat, false, true);
        pixels.ReadPixels(new Rect(0, 0, 32, 16), 0, 0);
        var dark = pixels.GetPixel(4, 8);
        var hud = pixels.GetPixel(8, 8);
        var bright = pixels.GetPixel(16, 8);
        var white = pixels.GetPixel(5, 8);
        var whiteHud = pixels.GetPixel(9, 8);
        Debug.Log($"Tone camera samples: {dark} {hud} {bright} white scene {white} HUD {whiteHud}");
        if (!(Mathf.Abs(dark.r - .07353f) < .0002f && Mathf.Abs(hud.r-.04f) < .0001f &&
              Mathf.Abs(hud.a-.75f) < .0001f && Mathf.Abs(bright.r-.6685f) < .002f &&
              Mathf.Abs(white.r-.8f) < .001f && whiteHud == new Color(1, 1, 1, .75f)))
            throw new Exception("Camera timing or HUD mismatch");
        camera.RemoveAllCommandBuffers();
        foreach (var buffer in new[] { scene, original, finish, overlay }) buffer.Release();
        camera.targetTexture = null;
        RenderTexture.active = null;
        RenderTexture.ReleaseTemporary(screen);
        UnityEngine.Object.DestroyImmediate(go);
    }

    private static void CheckAdaptation(Material material)
    {
        const int n = 128;
        var input = new Texture2D(n, n, TextureFormat.RGBAFloat, false, true);
        var output = new Texture2D(n, n, TextureFormat.RGBAFloat, false, true);
        var hdr = RenderTexture.GetTemporary(n, n, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        var screen = RenderTexture.GetTemporary(hdr.descriptor);
        float At(int x, int y) => output.GetPixel(x, y).r;
        void Draw(float local, float detail)
        {
            material.SetFloat("_Shadows", 1);
            material.SetFloat("_Highlights", 1);
            material.SetFloat("_Local", local);
            material.SetFloat("_Detail", detail);
            Graphics.Blit(input, hdr, material, 0);
            Graphics.Blit(hdr, screen, material, 1);
            RenderTexture.active = screen;
            output.ReadPixels(new Rect(0, 0, n, n), 0, 0);
        }
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float v = x < 64 ? .04f : 2f;
            int pattern = (x+y) % 2;
            if (y < 40) v = x < 64 ? .004f + .0003f * pattern : 2f + .1f * pattern;
            if (y > 86) v = .04f;
            input.SetPixel(x,y,new Color(v,v,v,.75f));
        }
        input.Apply();
        Draw(0,0);
        float shadow = At(32,64);
        Draw(1,0);
        float grain = At(21,20)-At(20,20);
        float texture = At(101,20)-At(100,20);
        Draw(1,1);
        float fine = At(101,20)-At(100,20);
        float noise = At(21,20)-At(20,20);
        float flat = At(32,64);
        Debug.Log($"Tone balance: shadow {shadow} -> {flat}, grain {grain} -> {noise}, texture {texture} -> {fine}");
        if (!(flat > shadow && flat < shadow*1.1f && noise > 0 && noise < grain &&
              fine > texture && fine < 2.5f*texture && At(94,64) < .8f))
            throw new Exception("Shadow balance, noise or texture mismatch");
        foreach (float k in new[] { 1f, 2f })
        {
            Draw(k,k);
            for (int x = 48; x < 80; x++)
                if (Mathf.Abs(At(x,64) - At(x < 64 ? 32 : 96,64)) > .0006f)
                    throw new Exception("Halo at flashlight boundary");
        }
        // Probe the inner axial ring and outer diagonal ring independently.
        foreach (var offset in new[] { new Vector2Int(3,0), new Vector2Int(9,9) })
        {
            input.SetPixel(32+offset.x,104+offset.y,new Color(.08f,.08f,.08f,.75f));
            input.Apply();
            Draw(1,1);
            if (!(At(32,104) > flat)) throw new Exception("Missing exposure scale " + offset);
            input.SetPixel(32+offset.x,104+offset.y,new Color(.04f,.04f,.04f,.75f));
        }
        input.Apply();
        Draw(1,1);
        if (At(32,104) != flat) throw new Exception("Exposure history leaked between frames");
        RenderTexture.active = null;
        RenderTexture.ReleaseTemporary(hdr);
        RenderTexture.ReleaseTemporary(screen);
        UnityEngine.Object.DestroyImmediate(input);
        UnityEngine.Object.DestroyImmediate(output);
    }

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
        var intermediate = RenderTexture.GetTemporary(target.descriptor);
        var result = new Texture2D(n, 1, TextureFormat.RGBAFloat, false, true);
        for (int i = 0; i < n; i++)
        {
            float x = i / 128f;
            source.SetPixel(i, 0, new Color(x, x / 2, x / 4, .75f));
        }
        source.Apply();
        void Render(float s, float h, float local, float detail)
        {
            material.SetFloat("_Shadows", s);
            material.SetFloat("_Highlights", h);
            material.SetFloat("_Local", local);
            material.SetFloat("_Detail", detail);
            Graphics.Blit(source, intermediate, material, 0);
            Graphics.Blit(intermediate, target, material, 1);
            RenderTexture.active = target;
            result.ReadPixels(new Rect(0, 0, n, 1), 0, 0);
        }
        foreach (float s in new[] { 0f, .5f, 1f, 1.5f, 2f })
        foreach (float h in new[] { 0f, .5f, 1f, 1.5f, 2f })
        {
            Render(s, h, 0, 0);
            float last = -1;
            for (int i = 0; i < n; i++)
            {
                float x = i / 128f;
                float y = x * (.2126f + .7152f / 2 + .0722f / 4);
                var c = result.GetPixel(i, 0);
                if (!(c.r > last) || Mathf.Abs(c.r - 2*c.g) > .0001f || Mathf.Abs(c.r - 4*c.b) > .0001f ||
                    Mathf.Abs(c.a - .75f) > .0001f ||
                    (s == 0 || y >= .24f || i == 0) && (h == 0 || x <= .35f) && Mathf.Abs(c.r-x) > .0001f ||
                    s > 0 && y > 0 && x <= .35f && y < .23f && c.r <= x ||
                    h > 0 && x > .41f && c.r >= x)
                    throw new Exception($"Tone mismatch {s}/{h} at {x}: {c}");
                last = c.r;
            }
        }

        // Simulate a grade that discards the bottom 0.003 of linear light.
        // Without early protection both dark patches would become identical black.
        foreach (float s in new[] { 0f, 1f, 2f })
        {
            float[] samples = { 0, .002f, .0028f, .005f, .04f, .08f, .12f, .24f };
            for (int i = 0; i < n; i++)
            {
                float v = samples[i % samples.Length];
                source.SetPixel(i, 0, new Color(v, v, v, .75f));
            }
            source.Apply();
            Render(s, 0, 0, 0);
            Debug.Log($"Tone shadows {s}: .005 -> {At(3)}, .04 -> {At(4)}, .08 -> {At(5)}");
            if (At(0) != 0 || Mathf.Abs(At(7)-.24f) > .0001f ||
                s == 1 && !(At(3) > .02f && At(3) < .023f && Mathf.Abs(At(4)-.08f) < .002f &&
                    Mathf.Abs(At(5)-.11765f) < .004f && Mathf.Abs(At(6)-.14512f) < .002f))
                throw new Exception("Black point or shadow balance changed");
            RenderTexture.active = intermediate;
            result.ReadPixels(new Rect(0, 0, n, 1), 0, 0);
            for (int i = 0; i < n; i++)
            {
                float v = Mathf.Max(0, At(i) - .003f);
                source.SetPixel(i, 0, new Color(v, v, v, .75f));
            }
            source.Apply();
            Graphics.Blit(source, target, material, 1);
            RenderTexture.active = target;
            result.ReadPixels(new Rect(0, 0, n, 1), 0, 0);
            if (At(0) != 0 || (s == 0 ? At(2) != 0 : !(At(2) > At(1) && At(1) > 0)))
                throw new Exception($"Near-black texture lost at {s}");
        }

        // A flashlight spot across alternating white tiles and grout. Record the
        // HDR shoulder, then apply a simulated 25% exposure lift and LDR clipping.
        foreach (float h in new[] { 0f, 1f, 2f })
        {
            for (int i = 0; i < n; i++)
            {
                float v = (i % 2 == 0 ? 2f : 2.5f) * (1 + (i / 32) * .1f);
                source.SetPixel(i, 0, new Color(v, v, v, .75f));
            }
            source.Apply();
            Render(0, h, 0, 0);
            RenderTexture.active = intermediate;
            result.ReadPixels(new Rect(0, 0, n, 1), 0, 0);
            float peak = At(n-1);
            if (h > 0 && peak >= .77f) throw new Exception("Insufficient pre-grade headroom");
            for (int i = 0; i < n; i++)
            {
                float v = Mathf.Min(1, At(i) * 1.25f);
                source.SetPixel(i, 0, new Color(v, v, v, .75f));
            }
            source.Apply();
            Graphics.Blit(source, target, material, 1);
            RenderTexture.active = target;
            result.ReadPixels(new Rect(0, 0, n, 1), 0, 0);
            Debug.Log($"Tone wall {h}: HDR peak {peak}, graded output {At(0)} to {At(n-1)}");
            for (int i = 0; i < n; i += 2)
                if (h == 0 ? At(i) != 1 || At(i+1) != 1 :
                    !(At(i) < At(i+1) && At(i+1) < (h == 1 ? .8f : .7f)))
                    throw new Exception($"White wall clipping or lost texture at {i}, strength {h}");
        }

        // Local adaptation must not reverse the ordering of flat HDR patches.
        for (int i = 0; i < n; i++)
        {
            float v = (i / 16) / 32f;
            source.SetPixel(i, 0, new Color(v, v, v, .75f));
        }
        source.Apply();
        foreach (float strength in new[] { 0f, 1f, 2f })
        {
            Render(strength, strength, 2, 2);
            for (int i = 24; i < n; i += 16)
                if (!(result.GetPixel(i, 0).r > result.GetPixel(i-16, 0).r))
                    throw new Exception($"Local contrast reversal at {i} / {strength}");
        }

        // A dark corridor next to bright plaster with a subtle repeating texture.
        for (int i = 0; i < n; i++)
        {
            float v = i < 256 ? 0 : i < 512 ? .04f : i < 768 ? 2 : 2 + .1f * (i % 2);
            source.SetPixel(i, 0, new Color(v, v, v, .75f));
        }
        source.Apply();
        float At(int x) => result.GetPixel(x, 0).r;
        Render(1, 1, 0, 0);
        float dark = At(340), wall = At(600), texture = At(801) - At(800);
        Render(2, 2, 0, 0);
        if (!(At(340) > dark && dark > .04f && At(600) < wall && wall < 2))
            throw new Exception("Strength ramp");
        Render(1, 1, 1, 0);
        if (!(At(340) > dark && At(600) < wall && At(0) == 0 && Mathf.Abs(At(511)-At(340)) < .002f))
            throw new Exception("Local exposure or edge bleed");
        Render(1, 1, 0, 1);
        if (!(At(801)-At(800) > texture && Mathf.Abs(At(600)-wall) < .0001f))
            throw new Exception("Flat area or detail loss");
        Render(2, 2, 2, 2);
        if (!(At(0) == 0 && At(340) < At(600) && At(800) < At(801) && At(801) < 1))
            throw new Exception("Extreme balance");
        RenderTexture.active = null;
        RenderTexture.ReleaseTemporary(intermediate);
        RenderTexture.ReleaseTemporary(target);
        CheckAdaptation(material);
        CheckCamera(material);
        Debug.Log("Tone GPU checks passed: 25 x 1024 + scene checks");
    }
}

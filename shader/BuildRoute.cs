// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildRoute
{
    public static void Run()
    {
        const string path = "Assets/Route.shader";
        Directory.CreateDirectory("Bundles");
        var build = new AssetBundleBuild { assetBundleName = "devour.route", assetNames = new[] { path } };
        if (!BuildPipeline.BuildAssetBundles("Bundles", new[] { build }, BuildAssetBundleOptions.StrictMode,
            BuildTarget.StandaloneWindows64)) throw new Exception("Route bundle build failed");
        var bundle = AssetBundle.LoadFromFile("Bundles/devour.route");
        var shader = bundle.LoadAsset<Shader>(path);
        if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
            throw new Exception("Route shader unsupported");
        var material = new Material(shader);
        var mesh = new Mesh();
        mesh.vertices = new[] { new Vector3(-.2f, 0, 0), new Vector3(.2f, 0, 0),
            new Vector3(-.2f, 0, 6), new Vector3(.2f, 0, 6) };
        mesh.uv = new[] { new Vector2(-.2f, 0), new Vector2(.2f, 0), new Vector2(-.2f, 6), new Vector2(.2f, 6) };
        mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        material.SetFloat("_Length", 6);
        var cam = new GameObject("Test camera").AddComponent<Camera>();
        cam.transform.position = new Vector3(0, 5, 3);
        cam.transform.rotation = Quaternion.Euler(90, 0, 0);
        cam.orthographic = true;
        cam.orthographicSize = 3;
        cam.renderingPath = RenderingPath.Forward;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        var target = new RenderTexture(240, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var result = new Texture2D(240, 720, TextureFormat.RGBA32, false, true);
        cam.targetTexture = target;
        var commands = new CommandBuffer();
        commands.DrawMesh(mesh, Matrix4x4.identity, material, 0);
        cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
        void Capture()
        {
            cam.Render();
            RenderTexture.active = target;
            result.ReadPixels(new Rect(0, 0, 240, 720), 0, 0);
            RenderTexture.active = null;
        }
        float Red(float z, float x = 0) => result.GetPixel((int)(120 + x * 120), (int)(z * 120)).r;
        void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("World route GPU check failed: " + message);
        }

        Capture();
        Require(Red(2) > .62f && Red(2) < .78f && Red(2, .08f) < .01f, "width and opacity");
        foreach (int spacing in new[] { 1, 2, 3 })
        {
            material.SetFloat("_Pitch", spacing);
            material.SetFloat("_Travel", 0);
            Capture();
            int count = 0;
            bool lit = false;
            for (int i = 0; i < 720; i++)
            {
                bool next = result.GetPixel(132, i).r > .3f;
                if (next && !lit) count++;
                lit = next;
            }
            Require(count == 6 / spacing, "arrow pitch " + spacing + " m, counted " + count);
            const float arrow = .12f;
            Require(Red(arrow, .1f) > .5f && Red(arrow + .2f, .1f) < .1f &&
                result.GetPixel(120, (int)(.24f * 120)).g > .25f, "forward direction");
            material.SetFloat("_Travel", .2f);
            Capture();
            Require(Red(arrow, .1f) < .1f && Red(arrow + .2f, .1f) > .5f, "advance by measured displacement");
        }
        material.SetFloat("_Length", .31f);
        material.SetFloat("_Travel", 0);
        Capture();
        Require(Red(.115f, .1f) > .45f && Red(.35f) < .01f, "short route direction and end clip");
        int FirstWing(float travel)
        {
            material.SetFloat("_Travel", travel);
            Capture();
            for (int i = 0; i < 96; i++)
                if (result.GetPixel(132, i).r > .4f) return i;
            throw new Exception("Missing arrow on the last 80 cm");
        }
        material.SetFloat("_Length", .8f);
        int advance = FirstWing(.2f) - FirstWing(0);
        Require(Math.Abs(advance - 24) <= 1, "last arrow 20 cm motion expected 24 px, got " + advance);
        material.SetFloat("_Pitch", 0);
        material.SetFloat("_Length", 6);
        material.SetFloat("_Style", 1);
        material.SetColor("_Tint", new Color(1, .19f, .19f, .4f));
        Capture();
        Require(Math.Abs(Red(2) - .4f) < .05f && Red(2.5f) < .01f, "dashed patrol at 40 percent");
        material.SetColor("_Tint", new Color(1, .19f, .19f, 1));
        Capture();
        Require(Red(2) > .95f && Red(2.5f) < .01f, "full patrol opacity");
        material.SetColor("_Tint", new Color(1, .19f, .19f, .7f));
        material.SetFloat("_Style", 0);
        material.SetVector("_Viewer", new Vector4(0, 0, 0, 3));
        Capture();
        Require(Red(2) > .5f && Red(4) < .01f, "distance clipping");
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(0, 1, 2);
        wall.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Unlit/Color")) { color = Color.black };
        Capture();
        Require(Red(2) < .01f && Red(1) > .5f, "visible mode respects depth");
        material.SetFloat("_ZTest", (int)CompareFunction.Always);
        Capture();
        Require(Red(2) > .5f, "through-wall mode");
        cam.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
        commands.Release();
        cam.targetTexture = null;
        target.Release();
        bundle.Unload(true);
        Debug.Log("World route GPU checks passed");
    }
}

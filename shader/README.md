# HDR tone pass

The project embeds `devour.tone` in the plugin. No separate shader installation is needed.
After changing the shader, use an empty Unity 2022.3.22f1 Windows project with the AssetBundle module.
Copy `Tone.shader` to `Assets/`, place `BuildTone.cs` in `Assets/Editor/` and create `Bundles/` at the project root.
Run Unity with a GPU and the following arguments.

```text
-batchmode -quit -projectPath <project> -buildTarget Win64 -executeMethod BuildTone.Run -logFile <log>
```

Check for `Tone GPU checks passed: 25 x 1024 + scene checks` and exit code 0. Copy `Bundles/devour.tone` here before building the DLL.
The test renders a linear HDR ramp through the bundled shader, checking monotonicity, unaffected ranges, hue and alpha. It also tests flat HDR patches, dark-to-bright edges, texture contrast and 200% strength. Near-black pairs pass through a simulated black-level cut between stages. The test verifies retained texture, a fixed black point and moderate shadow gain. A tiled wall receives a simulated 25% exposure increase between passes. A 2D half-float test checks both sampling radii, grain attenuation, fine contrast and hard edges with the four controls at 100%. The camera test checks that late highlight compression leaves the white HUD sample unchanged.

# World routes

The plugin embeds `devour.route`. To rebuild it, use a clean Unity 2022.3.22f1 Windows project with the AssetBundle, Image Conversion and Physics modules. Copy `Route.shader` to `Assets/` and `BuildRoute.cs` to `Assets/Editor/`. Run Unity with a GPU.

```text
-batchmode -quit -projectPath <project> -buildTarget Win64 -force-d3d11 -executeMethod BuildRoute.Run -logFile <log>
```

The test loads the built shader, measures the number, direction and displacement of the arrows, and checks line width, opacity, dashes, range clipping and depth testing. Confirm `World route GPU checks passed` and exit code 0, then copy `Bundles/devour.route` here before building the DLL.

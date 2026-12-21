# HDR tone pass

The project embeds `devour.tone` in the plugin. No separate shader installation is needed.
After changing the shader, use an empty Unity 2022.3.22f1 Windows project with the AssetBundle module.
Copy `Tone.shader` to `Assets/`, place `BuildTone.cs` in `Assets/Editor/` and create `Bundles/` at the project root.
Run Unity with a GPU and the following arguments.

```text
-batchmode -quit -projectPath <project> -buildTarget Win64 -executeMethod BuildTone.Run -logFile <log>
```

Check for `Tone GPU checks passed: 9 x 1024` and exit code 0. Copy `Bundles/devour.tone` here before building the DLL.
The test renders a linear HDR ramp through the bundled shader, checking monotonicity, unaffected ranges, hue and alpha.

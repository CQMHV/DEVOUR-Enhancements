// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.Enhancements;

// Game logic continues to see the original UV beam.
internal sealed class Beam(Player player, Settings settings) : CameraEffect(player)
{
    private Light light;
    private float brightness, range, angle;
    private Color color;

    protected override void Apply(Camera camera)
    {
        if (!settings.AnyLight) return;
        var spot = Player.Owner.flashlightSpot;
        if (!spot || !spot.isActiveAndEnabled) return;
        bool uv = Player.Owner.IsFrying();
        float intensity = settings[uv ? Key.UV : Key.Brightness];
        if (intensity == 1 && (uv || (settings[Key.Range] == 1 && settings[Key.Angle] == 1 &&
            settings[Key.Red] == 1 && settings[Key.Green] == 1 && settings[Key.Blue] == 1))) return;
        brightness = spot.intensity;
        range = spot.range;
        angle = spot.spotAngle;
        color = spot.color;
        light = spot;
        spot.intensity = brightness * intensity;
        if (uv) return;
        spot.range = range * settings[Key.Range];
        spot.spotAngle = Rules.Cone(angle, settings[Key.Angle]);
        spot.color = new Color(color.r * settings[Key.Red], color.g * settings[Key.Green],
            color.b * settings[Key.Blue], color.a);
    }

    protected override void Revert()
    {
        var spot = light;
        light = null;
        if (!spot) return;
        spot.intensity = brightness;
        spot.range = range;
        spot.spotAngle = angle;
        spot.color = color;
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
using Devour.ModSettingsMenu;
using UnityEngine;

namespace Devour.Enhancements;

internal sealed partial class Settings
{
    internal static readonly Key[] Categories =
        [Key.Bosses, Key.Minions, Key.Teammates, Key.Offerings, Key.Keys, Key.Items, Key.Collectables];

    internal static Rgb DefaultColor(Key category) => category switch
    {
        Key.Bosses => new(255, 48, 48),
        Key.Minions => new(255, 140, 32),
        Key.Teammates => new(64, 224, 255),
        Key.Offerings => new(208, 128, 255),
        Key.Keys => new(255, 208, 64),
        Key.Items => new(255, 255, 255),
        Key.Collectables => new(96, 255, 128),
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    internal Color Tint(Key key)
    {
        var rgb = DefaultColor(key);
        return new Color(rgb.Red / 255f, rgb.Green / 255f, rgb.Blue / 255f, 1);
    }
}

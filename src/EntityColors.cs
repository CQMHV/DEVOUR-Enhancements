// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.LocalizationAPI;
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

    private readonly Dictionary<Key, ConfigEntry<string>> colors = new();
    private void BindColors(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        foreach (var key in Categories)
        {
            var value = config.Bind("IndicatorColors", key.ToString(), DefaultColor(key).ToString(), string.Empty);
            colors.Add(key, value);
            entries.Add((value, Text.Bind("config.color", Text["option." + key])));
        }
    }

    private Rgb ReadColor(Key key) => Rgb.TryParse(Local(colors[key]).Value, out var rgb) ? rgb : DefaultColor(key);
    internal Color Tint(Key key)
    {
        var rgb = ReadColor(key);
        return new Color(rgb.Red / 255f, rgb.Green / 255f, rgb.Blue / 255f, 1);
    }

    private void AddColorPages(PageBuilder page)
    {
        page.AddSubpage(Text["page.colors"], child =>
        {
            foreach (var key in Categories)
            {
                bool Locked() => builtIns.IsLocked(colors[key]);
                child.AddColor(Text["option." + key], DefaultColor(key), () => ReadColor(key),
                    value => { if (!Locked()) Local(colors[key]).Value = value.ToString(); },
                    ColorSample.Outline | ColorSample.Marker);
                child.SetLastColorDefault(() => Rgb.TryParse((string)Local(colors[key]).DefaultValue, out var rgb)
                    ? rgb : DefaultColor(key));
                child.ConfigureLast(() => !Locked(), () => !Locked(), Text["preset.locked"]);
                child.AddReadout(Text["option." + key], () => $"{ReadColor(key)}  {Text.Get("preset.locked")}", Locked);
            }
        });
    }
}

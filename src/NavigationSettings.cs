// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.LocalizationAPI;
using Devour.ModSettingsMenu;

namespace Devour.Enhancements;

// Presentation stays local. No values in this class are included in a room snapshot.
internal sealed partial class Settings
{
    internal enum Detail
    {
        Ticks, Directions, Degrees, Rear, Rings, Distances, Arrows, Scale, Fade, Counts, Down,
        Exclamation, Pulse, Blood
    }

    internal sealed class ViewStyle
    {
        private readonly ConfigEntry<bool>[] toggles = new ConfigEntry<bool>[(int)Detail.Blood + 1];
        internal readonly ConfigEntry<float> Threshold;

        internal ViewStyle(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries, string section)
        {
            Threshold = config.Bind(section, "HeightThreshold", 2.4f,
                new ConfigDescription(string.Empty, new AcceptableValueRange<float>(.5f, 5)));
            entries.Add((Threshold, Text["view.height"]));
            foreach (var key in Enum.GetValues<Detail>())
            {
                if (key == Detail.Rings) continue;
                var entry = config.Bind(section, key.ToString(), true, string.Empty);
                toggles[(int)key] = entry;
                entries.Add((entry, Text["view." + key]));
            }
        }

        internal float Height => float.IsFinite(Threshold.Value)
            ? Math.Clamp(MathF.Round(Threshold.Value * 10) / 10, .5f, 5) : 2.4f;
        internal bool this[Detail key] => toggles[(int)key].Value;

        internal void Row(PageBuilder page, Detail key)
        {
            var entry = toggles[(int)key];
            page.AddToggle(Text["view." + key], true, () => entry.Value, v => entry.Value = v);
        }

        internal void Basic(PageBuilder page)
        {
            foreach (var key in Enum.GetValues<Detail>())
            {
                if (key >= Detail.Exclamation) break;
                if (toggles[(int)key] == null) continue;
                Row(page, key);
                if (key == Detail.Arrows)
                    page.AddSlider(Text["view.height"], .5f, 5, .1f, 2.4f, () => Height,
                        v => Threshold.Value = MathF.Round(v * 10) / 10, Text["unit.metres"]);
            }
        }
    }

    internal ViewStyle CompassStyle { get; }
    internal ViewLimits CompassView => Flag(Key.Compass)
        ? new ViewLimits(ReadModes(Key.CompassBosses), this[Key.CompassDistance], CompassStyle.Height, Flag(Key.CompassWarnings))
        : default;

    private IndicatorModes ReadModes(Key first)
    {
        var modes = new IndicatorModes();
        for (int i = 0; i < Categories.Length; i++)
            modes = modes.Set(Categories[i], (IndicatorMode)(int)this[first + i]);
        return modes;
    }

    private void AddCompass(PageBuilder page)
    {
        PersonalRow(page, Option.All[(int)Key.Compass]);
        PersonalRow(page, Option.All[(int)Key.CompassDistance]);
        page.AddSubpage(Text["page.basic"], CompassStyle.Basic);
        page.AddSubpage(Text["page.entities"], child =>
        {
            foreach (var o in Option.All.Where(o => o.CompassMode)) PersonalRow(child, o);
        });
        page.AddSubpage(Text["page.danger"], child =>
        {
            PersonalRow(child, Option.All[(int)Key.CompassWarnings]);
            CompassStyle.Row(child, Detail.Exclamation);
            CompassStyle.Row(child, Detail.Pulse);
            CompassStyle.Row(child, Detail.Blood);
        });
    }

    internal static string Direction(int index) => Text.Get("direction." + index);
    internal static string Metres => Text.Get("unit.metres");
}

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
                if (section == "Radar" ? key is Detail.Ticks or Detail.Degrees or Detail.Rear or >= Detail.Exclamation
                    : key == Detail.Rings) continue;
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
    internal ViewStyle RadarStyle { get; }
    internal ViewLimits RadarView => Flag(Key.Radar)
        ? new ViewLimits(ReadModes(Key.RadarBosses), this[Key.RadarDistance], RadarStyle.Height) : default;

    internal enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }
    private const Corner DefaultCorner = Corner.TopRight;
    private ConfigEntry<Corner> corner;
    private ConfigEntry<bool> north;
    private ConfigEntry<float> diameter, opacity;

    internal Corner Position => corner.Value;
    internal bool NorthUp => north.Value;
    internal float Diameter => float.IsFinite(diameter.Value) ? Math.Clamp(diameter.Value, 140, 340) : 200;
    internal float Opacity => float.IsFinite(opacity.Value) ? Math.Clamp(opacity.Value, 30, 100) / 100 : .85f;

    private void BindRadar(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        corner = config.Bind("Radar", "Position", DefaultCorner, string.Empty);
        north = config.Bind("Radar", "NorthUp", false, string.Empty);
        diameter = config.Bind("Radar", "Size", 200f, new ConfigDescription(string.Empty, new AcceptableValueRange<float>(140, 340)));
        opacity = config.Bind("Radar", "Opacity", 85f, new ConfigDescription(string.Empty, new AcceptableValueRange<float>(30, 100)));
        entries.Add((corner, Text["radar.position"]));
        entries.Add((north, Text["radar.north"]));
        entries.Add((diameter, Text["radar.size"]));
        entries.Add((opacity, Text["view.opacity"]));
    }

    private void AddRadar(PageBuilder page)
    {
        PersonalRow(page, Option.All[(int)Key.Radar]);
        PersonalRow(page, Option.All[(int)Key.RadarDistance]);
        page.AddSubpage(Text["page.basic"], child =>
        {
            child.AddChoice(Text["radar.orientation"], new[] { Text["radar.rotate"], Text["radar.north"] }, 0,
                () => NorthUp ? 1 : 0, value => north.Value = value == 1);
            child.AddChoice(Text["radar.position"], Enum.GetValues<Corner>().Select(c => Text["radar." + c]).ToArray(),
                (int)DefaultCorner, () => (int)Position, i => corner.Value = (Corner)i);
            child.AddSlider(Text["radar.size"], 140, 340, 10, 200, () => Diameter, v => diameter.Value = v);
            child.AddFormattedSlider(Text["view.opacity"], 30, 100, 5, 85, () => Opacity * 100,
                v => opacity.Value = v, v => $"{v:0}%");
            RadarStyle.Basic(child);
        });
        page.AddSubpage(Text["page.entities"], child =>
        {
            foreach (var o in Option.All.Where(o => o.RadarMode)) PersonalRow(child, o);
        });
        AddPursuit(page, 7);
    }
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
        AddPursuit(page, 6);
    }

    private void AddPursuit(PageBuilder page, int section) =>
        page.AddSubpage(Text["page.pursuit"], child =>
        {
            foreach (var option in Option.All.Where(o => o.Pursuit && o.Page == section)) PersonalRow(child, option);
        });

    private readonly ConfigEntry<RouteMode> routeMode;
    private ConfigEntry<float> routeWidth, routeOpacity;
    internal RouteMode Routes => (RouteMode)(int)this[Key.SceneMode];
    internal bool SceneEnabled => Routes != RouteMode.Off && (Flag(Key.ScenePursuitRoute) ||
        Flag(Key.SceneWanderRoute) || Flag(Key.SceneSearchPoint));
    internal float RouteWidth => float.IsFinite(routeWidth.Value) ? Math.Clamp(routeWidth.Value, .03f, .2f) : .08f;
    internal float RouteOpacity => float.IsFinite(routeOpacity.Value) ? Math.Clamp(routeOpacity.Value, 10, 100) / 100 : .7f;

    private void BindRoutes(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        routeWidth = config.Bind("SceneRoutes", "Width", .08f,
            new ConfigDescription(string.Empty, new AcceptableValueRange<float>(.03f, .2f)));
        routeOpacity = config.Bind("SceneRoutes", "Opacity", 70f,
            new ConfigDescription(string.Empty, new AcceptableValueRange<float>(10, 100)));
        entries.Add((routeWidth, Text["route.width"]));
        entries.Add((routeOpacity, Text["view.opacity"]));
    }

    private void AddRoutes(PageBuilder page)
    {
        PersonalRow(page, Option.All[(int)Key.SceneMode]);
        PersonalRow(page, Option.All[(int)Key.SceneDistance]);
        page.AddFormattedSlider(Text["route.width"], .03f, .2f, .01f, .08f, () => RouteWidth,
            v => routeWidth.Value = MathF.Round(v * 100) / 100, v => FormattableString.Invariant($"{v:0.00}{Metres}"));
        page.AddFormattedSlider(Text["view.opacity"], 10, 100, 5, 70, () => RouteOpacity * 100,
            v => routeOpacity.Value = v, v => $"{v:0}%");
        foreach (var option in Option.All.Where(o => o.Page == 8 && o.Toggle)) PersonalRow(page, option);
    }

    internal static string Direction(int index) => Text.Get("direction." + index);
    internal static string Metres => Text.Get("unit.metres");
}

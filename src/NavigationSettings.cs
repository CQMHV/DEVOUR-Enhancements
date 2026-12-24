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
        Ticks, Directions, Degrees, Rear, Rings, Distances, Scale, Fade
    }

    internal sealed class ViewStyle
    {
        private readonly ConfigEntry<bool>[] toggles = new ConfigEntry<bool>[(int)Detail.Fade + 1];
        internal readonly ConfigEntry<float> Threshold;

        private readonly Settings owner;
        private ConfigEntry<T> Local<T>(ConfigEntry<T> entry) => owner.Local(entry);

        internal ViewStyle(Settings owner, ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries, string section)
        {
            this.owner = owner;
            Threshold = config.Bind(section, "HeightThreshold", 2.4f,
                new ConfigDescription(string.Empty, new AcceptableValueRange<float>(.5f, 5)));
            entries.Add((Threshold, Text["view.height"]));
            foreach (var key in Enum.GetValues<Detail>())
            {
                if (section == "Radar" ? key is Detail.Ticks or Detail.Degrees or Detail.Rear or Detail.Scale or Detail.Fade
                    : key == Detail.Rings) continue;
                var entry = config.Bind(section, key.ToString(), true, string.Empty);
                toggles[(int)key] = entry;
                entries.Add((entry, Text["view." + key]));
            }
        }

        internal float Height => float.IsFinite(Local(Threshold).Value)
            ? Math.Clamp(MathF.Round(Local(Threshold).Value * 10) / 10, .5f, 5) : 2.4f;
        internal bool this[Detail key] => Local(toggles[(int)key]).Value;

        internal void Row(PageBuilder page, Detail key)
        {
            var entry = toggles[(int)key];
            owner.builtIns.Toggle(page, entry, Text["view." + key]);
        }

        internal void Basic(PageBuilder page)
        {
            foreach (var key in Enum.GetValues<Detail>())
            {
                if (toggles[(int)key] == null) continue;
                Row(page, key);
                if (key == Detail.Distances)
                    owner.builtIns.Slider(page, Threshold, Text["view.height"], .5f, 5, .1f, 2.4f, () => Height,
                        v => Local(Threshold).Value = MathF.Round(v * 10) / 10, Text["unit.metres"]);
            }
        }
    }

    private ConfigEntry<float> warningRange, bloodRange;
    internal float WarningRange => float.IsFinite(Local(warningRange).Value) ? Math.Clamp(MathF.Round(Local(warningRange).Value), 1, 100) : 10;
    internal float BloodRange => Math.Min(WarningRange, float.IsFinite(Local(bloodRange).Value) ? Math.Clamp(MathF.Round(Local(bloodRange).Value), 1, 100) : 5);

    private void DangerPage(PageBuilder child)
    {
        builtIns.Slider(child, warningRange, Text["view.warningRange"], 1, 100, 1, 10, () => WarningRange,
            v =>
            {
                var blood = Local(bloodRange);
                if (!builtIns.IsLocked(bloodRange) && blood.Value > v) blood.Value = v;
                Local(warningRange).Value = Math.Max(v, blood.Value);
            }, Text["unit.metres"]);
        builtIns.Slider(child, bloodRange, Text["view.bloodRange"], 1, 100, 1, 5, () => BloodRange,
            v =>
            {
                var warning = Local(warningRange);
                if (!builtIns.IsLocked(warningRange) && warning.Value < v) warning.Value = v;
                Local(bloodRange).Value = Math.Min(v, warning.Value);
            }, Text["unit.metres"]);
    }

    internal ViewStyle CompassStyle { get; }
    internal ViewStyle RadarStyle { get; }
    internal ViewLimits RadarView => Flag(Key.Radar)
        ? new ViewLimits(ReadModes(Key.RadarBosses), this[Key.RadarDistance], RadarStyle.Height, WarningRange, BloodRange) : default;

    internal enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }
    private const Corner DefaultCorner = Corner.TopRight;
    private ConfigEntry<Corner> corner;
    private ConfigEntry<bool> north, radarDots;
    private ConfigEntry<float> radarScale, opacity, mapRadius;
    internal float MapRadius => float.IsFinite(Local(mapRadius).Value)
        ? Math.Clamp(MathF.Round(Local(mapRadius).Value / 5) * 5, 5, 100) : 20;

    internal Corner Position => Local(corner).Value;
    internal bool RadarDots => Local(radarDots).Value;
    internal bool NorthUp => Local(north).Value;
    internal float RadarScalePercent => float.IsFinite(Local(radarScale).Value)
        ? Math.Clamp(MathF.Round(Local(radarScale).Value / 5) * 5, 25, 250) : 100;
    internal float Opacity => float.IsFinite(Local(opacity).Value) ? Math.Clamp(Local(opacity).Value, 30, 100) / 100 : .85f;

    private ConfigEntry<bool> pings, pingWalls, pingCompass, pingRadar, sharePings;
    private ConfigEntry<float> pingDuration;
    internal float PingDuration => float.IsFinite(Local(pingDuration).Value)
        ? Math.Clamp(MathF.Round(Local(pingDuration).Value), 1, NavigationPings.Unlimited) : NavigationPings.DefaultDuration;
    internal bool SharePings => Local(sharePings).Value;
    internal bool Pings => Local(pings).Value;
    internal bool PingWalls => Local(pingWalls).Value;
    internal bool PingCompass => Local(pingCompass).Value;
    internal bool PingRadar => Local(pingRadar).Value;

    private void BindPings(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        ConfigEntry<bool> Bind(string name, string key)
        {
            var entry = config.Bind("Pings", name, true, string.Empty);
            entries.Add((entry, Text[key]));
            return entry;
        }
        pings = Bind("Enabled", "ping.enable");
        sharePings = Bind("Shared", "ping.share");
        pingDuration = config.Bind("Pings", "DurationSeconds", NavigationPings.DefaultDuration,
            new ConfigDescription(string.Empty, new AcceptableValueRange<float>(1, NavigationPings.Unlimited)));
        entries.Add((pingDuration, Text["ping.duration"]));
        pingWalls = Bind("ThroughWalls", "ping.walls");
        pingCompass = Bind("Compass", "ping.compass");
        pingRadar = Bind("Radar", "ping.radar");
    }

    private void AddPings(PageBuilder page)
    {
        void Toggle(string key, ConfigEntry<bool> entry) =>
            builtIns.Toggle(page, entry, Text[key]);
        Toggle("ping.enable", pings);
        Toggle("ping.share", sharePings);
        builtIns.Slider(page, pingDuration, Text["ping.duration"], 1, NavigationPings.Unlimited, 1, NavigationPings.DefaultDuration,
            () => PingDuration, value => Local(pingDuration).Value = value,
            format: v => v == NavigationPings.Unlimited ? "∞" : $"{v:0}{Text.Get("unit.seconds")}");
        Toggle("ping.walls", pingWalls);
        Toggle("ping.compass", pingCompass);
        Toggle("ping.radar", pingRadar);
    }

    private void BindRadar(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        warningRange = config.Bind("Danger", "WarningRange", 10f, new ConfigDescription(string.Empty, new AcceptableValueRange<float>(1, 100)));
        bloodRange = config.Bind("Danger", "BloodRange", 5f, new ConfigDescription(string.Empty, new AcceptableValueRange<float>(1, 100)));
        entries.Add((warningRange, Text["view.warningRange"]));
        entries.Add((bloodRange, Text["view.bloodRange"]));
        corner = config.Bind("Radar", "Position", DefaultCorner, string.Empty);
        radarDots = config.Bind("Radar", "Dots", false, string.Empty);
        entries.Add((radarDots, Text["radar.dots"]));
        north = config.Bind("Radar", "NorthUp", false, string.Empty);
        mapRadius = config.Bind("Radar", "MapRadius", 20f,
            new ConfigDescription(string.Empty, new AcceptableValueRange<float>(5, 100)));
        entries.Add((mapRadius, Text["radar.mapRadius"]));
        radarScale = config.Bind("Radar", "ScalePercent", 100f, new ConfigDescription(string.Empty, new AcceptableValueRange<float>(25, 250)));
        opacity = config.Bind("Radar", "Opacity", 85f, new ConfigDescription(string.Empty, new AcceptableValueRange<float>(30, 100)));
        entries.Add((corner, Text["radar.position"]));
        entries.Add((north, Text["radar.north"]));
        entries.Add((radarScale, Text["radar.scalePercent"]));
        entries.Add((opacity, Text["view.opacity"]));
    }

    private void AddRadar(PageBuilder page, Action<PageBuilder, Option> row, bool personal)
    {
        row(page, Option.All[(int)Key.Radar]);
        if (personal) builtIns.Slider(page, mapRadius, Text["radar.mapRadius"], 5, 100, 5, 20, () => MapRadius,
            value => Local(mapRadius).Value = value, Text["unit.metres"]);
        row(page, Option.All[(int)Key.RadarDistance]);
        if (personal) page.AddSubpage(Text["page.basic"], AddRadarBasics);
        page.AddSubpage(Text["page.entities"], child =>
        {
            foreach (var o in Option.All.Where(o => o.RadarMode)) row(child, o);
        });
        if (personal) page.AddSubpage(Text["page.danger"], DangerPage);
        page.AddSubpage(Text["page.pursuit"], child =>
        {
            foreach (var option in Option.All.Where(o => o.Pursuit)) row(child, option);
        });

        void AddRadarBasics(PageBuilder child)
        {
            builtIns.ExtraRows(child, north, null, (rule, edit) =>
                child.AddChoice(Text["radar.orientation"], new[] { Text["radar.rotate"], Text["radar.north"] },
                    (int)(rule?.Initial ?? 0), () => NorthUp ? 1 : 0, value => { if (edit()) Local(north).Value = value == 1; }));
            builtIns.ExtraRows(child, corner, null, (rule, edit) =>
                child.AddChoice(Text["radar.position"], Enum.GetValues<Corner>().Select(c => Text["radar." + c]).ToArray(),
                    (int)(rule?.Initial ?? (int)DefaultCorner), () => (int)Position, i => { if (edit()) Local(corner).Value = (Corner)i; }));
            builtIns.Slider(child, radarScale, Text["radar.scalePercent"], 25, 250, 5, 100, () => RadarScalePercent,
                v => Local(radarScale).Value = v, format: v => $"{v:0}%");
            builtIns.Slider(child, opacity, Text["view.opacity"], 30, 100, 5, 85, () => Opacity * 100,
                v => Local(opacity).Value = v, format: v => $"{v:0}%");
            builtIns.Toggle(child, radarDots, Text["radar.dots"]);
            RadarStyle.Basic(child);
        }
    }

    internal ViewLimits CompassView => Flag(Key.Compass)
        ? new ViewLimits(ReadModes(Key.CompassBosses), this[Key.CompassDistance], CompassStyle.Height, WarningRange, BloodRange)
        : default;

    private IndicatorModes ReadModes(Key first)
    {
        var modes = new IndicatorModes();
        for (int i = 0; i < Categories.Length; i++)
            modes = modes.Set(Categories[i], (IndicatorMode)(int)this[first + i]);
        return modes;
    }

    private void AddCompass(PageBuilder page, Action<PageBuilder, Option> row, bool personal)
    {
        row(page, Option.All[(int)Key.Compass]);
        row(page, Option.All[(int)Key.CompassDistance]);
        if (personal) page.AddSubpage(Text["page.basic"], CompassStyle.Basic);
        page.AddSubpage(Text["page.entities"], child =>
        {
            foreach (var o in Option.All.Where(o => o.CompassMode)) row(child, o);
        });
        if (personal) page.AddSubpage(Text["page.danger"], DangerPage);
    }

    private readonly ConfigEntry<RouteMode> routeMode;
    private ConfigEntry<float> routeWidth, routeOpacity, wanderOpacity;
    internal RouteMode Routes => (RouteMode)(int)this[Key.SceneMode];
    internal bool SceneEnabled => Routes != RouteMode.Off && (Flag(Key.ScenePursuitRoute) ||
        Flag(Key.SceneWanderRoute) || Flag(Key.SceneSearchPoint));
    internal float RouteWidth => float.IsFinite(Local(routeWidth).Value) ? Math.Clamp(Local(routeWidth).Value, .03f, .2f) : .08f;
    internal float RouteOpacity => float.IsFinite(Local(routeOpacity).Value) ? Math.Clamp(Local(routeOpacity).Value, 10, 100) / 100 : .7f;

    internal float WanderOpacity => float.IsFinite(Local(wanderOpacity).Value) ? Math.Clamp(Local(wanderOpacity).Value, 10, 100) / 100 : .4f;

    private void BindRoutes(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        routeWidth = config.Bind("SceneRoutes", "Width", .08f,
            new ConfigDescription(string.Empty, new AcceptableValueRange<float>(.03f, .2f)));
        routeOpacity = config.Bind("SceneRoutes", "Opacity", 70f,
            new ConfigDescription(string.Empty, new AcceptableValueRange<float>(10, 100)));
        entries.Add((routeWidth, Text["route.width"]));
        wanderOpacity = config.Bind("SceneRoutes", "WanderOpacity", 40f,
            new ConfigDescription(string.Empty, new AcceptableValueRange<float>(10, 100)));
        entries.Add((routeOpacity, Text["route.opacity"]));
        entries.Add((wanderOpacity, Text["route.wanderOpacity"]));
    }

    private void AddRoutes(PageBuilder page, Action<PageBuilder, Option> row, bool personal)
    {
        row(page, Option.All[(int)Key.SceneMode]);
        row(page, Option.All[(int)Key.SceneDistance]);
        if (personal)
        {
            builtIns.Slider(page, routeWidth, Text["route.width"], .03f, .2f, .01f, .08f, () => RouteWidth,
                v => Local(routeWidth).Value = MathF.Round(v * 100) / 100, format: v => FormattableString.Invariant($"{v:0.00}{Metres}"));
            builtIns.Slider(page, routeOpacity, Text["route.opacity"], 10, 100, 5, 70, () => RouteOpacity * 100,
                v => Local(routeOpacity).Value = v, format: v => $"{v:0}%");
            builtIns.Slider(page, wanderOpacity, Text["route.wanderOpacity"], 10, 100, 5, 40, () => WanderOpacity * 100,
                v => Local(wanderOpacity).Value = v, format: v => $"{v:0}%");
        }
        foreach (var option in Option.All.Where(o => o.Page == 8 && o.Toggle)) row(page, option);
    }

    internal static string Direction(int index) => Text.Get("direction." + index);
    internal static string Metres => Text.Get("unit.metres");
}

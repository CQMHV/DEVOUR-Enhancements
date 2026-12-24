// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.LocalizationAPI;
using Devour.ModSettingsMenu;

namespace Devour.Enhancements;

internal sealed partial class Settings : IDisposable
{
    private static readonly ModLocalizer Text = ModLocalizer.LoadFor(
        typeof(Settings).Assembly, "Devour.Enhancements.Localization.json");
    private readonly IDisposable descriptions;
    private readonly ConfigEntry<float>[] values = new ConfigEntry<float>[Option.All.Length];
    private readonly ConfigEntry<bool>[] flags = new ConfigEntry<bool>[Option.All.Length];
    private readonly ConfigEntry<HighlightMode>[] modes = new ConfigEntry<HighlightMode>[Option.All.Length];
    private readonly ConfigEntry<IndicatorMode>[] indicators = new ConfigEntry<IndicatorMode>[Option.All.Length];
    private readonly ConfigEntry<CalmHintMode> hint;
    private readonly Dictionary<ShotKind, ConfigEntry<bool>> disabledShots = new();
    internal bool Suppress(ShotKind shot) => Local(disabledShots[shot]).Value;
    internal Settings(ConfigFile config, BuiltIn[] catalog = null, string directory = null,
        Func<string, string, Task<string>> chooseFile = null)
    {
        this.chooseFile = chooseFile ?? PresetDialog.Choose;
        var entries = new List<(ConfigEntryBase, LocalizedText)>();
        bool auto = config.SaveOnConfigSet;
        config.SaveOnConfigSet = false;
        try
        {
            builtIns = new BuiltIns(config, directory, EndTravel);
            foreach (var option in Option.All)
            {
                int i = (int)option.Key;
                var label = Text[option.Label];
                if (option.Indicator)
                {
                    string section = option.Page == 8 ? "SceneRoutes" : option.Page == 7 ? "Radar" : "Compass";
                    var name = option.Key.ToString();
                    if (option.Key == Key.SceneMode)
                    {
                        routeMode = config.Bind(section, name, (RouteMode)option.Default, string.Empty);
                        entries.Add((routeMode, label));
                    }
                    else if (option.HudMode)
                    {
                        indicators[i] = config.Bind(section, name, (IndicatorMode)option.Default, string.Empty);
                        entries.Add((indicators[i], Text.Bind("config.indicator", Text[option.ViewPage], label)));
                    }
                    else if (option.Toggle)
                    {
                        flags[i] = config.Bind(section, name, option.Default != 0, string.Empty);
                        entries.Add((flags[i], label));
                    }
                    else
                    {
                        values[i] = config.Bind(section, name, option.Default, new ConfigDescription(string.Empty,
                            new AcceptableValueRange<float>(option.Min, option.Max)));
                        entries.Add((values[i], label));
                    }
                }
                else if (option.Key == Key.CalmHint)
                {
                    hint = config.Bind("Progress", option.Key.ToString(), CalmHintMode.Aim, string.Empty);
                    entries.Add((hint, label));
                }
                else if (option.Highlight)
                {
                    modes[i] = config.Bind("Highlights", option.Key + "Mode", (HighlightMode)option.Default, string.Empty);
                    entries.Add((modes[i], Text.Bind("config.highlightMode", label)));
                }
                else if (option.Progress || (option.Page == 5 || option.Travel) && option.Toggle)
                {
                    flags[i] = config.Bind(option.Travel ? "Movement" : option.Progress ? "Progress" : "Survival", option.Key.ToString(), option.Default != 0, string.Empty);
                    entries.Add((flags[i], label));
                }
                else if (option.Toggle)
                {
                    flags[i] = config.Bind("Effects", "Disable" + option.Key, false, string.Empty);
                    entries.Add((flags[i], Text.Bind("config.disable", label)));
                }
                else
                {
                    values[i] = config.Bind(option.Page switch { 0 => "Flashlight", 1 => "Movement", 2 => "Effects", 5 => "Survival", _ => "Highlights" },
                        option.Key.ToString(), option.Default, new ConfigDescription(string.Empty,
                            new AcceptableValueRange<float>(option.Min, option.Max)));
                    entries.Add((values[i], option switch
                    {
                        { Key: Key.HighlightDistance } => Text["config.distance"],
                        { Key: Key.StandingSprint or Key.CrouchSprint or Key.VentSprint or Key.CrawlSprint or Key.Stack or Key.Slots or >= Key.ShadowLift and <= Key.DetailProtection } => label,
                        { OutlineWidth: true } => Text.Bind("config.outlineWidth", label),
                        _ => Text.Bind("config.multiplier", label)
                    }));
                }
                builtIns.Bind(entries[^1].Item1);
            }
            BindMatch(config, entries);
            foreach (var shot in Enum.GetValues<ShotKind>())
            {
                var entry = config.Bind("DisablePostProcessing", shot.ToString(), false, string.Empty);
                disabledShots.Add(shot, entry);
                entries.Add((entry, Text.Bind("config.disable", Text["shot." + shot])));
            }
            BindColors(config, entries);
            CompassStyle = new ViewStyle(this, config, entries, "Compass");
            RadarStyle = new ViewStyle(this, config, entries, "Radar");
            BindRadar(config, entries);
            BindPings(config, entries);
            BindRoutes(config, entries);
            BindRules(config, entries);
            builtIns.BindExtras(entries, catalog);
            entries.Add((builtIns.Selection, Text["preset.selection"]));
        }
        finally { config.SaveOnConfigSet = auto; }
        descriptions = ConfigDescriptions.Bind(entries.ToArray());
    }

    public void Dispose() => descriptions.Dispose();

    public float this[Key key]
    {
        get
        {
            if (remote == null) return Personal(key);
            var rule = remote[(int)key];
            if (!rule.Value.HasValue) return Personal(key);
            return rule.Mode == Policy.Cap ? Math.Min(Personal(key), rule.Value.Value) : rule.Value.Value;
        }
    }
    internal bool Flying { get; private set; }
    internal bool Clipping { get; private set; }
    internal void EndTravel() => Flying = Clipping = false;

    internal void SetFlight(bool on) => Flying = on && Flag(Key.AllowFlight) && Player.CanTravel;
    internal void SetNoClip(bool on) => Clipping = on && Flag(Key.AllowNoClip) && Player.CanTravel;

    private void EnforceTravelPermissions()
    {
        if (!Flag(Key.AllowFlight)) Flying = false;
        if (!Flag(Key.AllowNoClip)) Clipping = false;
    }

    internal static string TravelCaption(bool fly) => Text.Get(fly ? "flight.active" : "noclip.active");
    internal void Flip(Key key) => Set(Option.All[(int)key], Flag(key) ? 0 : 1);

    private float Personal(Key key) => builtIns.Value(key) ?? Stored(key);
    private float Stored(Key key) => Option.All[(int)key] switch
    {
        { Key: Key.CalmHint } => (int)hint.Value,
        { Key: Key.SceneMode } => (int)routeMode.Value,
        { Highlight: true } => (int)modes[(int)key].Value,
        { HudMode: true } => (int)indicators[(int)key].Value,
        { Toggle: true } => flags[(int)key].Value ? 1 : 0,
        var option => option.Normalize(values[(int)key].Value)
    };
    public bool Flag(Key key) => this[key] != 0;
    public HighlightMode Mode(Key key) => (HighlightMode)(int)this[key];
    public bool Highlighted(Key key) => Mode(key) != HighlightMode.GameDefault;
    public bool AnyItems => Highlighted(Key.Items) || Highlighted(Key.Keys) || Highlighted(Key.Collectables) || Highlighted(Key.Offerings);
    public bool AnyActors => Highlighted(Key.Offerings) || Highlighted(Key.Teammates) || Highlighted(Key.Bosses) || Highlighted(Key.Minions);
    public bool AnyProgress => Flag(Key.SelfProgress) || Flag(Key.TeammateProgress) ||
        Flag(Key.BossProgress) || Flag(Key.MinionProgress) || Flag(Key.ObstacleProgress);
    internal static string BackpackFull => Text.Get("state.backpackFull");
    internal static string CaptionForRescue => Text.Get("option.Rescue");
    internal static string Caption(string key) => Text.Get("progress." + key);

    internal bool AnyTone => Flag(Key.ShadowLift) || Flag(Key.HighlightCompression) ||
        Flag(Key.LocalAdaptation) || Flag(Key.DetailProtection);

    public bool AnyEffects
    {
        get
        {
            foreach (var entry in disabledShots.Values)
                if (Local(entry).Value) return true;
            for (var key = Key.Grain; key <= Key.RadialBlur; key++)
                if (Flag(key)) return true;
            return false;
        }
    }
    public bool AnyLight
    {
        get
        {
            for (var key = Key.Brightness; key <= Key.UV; key++)
                if (this[key] != 1) return true;
            return false;
        }
    }
    public void Set(Option o, float value)
    {
        if (HostLock(o.Key)) return;
        if (o.Key is Key.AllowFlight or Key.AllowNoClip)
        {
            if (!builtIns.TrySet(o.Key, value)) flags[(int)o.Key].Value = value >= .5f;
            EnforceTravelPermissions();
            return;
        }
        if (builtIns.TrySet(o.Key, value)) return;
        if (o.Key == Key.CalmHint) hint.Value = (CalmHintMode)(int)o.Normalize(value);
        else if (o.Key == Key.SceneMode) routeMode.Value = (RouteMode)(int)o.Normalize(value);
        else if (o.Highlight) modes[(int)o.Key].Value = (HighlightMode)(int)o.Normalize(value);
        else if (o.HudMode) indicators[(int)o.Key].Value = (IndicatorMode)(int)o.Normalize(value);
        else if (o.Toggle) flags[(int)o.Key].Value = value >= .5f;
        else values[(int)o.Key].Value = o.Normalize(value);
    }

    public IDisposable Register(string id) =>
        SettingsMenu.Register(id, Text["mod.name"], mod => BuildMenu(id, mod));

    private void BuildMenu(string id, ModBuilder mod)
    {
        var presets = mod.AddPage(Text["preset.title"]);
        presets.ResetLast = true;
        builtIns.Build(presets);
        AddFileActions(presets, id);
        AddCategories((title, build) => build(mod.AddPage(title)));
        AddEnvironment(mod.AddPage(Text["page.environment"]));
        AddRules(mod.AddPage(Text["rule.title"]));
    }

    // Both menus walk the same tree. A rule page replaces each personal
    // control with its policy and leaves out presentation-only branches.
    private void AddCategories(Action<LocalizedText, Action<PageBuilder>> add,
        Action<PageBuilder, Option> rule = null)
    {
        bool personal = rule == null;
        Action<PageBuilder, Option> row = rule ?? PersonalRow;
        void Rows(PageBuilder page, int section)
        {
            foreach (var option in Option.All)
                if (option.Page == section && !option.Travel && (personal || option.HasRule)) row(page, option);
        }

        add(Text["page.effects"], page =>
        {
            void VisualGroup(string title, params Key[] keys)
            {
                page.AddSubpage(Text[title], child =>
                {
                    foreach (var key in keys)
                    {
                        var option = Option.All[(int)key];
                        if (personal || option.HasRule) row(child, option);
                    }
                });
            }
            VisualGroup("page.tone", Key.ShadowLift, Key.HighlightCompression, Key.LocalAdaptation, Key.DetailProtection);
            VisualGroup("page.individualEffects", Key.Grain, Key.Aberration, Key.Depth, Key.Distortion,
                Key.Vignette, Key.Bloom, Key.RadialBlur);
            if (personal) page.AddSubpage(Text["shot.page"], child =>
            {
                foreach (var (shot, entry) in disabledShots)
                    builtIns.Toggle(child, entry, Text["shot." + shot], on: Text["state.disabled"], off: Text["state.default"]);
            });
        });
        add(Text["page.flashlight"], page => Rows(page, 0));
        add(Text["page.indicators"], page =>
        {
            page.AddSubpage(Text["page.highlights"], child => Rows(child, 3));
            page.AddSubpage(Text["page.compass"], child => AddCompass(child, row, personal));
            page.AddSubpage(Text["page.radar"], child => AddRadar(child, row, personal));
            page.AddSubpage(Text["page.routes"], child => AddRoutes(child, row, personal));
            if (personal) page.AddSubpage(Text["page.pings"], AddPings);
            if (personal) AddColorPages(page);
        });
        add(Text["page.progress"], page => Rows(page, 4));
        add(Text["page.movement"], page =>
        {
            Rows(page, 1);
            page.AddSubpage(Text["page.flight"], child =>
            {
                foreach (var option in Option.All)
                {
                    if (!option.Travel) continue;
                    row(child, option);
                    if (!personal || option.Key != Key.AllowNoClip) continue;
                    child.AddToggle(Text["flight.start"], false, () => Flying, SetFlight);
                    child.ConfigureLast(null, () => Flag(Key.AllowFlight) && Player.CanTravel, Text["state.disabled"]);
                    child.AddToggle(Text["noclip.start"], false, () => Clipping, SetNoClip);
                    child.ConfigureLast(null, () => Flag(Key.AllowNoClip) && Player.CanTravel, Text["state.disabled"]);
                }
                if (personal) child.AddAction(Text["flight.return"], Player.ReturnToSafety, () => "", () => Player.CanReturn);
            });
        });
        add(Text["page.survival"], page =>
        {
            Rows(page, 5);
            if (personal) builtIns.Toggle(page, unlockDoors, Text["match.doors"]);
        });
    }

    private bool HostLock(Key key) => Locked(key) || Capped(key) && builtIns.Editor(key) is { } rule &&
        remote[(int)key].Value <= (rule.Min ?? Option.All[(int)key].Min);

    private void PersonalRow(PageBuilder page, Option o)
    {
        // A host lock can put the actual value outside the preset's slider range.
        PresetValue Current() => HostLock(o.Key) ? null : builtIns.Editor(o.Key);
        float Read() => Capped(o.Key) && Current() == null && !HostLock(o.Key) ? Personal(o.Key) : this[o.Key];
        void Row(PresetValue editor, Option range, float? ceiling = null)
        {
            bool Visible()
            {
                if (Current() != editor) return false;
                if (editor == null || editor.Locked || !(o.Highlight || o.HudMode || o.Key == Key.SceneMode)) return true;
                float limit = Capped(o.Key) ? remote[(int)o.Key].Value.Value : o.Max;
                return ceiling == (limit < (editor.Max ?? o.Max) ? limit : null);
            }
            void Change(float value)
            {
                if (Visible() && !HostLock(o.Key)) Set(o, value);
            }
            float? initial = editor == null ? null : Math.Min(editor.Initial, range.Max);
            AddValue(page, range, Text[o.Label], Read, Change, initial);
            page.ConfigureLast(Visible,
                () => Visible() && !HostLock(o.Key) && editor?.Locked != true,
                editor?.Locked == true ? Text["preset.locked"] : Text["rule.locked"]);
        }
        Row(null, o);
        foreach (var editor in builtIns.Editors(o.Key))
        {
            var range = editor.Range(o);
            Row(editor, range);
            // Keep the native choice cycle inside the intersection with the room cap.
            if (!editor.Locked && (o.Highlight || o.HudMode || o.Key == Key.SceneMode))
                for (float limit = range.Min + 1; limit < range.Max; limit++)
                    Row(editor, range with { Max = limit }, limit);
        }
        if (o.Cappable)
            page.AddReadout(Text["rule.capInfo"], () => LimitText(o), () => Capped(o.Key));
    }

    private string LimitText(Option o)
    {
        if (!Capped(o.Key)) return string.Empty;
        string Format(float value)
        {
            if (o.Travel) return MultiplierText(value);
            if (o.Key == Key.Slots) return WithOriginal(value.ToString("0"), value, 0);
            if (o.Distance) return FormattableString.Invariant($"{value:0}{Metres}");
            if (o.Key == Key.SceneMode) return Text.Get((RouteMode)(int)value switch
            {
                RouteMode.Off => "hint.off", RouteMode.VisibleOnly => "route.visible", _ => "view.walls"
            });
            if (o.Highlight) return Text.Get((HighlightMode)(int)value switch
            {
                HighlightMode.GameDefault => "state.default", HighlightMode.VisibleOnly => "state.visibleOnly",
                _ => "state.throughWalls"
            });
            return Text.Get((IndicatorMode)(int)value switch
            {
                IndicatorMode.Off => "hint.off", IndicatorMode.InView => "view.screen",
                IndicatorMode.Unobstructed => "view.clear", _ => "view.walls"
            });
        }
        return Text.Get("rule.effective", Format(remote[(int)o.Key].Value.Value), Format(this[o.Key]));
    }

    private static void AddValue(PageBuilder page, Option o, LocalizedText label, Func<float> read,
        Action<float> write, float? presetDefault = null)
    {
        float initial = presetDefault ?? o.Default;
        void Choice(params LocalizedText[] choices)
        {
            int first = (int)o.Min;
            page.AddChoice(label, choices[first..((int)o.Max + 1)], (int)initial - first,
                () => (int)read() - first, i => write(first + i));
        }
        if (o.Key == Key.CalmHint)
            Choice(Text["hint.off"], Text["hint.uv"], Text["hint.aim"]);
        else if (o.Key == Key.SceneMode)
            Choice(Text["hint.off"], Text["route.visible"], Text["view.walls"]);
        else if (o.Highlight)
            Choice(Text["state.default"], Text["state.visibleOnly"], Text["state.throughWalls"]);
        else if (o.HudMode)
            Choice(Text["hint.off"], Text["view.screen"], Text["view.clear"], Text["view.walls"]);
        else if (o.Toggle && (o.Indicator || o.Travel))
            page.AddToggle(label, initial != 0, () => read() != 0, value => write(value ? 1 : 0));
        else if (o.Toggle)
            page.AddToggle(label, initial != 0, () => read() != 0, value => write(value ? 1 : 0),
                o.Progress || o.Page == 5 ? null : Text["state.disabled"], o.Progress || o.Page == 5 ? null : Text["state.default"]);
        else if (o.Distance || o.OutlineWidth)
            page.AddSlider(label, o.Min, o.Max, o.Step, initial, read, write,
                o.Distance ? Text["unit.metres"] : null);
        else
            page.AddFormattedSlider(label, o.Min, o.Max, o.Step, initial, read, write, v =>
            {
                string value = o.Key switch
                {
                    >= Key.ShadowLift and <= Key.DetailProtection => $"{v:0}%",
                    Key.Stack when v == Supplies.Unlimited => "∞",
                    Key.Stack or Key.Slots => v.ToString("0"),
                    Key.Drain when v == 0 => Text.Get("state.noDrain"),
                    _ => MultiplierText(v)
                };
                return o.Key switch
                {
                    Key.StandingSprint => WithOriginal(value, v, Rules.NativeSprintFactor),
                    >= Key.ShadowLift and <= Key.DetailProtection or Key.Slots => WithOriginal(value, v, 0),
                    >= Key.Brightness and <= Key.Jump or Key.Drain or Key.Recharge or Key.Stack => WithOriginal(value, v, 1),
                    _ => value
                };
            });
    }

    private static string MultiplierText(float value) =>
        FormattableString.Invariant($"{value:0.##}×");

    private static string WithOriginal(string text, float value, float original) =>
        Math.Abs(value - original) < .00001f ? text + Text.Get("unit.original") : text;
}

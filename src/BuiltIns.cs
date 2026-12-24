// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.LocalizationAPI;
using Devour.ModSettingsMenu;

namespace Devour.Enhancements;

internal sealed partial class Settings
{
    internal sealed record PresetValue
    {
        private PresetValue(float initial, bool locked, float? min = null, float? max = null)
            => (Initial, Locked, Min, Max) = (initial, locked, min, max);

        internal float Initial { get; }
        internal bool Locked { get; }
        internal float? Min { get; }
        internal float? Max { get; }

        internal static PresetValue Adjustable(float initial) => new(initial, false);
        internal static PresetValue Fixed(float value) => new(value, true);
        internal static PresetValue Clamped(float initial, float? min, float? max) => new(initial, false, min, max);

        internal Option Range(Option option) => option with { Min = Min ?? option.Min, Max = Max ?? option.Max };
    }

    internal sealed record BuiltIn(string Id, string Label, Dictionary<Key, PresetValue> Values)
    {
        internal Dictionary<(string Section, string Key), PresetValue> Extras { get; } = new();
    }

    private static readonly BuiltIn[] Catalog = CreateCatalog();
    private readonly BuiltIns builtIns;

    private ConfigEntry<T> Local<T>(ConfigEntry<T> entry) => builtIns.Local(entry);

    private sealed class BuiltIns
    {
        private readonly ConfigFile config;
        private readonly Action endTravel;
        private readonly Dictionary<ConfigEntryBase, ConfigEntryBase>[] extras;
        private ConfigEntryBase[] custom;
        private readonly BuiltIn[] profiles;
        internal bool ForcesFollow => index != 0;
        internal ConfigEntry<T> Local<T>(ConfigEntry<T> entry) =>
            index == 0 ? entry : (ConfigEntry<T>)extras[index][entry];

        internal bool IsLocked(ConfigEntryBase entry) => ExtraRule(index, entry)?.Locked == true;

        private PresetValue ExtraRule(int profile, ConfigEntryBase entry) => profile == 0 ? null :
            profiles[profile - 1].Extras.GetValueOrDefault((entry.Definition.Section, entry.Definition.Key));

        internal void BindExtras(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
        {
            custom = entries.Select(e => e.Item1).ToArray();
            var sharedDefinitions = entries.Where(e => !bindings.Contains(e.Item1)).ToArray();
            for (int i = 1; i < ids.Length; i++)
            {
                var scoped = extras[i] = new();
                foreach (var (entry, label) in sharedDefinitions)
                {
                    var range = ExtraRule(i, entry);
                    var limits = entry.Description.AcceptableValues;
                    if (range?.Min != null || range?.Max != null)
                    {
                        var original = (AcceptableValueRange<float>)limits;
                        float low = range.Min ?? original.MinValue, high = range.Max ?? original.MaxValue;
                        if (low < original.MinValue || high > original.MaxValue || low >= high ||
                            range.Initial < low || range.Initial > high)
                            throw new ArgumentException($"Invalid limits for {ids[i]}/{entry.Definition.Key}");
                        limits = new AcceptableValueRange<float>(low, high);
                    }
                    ConfigEntryBase Bind<T>(T value) => config.Bind("Preset." + ids[i] + "." + entry.Definition.Section,
                        entry.Definition.Key, value, new ConfigDescription(string.Empty, limits));
                    var local = entry.DefaultValue switch
                    {
                        bool flag => Bind(range == null ? flag : range.Initial != 0),
                        float value => Bind(range?.Initial ?? value),
                        Corner corner => Bind(range == null ? corner : (Corner)(int)range.Initial),
                        string color => Bind(range == null ? color : $"#{(int)range.Initial:X6}"),
                        Policy mode => Bind(mode),
                        RoomPolicy policy => Bind(policy),
                        _ => throw new InvalidOperationException(entry.Definition.Key)
                    };
                    if (range?.Locked == true) local.BoxedValue = local.DefaultValue;
                    scoped.Add(entry, local);
                    entries.Add((local, label));
                }
            }
        }

        // The menu binds fixed reset values and slider grids, so select one row per distinct rule.
        internal void ExtraRows(PageBuilder page, ConfigEntryBase entry, Func<bool> editable,
            Action<PresetValue, Func<bool>> build)
        {
            var rules = Enumerable.Range(0, ids.Length).Select(i => ExtraRule(i, entry)).ToArray();
            foreach (var rule in rules.Distinct())
            {
                bool Active() => (editable != null && !editable() ? null : rules[index]) == rule;
                bool CanEdit() => Active() && rule?.Locked != true && (editable == null || editable());
                build(rule, CanEdit);
                page.ConfigureLast(Active, CanEdit, Text[rule?.Locked == true ? "preset.locked" : "rule.locked"]);
            }
        }

        internal void Slider(PageBuilder page, ConfigEntry<float> entry, LocalizedText label,
            float min, float max, float step, float initial, Func<float> read, Action<float> write,
            LocalizedText suffix = null, Func<float, string> format = null, Func<bool> editable = null)
        {
            ExtraRows(page, entry, editable, (rule, canEdit) =>
            {
                float low = rule?.Min ?? min, high = rule?.Max ?? max, reset = rule?.Initial ?? initial;
                void Change(float value)
                {
                    if (canEdit()) write(Math.Clamp(value, low, high));
                }
                if (format == null) page.AddSlider(label, low, high, step, reset, read, Change, suffix);
                else page.AddFormattedSlider(label, low, high, step, reset, read, Change, format);
            });
        }

        internal void Toggle(PageBuilder page, ConfigEntry<bool> entry, LocalizedText label, Func<bool> editable = null,
            Func<bool> read = null, LocalizedText on = null, LocalizedText off = null)
        {
            ExtraRows(page, entry, editable, (rule, canEdit) =>
                page.AddToggle(label, rule == null ? (bool)entry.DefaultValue : rule.Initial != 0,
                    read ?? (() => Local(entry).Value), value => { if (canEdit()) Local(entry).Value = value; }, on, off));
        }

        private const string Custom = "Custom";
        private readonly string[] ids;
        private readonly LocalizedText[] labels;
        private sealed class Slot
        {
            internal readonly PresetValue Rule;
            internal readonly Option Range;
            internal readonly ConfigEntry<float> Entry;

            internal Slot(ConfigFile config, string id, Option option, PresetValue rule)
            {
                Rule = rule;
                Range = rule.Range(option);
                bool Valid(float n) => float.IsFinite(n) && n >= option.Min && n <= option.Max &&
                    Math.Abs(option.Normalize(n) - n) < .00001f;
                if (!Valid(rule.Initial) || !Valid(Range.Min) || !Valid(Range.Max) || Range.Min >= Range.Max ||
                    rule.Initial < Range.Min || rule.Initial > Range.Max)
                    throw new ArgumentException($"Invalid preset range or default for {id}/{option.Key}.");
                if (!rule.Locked)
                    Entry = config.Bind("Preset." + id, option.Key.ToString(), rule.Initial,
                        new ConfigDescription(string.Empty, new AcceptableValueRange<float>(Range.Min, Range.Max)));
            }

            internal float Value => Entry == null ? Rule.Initial : Normalize(Entry.Value);
            internal float Normalize(float value) => float.IsFinite(value) ? Range.Normalize(value) : Rule.Initial;
        }

        private readonly Slot[][] layers;
        private readonly HashSet<ConfigEntryBase> bindings = new();
        private readonly bool[] available = new bool[Option.All.Length];
        internal readonly ConfigEntry<string> Selection;
        private int index;

        internal BuiltIns(ConfigFile config, BuiltIn[] catalog, Action endTravel)
        {
            this.config = config;
            profiles = catalog;
            this.endTravel = endTravel;
            extras = new Dictionary<ConfigEntryBase, ConfigEntryBase>[catalog.Length + 1];
            ids = [Custom, .. catalog.Select(p => p.Id)];
            if (ids.Any(string.IsNullOrWhiteSpace) || ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length)
                throw new ArgumentException("Built-in preset IDs must be unique and non-empty.");
            labels = [Text["preset.custom"], .. catalog.Select(p => Text[p.Label])];
            layers = new Slot[ids.Length][];
            for (int i = 1; i < ids.Length; i++)
            {
                layers[i] = new Slot[Option.All.Length];
                var definitions = catalog[i - 1].Values;
                foreach (var (key, value) in definitions)
                {
                    if (!Enum.IsDefined(typeof(Key), key) || value == null)
                        throw new ArgumentException($"Invalid preset setting {ids[i]}/{key}.");
                }
                foreach (var option in Option.All)
                {
                    var key = option.Key;
                    if (!definitions.TryGetValue(key, out var rule))
                    {
                        // Flight and noclip are live session state, never persisted.
                        if (key is Key.Flight or Key.NoClip) continue;
                        rule = PresetValue.Adjustable(option.Default);
                    }
                    layers[i][(int)key] = new Slot(config, ids[i], option, rule);
                    available[(int)key] = true;
                }
            }
            Selection = config.Bind("Presets", "BuiltIn", Custom, string.Empty);
            index = Array.IndexOf(ids, Selection.Value);
            if (index < 0) Select(0);
        }

        private void Select(int next)
        {
            if (index != next) endTravel();
            Selection.Value = ids[next];
            index = next;
        }

        internal void Build(PageBuilder page)
        {
            page.AddChoice(Text["preset.builtin"], labels, 0, () => index, Select);
            page.AddAction(Text["preset.reset"], ResetCurrent, () => "", () => true);
        }

        private void ResetCurrent()
        {
            bool auto = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                endTravel();
                IEnumerable<ConfigEntryBase> entries = index == 0 ? custom : extras[index].Values;
                foreach (var entry in entries) entry.BoxedValue = entry.DefaultValue;
                if (index != 0)
                    foreach (var slot in layers[index])
                        if (slot?.Entry is { } entry) entry.Value = slot.Rule.Initial;
                if (auto) config.Save();
            }
            finally { config.SaveOnConfigSet = auto; }
        }

        internal void Bind(ConfigEntryBase entry) => bindings.Add(entry);

        internal IEnumerable<(ConfigEntryBase, LocalizedText)> Descriptions()
        {
            for (int i = 1; i < layers.Length; i++)
                foreach (var option in Option.All)
                    if (layers[i][(int)option.Key]?.Entry is { } entry)
                        yield return (entry, Text[option.Label]);
        }

        private Slot Active(Key key) => layers[index]?[(int)key];
        internal bool CanCover(Key key) => available[(int)key];
        internal float? Value(Key key) => Active(key)?.Value;
        // Each distinct editable range has its own slider grid and reset value.
        internal IEnumerable<PresetValue> Editors(Key key) => layers.Skip(1).Select(l => l[(int)key]?.Rule)
            .Where(rule => rule != null).Distinct();
        internal PresetValue Editor(Key key) => Active(key)?.Rule;

        internal bool TrySet(Key key, float value)
        {
            var slot = Active(key);
            if (slot == null) return false;
            if (!slot.Rule.Locked) slot.Entry.Value = slot.Normalize(value);
            return true;
        }
    }
}

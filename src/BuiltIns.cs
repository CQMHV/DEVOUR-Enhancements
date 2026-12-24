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

    private readonly BuiltIns builtIns;
    internal IReadOnlyList<BuiltIn> Profiles => builtIns.Profiles;

    private ConfigEntry<T> Local<T>(ConfigEntry<T> entry) => builtIns.Local(entry);

    private sealed partial class BuiltIns
    {
        private readonly ConfigFile config;
        private readonly Action endTravel;
        private readonly HashSet<ConfigEntryBase> bindings = new();
        private ConfigEntryBase[] custom;
        private (ConfigEntryBase Entry, LocalizedText Label)[] shared;
        private sealed record Layer(BuiltIn Profile, ConfigFile Storage, Slot[] Slots,
            Dictionary<ConfigEntryBase, ConfigEntryBase> Extras, bool External);
        private readonly List<Layer> layers = new() { null };
        internal IReadOnlyList<BuiltIn> Profiles => layers.Skip(1).Select(l => l.Profile).ToArray();
        private Layer ActiveLayer => layers[index];
        internal bool ForcesFollow => ActiveLayer is { External: false };
        internal ConfigEntryBase Current(ConfigEntryBase entry) => index == 0 ? entry : ActiveLayer.Extras[entry];
        internal ConfigEntry<T> Local<T>(ConfigEntry<T> entry) => (ConfigEntry<T>)Current(entry);
        internal bool IsLocked(ConfigEntryBase entry) => ExtraRule(index, entry)?.Locked == true;
        private PresetValue ExtraRule(int profile, ConfigEntryBase entry) => layers[profile]?.Profile.Extras
            .GetValueOrDefault((entry.Definition.Section, entry.Definition.Key));

        internal void BindExtras(List<(ConfigEntryBase, LocalizedText)> entries, BuiltIn[] catalog)
        {
            custom = entries.Select(e => e.Item1).ToArray();
            shared = entries.Where(e => !bindings.Contains(e.Item1)).ToArray();
            foreach (var (entry, _) in shared)
                if (entry.Definition.Section is not ("HostRules" or "HostValues"))
                    fields.Add(entry.Definition.Section + "." + entry.Definition.Key, entry);

            foreach (var profile in catalog ?? Bundled.Select(LoadResource).ToArray())
            {
                if (string.IsNullOrWhiteSpace(profile.Id) || profile.Id == Custom || layers.Skip(1).Any(l => l.Profile.Id == profile.Id))
                    throw new ArgumentException("Invalid preset ID.");
                var layer = BindLayer(profile, config, false);
                layers.Add(layer);
                foreach (var (entry, label) in shared) entries.Add((layer.Extras[entry], label));
                foreach (var option in Option.All)
                    if (layer.Slots[(int)option.Key]?.Entry is { } setting) entries.Add((setting, Text[option.Label]));
            }
            Refresh();
        }

        private Layer BindLayer(BuiltIn profile, ConfigFile storage, bool external)
        {
            var slots = new Slot[Option.All.Length];
            foreach (var option in Option.All)
            {
                var key = option.Key;
                if (!profile.Values.TryGetValue(key, out var rule))
                {
                    if (key is Key.Flight or Key.NoClip) continue;
                    rule = PresetValue.Adjustable(option.Default);
                }
                slots[(int)key] = new Slot(storage, profile.Id, option, rule);
            }
            var scoped = new Dictionary<ConfigEntryBase, ConfigEntryBase>();
            foreach (var (entry, _) in shared)
            {
                var def = entry.Definition;
                var range = profile.Extras.GetValueOrDefault((def.Section, def.Key));
                var limits = entry.Description.AcceptableValues;
                if (range?.Min != null || range?.Max != null)
                {
                    var original = (AcceptableValueRange<float>)limits;
                    float low = range.Min ?? original.MinValue, high = range.Max ?? original.MaxValue;
                    if (low >= high) throw new InvalidDataException(def.Key);
                    limits = new AcceptableValueRange<float>(low, high);
                }
                ConfigEntryBase Bind<T>(T value) => storage.Bind("Preset." + profile.Id + "." + def.Section,
                    def.Key, value, new ConfigDescription(string.Empty, limits));
                var local = entry.DefaultValue switch
                {
                    bool flag => Bind(range == null ? flag : range.Initial != 0),
                    float value => Bind(range?.Initial ?? value),
                    Corner corner => Bind(range == null ? corner : (Corner)(int)range.Initial),
                    string color => Bind(range == null ? color : $"#{(int)range.Initial:X6}"),
                    Policy mode => Bind(mode),
                    RoomPolicy policy => Bind(policy),
                    _ => throw new InvalidOperationException(def.Key)
                };
                if (range?.Locked == true) local.BoxedValue = local.DefaultValue;
                scoped.Add(entry, local);
            }
            return new Layer(profile, storage, slots, scoped, external);
        }

        // The menu binds fixed reset values and slider grids, so select one row per distinct rule.
        internal void ExtraRows(PageBuilder page, ConfigEntryBase entry, Func<bool> editable,
            Action<PresetValue, Func<bool>> build)
        {
            var rules = Enumerable.Range(0, layers.Count).Select(i => ExtraRule(i, entry)).ToArray();
            foreach (var rule in rules.Distinct())
            {
                bool Active() => (editable != null && !editable() ? null : ExtraRule(index, entry)) == rule;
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

        internal readonly ConfigEntry<string> Selection;
        private int index;

        internal BuiltIns(ConfigFile config, string directory, Action endTravel)
        {
            this.config = config;
            DirectoryPath = directory;
            this.endTravel = endTravel;
            Selection = config.Bind("Presets", "Selection", Custom, string.Empty);
        }

        private void Select(int next)
        {
            if (index != next) endTravel();
            Selection.Value = next == 0 ? Custom : layers[next].Profile.Id;
            index = next;
        }

        internal void Build(PageBuilder page)
        {
            page.AddDynamicChoice(Text["preset.selection"], () => layers.Count,
                i => i == 0 ? Text.Get("preset.custom") : layers[i].External
                    ? layers[i].Profile.Label : Text.Get(layers[i].Profile.Label), 0, () => index, Select);
            page.AddAction(Text["preset.reset"], ResetCurrent, () => "", () => true);
        }

        private void ResetCurrent()
        {
            var storage = ActiveLayer?.Storage ?? config;
            bool auto = storage.SaveOnConfigSet;
            storage.SaveOnConfigSet = false;
            try
            {
                endTravel();
                IEnumerable<ConfigEntryBase> entries = index == 0 ? custom : ActiveLayer.Extras.Values;
                foreach (var entry in entries) entry.BoxedValue = entry.DefaultValue;
                if (index != 0)
                    foreach (var slot in ActiveLayer.Slots)
                        if (slot?.Entry is { } entry) entry.Value = slot.Rule.Initial;
                if (auto) storage.Save();
            }
            finally { storage.SaveOnConfigSet = auto; }
        }

        internal void Bind(ConfigEntryBase entry) => bindings.Add(entry);

        private Slot Active(Key key) => ActiveLayer?.Slots[(int)key];
        internal float? Value(Key key) => Active(key)?.Value;
        internal IEnumerable<PresetValue> Editors(Key key) => layers.Skip(1).Select(l => l.Slots[(int)key]?.Rule)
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

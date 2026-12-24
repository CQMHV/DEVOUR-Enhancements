// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using System.Text.Json;

namespace Devour.Enhancements;

internal sealed partial class Settings
{
    private static readonly (string Id, string Label)[] Bundled =
    [
        ("Harmless", "preset.harmless"), ("Easy", "preset.easy"),
        ("NormalDifficulty", "preset.normal"), ("HardDifficulty", "preset.hard"),
        ("NightmareDifficulty", "preset.nightmare"), ("EndOfDaysDifficulty", "preset.endOfDays")
    ];

    private sealed partial class BuiltIns
    {
        private readonly Dictionary<string, ConfigEntryBase> fields = new(StringComparer.Ordinal);
        internal IEnumerable<KeyValuePair<string, ConfigEntryBase>> FileEntries => fields;

        private BuiltIn LoadResource((string Id, string Label) item)
        {
            using var stream = typeof(Settings).Assembly.GetManifestResourceStream("Presets." + item.Id + ".json")
                ?? throw new InvalidDataException(item.Id);
            return Parse(stream, item.Id, item.Label);
        }

        private BuiltIn Parse(Stream stream, string id, string label)
        {
            if (stream.Length > 65536) throw new InvalidDataException("Preset exceeds 64 KiB.");
            using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 3 });
            var profile = new BuiltIn(id, label, new());
            foreach (var field in doc.RootElement.EnumerateObject())
            {
                try
                {
                    if (fields.TryGetValue(field.Name, out var entry))
                    {
                        var def = entry.Definition;
                        var rule = ReadRule(field.Value, value => ExtraNumber(entry, value), entry.DefaultValue is float);
                        profile.Extras.Add((def.Section, def.Key), rule);
                    }
                    else
                    {
                        if (!Enum.TryParse<Key>(field.Name, out var key) || !Enum.IsDefined(key) || key.ToString() != field.Name)
                            throw new InvalidDataException("Unknown setting.");
                        var option = Option.All[(int)key];
                        var rule = ReadRule(field.Value, value =>
                            option.Toggle ? (value.GetBoolean() ? 1 : 0) :
                            Number(value, option.Min, option.Max, option.Step), !option.Toggle);
                        if (key is Key.Flight or Key.NoClip && (!rule.Locked || rule.Initial != 0))
                            throw new InvalidDataException("Temporary movement can only be locked off.");
                        profile.Values.Add(key, rule);
                    }
                }
                catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or FormatException)
                {
                    throw new InvalidDataException($"{field.Name}: {e.Message}", e);
                }
            }
            if (profile.Values.Count + profile.Extras.Count == 0) throw new InvalidDataException("Empty preset.");
            float Initial(string key) => profile.Extras.GetValueOrDefault(("Danger", key))?.Initial
                ?? (float)fields["Danger." + key].DefaultValue;
            if (Initial("BloodRange") > Initial("WarningRange"))
                throw new InvalidDataException("BloodRange exceeds WarningRange.");
            return profile;
        }

        private static PresetValue ReadRule(JsonElement node, Func<JsonElement, float> read, bool canClamp)
        {
            if (node.ValueKind != JsonValueKind.Object) return PresetValue.Adjustable(read(node));
            var parts = node.EnumerateObject().ToDictionary(x => x.Name, x => x.Value);
            if (!parts.Remove("value", out var value)) throw new InvalidDataException("Expected value.");
            float initial = read(value);
            bool locked = parts.Remove("locked", out var flag) && flag.GetBoolean();
            float? min = parts.Remove("min", out var low) ? read(low) : null;
            float? max = parts.Remove("max", out var high) ? read(high) : null;
            if (parts.Count != 0) throw new InvalidDataException("Unknown rule field.");
            if (min == null && max == null)
                return locked ? PresetValue.Fixed(initial) : PresetValue.Adjustable(initial);
            if (!canClamp || locked || min > initial || max < initial || min >= max)
                throw new InvalidDataException("Invalid bounds.");
            return PresetValue.Clamped(initial, min, max);
        }

        private static float ExtraNumber(ConfigEntryBase entry, JsonElement node)
        {
            if (entry.DefaultValue is bool) return node.GetBoolean() ? 1 : 0;
            if (entry.DefaultValue is Corner && Enum.TryParse<Corner>(node.GetString(), out var c) &&
                Enum.IsDefined(c) && c.ToString() == node.GetString()) return (int)c;
            if (entry.DefaultValue is string && Devour.ModSettingsMenu.Rgb.TryParse(node.GetString(), out var color))
                return (color.Red << 16) | (color.Green << 8) | color.Blue;
            if (entry.Description.AcceptableValues is not AcceptableValueRange<float> limits)
                throw new InvalidDataException("Invalid value.");
            float step = entry.Definition.Key switch
            {
                "BossSpeed" or "MinionSpeed" or "HeightThreshold" => .1f,
                "Width" => .01f,
                "ScalePercent" or "MapRadius" or "Opacity" or "WanderOpacity" => 5,
                _ => 1
            };
            return Number(node, limits.MinValue, limits.MaxValue, step);
        }

        private static float Number(JsonElement node, float min, float max, float step)
        {
            float n = node.GetSingle();
            if (!float.IsFinite(n) || n < min || n > max || Math.Abs(MathF.Round(n / step) * step - n) > .00001f)
                throw new InvalidDataException("Value outside the control range or step.");
            return n;
        }
    }
}

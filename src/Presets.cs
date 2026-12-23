// SPDX-License-Identifier: AGPL-3.0-only
using System.Diagnostics;
using System.Text.Json;
using BepInEx.Configuration;
using Devour.ModSettingsMenu;
using Photon.Bolt;

namespace Devour.Enhancements;

internal sealed partial class Settings
{
    private readonly Presets presets;

    // Entries are the local BepInEx values, never the effective room overrides.
    private sealed class Presets
    {
        private const string Format = "DEVOUR-Enhancements/1";
        private readonly ConfigFile config;
        private readonly Dictionary<string, ConfigEntryBase> entries;
        private readonly string library, exchange;
        private readonly Files saved, incoming;
        private Dictionary<string, object> undo;
        private bool includeEnvironment, includeRules;
        private string status;

        private static bool Guest => BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer && !BoltNetwork.IsServer;
        private enum Group { Personal, Environment, Rules }

        private static Group Category(ConfigEntryBase entry) => entry.Definition.Section switch
        {
            "Match" or "Environment" => Group.Environment,
            "HostRules" or "HostValues" => Group.Rules,
            _ => Group.Personal
        };

        private bool Selected(ConfigEntryBase entry) => Category(entry) switch
        {
            Group.Environment => includeEnvironment && !Guest,
            Group.Rules => includeRules && !Guest,
            _ => true
        };

        internal Presets(ConfigFile config, IEnumerable<ConfigEntryBase> bindings)
        {
            this.config = config;
            entries = bindings.ToDictionary(e => e.Definition.Section + "." + e.Definition.Key);
            library = Path.Combine(Path.GetDirectoryName(config.ConfigFilePath), "Devour.Enhancements", "Presets");
            exchange = Path.Combine(library, "Exchange");
            saved = new Files(library, file => Run(() => Apply(file), "applied"));
            incoming = new Files(exchange, file => Run(() =>
            {
                var values = Read(file);
                Store(values, Path.GetFileNameWithoutExtension(file));
            }, "imported"));
            Run(Refresh, null);
        }

        internal void Build(PageBuilder page)
        {
            page.AddToggle(Text["preset.environment"], false, () => includeEnvironment && !Guest, v => includeEnvironment = !Guest && v);
            page.ConfigureLast(null, () => !Guest, Text["rule.locked"]);
            page.AddToggle(Text["preset.rules"], false, () => includeRules && !Guest, v => includeRules = !Guest && v);
            page.ConfigureLast(null, () => !Guest, Text["rule.locked"]);
            page.AddAction(Text["preset.save"], () => Run(() =>
                Store(Capture(), DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")), "saved"),
                () => "", () => true);
            page.AddPicker(Text["preset.local"], Text["preset.apply"], saved);
            page.AddAction(Text["preset.undo"], () => Run(() =>
            {
                Write(undo);
                undo = null;
            }, "undone"), () => "", () => undo != null && (!Guest || undo.Keys.All(k => Category(entries[k]) == Group.Personal)));
            page.AddAction(Text["preset.export"], () => Run(() =>
            {
                string file = saved.Current;
                incoming.Refresh(Publish(exchange, Path.GetFileNameWithoutExtension(file), SelectedValues(file)));
            }, "exported"), () => saved.Display, () => saved.CanApply);
            page.AddPicker(Text["preset.file"], Text["preset.import"], incoming);
            page.AddAction(Text["preset.folder"], () => Run(() =>
            {
                Directory.CreateDirectory(exchange);
                Process.Start(new ProcessStartInfo(exchange) { UseShellExecute = true })?.Dispose();
            }, null), () => "Exchange", () => true);
            page.AddAction(Text["preset.refresh"], () => Run(Refresh, "refreshed"),
                () => status == null ? "" : Text.Get("preset." + status), () => true);
        }

        private void Refresh()
        {
            saved.Refresh();
            incoming.Refresh();
        }

        private void Run(Action command, string success)
        {
            try { command(); status = success; }
            catch (Exception error)
            {
                status = "error";
                Plugin.LogInfo($"[Presets] {error}");
            }
        }

        private sealed class Files(string folder, Action<string> apply) : ISettingsPicker
        {
            private string[] paths = [];
            private int index;
            internal string Current => CanApply ? paths[index] : null;
            public string Display => CanApply ? Path.GetFileNameWithoutExtension(Current) : "—";
            public bool CanBrowse => paths.Length > 1;
            public bool CanApply => paths.Length > 0;
            public void Step(int direction)
            {
                if (CanBrowse) index = (index + Math.Sign(direction) + paths.Length) % paths.Length;
            }
            public void Apply() { if (CanApply) apply(Current); }
            public void Cancel() { }
            public void Reset() => index = 0;
            internal void Refresh(string select = null)
            {
                select ??= Current;
                paths = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json")
                    .OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase).ToArray() : [];
                index = Math.Max(0, Array.IndexOf(paths, select));
            }
        }

        private Dictionary<string, object> Capture() => entries
            .Where(pair => Selected(pair.Value)).ToDictionary(p => p.Key, p => p.Value.BoxedValue);

        private Dictionary<string, object> SelectedValues(string file)
        {
            var values = Read(file);
            foreach (string key in values.Keys.Where(k => !Selected(entries[k])).ToArray()) values.Remove(key);
            return values;
        }

        private void Apply(string file)
        {
            undo = Write(SelectedValues(file));
        }

        private Dictionary<string, object> Write(Dictionary<string, object> changes)
        {
            var previous = changes.Keys.ToDictionary(k => k, k => entries[k].BoxedValue);
            bool auto = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                foreach (var (key, value) in changes) entries[key].BoxedValue = value;
                config.Save();
                return previous;
            }
            catch
            {
                foreach (var (key, value) in previous) entries[key].BoxedValue = value;
                throw;
            }
            finally { config.SaveOnConfigSet = auto; }
        }

        private void Store(Dictionary<string, object> values, string name) =>
            saved.Refresh(Publish(library, name, values));

        // Publish only complete files. Never replace another preset with the same name.
        private string Publish(string folder, string name, Dictionary<string, object> values)
        {
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, name + ".json");
            if (File.Exists(target)) target = Path.Combine(folder, name + "-" + Guid.NewGuid().ToString("N")[..8] + ".json");
            var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
                {
                    json.WriteStartObject();
                    json.WriteString("format", Format);
                    foreach (var (key, value) in values)
                    {
                        switch (value)
                        {
                            case bool flag: json.WriteBoolean(key, flag); break;
                            case float number: json.WriteNumber(key, number); break;
                            default: json.WriteString(key, value.ToString()); break;
                        }
                    }
                    json.WriteEndObject();
                }
                Read(temp);
                File.Move(temp, target);
                return target;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private Dictionary<string, object> Read(string file)
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Expected a regular preset file.");
            using var stream = File.OpenRead(file);
            if (stream.Length > 128 * 1024) throw new InvalidDataException("Preset too large.");
            using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 2 });
            var result = new Dictionary<string, object>();
            bool format = false;
            var groups = new HashSet<Group> { Group.Personal };
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (property.Name == "format" && !format && property.Value.GetString() == Format)
                {
                    format = true;
                    continue;
                }
                if (!entries.TryGetValue(property.Name, out var entry) || result.ContainsKey(property.Name))
                    throw new InvalidDataException(property.Name);
                groups.Add(Category(entry));
                var type = entry.SettingType;
                var raw = property.Value;
                object value;
                if (type == typeof(bool)) value = raw.GetBoolean();
                else if (type == typeof(float) && raw.TryGetSingle(out float number) && float.IsFinite(number)) value = number;
                else if (type.IsEnum && raw.GetString() is string name && Enum.IsDefined(type, name)) value = Enum.Parse(type, name);
                else if (type == typeof(string) && Rgb.TryParse(raw.GetString(), out var color)) value = color.ToString();
                else throw new InvalidDataException(property.Name);
                if (entry.Description.AcceptableValues is AcceptableValueBase range && !range.IsValid(value))
                    throw new InvalidDataException(property.Name);
                result.Add(property.Name, value);
            }
            if (!format || result.Count != entries.Values.Count(e => groups.Contains(Category(e))))
                throw new InvalidDataException("Incomplete preset.");
            return result;
        }
    }
}

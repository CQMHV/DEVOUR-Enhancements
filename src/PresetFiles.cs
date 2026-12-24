// SPDX-License-Identifier: AGPL-3.0-only
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BepInEx.Configuration;
using Devour.ModSettingsMenu;
using Photon.Bolt;

namespace Devour.Enhancements;

internal sealed partial class Settings
{
    private readonly Func<string, string, Task<string>> chooseFile;
    private Task<string> pendingFile;
    private string exportStatus, refreshStatus;
    private byte[] snapshot;

    private void AddFileActions(PageBuilder page, string id)
    {
        bool Ready() => pendingFile == null;
        void Refresh()
        {
            int errors = builtIns.Refresh();
            SettingsMenu.RefreshPages(id, mod => BuildMenu(id, mod));
            refreshStatus = errors == 0 ? "preset.refreshed" : "preset.skipped";
        }
        page.AddAction(Text["preset.export"], () =>
        {
            exportStatus = null;
            try
            {
                Directory.CreateDirectory(builtIns.DirectoryPath);
                snapshot = ExportValues();
                pendingFile = chooseFile(builtIns.DirectoryPath, Text.Get("preset.export"));
            }
            catch (Exception e) { FileError(e); }
        }, () => exportStatus == null ? "" : Text.Get(exportStatus), Ready);
        page.AddAction(Text["preset.refresh"], () =>
        {
            try { Refresh(); }
            catch (Exception e) { refreshStatus = "preset.error"; Plugin.LogInfo(e.Message); }
        }, () => refreshStatus == null ? "" : Text.Get(refreshStatus), Ready);
        page.AddAction(Text["preset.folder"], () =>
        {
            try
            {
                Directory.CreateDirectory(builtIns.DirectoryPath);
                Process.Start(new ProcessStartInfo(builtIns.DirectoryPath) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception e) { FileError(e); }
        }, () => "", Ready);
    }

    private void FileError(Exception e)
    {
        exportStatus = "preset.error";
        Plugin.LogInfo($"Preset file: {e.Message}");
    }

    internal void PollPresetFile()
    {
        if (pendingFile?.IsCompleted != true) return;
        try
        {
            var path = pendingFile.GetAwaiter().GetResult();
            if (path == null) return;
            if (!Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select a JSON file.");
            WriteValues(path, snapshot);
            exportStatus = "preset.exported";
        }
        catch (Exception e) { FileError(e); }
        finally { pendingFile = null; snapshot = null; }
    }

    internal static void WriteValues(string path, byte[] data)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    internal byte[] ExportValues()
    {
        var data = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var o in Option.All)
        {
            if (o.Key is Key.Flight or Key.NoClip) continue;
            data.Add(o.Key.ToString(), o.Toggle ? Flag(o.Key) : MathF.Round(this[o.Key], 2));
        }
        bool guest = BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer && !BoltNetwork.IsServer;
        foreach (var (name, entry) in builtIns.FileEntries)
        {
            if (guest && entry.Definition.Section is ("Match" or "Environment")) continue;
            object value = builtIns.Current(entry).BoxedValue;
            if (value is Corner position) value = position.ToString();
            if (entry == bloodRange) value = BloodRange;
            data.Add(name, value is float number ? MathF.Round(number, 2) : value);
        }
        return JsonSerializer.SerializeToUtf8Bytes(data, new JsonSerializerOptions { WriteIndented = true });
    }

    private sealed partial class BuiltIns
    {
        internal string DirectoryPath { get; }

        internal int Refresh()
        {
            int errors = 0;
            var files = new List<Layer>();
            if (DirectoryPath != null)
            {
                try
                {
                    Directory.CreateDirectory(DirectoryPath);
                    foreach (string path in Directory.GetFiles(DirectoryPath, "*.json")
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                    {
                        try
                        {
                            string name = Path.GetFileNameWithoutExtension(path);
                            if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl) || name.Contains('<') || name.Contains('>'))
                                throw new InvalidDataException("Invalid preset name.");
                            var digest = SHA256.HashData(Encoding.UTF8.GetBytes(name.ToUpperInvariant()));
                            var id = "File-" + Convert.ToHexString(digest);
                            using var stream = File.OpenRead(path);
                            var profile = Parse(stream, id, name);
                            files.Add(LoadLayer(profile));
                        }
                        catch (Exception e)
                        {
                            errors++;
                            Plugin.LogInfo($"Skipping preset {path}: {e.Message}");
                        }
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Plugin.LogInfo($"Preset directory: {e.Message}");
                    if (layers.Any(l => l?.External == true)) return 1;
                    errors++;
                }
            }
            string previous = Selection.Value;
            layers.RemoveAll(l => l?.External == true);
            layers.AddRange(files);
            int next = layers.FindIndex(l => l?.Profile.Id == previous);
            if (next < 0) next = 0;
            if (index != next || next > 0 && layers[next].External) endTravel();
            index = next;
            if (next == 0 && previous != Custom) Selection.Value = Custom;
            return errors;
        }

        private Layer LoadLayer(BuiltIn profile)
        {
            string folder = Path.Combine(Path.GetDirectoryName(config.ConfigFilePath), "Devour.Enhancements", "Profiles");
            var store = new ConfigFile(Path.Combine(folder, profile.Id + ".cfg"), false)
                { SaveOnConfigSet = false, GenerateSettingDescriptions = false };
            var layer = BindLayer(profile, store, true);
            // BepInEx saves every entry. Compare with the last defaults so untouched settings
            // follow file edits, while personal changes survive within the new bounds.
            var defaults = store.Bind("Source", "Defaults", "", string.Empty);
            var prior = defaults.Value.Length == 0 ? new Dictionary<string, string>() :
                JsonSerializer.Deserialize<Dictionary<string, string>>(defaults.Value);
            var current = new Dictionary<string, string>();
            foreach (var entry in layer.Extras.Values.Concat(layer.Slots.Where(s => s?.Entry != null)
                .Select(s => (ConfigEntryBase)s.Entry)))
            {
                var def = entry.Definition;
                var key = def.Section[(profile.Id.Length + "Preset.".Length)..] + "." + def.Key;
                if (prior.TryGetValue(key, out var old) && old == entry.GetSerializedValue())
                    entry.BoxedValue = entry.DefaultValue;
                current.Add(key, TomlTypeConverter.ConvertToString(entry.DefaultValue, entry.SettingType));
            }
            defaults.Value = JsonSerializer.Serialize(current);
            store.SaveOnConfigSet = true;
            return layer;
        }
    }
}

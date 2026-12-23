// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.Enhancements;
using Devour.ModSettingsMenu;
using Photon.Bolt;
using System.Text.Json.Nodes;

internal static class PresetTests
{
    internal static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("DevourPresets-").FullName;
        var network = (BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, BoltNetwork.IsServer);
        try
        {
            BoltNetwork.IsRunning = false;
            var config = new ConfigFile { ConfigFilePath = Path.Combine(root, "devour.enhancements.cfg") };
            using var settings = new Settings(config);
            using var registration = settings.Register("preset.tests");
            var page = SettingsMenu.Mods.Single(m => m.Id == "preset.tests").Pages.Single(p => p.Title.Key == "preset.title");
            T Row<T>(string name) where T : Setting => (T)page.Items.Single(i => i.Label.Key == "preset." + name);
            var local = Row<PickerSetting>("local").Picker;
            var incoming = Row<PickerSetting>("file").Picker;
            var environment = Row<ToggleSetting>("environment");
            var rules = Row<ToggleSetting>("rules");
            var undo = Row<ActionSetting>("undo");
            var export = Row<ActionSetting>("export");
            void Save() => Row<ActionSetting>("save").Run();
            void Refresh() => Row<ActionSetting>("refresh").Run();
            var library = Path.Combine(root, "Devour.Enhancements", "Presets");
            var exchange = Path.Combine(library, "Exchange");
            var speed = (ConfigEntry<float>)config.Entries[("Movement", "StandingWalk")];
            var policy = (ConfigEntry<Policy>)config.Entries[("HostRules", "StandingWalk")];
            var boss = (ConfigEntry<float>)config.Entries[("Match", "BossSpeed")];
            var color = (ConfigEntry<string>)config.Entries[("IndicatorColors", "Items")];
            check(!local.CanApply && !incoming.CanBrowse && !export.Enabled && !undo.Enabled, "empty presets");
            speed.Value = 2;
            color.Value = "#123456";
            settings.Flip(Key.Flight);
            Save();
            string personal = Directory.GetFiles(library, "*.json").Single();
            var data = JsonNode.Parse(File.ReadAllText(personal)).AsObject();
            check(data["Movement.StandingWalk"].GetValue<float>() == 2 && !data.ContainsKey("HostRules.All") &&
                !data.ContainsKey("Environment.FreeOfferingPickup") && !data.ContainsKey("Match.BossSpeed") &&
                !data.ContainsKey("Movement.Flight"), "personal file excludes runtime and room data");
            settings.EndTravel();
            speed.Value = 3;
            boss.Value = .5f;
            policy.Value = Policy.Fixed;
            color.Value = "#FFFFFF";
            int saves = config.Saves;
            local.Apply();
            check(speed.Value == 2 && boss.Value == .5f && policy.Value == Policy.Fixed && color.Value == "#123456" &&
                config.Saves == saves + 1 && config.SaveOnConfigSet && !settings.Flag(Key.Flight), "batched personal apply");
            undo.Run();
            check(speed.Value == 3 && color.Value == "#FFFFFF" && !undo.Enabled, "one-step undo");
            config.FailSave = true;
            local.Apply();
            check(speed.Value == 3 && color.Value == "#FFFFFF" && !undo.Enabled && config.SaveOnConfigSet, "write failure rollback");
            config.FailSave = false;
            environment.Advance();
            rules.Advance();
            Save();
            check(local.CanBrowse && Directory.GetFiles(library, "*.json").Length == 2, "independent saves");
            boss.Value = 1;
            policy.Value = Policy.Free;
            BoltNetwork.IsRunning = true;
            BoltNetwork.IsServer = BoltNetwork.IsSinglePlayer = false;
            speed.Value = 4;
            local.Apply();
            check(speed.Value == 3 && boss.Value == 1 && policy.Value == Policy.Free, "guest cannot alter room settings");
            export.Run();
            check(!File.ReadAllText(Directory.GetFiles(exchange).Single()).Contains("HostRules."), "guest exports only local values");
            BoltNetwork.IsServer = true;
            local.Apply();
            check(boss.Value == .5f && policy.Value == Policy.Fixed, "host opt-in restores environment and room policies");
            export.Run();
            check(Directory.GetFiles(exchange).Length == 2 && incoming.CanBrowse, "export never overwrites a file");
            speed.Value = 1;
            incoming.Apply();
            check(speed.Value == 1 && Directory.GetFiles(library, "*.json").Length == 3, "import does not apply");
            local.Apply();
            check(speed.Value == 3, "imported preset is immediately selectable");
            local.Step(1);
            local.Step(-1);
            string broken = Path.Combine(exchange, "invalid.json");
            foreach (string path in Directory.GetFiles(exchange)) File.Delete(path);
            string original = File.ReadAllText(personal);
            foreach (string invalid in new[] { "{", "{}", original.Replace("Enhancements/1", "Enhancements/2"),
                original.Insert(1, "\"unexpected\":1,"), original.Insert(1, "\"Movement.StandingWalk\":1,"),
                original.Replace("#123456", "#XYZ000"), original.Replace("\"Movement.StandingWalk\": 2", "\"Movement.StandingWalk\": 500"),
                new string(' ', 131073) })
            {
                File.WriteAllText(broken, invalid);
                Refresh();
                incoming.Apply();
                check(incoming.CanApply && Directory.GetFiles(library, "*.json").Length == 3 &&
                    speed.Value == 3 && undo.Enabled, "invalid preset rejected without mutation");
            }
            undo.Run();
            check(speed.Value == 1, "failed imports preserve undo");
            foreach (bool withEnvironment in new[] { false, true })
            foreach (bool withRules in new[] { false, true })
            {
                environment.Reset();
                rules.Reset();
                if (withEnvironment) environment.Advance();
                if (withRules) rules.Advance();
                boss.Value = .5f;
                policy.Value = Policy.Fixed;
                Save();
                string filename = local.Display + ".json";
                var content = JsonNode.Parse(File.ReadAllText(Path.Combine(library, filename))).AsObject();
                check(content.ContainsKey("Match.BossSpeed") == withEnvironment &&
                    content.ContainsKey("Environment.FreeOfferingPickup") == withEnvironment &&
                    content.ContainsKey("HostRules.All") == withRules && content.ContainsKey("HostValues.StandingWalk") == withRules,
                    "save independent preset groups");
                boss.Value = 1;
                policy.Value = Policy.Free;
                local.Apply();
                check(boss.Value == (withEnvironment ? .5f : 1) && policy.Value == (withRules ? Policy.Fixed : Policy.Free),
                    "apply independent preset groups");
                export.Run();
                check(JsonNode.DeepEquals(content, JsonNode.Parse(File.ReadAllText(Path.Combine(exchange, incoming.Display + ".json")))),
                    "export selected groups");
            }
            rules.Reset();
            policy.Value = Policy.Free;
            boss.Value = 1;
            local.Apply();
            check(policy.Value == Policy.Free && boss.Value == .5f, "environment only from full preset");
            environment.Reset();
            rules.Advance();
            boss.Value = 1;
            local.Apply();
            check(policy.Value == Policy.Fixed && boss.Value == 1, "rules only from full preset");
            export.Run();
            var rulesOnly = File.ReadAllText(Path.Combine(exchange, incoming.Display + ".json"));
            check(rulesOnly.Contains("HostRules.All") && !rulesOnly.Contains("Match.BossSpeed"), "filtered export");
        }
        finally
        {
            (BoltNetwork.IsRunning, BoltNetwork.IsSinglePlayer, BoltNetwork.IsServer) = network;
            Directory.Delete(root, true);
        }
    }
}

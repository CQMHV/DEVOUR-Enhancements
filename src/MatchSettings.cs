// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.LocalizationAPI;
using Devour.ModSettingsMenu;
using Photon.Bolt;

namespace Devour.Enhancements;

internal sealed partial class Settings
{
    // Door permission is personal. Movement speeds belong to the simulation host.
    private ConfigEntry<bool> unlockDoors, preventOfferingEscape, freeOfferingPickup;
    internal bool FreeOfferingPickup => BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer && !BoltNetwork.IsServer
        ? remote != null && hostFreeOfferingPickup : freeOfferingPickup.Value;
    internal bool PreventOfferingEscape => preventOfferingEscape.Value;
    private ConfigEntry<float> bossSpeed, minionSpeed;
    internal bool UnlockDoors => unlockDoors.Value;
    internal float BossSpeed => NormalizeSpeed(bossSpeed.Value);
    internal float MinionSpeed => NormalizeSpeed(minionSpeed.Value);
    private const float Slowest = 0, Fastest = 3;
    private static float NormalizeSpeed(float speed) =>
        float.IsFinite(speed) ? Math.Clamp(speed, Slowest, Fastest) : 1;

    private void BindMatch(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        unlockDoors = config.Bind("Survival", "UnlockDoors", false, string.Empty);
        entries.Add((unlockDoors, Text["match.doors"]));
        preventOfferingEscape = config.Bind("Environment", "PreventOfferingEscape", false, string.Empty);
        entries.Add((preventOfferingEscape, Text["match.preventOfferingEscape"]));
        freeOfferingPickup = config.Bind("Environment", "FreeOfferingPickup", false, string.Empty);
        entries.Add((freeOfferingPickup, Text["match.freeOfferingPickup"]));
        bossSpeed = Speed("BossSpeed", "match.boss");
        minionSpeed = Speed("MinionSpeed", "match.minion");

        ConfigEntry<float> Speed(string key, string label)
        {
            var entry = config.Bind("Match", key, 1f, new ConfigDescription(string.Empty,
                new AcceptableValueRange<float>(Slowest, Fastest)));
            entries.Add((entry, Text.Bind("config.multiplier", Text[label])));
            return entry;
        }
    }

    private void AddEnvironment(PageBuilder page)
    {
        static bool Editable() => !BoltNetwork.IsRunning || BoltNetwork.IsSinglePlayer || BoltNetwork.IsServer;
        var locked = Text["rule.locked"];
        Slider("match.boss", bossSpeed);
        Slider("match.minion", minionSpeed);
        page.AddToggle(Text["match.preventOfferingEscape"], false, () => PreventOfferingEscape,
            value => { if (Editable()) preventOfferingEscape.Value = value; });
        page.ConfigureLast(null, Editable, locked);

        page.AddToggle(Text["match.freeOfferingPickup"], false, () => FreeOfferingPickup,
            value => { if (Editable()) freeOfferingPickup.Value = value; });
        page.ConfigureLast(null, Editable, locked);

        void Slider(string key, ConfigEntry<float> entry)
        {
            page.AddFormattedSlider(Text[key], Slowest, Fastest, .1f, 1, () => NormalizeSpeed(entry.Value),
                value => { if (Editable()) entry.Value = NormalizeSpeed(value); }, v => WithOriginal(MultiplierText(v), v, 1));
            page.ConfigureLast(null, Editable, locked);
        }
    }
}

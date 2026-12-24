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
        ? remote != null && hostFreeOfferingPickup : Local(freeOfferingPickup).Value;
    internal bool PreventOfferingEscape => Local(preventOfferingEscape).Value;
    private ConfigEntry<float> bossSpeed, minionSpeed;
    internal bool UnlockDoors => Local(unlockDoors).Value;
    internal float BossSpeed => NormalizeSpeed(Local(bossSpeed).Value);
    internal float MinionSpeed => NormalizeSpeed(Local(minionSpeed).Value);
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
        Slider("match.boss", bossSpeed);
        Slider("match.minion", minionSpeed);
        builtIns.Toggle(page, preventOfferingEscape, Text["match.preventOfferingEscape"], Editable);

        builtIns.Toggle(page, freeOfferingPickup, Text["match.freeOfferingPickup"], Editable, () => FreeOfferingPickup);

        void Slider(string key, ConfigEntry<float> entry)
        {
            builtIns.Slider(page, entry, Text[key], Slowest, Fastest, .1f, 1, () => NormalizeSpeed(Local(entry).Value),
                value => Local(entry).Value = NormalizeSpeed(value), format: v => WithOriginal(MultiplierText(v), v, 1),
                editable: Editable);
        }
    }
}

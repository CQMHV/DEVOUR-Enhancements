// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx.Configuration;
using Devour.LocalizationAPI;

namespace Devour.Enhancements;

internal sealed partial class Settings
{
    private ConfigEntry<bool> unlockDoors;
    internal bool UnlockDoors => unlockDoors.Value;
    private void BindMatch(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        unlockDoors = config.Bind("Survival", "UnlockDoors", false, string.Empty);
        entries.Add((unlockDoors, Text["match.doors"]));
    }
}

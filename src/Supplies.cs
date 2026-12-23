// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.Enhancements;

internal static class Supplies
{
    internal const int Unlimited = 21;
    internal const int MaxSlots = 10;
    internal static float Battery(float current, float next, float rate, bool firing) =>
        firing && next < current && rate != 1 ? current - (current - next) * rate : next;

    // NolanBehaviour.Update accumulates work with the rescuer's perks.
    // Under Pressure overrides Team Leader. Field Medic changes the duration.
    internal static float RescueRate(bool medic, bool leader, bool pressure) =>
        (pressure ? 2.5f : leader ? 2f : 1f) / (medic ? 1f : 3f);
}

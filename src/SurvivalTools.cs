using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using Photon.Bolt.Internal;
using UdpKit;
using UnityEngine;
using Object = UnityEngine.Object;
using Attribute = Opsive.UltimateCharacterController.Traits.Attribute;

namespace Devour.Enhancements;

internal static class SurvivalTools
{
    private static NolanBehaviour local;
    private static Survival match;
    private static Settings Settings => Plugin.Options;
    private static bool reported;
    private static nint updating;

    internal static void Install(Harmony hooks)
    {
        void Prefix(Type type, string method, string callback) =>
            hooks.Patch(AccessTools.DeclaredMethod(type, method), prefix: new HarmonyMethod(typeof(SurvivalTools), callback));
        Prefix(typeof(Attribute), "set_Value", nameof(ChangeAttribute));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(Attribute), "UpdateValue"),
            prefix: new HarmonyMethod(typeof(SurvivalTools), nameof(BeforeDrain)),
            finalizer: new HarmonyMethod(typeof(SurvivalTools), nameof(AfterDrain)));
        Prefix(typeof(NolanBehaviour), "OnPoisonDamage", nameof(AllowDamage));
    }

    internal static void Report(Exception e)
    {
        if (!reported) Plugin.LogError(e);
        reported = true;
    }

    private static bool AllowDamage(NolanBehaviour __instance, float __1) =>
        !local || __instance != local || !match || __1 <= 0 || !Settings.Flag(Key.Immunity);

    // Opsive schedules the next tick here. Adjust just this tick, leaving
    // the active perk and difficulty state intact even on an exception.
    private static void BeforeDrain(Attribute __instance, out float? __state)
    {
        __state = null;
        if (!local || !match || updating != 0 || local.batteryAttribute?.Pointer != __instance.Pointer ||
            __instance.AutoUpdateValueType != Attribute.AutoUpdateValue.Decrease || !local.IsFrying()) return;
        float rate = Settings[Key.Drain];
        if (rate == 1) return;
        __state = __instance.m_AutoUpdateAmount;
        updating = __instance.Pointer;
        __instance.m_AutoUpdateAmount *= rate;
    }

    private static void AfterDrain(Attribute __instance, float? __state)
    {
        if (!__state.HasValue) return;
        updating = 0;
        __instance.m_AutoUpdateAmount = __state.Value;
    }

    private static void ChangeAttribute(Attribute __instance, ref float __0)
    {
        if (!local || !match) return;
        try
        {
            if (updating != __instance.Pointer && local.batteryAttribute?.Pointer == __instance.Pointer)
            {
                float rate = Settings[Key.Drain];
                if (rate != 1 && __0 < __instance.Value)
                    __0 = Supplies.Battery(__instance.Value, __0, rate, local.IsFrying());
            }
            else if (local.poisonAttribute?.Pointer == __instance.Pointer && Settings.Flag(Key.Immunity)
                && __0 > __instance.Value) __0 = __instance.Value;
        }
        catch (Exception e) { Report(e); }
    }

    internal static void Reset()
    {
        local = null;
        match = null;
        reported = false;
        updating = 0;
    }

    internal static void Tick(NolanBehaviour player)
    {
        if (!BoltNetwork.IsRunning) { Reset(); return; }
        if (player) match = player.m_Survival;
        local = player;
    }
}

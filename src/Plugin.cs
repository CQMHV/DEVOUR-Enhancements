using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Devour.LocalizationAPI;
using Devour.ModSettingsMenu;
using HarmonyLib;
using Photon.Bolt;
using Opsive.UltimateCharacterController.Character;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

[BepInPlugin(Plugin.Id, "DEVOUR Enhancements", "0.1.0")]
[BepInDependency(LocalizationApi.PluginId, BepInDependency.DependencyFlags.HardDependency)]
[BepInDependency(SettingsMenu.PluginId, BepInDependency.DependencyFlags.HardDependency)]
[BepInProcess("DEVOUR.exe")]
public sealed class Plugin : BasePlugin
{
    internal const string Id = "devour.enhancements";
    private static ManualLogSource logger;
    private Driver driver;
    private IDisposable registration;
    private readonly Harmony harmony = new(Id);
    internal static Settings Options { get; private set; }
    internal static void LogError(Exception e) => logger.LogError(e);
    internal static void LogInfo(string message) => logger.LogInfo(message);

    public override void Load()
    {
        logger = Log;
        Options = new Settings(Config);
        try
        {
            registration = Options.Register(Id);
            driver = AddComponent<Driver>();
        }
        catch
        {
            registration?.Dispose();
            Options?.Dispose();
            harmony.UnpatchSelf();
            throw;
        }
    }

    public override bool Unload()
    {
        registration?.Dispose();
        Options?.Dispose();
        harmony.UnpatchSelf();
        if (driver) Object.Destroy(driver);
        return true;
    }
}

public sealed class Driver(IntPtr ptr) : MonoBehaviour(ptr)
{
    private bool stopped;

    private void Update()
    {
        if (stopped) return;
        Plugin.Options.PollRules(Time.unscaledTime);
    }

    private void OnDestroy()
    {
        if (stopped) return;
        stopped = true;
    }
}

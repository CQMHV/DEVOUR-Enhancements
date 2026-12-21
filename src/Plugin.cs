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
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CharacterLocomotion), "UpdateMotorThrottle", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(Player), nameof(Player.BeforeMotor)),
                finalizer: new HarmonyMethod(typeof(Player), nameof(Player.AfterMotor)));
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
    private Player player;
    private Beam beam;
    private bool stopped, beamFailed, playerFailed;

    private void Update()
    {
        if (stopped) return;
        Plugin.Options.PollRules(Time.unscaledTime);
        if (!playerFailed)
        {
            try
            {
                player ??= new Player(Plugin.Options);
                player.Tick();
            }
            catch (Exception e)
            {
                playerFailed = beamFailed = true;
                Plugin.LogError(e);
                beam?.Dispose();
                beam = null;
                player?.Release();
            }
        }
        if (!beamFailed)
        {
            try
            {
                beam ??= new Beam(player, Plugin.Options);
                beam.Restore();
            }
            catch (Exception e)
            {
                beamFailed = true;
                Plugin.LogError(e);
                beam?.Dispose();
                beam = null;
            }
        }
    }

    private void OnDestroy()
    {
        if (stopped) return;
        stopped = true;
        beam?.Dispose();
        player?.Release();
    }
}

// SPDX-License-Identifier: AGPL-3.0-only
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

[BepInPlugin(Plugin.Id, "DEVOUR Enhancements", "1.3.0")]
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
            harmony.Patch(AccessTools.DeclaredMethod(typeof(BehaviorDesigner.Runtime.Tasks.PlayersFocusingMeWait),
                "OnUpdate", Type.EmptyTypes), postfix: new HarmonyMethod(typeof(ProgressSource), nameof(ProgressSource.AfterFocusTick)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ManorLumpController._WaitToKnockout_d__68),
                "MoveNext", Type.EmptyTypes), postfix: new HarmonyMethod(typeof(ProgressSource), nameof(ProgressSource.AfterLumpTick)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(UdpKit.Platform.Photon.PhotonPoller),
                "OnEvent", [typeof(ExitGames.Client.Photon.EventData)]),
                postfix: new HarmonyMethod(typeof(SnapshotEvents), nameof(SnapshotEvents.OnEvent)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(UnityEngine.Rendering.PostProcessing.PostProcessLayer),
                "RenderBuiltins", [typeof(UnityEngine.Rendering.PostProcessing.PostProcessRenderContext), typeof(bool), typeof(int), typeof(int)]),
                prefix: new HarmonyMethod(typeof(Effects), nameof(Effects.BeforeBuiltins)),
                finalizer: new HarmonyMethod(typeof(Effects), nameof(Effects.AfterBuiltins)));
            var blurCheck = new HarmonyMethod(typeof(Effects), nameof(Effects.AfterBlurCheck));
            foreach (var type in new[] { typeof(UnityEngine.Rendering.PostProcessing.DepthOfField),
                typeof(UnityEngine.Rendering.PostProcessing.MotionBlur) })
                harmony.Patch(AccessTools.DeclaredMethod(type, "IsEnabledAndSupported",
                    [typeof(UnityEngine.Rendering.PostProcessing.PostProcessRenderContext)]), postfix: blurCheck);
            SurvivalTools.Install(harmony);
            PerkLoadout.Install(harmony);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(LockedInteractable), "CanInteract", [typeof(GameObject)]),
                postfix: new HarmonyMethod(typeof(SurvivalTools), nameof(SurvivalTools.CheckDoor)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(LockedFeedbackInteractable), "CanInteract", [typeof(GameObject)]),
                postfix: new HarmonyMethod(typeof(SurvivalTools), nameof(SurvivalTools.CheckLockedFeedback)));
            MatchSpeed.Install(harmony);
            NavigationDiagnostics.Install(harmony);
            NavigationVision.Install(harmony);
            TrackLifetimes();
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

    private void TrackLifetimes()
    {
        // Observe the original transitions without changing returns, timers or network state.
        var end = new HarmonyMethod(typeof(EntityLife), nameof(EntityLife.End));
        var begin = new HarmonyMethod(typeof(EntityLife), nameof(EntityLife.Begin));
        Type[] basic = [typeof(BoarBehaviour), typeof(CrowBehaviour), typeof(GhostBehaviour),
            typeof(MonkeyBehaviour), typeof(SpiderBehaviour), typeof(CorpseBehaviour),
            typeof(PurgatoryCorpseBehaviour), typeof(PurgatoryGhostBehaviour)];
        foreach (var type in basic)
        {
            harmony.Patch(AccessTools.DeclaredMethod(type, "Die"), postfix: end);
            harmony.Patch(AccessTools.DeclaredMethod(type, "Despawn"), postfix: end);
            harmony.Patch(AccessTools.DeclaredMethod(type, "Awake"), postfix: begin);
            if (type == typeof(PurgatoryCorpseBehaviour) || type == typeof(PurgatoryGhostBehaviour)) continue;
            harmony.Patch(AccessTools.DeclaredMethod(type, "Attached"), postfix: begin);
            if (type == typeof(BoarBehaviour) || type == typeof(MonkeyBehaviour))
                harmony.Patch(AccessTools.DeclaredMethod(type, "Spawn"), postfix: begin);
            if (type != typeof(CorpseBehaviour))
                harmony.Patch(AccessTools.DeclaredMethod(type, "Respawn"), postfix: begin);
        }
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CorpseBehaviour), "OnDeath"), postfix: end);
        var demon = typeof(SurvivalDemonBehaviour);
        harmony.Patch(AccessTools.DeclaredMethod(demon, "OnDemonKill"), postfix: end);
        harmony.Patch(AccessTools.DeclaredMethod(demon, "Despawn"), postfix: end);
        harmony.Patch(AccessTools.DeclaredMethod(demon, "Spawn"), postfix: begin);
        harmony.Patch(AccessTools.DeclaredMethod(demon, "Attached"), postfix: begin);
    }

    public override bool Unload()
    {
        registration?.Dispose();
        Options?.Dispose();
        harmony.UnpatchSelf();
        EntityLife.Clear();
        if (driver) Object.Destroy(driver);
        return true;
    }
}

public sealed class Driver(IntPtr ptr) : MonoBehaviour(ptr)
{
    private Player player;
    private Beam beam;
    private ItemHighlights items;
    private ActorHighlights actors;
    private Effects effects;
    private TonePass tone;
    private bool toneFailed;
    private ProgressHud progress;
    private NavigationHud navigation;
    private bool navigationFailed;
    private bool stopped, effectsFailed, beamFailed, playerFailed, itemsFailed, actorsFailed, progressFailed;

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
                items?.Dispose();
                items = null;
                actors?.Dispose();
                actors = null;
                player?.Release();
            }
        }
        try { PerkLoadout.Tick(player?.Owner, Plugin.Options); }
        catch (Exception e) { SurvivalTools.Report(e); }
        try { SurvivalTools.Tick(player?.Owner); }
        catch (Exception e) { SurvivalTools.Report(e); }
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
        if (!playerFailed && !itemsFailed)
        {
            try
            {
                if (Plugin.Options.AnyItems && player.Owner)
                {
                    items ??= new ItemHighlights(player, Plugin.Options);
                    items.Restore();
                }
                else if (items != null)
                {
                    items.Dispose();
                    items = null;
                }
            }
            catch (Exception e)
            {
                itemsFailed = true;
                Plugin.LogError(e);
                items?.Dispose();
                items = null;
            }
        }
        if (!playerFailed && !actorsFailed)
        {
            try
            {
                if (Plugin.Options.AnyActors && player.Owner)
                {
                    actors ??= new ActorHighlights(player, Plugin.Options);
                    actors.Restore();
                }
                else if (actors != null)
                {
                    actors.Dispose();
                    actors = null;
                }
            }
            catch (Exception e)
            {
                actorsFailed = true;
                Plugin.LogError(e);
                actors?.Dispose();
                actors = null;
            }
        }
        if (!navigationFailed)
        {
            try
            {
                bool serving = (navigation != null || player?.Owner) && BoltNetwork.IsRunning &&
                    BoltNetwork.IsServer && !BoltNetwork.IsSinglePlayer;
                if (!playerFailed && (serving || player.Owner && (Plugin.Options.CenterAllowed || Plugin.Options.Flag(Key.Compass) ||
                    Plugin.Options.Flag(Key.Radar) || Plugin.Options.Pings || Plugin.Options.SceneEnabled)))
                {
                    navigation ??= new NavigationHud(player, Plugin.Options);
                    navigation.Tick();
                }
                else if (navigation != null)
                {
                    navigation.Dispose();
                    navigation = null;
                }
            }
            catch (Exception e)
            {
                navigationFailed = true;
                Plugin.LogError(e);
                navigation?.Dispose();
                navigation = null;
            }
        }
        if (!progressFailed)
        {
            try
            {
                // Guests also report their injury while their own HUD is off.
                bool serving = BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer &&
                    (player?.Owner || (progress != null && BoltNetwork.IsServer));
                bool show = !playerFailed && (serving || (player.Owner && Plugin.Options.AnyProgress));
                if (progress != null && (!show || (!serving && progress.Owner != player.Owner)))
                {
                    progress.Dispose();
                    progress = null;
                }
                if (show)
                {
                    progress ??= new ProgressHud(player, Plugin.Options);
                    progress.Tick();
                }
            }
            catch (Exception e)
            {
                progressFailed = true;
                Plugin.LogError(e);
                progress?.Dispose();
                progress = null;
            }
        }
        if (!toneFailed)
        {
            try
            {
                if (Plugin.Options.AnyTone)
                {
                    tone ??= new TonePass(player, Plugin.Options);
                    tone.Restore();
                }
                else if (tone != null)
                {
                    tone.Dispose();
                    tone = null;
                }
            }
            catch (Exception e)
            {
                toneFailed = true;
                Plugin.LogError(e);
                tone?.Dispose();
                tone = null;
            }
        }
        if (!effectsFailed)
        {
            try
            {
                if (Plugin.Options.AnyEffects)
                {
                    effects ??= new Effects(player, Plugin.Options);
                    effects.Restore();
                }
                else
                {
                    effects?.Dispose();
                    effects = null;
                }
            }
            catch (Exception e)
            {
                effectsFailed = true;
                Plugin.LogError(e);
                effects?.Dispose();
                effects = null;
            }
        }
    }

    private void OnDestroy()
    {
        if (stopped) return;
        stopped = true;
        tone?.Dispose();
        PerkLoadout.Clear();
        SurvivalTools.Reset();
        progress?.Dispose();
        navigation?.Dispose();
        actors?.Dispose();
        items?.Dispose();
        beam?.Dispose();
        effects?.Dispose();
        player?.Release();
    }
}

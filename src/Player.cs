// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using MotorPreset = Opsive.UltimateCharacterController.StateSystem.State;
using StateManager = Opsive.UltimateCharacterController.StateSystem.StateManager;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Opsive.UltimateCharacterController.Character;
using Opsive.UltimateCharacterController.Character.Abilities;
using Controller = Opsive.UltimateCharacterController.Camera.CameraController;

namespace Devour.Enhancements;

internal sealed partial class Player(Settings settings)
{
    private UltimateCharacterLocomotion motor;
    private Jump jump;
    private static Player active;
    private CharacterLoader binding;
    private bool applying;
    private Override<float> force;
    private readonly List<(MotorPreset Target, Il2CppReferenceArray<MotorPreset> Original)> blocked = new();
    private bool slowImmune;
    private BeingHeld movableGrip;
    private bool originalInput, originalCenter;

    // Keep the native ability, hit feedback and host timer running. Only the
    // local positional input gate and automatic pull belong to this override.
    private void SetGripMovement(BeingHeld grip)
    {
        if (movableGrip?.Pointer == grip?.Pointer) return;
        if (movableGrip != null)
        {
            movableGrip.AllowPositionalInput = originalInput;
            movableGrip.CenterPlayerOnHeldBy = originalCenter;
        }
        movableGrip = grip;
        if (grip == null) return;
        originalInput = grip.AllowPositionalInput;
        originalCenter = grip.CenterPlayerOnHeldBy;
        grip.AllowPositionalInput = true;
        grip.CenterPlayerOnHeldBy = false;
    }

    // Block only the locomotion presets. Keep native activation and expiry intact,
    // including FreezerRoom's role as a blocker of other movement states.
    private void SetSlowImmunity(bool enabled)
    {
        if (enabled == slowImmune) return;
        if (enabled)
        {
            var states = motor.States;
            if (states == null || states.Length == 0) return;
            var blocker = new MotorPreset { m_Active = true };
            slowImmune = true;
            foreach (var state in states)
            {
                if (state?.Name is not ("Poison" or "PerkImmunePoison" or "FreezerRoom")) continue;
                var original = state.m_BlockStates;
                int count = original?.Length ?? 0;
                var updated = new Il2CppReferenceArray<MotorPreset>(count + 1);
                for (int i = 0; i < count; i++) updated[i] = original[i];
                updated[count] = blocker;
                blocked.Add((state, original));
                state.m_BlockStates = updated;
            }
        }
        else
        {
            slowImmune = false;
            foreach (var entry in blocked) entry.Target.m_BlockStates = entry.Original;
        }
        try
        {
            // Re-evaluate active presets immediately if toggled during a slowdown.
            if (motor)
                foreach (var entry in blocked)
                    if (entry.Target.Active)
                    {
                        StateManager.Instance.CombineStates(entry.Target, true, motor.States);
                        break;
                    }
        }
        finally
        {
            if (!enabled) blocked.Clear();
        }
    }
    public NolanBehaviour Owner { get; private set; }
    public Camera Camera { get; private set; }
    // A downed player still has a viewpoint, even when they cannot act.
    internal bool CanDisplayIndicators => Owner && Owner.isActiveAndEnabled &&
        Owner.purgatoryState?.Active != true && !Owner.IsBeingCarried() && !Owner.jumpScareActive;

    internal EntityIndex Entities { get; } = new();

    public void Tick()
    {
        var camera = Camera.main;
        var controller = camera && !camera.stereoEnabled ? camera.GetComponent<Controller>() : null;
        var character = controller && controller.isActiveAndEnabled ? controller.Character : null;
        var loader = character ? character.GetComponent<CharacterLoader>() : null;
        var player = loader ? loader.behaviour : null;
        if (!player || !player.isActiveAndEnabled || !Local(loader))
        {
            Release();
            return;
        }
        var next = player.locomotion;
        if (Owner != player || next != motor)
        {
            Release();
            Owner = player;
            motor = next;
        }
        Camera = camera;
        binding = loader;
        if (!motor) return;
        active = this;
        UpdateTravel();
        bool ignoreSlow = settings.Flag(Key.SlowImmunity);
        SetSlowImmunity(ignoreSlow);
        SetGripMovement(ignoreSlow && player.m_numDemonsHoldingPlayer > 0 && player.IsBeingHeld()
            ? player.m_beingHeldAbility : null);
        if (jump == null && settings[Key.Jump] != 1 && motor.Abilities is { } abilities)
            foreach (var ability in abilities)
                if (ability?.TryCast<Jump>() is { } found) { jump = found; break; }
        if (jump == null) return;
        float current = jump.Force;
        float desired = force.Set(current, force.Base(current) * settings[Key.Jump]);
        if (desired != current) jump.Force = desired;
    }

    private static bool Local(CharacterLoader loader)
    {
        var entity = loader ? loader.entity : null;
        // An owner without delegated control can have HasControl == false.
        return entity && entity.IsAttached &&
            Rules.Local(entity.HasControl, entity.IsOwner, entity.IsControlled);
    }

    internal struct MotorState
    {
        public Player Player;
        public Vector3 Ground, Air;
        public bool GroundChanged, AirChanged;
    }

    internal static void BeforeMotor(CharacterLocomotion __instance, out MotorState __state)
    {
        __state = default;
        var p = active;
        if (p == null || p.applying || !__instance || __instance != p.motor) return;
        try
        {
            var owner = p.Owner;
            if (!owner || !owner.isActiveAndEnabled || !Local(p.binding) ||
                p.binding.behaviour != owner || owner.locomotion != __instance) return;
            var ground = p.GroundMultiplier(owner);
            var air = p.AirMultiplier;
            if (ground == 1 && air == 1) return;
            p.applying = true;
            __state.Player = p;
            if (ground != 1)
            {
                __state.Ground = __instance.MotorAcceleration;
                __state.GroundChanged = true;
                __instance.MotorAcceleration = __state.Ground * ground;
            }
            if (air != 1)
            {
                __state.Air = __instance.MotorAirborneAcceleration;
                __state.AirChanged = true;
                __instance.MotorAirborneAcceleration = __state.Air * air;
            }
        }
        catch (Exception e)
        {
            AfterMotor(__instance, ref __state);
            Plugin.LogError(e);
        }
    }

    private float AirMultiplier => settings[Key.Air];

    private float GroundMultiplier(NolanBehaviour owner)
    {
        if (owner.purgatoryState?.Active != true)
        {
            if (owner.IsCrawling()) return HeldSpeed(owner, Key.CrawlSpeed, Key.CrawlSprint);
            if (owner.IsInVent()) return HeldSpeed(owner, Key.VentSpeed, Key.VentSprint);
        }
        if (owner.heightChangeAbility?.IsActive == true) return HeldSpeed(owner, Key.Crouch, Key.CrouchSprint);
        // SpeedChange already doubles movement input. Apply only the relative correction.
        float speed = settings[Key.StandingWalk];
        return owner.speedChangeAbility?.IsActive == true
            ? speed * (settings[Key.StandingSprint] / Rules.NativeSprintFactor) : speed;
    }

    // These postures disable the native SpeedChange ability. Read the bound
    // action directly without enabling the ability or changing the posture.
    private float HeldSpeed(NolanBehaviour owner, Key movement, Key sprint)
    {
        float speed = settings[movement];
        float factor = settings[sprint];
        return factor != 1 && owner.devourInput && owner.devourInput.GetButton("Change Speeds")
            ? speed * factor : speed;
    }

    // Harmony finalizer also runs when the original calculation throws.
    internal static void AfterMotor(CharacterLocomotion __instance, ref MotorState __state)
    {
        var p = __state.Player;
        if (p == null) return;
        try
        {
            if (!__instance) return;
            try
            {
                if (__state.GroundChanged) __instance.MotorAcceleration = __state.Ground;
            }
            finally
            {
                if (__state.AirChanged) __instance.MotorAirborneAcceleration = __state.Air;
            }
        }
        finally
        {
            p.applying = false;
            __state = default;
        }
    }

    public void Release()
    {
        EndTravel();
        if (active == this) active = null;
        SetGripMovement(null);
        SetSlowImmunity(false);
        binding = null;
        Entities.Clear();
        if (motor && jump != null)
        {
            float current = jump.Force;
            float original = force.Release(current);
            if (original != current) jump.Force = original;
        }
        force = default;
        Owner = null;
        Camera = null;
        motor = null;
        jump = null;
    }
}

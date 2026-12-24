// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Opsive.UltimateCharacterController.Character;
using Opsive.UltimateCharacterController.Character.Abilities;
using UnityEngine;

namespace Devour.Enhancements;

internal sealed partial class Player
{
    private readonly SupplyLabel travelHud = new(true);
    private Il2CppReferenceArray<Collider> overlaps;
    private Vector3? groundedPoint, lastClear;
    private bool flight, noClip, flightStep, returning;
    private Survival match;

    private bool Controllable => motor && Camera && Local(binding) && binding.behaviour == Owner &&
        ProgressSource.Ready(Owner) && Owner.locomotion == motor && Owner.m_Survival &&
        !Owner.IsHiding() && !Owner.m_Survival.m_endingPlaying &&
        ViewContext.Resolve(Camera, Owner.m_Survival, Owner).Kind == ShotKind.Gameplay;

    private bool ReadingInput => Application.isFocused && Owner.gameUI && !Owner.gameUI.UIOpen() &&
        !Owner.gameUI.EmotesIsOpen() && !Owner.gameUI.isVoteActive && !Owner.emoteStateActive;

    internal static bool CanTravel => active?.Controllable == true;
    internal static bool CanReturn => active?.groundedPoint != null && active.Controllable;
    internal static void ReturnToSafety()
    {
        if (CanReturn) active.returning = true;
    }

    private void EndTravel()
    {
        settings.EndTravel();
        flight = noClip = returning = false;
        groundedPoint = lastClear = null;
        match = null;
        travelHud.Clear();
    }

    private void UpdateTravel()
    {
        if (match is not null && match != Owner.m_Survival) { EndTravel(); return; }
        bool flyKey = Input.GetKeyDown(KeyCode.F6), wallKey = Input.GetKeyDown(KeyCode.F7);
        bool reset = Input.GetKeyDown(KeyCode.F8);
        if (!flight && !noClip && !groundedPoint.HasValue && !flyKey && !wallKey &&
            !settings.Flying && !settings.Clipping) return;
        if (!Controllable) { EndTravel(); return; }
        match = Owner.m_Survival;
        bool input = ReadingInput;
        if (input && flyKey) settings.SetFlight(!settings.Flying);
        if (input && wallKey) settings.SetNoClip(!settings.Clipping);
        if ((returning || reset && input) && groundedPoint is { } point)
        {
            returning = false;
            if (ClearAt(point) && HasFloor(point))
            {
                motor.SetPosition(point, true);
                EndTravel();
                return;
            }
        }

        bool fly = settings.Flying, clip = settings.Clipping;
        var here = Owner.transform.position;
        bool clear = ClearAt(here);
        bool grounded = clear && motor.Grounded && HasFloor(here);
        if (clear)
        {
            lastClear = here;
            if (grounded) groundedPoint = here;
        }
        if (noClip && (!clip || flight && !fly) && !clear) ExitSolid(here);
        if (clip && !lastClear.HasValue) clip = false;
        flight = fly;
        noClip = clip;
        if (!flight && !noClip)
        {
            travelHud.Clear();
            if (grounded || !groundedPoint.HasValue) EndTravel();
            return;
        }
        if (!input) { travelHud.Clear(); return; }
        string label = flight ? "↑ " + Settings.TravelCaption(true) : "";
        if (noClip) label += "  » " + Settings.TravelCaption(false);
        travelHud.Show(Owner, label);
    }

    private bool HasFloor(Vector3 position) =>
        Physics.Raycast(position + new Vector3(0, .12f, 0), new Vector3(0, -1, 0), .32f,
            motor.m_CharacterLayerManager.SolidObjectLayers.value, QueryTriggerInteraction.Ignore);

    private bool ClearAt(Vector3 position)
    {
        var body = Owner.GetCapsuleCollider();
        if (!body || !motor.m_CharacterLayerManager) return false;
        var bounds = body.bounds;
        float radius = Math.Max(bounds.size.x, bounds.size.z) * .5f;
        if (radius <= .02f || bounds.size.y <= .04f) return false;
        var center = bounds.center + (position - Owner.transform.position);
        var axis = new Vector3(0, Math.Max(0, bounds.size.y * .5f - radius), 0);
        overlaps ??= new Il2CppReferenceArray<Collider>(32);
        int count = Physics.OverlapCapsuleNonAlloc(center - axis, center + axis, radius - .02f,
            overlaps, motor.m_CharacterLayerManager.SolidObjectLayers.value, QueryTriggerInteraction.Ignore);
        if (count == overlaps.Length) return false;
        for (int i = 0; i < count; i++)
            if (overlaps[i] && !overlaps[i].transform.IsChildOf(Owner.transform)) return false;
        return true;
    }

    private void ExitSolid(Vector3 here)
    {
        for (int ring = 1; ring <= 5; ring++)
            for (int i = 0; i < 10; i++)
            {
                float angle = i * MathF.PI / 4;
                var direction = i < 8 ? new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) :
                    new Vector3(0, i == 8 ? 1 : -1, 0);
                var candidate = here + direction * (.4f * ring);
                if (!ClearAt(candidate)) continue;
                motor.SetPosition(candidate, true);
                return;
            }
        if (lastClear is { } previous && ClearAt(previous)) motor.SetPosition(previous, true);
        else if (groundedPoint is { } ground && ClearAt(ground) && HasFloor(ground)) motor.SetPosition(ground, true);
    }

    internal struct TravelStep
    {
        internal Player Player;
        internal bool Gravity, Stick, Horizontal, Vertical;
    }

    internal static bool AllowPosture(Ability __instance) =>
        active is not { flight: true } p || __instance.m_CharacterLocomotion != p.motor || !p.Controllable;

    internal static void BeginTravelStep(CharacterLocomotion __instance, out TravelStep __state)
    {
        __state = default;
        var p = active;
        if (p == null || !p.flight && !p.noClip || __instance != p.motor || !p.Controllable) return;
        __state = new TravelStep { Player = p, Gravity = __instance.m_UseGravity, Stick = __instance.m_StickToGround,
            Horizontal = __instance.m_DetectHorizontalCollisions, Vertical = __instance.m_DetectVerticalCollisions };
        p.flightStep = p.flight;
        if (p.flight)
        {
            __instance.m_UseGravity = false;
            __instance.m_StickToGround = false;
            __instance.GravityAmount = 0;
        }
        if (p.noClip)
        {
            __instance.m_DetectHorizontalCollisions = false;
            if (p.flight) __instance.m_DetectVerticalCollisions = false;
        }
    }

    internal static void EndTravelStep(CharacterLocomotion __instance, ref TravelStep __state)
    {
        if (__state.Player == null) return;
        __state.Player.flightStep = false;
        if (__instance)
        {
            __instance.m_UseGravity = __state.Gravity;
            __instance.m_StickToGround = __state.Stick;
            __instance.m_DetectHorizontalCollisions = __state.Horizontal;
            __instance.m_DetectVerticalCollisions = __state.Vertical;
        }
        __state = default;
    }

    internal static bool ApplyFlight(CharacterLocomotion motor)
    {
        if (active is not { flightStep: true } p || motor != p.motor) return false;
        motor.MotorThrottle = default;
        motor.MoveDirection = p.FlightDirection();
        return true;
    }

    private Vector3 FlightDirection()
    {
        var input = Owner.devourInput;
        var handler = Owner.locomotionHandler;
        if (!ReadingInput || !input || !handler || motor.MotorDamping <= 0) return default;
        var look = Camera.transform.forward;
        float horizontal = MathF.Sqrt(look.x * look.x + look.z * look.z);
        var flat = horizontal > .0001f ? new Vector3(look.x / horizontal, 0, look.z / horizontal) :
            Owner.transform.forward;
        var forward = settings.Flag(Key.FlyLook) ? look : flat;
        var direction = forward * input.GetAxisRaw(handler.ForwardInputName) +
            new Vector3(flat.z, 0, -flat.x) * input.GetAxisRaw(handler.HorizontalInputName);
        direction.y += (Input.GetKey(KeyCode.Space) ? 1 : 0) -
            (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ? 1 : 0);
        float magnitude = Math.Max(1, MathF.Sqrt(direction.sqrMagnitude));
        // Steady straight-line throttle at unit input, before ground speed modifiers.
        float step = 6 * motor.MotorAcceleration.z / motor.MotorDamping * motor.TimeScale * Time.deltaTime;
        float gain = settings[Key.FlySpeed] * (input.GetButton("Change Speeds") ? settings[Key.FlySprint] : 1);
        direction.y *= settings[Key.FlyVertical];
        return direction * (gain * step / magnitude);
    }
}

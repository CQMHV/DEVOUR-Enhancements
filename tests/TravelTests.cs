// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using Devour.ModSettingsMenu;
using Opsive.UltimateCharacterController.Character;
using Opsive.UltimateCharacterController.Character.Abilities;
using UnityEngine;
using Controller = Opsive.UltimateCharacterController.Camera.CameraController;

internal static class TravelTests
{
    public static void Run(Settings settings, Mod mod, Action<bool, string> check)
    {
        var previous = Camera.main;
        var owner = new NolanBehaviour { gameUI = SupplyTests.Interface(), m_Survival = new() };
        var entity = new Photon.Bolt.BoltEntity { IsAttached = true, HasControl = true };
        var loader = new CharacterLoader { behaviour = owner, entity = entity };
        var controller = new Controller { Character = new UnityEngine.Object { Component = loader } };
        var camera = Camera.main = new Camera { Component = controller };
        var player = new Player(settings);
        var motor = owner.locomotion;
        var input = owner.devourInput;
        motor.MotorAcceleration = new Vector3(1, 0, 1);
        void Frame(KeyCode key = KeyCode.None)
        {
            Input.Digit = key;
            owner.Body.bounds = new(owner.transform.position + new Vector3(0, 1, 0), new Vector3(.6f, 2, .6f));
            player.Tick();
            Input.Digit = KeyCode.None;
        }
        void Step(bool fly, bool clip, Vector3 expected, KeyCode button = KeyCode.None)
        {
            Input.Digit = button;
            motor.MoveDirection = new Vector3(1, 1, 1);
            Player.BeginTravelStep(motor, out var state);
            try
            {
                check(motor.m_UseGravity == !fly && motor.m_StickToGround == !fly &&
                    motor.m_DetectHorizontalCollisions == !clip && motor.m_DetectVerticalCollisions == !(fly && clip),
                    "travel collision flags");
                MatchSpeed.BeforeCollision(motor);
                check((motor.MoveDirection - expected).sqrMagnitude < .000001f, "travel step " + expected);
            }
            finally { Player.EndTravelStep(motor, ref state); Input.Digit = KeyCode.None; }
            check(motor.m_UseGravity && motor.m_StickToGround && motor.m_DetectHorizontalCollisions &&
                motor.m_DetectVerticalCollisions && !Player.ApplyFlight(motor), "travel step restored");
        }
        var page = mod.Pages.Single(p => p.Title.Key == "page.movement").Items.OfType<SubpageSetting>().Single().Child;
        var fly = page.Items.OfType<ToggleSetting>().Single(t => t.Label.Key == "flight.start");
        var clip = page.Items.OfType<ToggleSetting>().Single(t => t.Label.Key == "noclip.start");
        Frame();
        check(!fly.Editable && !clip.Editable, "start controls disabled without permission");
        Step(false, false, new(1, 1, 1));
        Frame(KeyCode.F6);
        Frame(KeyCode.F7);
        check(!settings.Flying && !settings.Clipping, "disabled permissions block both keys");
        settings.Flip(Key.AllowFlight);
        settings.Flip(Key.AllowNoClip);
        Frame();
        check(!settings.Flying && !settings.Clipping, "granting permissions never activates modes");
        check(fly.Editable && clip.Editable, "allow switches unlock start controls");
        var granted = settings.ExportValues();
        fly.Advance();
        clip.Advance();
        check(settings.ExportValues().SequenceEqual(granted), "active modes excluded from exported settings");
        Frame();
        Step(true, true, default);
        settings.Flip(Key.AllowFlight);
        check(!settings.Flying && settings.Clipping, "independent flight revocation");
        settings.Flip(Key.AllowNoClip);
        settings.Flip(Key.AllowFlight);
        settings.Flip(Key.AllowNoClip);
        Frame();
        check(!settings.Flying && !settings.Clipping, "restoring permission does not resume");
        Frame(KeyCode.F6);
        Step(true, false, default);
        fly.Advance();
        check(!settings.Flying, "menu toggles off a keyboard-started flight");
        fly.Advance();
        check(Player.CanReturn && !Player.AllowPosture(new Jump { m_CharacterLocomotion = motor }) &&
            Player.AllowPosture(new Jump { m_CharacterLocomotion = new() }), "local flight only");
        Step(true, false, new(0, .12f, 0), KeyCode.Space);
        Step(true, false, new(0, -.12f, 0), KeyCode.LeftControl);
        input.Axis = new(0, 1);
        camera.transform.forward = new(0, .6f, .8f);
        Step(true, false, new(0, 0, .12f));
        settings.Flip(Key.FlyLook);
        input.SprintHeld = true;
        Step(true, false, new(0, .144f, .192f));
        settings.Flip(Key.FlyLook);
        owner.gameUI.Open = true;
        Frame(KeyCode.F7);
        Step(true, false, default);
        owner.gameUI.Open = false;
        Frame(KeyCode.F7);
        Step(true, true, new(0, 0, .24f));
        var other = new UltimateCharacterLocomotion();
        Player.BeginTravelStep(other, out var remote);
        check(remote.Player == null && !Player.ApplyFlight(other), "other motor not touched");
        motor.Grounded = false;
        owner.transform.position = new(2, 3, 4);
        var obstacle = new Collider();
        Physics.Solid = p => p.x == 0 ? obstacle : null;
        Frame(KeyCode.F8);
        check(!motor.Destination.HasValue && settings.Flying, "F8 rejects an obstructed return");
        Physics.Solid = null;
        Physics.Floor = false;
        Frame(KeyCode.F8);
        check(!motor.Destination.HasValue && settings.Flying, "F8 rejects missing ground");
        Physics.Floor = true;
        Frame(KeyCode.F8);
        check(motor.Destination == default(Vector3) && !settings.Flying && !settings.Clipping,
            "F8 uses the last grounded location");
        motor.Grounded = true;
        Frame(KeyCode.F7);
        Step(false, true, new(1, 1, 1));
        var wall = new Collider();
        Physics.Solid = p => p.x < 2.3f ? wall : null;
        Frame(KeyCode.F7);
        check(motor.Destination?.x == 2.4f, "leave wall at a nearby open capsule");
        Physics.Solid = null;
        Frame(KeyCode.F6);
        owner.Held = true;
        Step(false, false, new(1, 1, 1));
        Frame();
        check(!settings.Flying && !Player.CanReturn, "grip clears travel");
        owner.Held = false;
        Frame(KeyCode.F6);
        owner.m_Survival = new();
        Frame(KeyCode.F8);
        check(!Player.CanReturn && !settings.Flying && motor.Destination?.x == 2.4f,
            "scene transition discards the previous return point");
        Frame(KeyCode.F6);
        owner.crawlAbility.IsActive = true;
        Frame();
        check(!settings.Flying && !Player.CanReturn, "downed cancels flight");
        owner.crawlAbility.IsActive = false;
        Frame(KeyCode.F6);
        entity.HasControl = false;
        Step(false, false, new(1, 1, 1));
        Frame();
        check(!settings.Flying && !player.Owner, "control loss releases travel");
        check(settings.Flag(Key.AllowFlight) && settings.Flag(Key.AllowNoClip), "permissions survive travel");
        settings.Flip(Key.AllowFlight);
        settings.Flip(Key.AllowNoClip);
        player.Release();
        Camera.main = previous;
    }
}

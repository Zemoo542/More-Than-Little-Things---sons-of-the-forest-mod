using System;
using RedLoader;
using HarmonyLib;
using TheForest;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreThanLittleThings.Modules;

internal sealed class FlyModule : IModule
{
    private const float BaseSpeed = 10f;
    private const float SprintFactor = 2f;
    private const float Acceleration = 45f;

    private static bool _flying;
    private static bool _allowedFallDamage;
    private static bool _usedGravity;

    public string Name => "Fly";

    public bool Enabled => true;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(FirstPersonCharacter), nameof(FirstPersonCharacter.FixedUpdate)),
            prefix: new HarmonyMethod(typeof(FlyModule), nameof(FixedPrefix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void Update()
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        if (_flying && LocalPlayer.IsInWorld)
        {
            Command("off");
        }

        _flying = false;
    }

    internal static void RegisterAutocomplete()
    {
        var console = Array.Find(AppDomain.CurrentDomain.GetAssemblies(), assembly => assembly.GetName().Name == "ImprovedDebugConsole");
        if (console == null)
        {
            return;
        }

        try
        {
            var engine = console.GetType("ImprovedDebugConsole.Managers.AdvancedConsoleEngine", true)!;
            var register = engine.GetMethod("RegisterExternalCommand") ?? throw new MissingMethodException(engine.FullName, "RegisterExternalCommand");
            register.Invoke(null, new object?[] { "fly", "Toggle flight. Space rises, Left Ctrl descends and Shift speeds up.", new[] { "On/Off" }, null, true });
            register.Invoke(null, new object?[] { "execution", "Use list for IDs, rescue <ID> to practice rescues solo, or stop to cancel.", new[] { "1-20/next/all", "1p/3p" }, null, true });
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not register command autocomplete: {exception}");
        }
    }

    internal static string Command(string args)
    {
        var value = (args ?? "").Trim().ToLowerInvariant();
        var on = value switch
        {
            "on" or "1" or "true" => true,
            "off" or "0" or "false" => false,
            _ => !_flying,
        };

        var character = LocalPlayer.FpCharacter;
        var body = LocalPlayer.Rigidbody;
        if (character == null || body == null)
        {
            return "Load into a game first.";
        }

        if (on == _flying)
        {
            return $"Fly is already {(on ? "on" : "off")}.";
        }

        _flying = on;
        if (on)
        {
            _allowedFallDamage = character._allowFallDamage;
            _usedGravity = body.useGravity;
            character._allowFallDamage = false;
            character.SetDisabledGravity(true);
            body.useGravity = false;
            return "Fly on: WASD to move, Space up, Left Ctrl down, Shift for faster. Works with speedyrun.";
        }

        character.SetDisabledGravity(false);
        body.useGravity = _usedGravity;
        character.ClearFallDamageFlag();
        character._allowFallDamage = _allowedFallDamage;
        return "Fly off.";
    }

    private static bool FixedPrefix(FirstPersonCharacter __instance)
    {
        if (!_flying || __instance != LocalPlayer.FpCharacter)
        {
            return true;
        }

        var body = LocalPlayer.Rigidbody;
        var camera = LocalPlayer.MainCamTr;
        var keyboard = Keyboard.current;
        if (body == null || camera == null || keyboard == null || body.isKinematic)
        {
            return true;
        }

        var forward = Vector3.ProjectOnPlane(camera.forward, Vector3.up).normalized;
        var right = Vector3.ProjectOnPlane(camera.right, Vector3.up).normalized;
        var move = Vector3.zero;
        if (keyboard.wKey.isPressed)
        {
            move += forward;
        }

        if (keyboard.sKey.isPressed)
        {
            move -= forward;
        }

        if (keyboard.dKey.isPressed)
        {
            move += right;
        }

        if (keyboard.aKey.isPressed)
        {
            move -= right;
        }

        if (move.sqrMagnitude > 1f)
        {
            move.Normalize();
        }

        if (keyboard.spaceKey.isPressed)
        {
            move += Vector3.up;
        }

        if (keyboard.leftCtrlKey.isPressed)
        {
            move -= Vector3.up;
        }

        var speed = BaseSpeed * (keyboard.leftShiftKey.isPressed ? SprintFactor : 1f) * SpeedyRunFactor();
        body.velocity = Vector3.MoveTowards(body.velocity, move * speed, Acceleration * SpeedyRunFactor() * Time.fixedDeltaTime);
        return false;
    }

    private static float SpeedyRunFactor()
    {
        var console = DebugConsole.GetInstance();
        return console != null && console._speedyRunIsActive ? Mathf.Max(1f, console._speedyRunMultipler) : 1f;
    }
}

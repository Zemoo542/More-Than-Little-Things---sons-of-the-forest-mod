using System;
using System.Linq;
using HarmonyLib;
using RedLoader;
using Sons.Weapon;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class RadioModule : IModule
{
    private static bool _indestructibleModLoaded;
    private static int _logged;

    public string Name => "Radios";

    public bool Enabled => Settings.Radios.Enabled.Value;

    internal static bool Yielding => _indestructibleModLoaded && Settings.Radios.YieldToIndestructibleMods.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        _indestructibleModLoaded = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetName().Name ?? "")
            .Any(name => name.Contains("Indestructible", StringComparison.OrdinalIgnoreCase) && name.Contains("Radio", StringComparison.OrdinalIgnoreCase));
        if (_indestructibleModLoaded)
        {
            RLog.Msg($"[{ModMain.ModName}] An indestructible radio mod is installed: hits still silence playing radios, but radios never break while 'Yield To Indestructible Mods' is on.");
        }

        harmony.Patch(AccessTools.Method(typeof(DamageNode), nameof(DamageNode.OnImpact)),
            prefix: new HarmonyMethod(typeof(RadioModule), nameof(ImpactPrefix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void Update()
    {
    }

    public void OnSceneChanged(bool inGame)
    {
    }

    private static bool ImpactPrefix(DamageNode __instance, IImpactData impactData)
    {
        if (!Settings.Radios.Enabled.Value || impactData == null)
        {
            return true;
        }

        var radio = __instance.GetComponent<Radio>();
        if (radio == null || radio._isBroken)
        {
            return true;
        }

        var point = __instance.transform.position;
        ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.Sparks, point, Quaternion.identity, Vector3.zero, false);
        if (radio._isOn)
        {
            radio.PowerOnOff();
            Log("Radio hit while playing, it went silent.");
            return false;
        }

        if (Yielding || !__instance.enabled)
        {
            return true;
        }

        __instance.ForceBreak();
        Log("Radio hit while off, it broke.");
        return false;
    }

    private static void Log(string message)
    {
        if (_logged++ < 10)
        {
            RLog.Msg($"[{ModMain.ModName}] {message}");
        }
    }
}

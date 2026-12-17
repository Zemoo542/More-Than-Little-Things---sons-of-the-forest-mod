using System;
using HarmonyLib;
using RedLoader;
using Sons.Weapon;
using SonsSdk;

namespace MoreThanLittleThings.Modules;

internal sealed class RifleCapacityModule : IModule
{
    private static bool _logged;

    public string Name => "Rifle Capacity";

    public bool Enabled => true;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(RangedWeapon), nameof(RangedWeapon.Awake)),
            postfix: new HarmonyMethod(typeof(RifleCapacityModule), nameof(AwakePostfix)));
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

    private static void AwakePostfix(RangedWeapon __instance)
    {
        if (__instance._weaponItemId != ItemTools.Identifiers.Rifle)
        {
            return;
        }

        try
        {
            var ammo = __instance._ammo;
            if (ammo == null)
            {
                return;
            }

            var capacity = (int)Settings.Weapons.RifleRounds.Value;
            if (!_logged)
            {
                _logged = true;
                RLog.Msg($"[{ModMain.ModName}] Rifle holds {capacity} rounds (vanilla {ammo._maxCount}, starts with {ammo._currentCount}).");
            }

            if (ammo._currentCount >= ammo._maxCount)
            {
                ammo._currentCount = capacity;
            }

            ammo._maxCount = capacity;
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Rifle capacity change failed: {exception}");
        }
    }
}

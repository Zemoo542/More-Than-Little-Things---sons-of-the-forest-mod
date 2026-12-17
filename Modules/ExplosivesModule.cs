using System;
using Construction;
using HarmonyLib;
using MoreThanLittleThings.Modules.HeliShootdown;
using RedLoader;
using Sons.Gameplay;
using Sons.Weapon;
using Sons.TerrainDetail;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed class ExplosivesModule : IModule
{
    private const float StructureDamageSeconds = 1.5f;

    private static AllowStructureDamageValidator? _validator;
    private static bool _originalStructureDamage;
    private static float _restoreAt = -1f;
    private static float _molotovAt = -10f;

    public string Name => "Explosives";

    public bool Enabled => Settings.Explosives.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Molotov), "BreakBottleReal"),
            prefix: new HarmonyMethod(typeof(ExplosivesModule), nameof(MolotovPrefix)));
        harmony.Patch(AccessTools.Method(typeof(global::Explode), "OnEnable"),
            prefix: new HarmonyMethod(typeof(ExplosivesModule), nameof(ExplodePrefix)),
            postfix: new HarmonyMethod(typeof(ExplosivesModule), nameof(ExplodePostfix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        _validator = null;
        _restoreAt = -1f;
    }

    public void Update()
    {
        if (_restoreAt > 0f && Time.time >= _restoreAt)
        {
            _restoreAt = -1f;
            _validator?.SetStructureDamage(_originalStructureDamage);
        }
    }

    private static void MolotovPrefix()
    {
        _molotovAt = Time.time;
    }

    internal static bool FromMolotov => Time.time - _molotovAt < 0.5f;

    private static void ExplodePrefix()
    {
        if (!Settings.Explosives.Enabled.Value || !Settings.Explosives.DamageBuildings.Value || FromMolotov)
        {
            return;
        }

        try
        {
            var validator = Validator();
            if (validator == null)
            {
                return;
            }

            if (_restoreAt < 0f)
            {
                _originalStructureDamage = validator._structureDamage;
            }

            validator.SetStructureDamage(true);
            _restoreAt = Time.time + StructureDamageSeconds;
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Enabling explosion building damage failed: {exception}");
        }
    }

    private static void ExplodePostfix(global::Explode __instance)
    {
        if (!Settings.Explosives.Enabled.Value || FromMolotov)
        {
            return;
        }

        try
        {
            var point = __instance.transform.position;
            var radius = __instance._radius;
            CrashEffects.FellTrees(point, radius * Settings.Explosives.TreeRadius.Value);
            var reach = radius * Settings.Explosives.BreakRadius.Value;
            var reachSqr = reach * reach;
            var broken = 0;
            foreach (var breakable in Object.FindObjectsOfType<BreakableObject>())
            {
                if ((breakable.transform.position - point).sqrMagnitude <= reachSqr)
                {
                    breakable.BreakImmediate();
                    broken++;
                }
            }

            var bushes = 0;
            foreach (var bush in Object.FindObjectsOfType<BurnableFoliage>())
            {
                var holder = bush._worldObjectLocatorHolder;
                if (holder != null && (bush.transform.position - point).sqrMagnitude <= reachSqr)
                {
                    holder.SetState(WorldObjectState.Destroyed, true);
                    bushes++;
                }
            }

            RLog.Msg($"[{ModMain.ModName}] Explosion at {point} (radius {radius:F1} m) broke {broken} object(s) and {bushes} bush(es).");
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Explosion effects failed: {exception}");
        }
    }

    private static AllowStructureDamageValidator? Validator()
    {
        if (_validator != null)
        {
            return _validator;
        }

        var manager = StructureDestructionManager._instance;
        if (manager == null)
        {
            return null;
        }

        foreach (var validator in manager._validators)
        {
            var allow = validator?.TryCast<AllowStructureDamageValidator>();
            if (allow != null)
            {
                _validator = allow;
                return allow;
            }
        }

        RLog.Warning($"[{ModMain.ModName}] No structure damage validator found, explosions follow the game's Structure Damage option.");
        return null;
    }
}

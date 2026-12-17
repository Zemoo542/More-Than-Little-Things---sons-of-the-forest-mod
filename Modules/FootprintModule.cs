using System;
using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace MoreThanLittleThings.Modules;

internal sealed class FootprintModule : IModule
{
    internal static DecalProjector? VanillaDecal;

    private static readonly HashSet<IntPtr> PatchedPrefabs = new();
    private static int _logged;

    public string Name => "Footprints";

    public bool Enabled => Settings.Footprints.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(FootprintDecalSpawner), nameof(FootprintDecalSpawner.Awake)),
            postfix: new HarmonyMethod(typeof(FootprintModule), nameof(AwakePostfix)));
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

    private static void AwakePostfix(FootprintDecalSpawner __instance)
    {
        if (!Settings.Footprints.Enabled.Value)
        {
            return;
        }

        var multiplier = Settings.Footprints.LifetimeMultiplier.Value;
        var before = __instance._prefabLifespan;
        __instance._prefabLifespan = before * multiplier;
        foreach (var prefab in __instance._prefabs)
        {
            if (prefab == null || !PatchedPrefabs.Add(prefab.Pointer))
            {
                continue;
            }

            foreach (var decal in prefab.GetComponentsInChildren<DecalProjector>(true))
            {
                VanillaDecal ??= decal;
                var original = decal.drawDistance;
                decal.drawDistance = Mathf.Max(original, Settings.Footprints.VisibleDistance.Value);
                decal.fadeScale = Mathf.Min(decal.fadeScale, 0.3f);
                RLog.Msg($"[{ModMain.ModName}] Footprint decal '{prefab.name}' visible to {original:F0} -> {decal.drawDistance:F0} m.");
            }
        }

        var manager = __instance.GetComponentInParent<FootprintParticlesManager>();
        if (manager != null && manager._targets != null)
        {
            foreach (var target in manager._targets)
            {
                if (target == null)
                {
                    continue;
                }

                foreach (var system in target.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = system.main;
                    main.startLifetimeMultiplier *= multiplier;
                }
            }
        }

        if (_logged++ < 5)
        {
            RLog.Msg($"[{ModMain.ModName}] Footprints on '{__instance.name}' last {before:F0} -> {__instance._prefabLifespan:F0} s.");
        }
    }
}

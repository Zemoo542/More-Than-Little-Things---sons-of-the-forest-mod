using System;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules.HeliShootdown;

internal sealed class HeliShootdownModule : IModule
{
    private const float ScanInterval = 0.5f;

    private float _nextScan;

    public string Name => "Heli Shootdown";

    public bool Enabled => Settings.Heli.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Molotov), "BreakBottleReal"),
            postfix: new HarmonyMethod(typeof(HeliShootdownModule), nameof(MolotovPostfix)));
    }

    private static void MolotovPostfix(Molotov __instance)
    {
        if (Settings.Heli.Enabled.Value && __instance.isLit)
        {
            HeliDamageable.MolotovBurst(__instance.transform.position);
        }
    }

    public void OnGameStart(string modFolder)
    {
        HeliSounds.Load(System.IO.Path.Combine(modFolder, "Sounds"));
    }

    public void Update()
    {
        HeliSounds.Tick();
        if (Time.time < _nextScan || !BoltNetwork.isServerOrNotRunning)
        {
            return;
        }

        _nextScan = Time.time + ScanInterval;
        foreach (var actor in GameTools.ActiveActors())
        {
            if (actor.TypeId != VailActorTypeId.Helicopter)
            {
                continue;
            }

            var mover = actor.GetComponentInChildren<HelicopterMover>();
            if (mover == null)
            {
                continue;
            }

            try
            {
                HeliDamageable.Track(mover);
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModMain.ModName}] Could not make helicopter damageable: {exception}");
            }
        }
    }

    public void OnSceneChanged(bool inGame)
    {
        _nextScan = 0f;
    }
}

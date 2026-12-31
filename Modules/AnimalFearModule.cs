using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class AnimalFearModule : IModule
{
    private const int GunsPlusMp7 = 7490;
    private const float FishScanInterval = 0.25f;
    private const float FishFleeSeconds = 2.5f;

    internal static readonly HashSet<int> Guns = new()
    {
        ItemTools.Identifiers.CompactPistol, ItemTools.Identifiers.Revolver, ItemTools.Identifiers.Rifle, ItemTools.Identifiers.ShotgunPumpAction, GunsPlusMp7
    };

    private static readonly Dictionary<int, (VailActor Fish, float Until)> FleeingFish = new();
    private static float _nextFishScan;
    private static int _lastShotFrame = -1;
    private static bool _fishLogged;

    public string Name => "Animal Fear";

    public bool Enabled => Settings.Nature.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(RangedWeaponController), nameof(RangedWeaponController.FireWeapon)),
            postfix: new HarmonyMethod(typeof(AnimalFearModule), nameof(FirePostfix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        FleeingFish.Clear();
    }

    public void Update()
    {
        if (!Settings.Nature.FishFlee.Value || LocalPlayer.Transform == null)
        {
            return;
        }

        if (Time.time >= _nextFishScan)
        {
            _nextFishScan = Time.time + FishScanInterval;
            ScanFish();
        }

        if (FleeingFish.Count > 0)
        {
            MoveFish();
        }
    }

    private static void FirePostfix(RangedWeaponController __instance)
    {
        if (!Settings.Nature.Enabled.Value || !Guns.Contains(__instance.ItemId) || Time.frameCount == _lastShotFrame || LocalPlayer.Transform == null)
        {
            return;
        }

        _lastShotFrame = Time.frameCount;
        var origin = LocalPlayer.Transform.position;
        NatureSoundsModule.Silence(Settings.Nature.GunshotQuietSeconds.Value);
        var radius = Settings.Nature.GunshotRadius.Value;
        var scared = 0;
        foreach (var actor in GameTools.ActiveActors())
        {
            if (actor.ClassId != VailActorClassId.Animal || actor.TypeId is VailActorTypeId.Shark or VailActorTypeId.KillerWhale || actor.IsDead()
                || (actor.transform.position - origin).sqrMagnitude > radius * radius)
            {
                continue;
            }

            actor.SetIsScared(true);
            scared++;
        }

        RLog.Msg($"[{ModMain.ModName}] Gunshot: {scared} animal(s) within {radius:F0} m scared, nature quiet for {Settings.Nature.GunshotQuietSeconds.Value:F0}s.");
    }

    private static void ScanFish()
    {
        if (!LocalPlayer.InWater)
        {
            return;
        }

        var player = LocalPlayer.Transform.position;
        var distance = Settings.Nature.FishFleeDistance.Value;
        foreach (var actor in GameTools.ActiveActors())
        {
            if (actor.TypeId != VailActorTypeId.Salmon || actor.IsDead() || (actor.transform.position - player).sqrMagnitude > distance * distance)
            {
                continue;
            }

            FleeingFish[actor.GetInstanceID()] = (actor, Time.time + FishFleeSeconds);
            if (!_fishLogged)
            {
                _fishLogged = true;
                RLog.Msg($"[{ModMain.ModName}] Fish '{actor.name}' swims away from you.");
            }
        }
    }

    private static void MoveFish()
    {
        var player = LocalPlayer.Transform.position;
        var speed = Settings.Nature.FishFleeSpeed.Value;
        var done = new List<int>();
        foreach (var (id, entry) in FleeingFish)
        {
            var fish = entry.Fish;
            if (fish == null || fish.IsDead() || Time.time > entry.Until)
            {
                done.Add(id);
                continue;
            }

            var transform = fish.transform;
            var away = transform.position - player;
            away.y *= 0.3f;
            if (away.sqrMagnitude < 0.0001f)
            {
                away = transform.forward;
            }

            away.Normalize();
            var next = transform.position + away * (speed * Time.deltaTime);
            if (!GameTools.TryWaterDepth(next, out var depth, out var surface) || depth < 0.6f)
            {
                continue;
            }

            next.y = Mathf.Clamp(next.y, surface - depth + 0.3f, surface - 0.3f);
            transform.position = next;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(away, Vector3.up), Time.deltaTime * 8f);
        }

        foreach (var id in done)
        {
            FleeingFish.Remove(id);
        }
    }
}

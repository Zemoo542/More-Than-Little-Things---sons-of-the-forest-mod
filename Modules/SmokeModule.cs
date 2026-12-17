using System;
using System.Collections.Generic;
using Construction;
using Il2CppInterop.Runtime;
using MoreThanLittleThings.Modules.HeliShootdown;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Atmosphere;
using Sons.Environment;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed class SmokeModule : IModule
{
    private const float FireScanInterval = 1f;
    private const float FireRange = 60f;
    private const float ScentInterval = 0.5f;
    private const float ScentCooldown = 15f;

    private static readonly List<CookingFireNew> Fires = new();
    private static readonly Dictionary<IntPtr, List<ParticleSystem>> SmokeSystems = new();
    private static readonly HashSet<IntPtr> WindedSmoke = new();
    private static readonly Dictionary<int, float> Smelled = new();
    private static Volume? _volume;
    private static float _nextFireScan;
    private static float _nextScent;
    private static float _nextCough;
    private static float _inSmoke;
    private static int _scentLogs;

    public string Name => "Smoke, Wind And Scent";

    public bool Enabled => Settings.Smoke.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Fires.Clear();
        WindedSmoke.Clear();
        SmokeSystems.Clear();
        Smelled.Clear();
        _inSmoke = 0f;
    }

    public void Update()
    {
        if (LocalPlayer.Transform == null)
        {
            return;
        }

        var (wind, strength) = Wind();
        var now = Time.time;
        if (now >= _nextFireScan)
        {
            _nextFireScan = now + FireScanInterval;
            ScanFires(wind, strength);
        }

        var target = Settings.Smoke.SmokeEffects.Value ? PlumeAmount(wind, strength) : 0f;
        _inSmoke = Mathf.MoveTowards(_inSmoke, target, Time.deltaTime * (target > _inSmoke ? 1.5f : 0.6f));
        ApplyScreen(_inSmoke);
        if (_inSmoke > 0.6f && now >= _nextCough)
        {
            _nextCough = now + UnityEngine.Random.Range(4f, 8f);
            HeliSounds.PlayCough(LocalPlayer.MainCamTr.position);
        }

        if (Settings.Smoke.Scent.Value && now >= _nextScent && strength > 0.05f)
        {
            _nextScent = now + ScentInterval;
            Scent(wind);
        }
    }

    private static (Vector3 Direction, float Strength) Wind()
    {
        var manager = WindManager._instance;
        var zone = manager == null ? null : manager._windZone;
        if (zone == null)
        {
            return (Vector3.forward, 0f);
        }

        var direction = zone.transform.forward;
        direction.y = 0f;
        return (direction.sqrMagnitude < 0.0001f ? Vector3.forward : direction.normalized, Mathf.Max(0f, zone.windMain));
    }

    private static void ScanFires(Vector3 wind, float strength)
    {
        Fires.Clear();
        Fires.AddRange(FireRegistry.LitWithin(LocalPlayer.Transform.position, FireRange));
        foreach (var fire in Fires)
        {
            if (!SmokeSystems.TryGetValue(fire.Pointer, out var systems))
            {
                systems = new List<ParticleSystem>();
                foreach (var system in fire.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (system.name.IndexOf("smoke", StringComparison.OrdinalIgnoreCase) >= 0 && system.GetComponentInParent<WindParticles>() == null)
                    {
                        systems.Add(system);
                    }
                }

                SmokeSystems[fire.Pointer] = systems;
            }

            foreach (var system in systems)
            {
                if (system == null)
                {
                    continue;
                }

                var force = system.forceOverLifetime;
                var push = system.transform.InverseTransformDirection(wind * (0.4f + strength * Settings.Smoke.WindStrength.Value));
                force.xMultiplier = push.x;
                force.zMultiplier = push.z;
                if (WindedSmoke.Add(system.Pointer))
                {
                    RLog.Msg($"[{ModMain.ModName}] Campfire smoke '{system.name}' now drifts with the wind ({wind}, strength {strength:F2}).");
                }
            }
        }
    }

    private static float PlumeAmount(Vector3 wind, float strength)
    {
        var player = LocalPlayer.MainCamTr.position;
        var best = 0f;
        foreach (var fire in Fires)
        {
            if (fire == null || !fire.IsLit)
            {
                continue;
            }

            var offset = player - fire.transform.position;
            var height = offset.y;
            offset.y = 0f;
            var along = Vector3.Dot(offset, wind);
            var lean = Mathf.Lerp(3f, 0.6f, Mathf.Clamp01(strength));
            var lateral = (offset - wind * along).magnitude;
            var reach = 2f + strength * 6f;
            if (along < -0.3f || along > reach || height < 0.2f || height > 1.2f + along * lean + 2.5f)
            {
                continue;
            }

            var width = 0.6f + along * 0.35f;
            if (lateral > width)
            {
                continue;
            }

            best = Mathf.Max(best, (1f - lateral / width) * (1f - Mathf.Clamp01(along / reach) * 0.5f));
        }

        return best;
    }

    private static void ApplyScreen(float amount)
    {
        if (_volume == null)
        {
            if (amount <= 0f)
            {
                return;
            }

            try
            {
                var go = new GameObject($"{ModMain.ModName}_SmokeVolume");
                Object.DontDestroyOnLoad(go);
                _volume = go.AddComponent<Volume>();
                _volume.isGlobal = true;
                _volume.priority = 200f;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var vignette = profile.Add(Il2CppType.Of<Vignette>(), true).Cast<Vignette>();
                vignette.intensity.Override(0.5f);
                vignette.smoothness.Override(0.8f);
                vignette.color.Override(new Color(0.18f, 0.17f, 0.16f));
                var color = profile.Add(Il2CppType.Of<ColorAdjustments>(), true).Cast<ColorAdjustments>();
                color.saturation.Override(-25f);
                color.contrast.Override(-10f);
                _volume.sharedProfile = profile;
                RLog.Msg($"[{ModMain.ModName}] Smoke screen effect ready.");
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModMain.ModName}] Could not create the smoke screen effect: {exception}");
                Settings.Smoke.SmokeEffects.Value = false;
                return;
            }
        }

        _volume.weight = amount;
    }

    private static void Scent(Vector3 wind)
    {
        var player = LocalPlayer.Transform.position;
        var range = Settings.Smoke.ScentRange.Value;
        var now = Time.time;
        foreach (var actor in GameTools.ActiveActors())
        {
            if (actor.ClassId != VailActorClassId.Animal || actor.TypeId is VailActorTypeId.Shark or VailActorTypeId.KillerWhale or VailActorTypeId.Salmon || actor.IsDead())
            {
                continue;
            }

            var offset = actor.transform.position - player;
            offset.y = 0f;
            var distance = offset.magnitude;
            if (distance > range || distance < 1f || Vector3.Dot(offset / distance, wind) < 0.7f)
            {
                continue;
            }

            var id = actor.GetInstanceID();
            if (Smelled.TryGetValue(id, out var until) && now < until)
            {
                continue;
            }

            Smelled[id] = now + ScentCooldown;
            actor.SetIsScared(true);
            if (_scentLogs++ < 5)
            {
                RLog.Msg($"[{ModMain.ModName}] A {actor.TypeId} {distance:F0} m downwind smelled you and fled.");
            }
        }
    }
}

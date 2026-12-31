using System;
using System.Collections.Generic;
using Construction.Utils;
using HarmonyLib;
using Sons.StatSystem;
using Il2CppInterop.Runtime;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Gameplay;
using Sons.Items.Core;
using Sons.Physics;
using Sons.Weapon;
using TheForest.Items.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings;

internal static class GameTools
{
    private static readonly Dictionary<string, string> ResolvedEvents = new();
    private static readonly Dictionary<int, Action<IImpactData>> ShotTargets = new();
    private static readonly Color BloodColor = new(0.42f, 0.02f, 0.02f, 0.55f);
    private static ParticleSystem? _smokeTemplate;
    private static ParticleSystem? _bloodEmitter;
    private static bool _hungerUnavailable;
    private static readonly List<VailActor> Actors = new();
    private static int _actorFrame = -1;

    internal static void MakeHungry(VailActor actor, bool log)
    {
        if (_hungerUnavailable)
        {
            return;
        }

        Stat? fullness;
        try
        {
            fullness = actor.GetStatsManager()?.GetStat(Il2CppType.Of<FullnessStat>());
        }
        catch (Exception exception)
        {
            _hungerUnavailable = true;
            RLog.Error($"[{ModMain.ModName}] Reading animal fullness failed, animals cannot be made hungry: {exception}");
            return;
        }

        if (fullness == null)
        {
            if (log)
            {
                RLog.Msg($"[{ModMain.ModName}] {actor.TypeId} has no fullness stat, it eats only if its AI wants to.");
            }

            return;
        }

        var before = fullness.Sample();
        fullness.SetCurrentValue(fullness.GetMin());
        if (log)
        {
            RLog.Msg($"[{ModMain.ModName}] {actor.TypeId} gets hungry (fullness {before:F0} -> {fullness.Sample():F0}).");
        }
    }

    internal static void InstallShotRouter(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(PhysicalImpactReceiver), nameof(PhysicalImpactReceiver.IImpactReceiver_OnImpact)),
            prefix: new HarmonyMethod(typeof(GameTools), nameof(ShotPrefix)));
    }

    internal static void RegisterShotTarget(GameObject target, Action<IImpactData> onShot)
    {
        if (target.GetComponent<PhysicalImpactReceiver>() == null)
        {
            target.AddComponent<PhysicalImpactReceiver>();
        }

        ShotTargets[target.GetInstanceID()] = onShot;
    }

    internal static void UnregisterShotTarget(GameObject target) => ShotTargets.Remove(target.GetInstanceID());

    private static bool ShotPrefix(PhysicalImpactReceiver __instance, IImpactData impactData)
    {
        if (!ShotTargets.TryGetValue(__instance.gameObject.GetInstanceID(), out var onShot))
        {
            return true;
        }

        try
        {
            onShot(impactData);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Shot handler on '{__instance.name}' failed: {exception}");
        }

        return false;
    }

    internal static ParticleSystem? SmokeTemplate()
    {
        if (_smokeTemplate != null)
        {
            return _smokeTemplate;
        }

        var candidates = new List<(ParticleSystem System, float Score)>();
        foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<ParticleSystem>()))
        {
            var system = found.TryCast<ParticleSystem>();
            if (system == null || !system.name.Contains("smoke", StringComparison.OrdinalIgnoreCase) || system.name.Contains("(Clone)") || system.name.StartsWith(ModMain.ModName))
            {
                continue;
            }

            var main = system.main;
            candidates.Add((system, main.startLifetimeMultiplier * main.startSizeMultiplier));
        }

        if (candidates.Count == 0)
        {
            RLog.Error($"[{ModMain.ModName}] No smoke particle system is loaded, smoke and blood clouds are disabled.");
            return null;
        }

        candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
        _smokeTemplate = candidates[0].System;
        RLog.Msg($"[{ModMain.ModName}] Using smoke '{_smokeTemplate.name}' out of {candidates.Count} loaded smoke systems.");
        return _smokeTemplate;
    }

    private static ParticleSystem? BloodTemplate()
    {
        ParticleSystem? best = null;
        var bestScore = 0f;
        foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<ParticleSystem>()))
        {
            var system = found.TryCast<ParticleSystem>();
            if (system == null || system.name.StartsWith(ModMain.ModName) || system.name.Contains("(Clone)")
                || !system.name.Contains("blood", StringComparison.OrdinalIgnoreCase) || system.name.Contains("decal", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var main = system.main;
            var score = main.startSizeMultiplier * Mathf.Max(0.1f, main.startLifetimeMultiplier);
            if (score > bestScore)
            {
                best = system;
                bestScore = score;
            }
        }

        if (best == null)
        {
            RLog.Msg($"[{ModMain.ModName}] No blood particles are loaded, tinting smoke red for blood in water.");
            return SmokeTemplate();
        }

        RLog.Msg($"[{ModMain.ModName}] Blood in water uses particles '{best.name}'.");
        return best;
    }

    internal static void BloodCloud(Vector3 position, int count)
    {
        var emitter = BloodEmitter();
        if (emitter == null)
        {
            return;
        }

        emitter.transform.position = position;
        emitter.Emit(count);
    }

    private static ParticleSystem? BloodEmitter()
    {
        if (_bloodEmitter != null)
        {
            return _bloodEmitter;
        }

        var template = BloodTemplate();
        if (template == null)
        {
            return null;
        }

        var copy = Object.Instantiate(template.gameObject);
        copy.name = $"{ModMain.ModName}_BloodCloud";
        copy.transform.rotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one;
        foreach (var child in copy.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (child.gameObject != copy)
            {
                Object.Destroy(child.gameObject);
            }
        }

        copy.SetActive(true);
        var system = copy.GetComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startColor = BloodColor;
        main.startLifetimeMultiplier = 12f;
        main.startSize = 1.3f;
        main.startSpeedMultiplier = 0.03f;
        main.gravityModifierMultiplier = 0f;
        main.simulationSpeed = 0.5f;
        main.maxParticles = 600;
        var emission = system.emission;
        emission.enabled = false;
        var force = system.forceOverLifetime;
        force.xMultiplier = 0f;
        force.yMultiplier = 0f;
        force.zMultiplier = 0f;
        var shape = system.shape;
        shape.scale = new Vector3(0.6f, 0.05f, 0.6f);
        var renderer = copy.GetComponent<ParticleSystemRenderer>();
        if (renderer != null)
        {
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        }

        system.Play();
        _bloodEmitter = system;
        return system;
    }

    internal static T? FindLoaded<T>() where T : Object
    {
        foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<T>()))
        {
            var typed = found.TryCast<T>();
            if (typed != null)
            {
                return typed;
            }
        }

        return null;
    }

    internal static T AddStimuli<T>(Transform parent, Vector3 localPosition, Action<T> configure) where T : MonoBehaviourStimuli
    {
        var holder = new GameObject($"{ModMain.ModName}_{typeof(T).Name}");
        holder.SetActive(false);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPosition;
        var stimuli = holder.AddComponent<T>();
        configure(stimuli);
        holder.SetActive(true);
        return stimuli;
    }

    internal static void CopyConsumable(ConsumableStimuli target, ConsumableStimuli template, GameObject? destroyWhenEaten)
    {
        target._uses = template._uses;
        target._cooldown = template._cooldown;
        target._consumeTime = template._consumeTime;
        target._isBloody = template._isBloody;
        target._foodTypeAnimParam = template._foodTypeAnimParam;
        target._destroyGameObject = destroyWhenEaten;
        target._visibleRangeMultiplier = template._visibleRangeMultiplier;
        target._validateNavGraph = template._validateNavGraph;
        target._positionType = template._positionType;
        target._illumination = template._illumination;
        target._illumination2 = template._illumination2;
        target._overlapCheckRadius = template._overlapCheckRadius;
        target._reserveFlags = template._reserveFlags;
    }

    internal static GameObject? SpawnPickup(ItemData item, Vector3 position, Quaternion rotation, Vector3 mpVelocity, int itemCount = 1, bool isDynamic = true)
    {
        return ItemUtils.SpawnItemPickup(item, position, rotation, mpVelocity, isDynamic: isDynamic, shouldDespawn: false, itemCount: itemCount,
            spVelocity: new Il2CppSystem.Nullable<Vector3>(), spAngularVelocity: new Il2CppSystem.Nullable<Vector3>());
    }

    private static readonly System.Reflection.PropertyInfo? PickupCache = typeof(PickUp).GetProperty("_itemDataCached");

    internal static void SetPickupId(PickUp pickup, int itemId)
    {
        pickup._itemId = itemId;
        if (PickupCache?.SetMethod != null && PickupCache.PropertyType == typeof(ItemData))
        {
            PickupCache.SetValue(pickup, null);
        }
    }

    internal static List<PickUp> PickupsNear(Vector3 center, float radius, int itemId, int? otherId = null)
    {
        var result = new List<PickUp>();
        foreach (var collider in Physics.OverlapSphere(center, radius, Layers.PickUpMask, QueryTriggerInteraction.Collide))
        {
            var pickup = collider.GetComponentInParent<PickUp>();
            if (pickup != null && (pickup._itemId == itemId || pickup._itemId == otherId) && !result.Contains(pickup))
            {
                result.Add(pickup);
            }
        }

        return result;
    }

    internal static List<VailActor> ActiveActors()
    {
        var frame = Time.frameCount;
        if (_actorFrame == frame)
        {
            return Actors;
        }

        _actorFrame = frame;
        Actors.Clear();
        var active = VailActorManager._instance?._activeActors;
        if (active != null)
        {
            foreach (var actor in active)
            {
                if (actor != null)
                {
                    Actors.Add(actor);
                }
            }
        }

        return Actors;
    }

    internal static bool HasRoofOverhead(Vector3 position) => Physics.Raycast(position + Vector3.up * 0.5f, Vector3.up, 25f, Physics.AllLayers, QueryTriggerInteraction.Ignore);

    private static GameObject? _splashPrefab;
    private static GameObject? _waterPlume;
    private static bool _searchedPlume;

    internal static void BigSplash(Vector3 surface, float scale)
    {
        if (_splashPrefab == null)
        {
            var manager = ImpactEffectManager._instance;
            if (manager != null)
            {
                foreach (var definition in manager._particleTypeDefinitions)
                {
                    if (definition != null && definition._type == ImpactEffectManager.ParticleType.BodyWaterImpact && definition._prefabs != null && definition._prefabs.Length > 0)
                    {
                        _splashPrefab = definition._prefabs[0];
                        break;
                    }
                }
            }

            if (_splashPrefab == null)
            {
                RLog.Warning($"[{ModMain.ModName}] No body water splash prefab found, using small splashes.");
                SplashBurst(surface, scale, Mathf.Clamp(Mathf.RoundToInt(scale * 3f), 3, 24));
                return;
            }
        }

        var splash = Object.Instantiate(_splashPrefab, surface, Quaternion.LookRotation(Vector3.up));
        splash.transform.localScale = Vector3.one * scale;
        foreach (var system in splash.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = system.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            system.Play();
        }

        Object.Destroy(splash, 12f);
    }

    internal static void WaterPlume(Vector3 surface, float scale)
    {
        if (!_searchedPlume)
        {
            _searchedPlume = true;
            foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<global::Explode>()))
            {
                var explode = found.TryCast<global::Explode>();
                if (explode != null && explode._waterExplosionFx != null)
                {
                    _waterPlume = explode._waterExplosionFx;
                    RLog.Msg($"[{ModMain.ModName}] Water explosion effect '{_waterPlume.name}' found on '{explode.name}'.");
                    break;
                }
            }

            if (_waterPlume == null)
            {
                RLog.Warning($"[{ModMain.ModName}] No loaded explosive has a water explosion effect.");
            }
        }

        if (_waterPlume == null)
        {
            return;
        }

        var plume = Object.Instantiate(_waterPlume, surface, Quaternion.identity);
        plume.transform.localScale = Vector3.one * scale;
        foreach (var system in plume.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = system.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }

        Object.Destroy(plume, 20f);
    }

    internal static void SplashBurst(Vector3 surface, float radius, int count)
    {
        ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.BodyWaterImpact, surface, Quaternion.LookRotation(Vector3.up), Vector3.up * 4f, false);
        for (var i = 1; i < count; i++)
        {
            var angle = i * Mathf.PI * 2f / (count - 1);
            var ring = radius * UnityEngine.Random.Range(0.35f, 1f);
            var spot = surface + new Vector3(Mathf.Cos(angle) * ring, 0f, Mathf.Sin(angle) * ring);
            ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.BodyWaterImpact, spot, Quaternion.LookRotation(Vector3.up), Vector3.up * UnityEngine.Random.Range(2f, 5f), false);
        }
    }

    internal static bool TryWaterDepth(Vector3 position, out float depth, out float surfaceY)
    {
        depth = 0f;
        surfaceY = 0f;
        var origin = position + Vector3.up * 30f;
        if (Physics.Raycast(origin, Vector3.down, out var water, 60f, Layers.WaterMask, QueryTriggerInteraction.Collide))
        {
            surfaceY = water.point.y;
        }
        else
        {
            surfaceY = WaterLevelSensor.GetOceanSeaLevel();
            if (position.y > surfaceY + 30f)
            {
                return false;
            }
        }

        if (position.y > surfaceY + 0.5f)
        {
            return false;
        }

        depth = Physics.Raycast(new Vector3(position.x, surfaceY + 0.5f, position.z), Vector3.down, out var ground, 200f, Layers.TerrainMask, QueryTriggerInteraction.Ignore)
            ? surfaceY - ground.point.y
            : 200f;
        return depth > 0f;
    }

    internal static string ResolveEvent(string suffix, string mustContain)
    {
        var key = suffix + "|" + mustContain;
        if (ResolvedEvents.TryGetValue(key, out var cached))
        {
            return cached;
        }

        if (!FMOD_StudioSystem.TryGetInstance(out var studio))
        {
            return string.Empty;
        }

        var path = string.Empty;
        var events = studio.DumpAllEvents();
        for (var i = 0; events != null && i < events.Count; i++)
        {
            var candidate = events[i];
            if (candidate != null && candidate.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && candidate.Contains(mustContain, StringComparison.OrdinalIgnoreCase))
            {
                path = candidate;
                break;
            }
        }

        ResolvedEvents[key] = path;
        RLog.Msg(path.Length == 0
            ? $"[{ModMain.ModName}] No sound event ends with '{suffix}' (containing '{mustContain}'), it will be silent."
            : $"[{ModMain.ModName}] Using sound '{path}'.");
        return path;
    }

    internal static void PlayEvent(string path, Vector3 position, float volume = 1f)
    {
        if (string.IsNullOrEmpty(path) || !FMOD_StudioSystem.TryGetInstance(out var studio))
        {
            return;
        }

        var instance = studio.GetEvent(path);
        if (!instance.isValid())
        {
            return;
        }

        instance.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(position));
        if (volume < 1f)
        {
            instance.setVolume(Mathf.Clamp01(volume));
        }
        instance.start();
        instance.release();
    }
}

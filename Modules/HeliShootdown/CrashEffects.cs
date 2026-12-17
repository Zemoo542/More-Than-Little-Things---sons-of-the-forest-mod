using System;
using System.Collections.Generic;
using System.Globalization;
using Construction.Utils;
using Il2CppInterop.Runtime;
using RedLoader;
using Sons.Gameplay.TreeCutting;
using Sons.Items.Core;
using Sons.Weapon;
using SonsSdk;
using TheForest.Items.Utils;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace MoreThanLittleThings.Modules.HeliShootdown;

internal static class CrashEffects
{


    private const int TorchId = 503;

    private static GameObject? _explosionPrefab;

    internal static void MetalHit(Vector3 point, Vector3 from)
    {
        ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.Sparks, point, Quaternion.LookRotation(from - point), Vector3.zero, false);
        HeliSounds.PlayHit(point);
    }

    internal static List<GameObject> AttachSmoke(Transform parent, Vector3 localPosition, float scale, float puffInterval, float lifetimeMultiplier)
    {
        var roots = new List<GameObject>();
        var template = GameTools.SmokeTemplate();
        if (template == null)
        {
            return roots;
        }

        var copy = Object.Instantiate(template.gameObject, parent);
        copy.name = "HeliShootdownSmoke";
        foreach (var child in copy.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (child.gameObject != copy && !child.name.Contains("smoke", StringComparison.OrdinalIgnoreCase))
            {
                Object.Destroy(child.gameObject);
            }
        }

        copy.transform.localPosition = localPosition;
        copy.transform.rotation = template.transform.rotation;
        copy.transform.localScale = Vector3.one * scale;
        copy.SetActive(true);
        foreach (var child in copy.GetComponentsInChildren<ParticleSystem>(true))
        {
            child.gameObject.SetActive(true);
            child.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = child.main;
            main.loop = true;
            main.duration = puffInterval;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetimeMultiplier *= lifetimeMultiplier;
            child.Play();
        }

        roots.Add(copy);
        return roots;
    }

    internal static List<GameObject> AttachFire(Transform parent, Vector3 localPosition, float scale)
    {
        var roots = new List<GameObject>();
        var torch = ItemTools.GetHeldPrefab(TorchId);
        if (torch == null)
        {
            RLog.Error($"[{ModMain.ModName}] Torch prefab not found, the falling helicopter will have no flames.");
            return roots;
        }

        var systems = torch.GetComponentsInChildren<ParticleSystem>(true);
        foreach (var system in systems)
        {
            var nested = false;
            foreach (var other in systems)
            {
                if (other != system && system.transform.IsChildOf(other.transform))
                {
                    nested = true;
                    break;
                }
            }

            if (nested)
            {
                continue;
            }

            var copy = Object.Instantiate(system.gameObject, parent);
            copy.transform.localPosition = localPosition;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one * scale;
            copy.SetActive(true);
            foreach (var child in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                child.gameObject.SetActive(true);
                var main = child.main;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                child.Play();
            }

            roots.Add(copy);
        }

        return roots;
    }

    internal static void Explode(Vector3 point)
    {
        var prefab = ExplosionPrefab();
        if (prefab == null)
        {
            RLog.Error($"[{ModMain.ModName}] No explosion prefab found, the crash will not explode.");
            return;
        }

        var holder = new GameObject("HeliShootdownExplosionHolder");
        holder.SetActive(false);
        var explosion = Object.Instantiate(prefab, holder.transform);
        explosion.transform.SetPositionAndRotation(point, Quaternion.identity);
        foreach (var explode in explosion.GetComponentsInChildren<global::Explode>(true))
        {
            explode.SetIsOwner(true);
        }

        explosion.transform.SetParent(null, true);
        explosion.SetActive(true);
        Object.Destroy(holder);
    }

    internal static void Splash(Vector3 surface, float radius)
    {
        GameTools.WaterPlume(surface, 3f);
        GameTools.BigSplash(surface, Mathf.Clamp(radius * 0.8f, 4f, 10f));
        for (var i = 0; i < 6; i++)
        {
            var angle = i * Mathf.PI / 3f;
            GameTools.BigSplash(surface + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * 0.6f, Mathf.Clamp(radius * 0.4f, 2f, 6f));
        }

        GameTools.SplashBurst(surface, radius * 1.2f, 24);
        RLog.Msg($"[{ModMain.ModName}] Helicopter hit the water at {surface}.");
    }

    private static GameObject? ExplosionPrefab()
    {
        if (_explosionPrefab != null)
        {
            return _explosionPrefab;
        }

        foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Bomb>()))
        {
            var bomb = found.TryCast<Bomb>();
            if (bomb != null && bomb.Explosion != null)
            {
                _explosionPrefab = bomb.Explosion;
                RLog.Msg($"[{ModMain.ModName}] Using explosion '{_explosionPrefab.name}' from '{bomb.name}'.");
                break;
            }
        }

        return _explosionPrefab;
    }

    internal static void FellTrees(Vector3 point, float radius)
    {
        if (radius <= 0f)
        {
            return;
        }

        var felled = new HashSet<int>();
        foreach (var collider in Physics.OverlapSphere(point, radius, Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            var tree = collider.GetComponentInParent<TreeSwapper>();
            if (tree == null)
            {
                continue;
            }

            var away = Vector3.ProjectOnPlane(tree.transform.position - point, Vector3.up);
            if (away.sqrMagnitude > (radius + 2f) * (radius + 2f) || !felled.Add(tree.GetInstanceID()))
            {
                continue;
            }

            tree.InstantCutForceFall(away.sqrMagnitude > 0.01f ? away.normalized : Random.onUnitSphere);
        }

        if (felled.Count > 0)
        {
            RLog.Msg($"[{ModMain.ModName}] Crash knocked down {felled.Count} tree(s).");
        }
    }

    private static List<(int ItemId, int Count)> ParseLootTable()
    {
        var table = new List<(int, int)>();
        foreach (var entry in Settings.Heli.LootTable.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var itemId) && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0)
            {
                table.Add((itemId, count));
            }
            else
            {
                RLog.Warning($"[{ModMain.ModName}] Ignoring loot table entry '{entry}', expected itemId:count.");
            }
        }

        return table;
    }

    internal static void SpawnLoot(Vector3 center, float ring)
    {
        var table = ParseLootTable();
        var min = Mathf.RoundToInt(Settings.Heli.LootMin.Value);
        var max = Mathf.Max(min, Mathf.RoundToInt(Settings.Heli.LootMax.Value));
        if (table.Count == 0 || max == 0)
        {
            return;
        }

        var count = Random.Range(min, max + 1);
        var startAngle = Random.Range(0f, 360f);
        for (var i = 0; i < count; i++)
        {
            var (itemId, amount) = table[Random.Range(0, table.Count)];
            var item = ItemDatabaseManager.ItemById(itemId);
            if (item == null)
            {
                RLog.Warning($"[{ModMain.ModName}] Loot item {itemId} does not exist, skipped.");
                continue;
            }

            var angle = startAngle + 360f * i / count + Random.Range(-20f, 20f);
            var position = center + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * (ring + Random.Range(0f, 3f));
            if (Physics.Raycast(position + Vector3.up * 20f, Vector3.down, out var hit, 60f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
            {
                position = hit.point;
            }

            ItemUtils.SpawnItemPickup(item, position + Vector3.up * 0.4f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), Vector3.zero, shouldDespawn: false, itemCount: amount);
        }

        RLog.Msg($"[{ModMain.ModName}] Spawned {count} loot pickup(s) at the crash site.");
    }
}

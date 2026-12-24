using System;
using System.Collections.Generic;
using Construction.Utils;
using RedLoader;
using Sons.Cutscenes;
using Sons.Gameplay;
using Sons.Gameplay.GPS;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules.HeliShootdown;

internal static class CrashSite
{
    private const float SinkDepth = 0.4f;

    internal static GameObject? Spawn(Vector3 ground, float yaw, out Bounds bounds)
    {
        bounds = default;
        var crash = FindCrash(Settings.Heli.WreckStyle.Value);
        if (crash == null)
        {
            return null;
        }

        var wreckPrefab = crash._crashedHelicopterGo;
        if (wreckPrefab == null)
        {
            RLog.Error($"[{ModMain.ModName}] {crash.GetIl2CppType().Name} has no crashed helicopter prefab.");
            return null;
        }

        var rotation = Quaternion.Euler(0f, yaw, 0f);
        var wreck = Object.Instantiate(wreckPrefab, ground, rotation);
        wreck.name = "HeliShootdownCrashSite";
        Vector3? crateOffset = null;
        foreach (var renderer in wreck.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.name == "StorageCrateBLid")
            {
                crateOffset = wreck.transform.InverseTransformPoint(renderer.bounds.center);
                renderer.gameObject.SetActive(false);
                break;
            }
        }

        var renderers = new List<string>();
        if (TryRenderedBounds(wreck, renderers, out bounds))
        {
            var shift = new Vector3(ground.x - bounds.center.x, ground.y - bounds.min.y - SinkDepth, ground.z - bounds.center.z);
            wreck.transform.position += shift;
            bounds.center += shift;
        }
        else
        {
            bounds = new Bounds(ground + Vector3.up * 2f, Vector3.one * 4f);
        }

        RLog.Msg($"[{ModMain.ModName}] Spawned crash site '{wreckPrefab.name}' from {crash.GetIl2CppType().Name}, {renderers.Count} visible mesh(es), size {bounds.size}: {string.Join(", ", renderers.GetRange(0, Math.Min(renderers.Count, 12)))}");

        var pickupsPrefab = crash._placedPickups;
        if (pickupsPrefab == null)
        {
            RLog.Warning($"[{ModMain.ModName}] {crash.GetIl2CppType().Name} has no crash site pickups.");
            return wreck;
        }

        var holder = new GameObject("HeliShootdownPickupHolder");
        holder.SetActive(false);
        var pickups = Object.Instantiate(pickupsPrefab, wreck.transform.position, rotation, holder.transform);
        pickups.name = "HeliShootdownCrashPickups";
        if (crateOffset.HasValue)
        {
            var spot = wreck.transform.TransformPoint(crateOffset.Value);
            for (var i = 0; i < pickups.transform.childCount; i++)
            {
                var template = pickups.transform.GetChild(i);
                if (template.name.Contains(".BasicStorageCrateItems.", StringComparison.Ordinal))
                {
                    var crate = Object.Instantiate(template.gameObject, spot, template.rotation, pickups.transform);
                    crate.name = "HeliShootdownStorageCrate";
                    break;
                }
            }
        }

        var crashId = Guid.NewGuid().ToString("N").Substring(0, 8);
        var cases = pickups.GetComponentsInChildren<ContainerItemSpawner>(true);
        for (var i = 0; i < cases.Length; i++)
        {
            cases[i].SetContainerId($"MTLT_HeliCrash_{crashId}_{i}");
        }

        pickups.transform.SetParent(null, true);
        Object.Destroy(holder);
        var names = new List<string>();
        for (var i = 0; i < pickups.transform.childCount; i++)
        {
            var child = pickups.transform.GetChild(i);
            names.Add(child.name);
            var origin = new Vector3(child.position.x, ground.y + 30f, child.position.z);
            if (Physics.Raycast(origin, Vector3.down, out var hit, 80f, Layers.TerrainMask, QueryTriggerInteraction.Ignore))
            {
                child.position = hit.point + Vector3.up * 0.15f;
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Spawned crash site pickups '{pickupsPrefab.name}' with {cases.Length} fresh container(s): {string.Join(", ", names)}");
        RemoveMapIcons(wreck);
        return wreck;
    }

    private static void RemoveMapIcons(GameObject wreck)
    {
        var removed = new List<string>();
        foreach (var locator in wreck.GetComponentsInChildren<GPSLocator>(true))
        {
            removed.Add(locator.name);
            Object.Destroy(locator);
        }

        RLog.Msg($"[{ModMain.ModName}] Removed {removed.Count} map icon(s) from the wreck: {string.Join(", ", removed)}.");
    }

    private static CrashCutsceneBase? FindCrash(string style)
    {
        var manager = CutsceneManager._instance;
        var opening = manager == null || manager._openingCutscene == null ? null : manager._openingCutscene.GetComponent<OpeningCutscene>();
        if (opening == null)
        {
            RLog.Error($"[{ModMain.ModName}] Opening cutscene prefab not found, using the falling wreck instead.");
            return null;
        }

        var available = new List<string>();
        foreach (var prefab in opening._helicopterCrashCutscenes)
        {
            var crash = prefab == null ? null : prefab.GetComponent<CrashCutsceneBase>();
            if (crash == null)
            {
                continue;
            }

            var type = crash.GetIl2CppType().Name;
            available.Add(type);
            if (type.Contains(style, StringComparison.OrdinalIgnoreCase))
            {
                return crash;
            }
        }

        RLog.Error($"[{ModMain.ModName}] No crash type matching WreckStyle '{style}'. Available: {string.Join(", ", available)}.");
        return null;
    }

    private static bool TryRenderedBounds(GameObject root, List<string> names, out Bounds bounds)
    {
        bounds = default;
        var found = false;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || (renderer.TryCast<MeshRenderer>() == null && renderer.TryCast<SkinnedMeshRenderer>() == null))
            {
                continue;
            }

            names.Add(renderer.name);
            if (found)
            {
                bounds.Encapsulate(renderer.bounds);
            }
            else
            {
                bounds = renderer.bounds;
                found = true;
            }
        }

        return found;
    }
}

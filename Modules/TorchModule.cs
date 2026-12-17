using System;
using HarmonyLib;
using RedLoader;
using Sons.Gui;
using TheForest.Player.Actions;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class TorchModule : IModule
{
    private const float FloorNormal = 0.6f;
    private const float WallLift = 0.35f;
    private const float Embed = 0.04f;

    private static string _loggedRecipe = "";
    private static string _loggedStick = "";

    public string Name => "Torches Anywhere";

    public bool Enabled => Settings.Torches.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(PlayerStructurePlaceAction.SinglePlaceOperation), nameof(PlayerStructurePlaceAction.SinglePlaceOperation.TheForest_Player_Actions_PlayerStructurePlaceAction_IPlaceOperation_Update)),
            postfix: new HarmonyMethod(typeof(TorchModule), nameof(UpdatePostfix)));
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

    private static void UpdatePostfix(PlayerStructurePlaceAction.SinglePlaceOperation __instance)
    {
        if (!Settings.Torches.Enabled.Value)
        {
            return;
        }

        var recipe = __instance.Recipe;
        if (recipe == null || recipe.Name == null || recipe.Name.IndexOf("torch", StringComparison.OrdinalIgnoreCase) < 0)
        {
            return;
        }

        if (_loggedRecipe != recipe.Name)
        {
            _loggedRecipe = recipe.Name;
            RLog.Msg($"[{ModMain.ModName}] Placing '{recipe.Name}' (anchor {recipe.Anchor}): any surface allowed.");
        }

        var ray = __instance._rayTransform;
        if (ray == null)
        {
            return;
        }

        var root = __instance._placementTargetRoot;
        var range = __instance._maxPlacementRange * Mathf.Max(1f, recipe.MaxDistanceMultiplier);
        RaycastHit? nearest = null;
        foreach (var candidate in Physics.RaycastAll(ray.position, ray.forward, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            var other = candidate.collider.transform;
            if (other.IsChildOf(root) || (LocalPlayer.Transform != null && other.IsChildOf(LocalPlayer.Transform)))
            {
                continue;
            }

            if (nearest == null || candidate.distance < nearest.Value.distance)
            {
                nearest = candidate;
            }
        }

        if (nearest is not { } hit)
        {
            return;
        }

        root.position = hit.point;
        var facing = ray.position - hit.point;
        facing.y = 0f;
        __instance.ProcessRotationAndAlignment(hit.normal.y < FloorNormal ? hit.normal : facing.sqrMagnitude < 0.0001f ? -ray.forward : facing.normalized);
        Align(root, hit.point, hit.normal);
        __instance.HasValidPlacementTarget = true;
        __instance.TogglePlaceIcon(true);
        UiManager.SetActive("construction.Place", true);
    }

    private static void Align(Transform root, Vector3 point, Vector3 normal)
    {
        MeshFilter? stick = null;
        var length = 0f;
        var axis = Vector3.up;
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.sharedMesh == null)
            {
                continue;
            }

            var size = Vector3.Scale(filter.sharedMesh.bounds.size, filter.transform.lossyScale);
            var longest = Mathf.Max(size.x, size.y, size.z);
            if (longest > length)
            {
                length = longest;
                stick = filter;
                axis = longest == size.x ? Vector3.right : longest == size.y ? Vector3.up : Vector3.forward;
            }
        }

        if (stick == null)
        {
            return;
        }

        var center = stick.transform.TransformPoint(stick.sharedMesh.bounds.center);
        var direction = stick.transform.TransformDirection(axis).normalized;
        var flame = root.GetComponentInChildren<Light>(true);
        var tip = flame != null ? flame.transform.position : center + Vector3.up;
        if (Vector3.Dot(tip - center, direction) < 0f)
        {
            direction = -direction;
        }

        if (_loggedStick != stick.name)
        {
            _loggedStick = stick.name;
            RLog.Msg($"[{ModMain.ModName}] Torch stick '{stick.name}' ({length:F2} m, flame {(flame != null ? flame.name : "not found")}) now points out of the surface.");
        }

        var outward = (normal + Vector3.up * WallLift).normalized;
        root.rotation = Quaternion.FromToRotation(direction, outward) * root.rotation;
        var baseEnd = stick.transform.TransformPoint(stick.sharedMesh.bounds.center) - outward * length * 0.5f;
        root.position += point - normal * Embed - baseEnd;
    }
}

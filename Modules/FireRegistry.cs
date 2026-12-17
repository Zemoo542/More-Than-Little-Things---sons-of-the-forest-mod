using System;
using System.Collections.Generic;
using Construction;
using HarmonyLib;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal static class FireRegistry
{
    private static readonly Dictionary<IntPtr, CookingFireNew> Fires = new();

    internal static IEnumerable<CookingFireNew> All => Fires.Values;

    internal static void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(CookingFireNew), nameof(CookingFireNew.OnEnable)),
            postfix: new HarmonyMethod(typeof(FireRegistry), nameof(EnablePostfix)));
        harmony.Patch(AccessTools.Method(typeof(CookingFireNew), nameof(CookingFireNew.OnDisable)),
            postfix: new HarmonyMethod(typeof(FireRegistry), nameof(DisablePostfix)));
    }

    internal static void Clear() => Fires.Clear();

    internal static List<CookingFireNew> LitWithin(Vector3 center, float range)
    {
        var result = new List<CookingFireNew>();
        var stale = new List<IntPtr>();
        foreach (var (pointer, fire) in Fires)
        {
            if (fire == null)
            {
                stale.Add(pointer);
                continue;
            }

            if (fire.IsLit && (fire.transform.position - center).sqrMagnitude <= range * range)
            {
                result.Add(fire);
            }
        }

        foreach (var pointer in stale)
        {
            Fires.Remove(pointer);
        }

        return result;
    }

    private static void EnablePostfix(CookingFireNew __instance) => Fires[__instance.Pointer] = __instance;

    private static void DisablePostfix(CookingFireNew __instance) => Fires.Remove(__instance.Pointer);
}

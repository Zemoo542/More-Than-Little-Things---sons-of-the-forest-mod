using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RedLoader;
using Sons.Lodding;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed class LodModule : IModule
{
    internal static readonly string[] Presets = { "Low", "Default", "Overhauled" };

    private static IntPtr _manager;
    private static float[] _ranges = Array.Empty<float>();
    private static float[] _rangesSmall = Array.Empty<float>();
    private static float[] _stippling = Array.Empty<float>();
    private static float _lodBias = -1f;
    private static string _applied = "";
    private static MethodInfo? _grassInstance;
    private static MethodInfo? _refreshGrass;
    private static float[]? _grassArgs;
    private static bool _grassUseLodMesh;
    private static readonly Dictionary<IntPtr, (float Renderer, float Shadows)> CullOriginals = new();
    private static IntPtr _grid;
    private static readonly Dictionary<IntPtr, float> GreebleOriginals = new();
    private static float _gridRadius;
    private static bool _cullLogged;

    public string Name => "LOD";

    public bool Enabled => true;

    public void Install(HarmonyLib.Harmony harmony)
    {
        var grass = Type.GetType("AdvancedTerrainGrass.GrassManager, AdvancedTerrainGrass", false);
        var get = grass?.GetMethod("GetInstance", BindingFlags.Static | BindingFlags.Public);
        var refresh = grass?.GetMethod("RefreshGrassRenderingSettings", BindingFlags.Instance | BindingFlags.Public);
        if (get == null || refresh == null || refresh.GetParameters().Length != 13)
        {
            RLog.Warning($"[{ModMain.ModName}] Grass controls unavailable. Object LOD and culling remain active.");
            return;
        }
        harmony.Patch(refresh, prefix: new HarmonyMethod(typeof(LodModule), nameof(GrassPrefix)));
        _grassInstance = get;
        _refreshGrass = refresh;
    }

    private static void GrassPrefix(float t_DetailDensity, ref float t_CullDistance, ref float t_FadeLength, ref float t_CacheDistance, ref float t_SmallDetailFadeStart, ref float t_SmallDetailFadeLength, ref float t_DetailFadeStart, ref float t_DetailFadeLength, float t_ShadowStart, float t_ShadowFadeLength, float t_ShadowStartFoliage, float t_ShadowFadeLengthFoliage, bool t_UseLodMesh)
    {
        _grassArgs = new[] { t_DetailDensity, t_CullDistance, t_FadeLength, t_CacheDistance, t_SmallDetailFadeStart, t_SmallDetailFadeLength, t_DetailFadeStart, t_DetailFadeLength, t_ShadowStart, t_ShadowFadeLength, t_ShadowStartFoliage, t_ShadowFadeLengthFoliage };
        _grassUseLodMesh = t_UseLodMesh;
        var preset = Settings.Graphics.Lod.Value;
        var factor = GrassFactor(preset);
        var fade = FadeFactor(preset);
        t_CullDistance *= factor;
        t_FadeLength *= factor * fade;
        t_CacheDistance *= factor;
        t_SmallDetailFadeStart *= SmallDetailFactor(preset);
        t_SmallDetailFadeLength *= SmallDetailFactor(preset);
        t_DetailFadeStart *= factor;
        t_DetailFadeLength *= factor * fade;
        RLog.Msg($"[{ModMain.ModName}] Grass and small detail distances x{factor:F2}: cull {t_CullDistance:F0} m, detail fade from {t_DetailFadeStart:F0} m, small detail fade from {t_SmallDetailFadeStart:F0} m.");
    }

    public void OnGameStart(string modFolder)
    {
        _applied = "";
    }

    public void Update()
    {
        if (Settings.Graphics.Lod.Value != _applied)
        {
            Apply();
            return;
        }

        if (CullingGrid.TryGetInstance(out var grid) && grid.Pointer != _grid)
        {
            Apply();
        }
    }

    public void OnSceneChanged(bool inGame)
    {
        _applied = "";
    }

    internal static float GrassFactor(string preset) => preset switch
    {
        "Low" => 0.75f,
        "Overhauled" => 2f,
        _ => 1f
    };

    internal static float SmallFactor(string preset) => preset switch
    {
        "Low" => 0.7f,
        "Overhauled" => 4f,
        _ => 1f
    };

    internal static float SmallDetailFactor(string preset) => preset switch
    {
        "Low" => 0.75f,
        "Overhauled" => 4f,
        _ => 1f
    };

    internal static float FadeFactor(string preset) => preset switch
    {
        "Overhauled" => 2f,
        _ => 1f
    };

    internal static float CullFactor(string preset) => preset switch
    {
        "Low" => 0.75f,
        "Overhauled" => 3f,
        _ => 1f
    };

    internal static float Factor(string preset) => preset switch
    {
        "Low" => 0.7f,
        "Overhauled" => 1.8f,
        _ => 1f
    };

    internal static string Apply()
    {
        var preset = Settings.Graphics.Lod.Value;
        _applied = preset;
        var manager = LodManager.Instance;
        if (manager == null)
        {
            return "LOD manager not loaded yet.";
        }

        if (manager.Pointer != _manager)
        {
            _manager = manager.Pointer;
            _ranges = Copy(manager.RangeMultiplierPerQuality);
            _rangesSmall = Copy(manager.RangeMultiplierPerQualitySmall);
            _stippling = Copy(manager.StipplingRangeMultiplierPerQuality);
        }

        if (_lodBias < 0f)
        {
            _lodBias = QualitySettings.lodBias;
        }

        var factor = Factor(preset);
        Scale(manager.RangeMultiplierPerQuality, _ranges, factor);
        Scale(manager.RangeMultiplierPerQualitySmall, _rangesSmall, SmallFactor(preset));
        Scale(manager.StipplingRangeMultiplierPerQuality, _stippling, factor * FadeFactor(preset));
        QualitySettings.lodBias = _lodBias * factor;
        LodManager.SetDrawDistanceQuality(LodManager.GetDrawDistanceQualitySetting());
        var cull = CullDistanceManager.Instance;
        var cullNote = "prop culling not loaded yet";
        if (cull != null)
        {
            cullNote = $"prop pop-in distance x{CullFactor(preset):F2} ({ApplyCull(cull, CullFactor(preset))} layers)";
        }

        var gridNote = "culling grid not loaded yet";
        if (CullingGrid.TryGetInstance(out var grid))
        {
            if (grid.Pointer != _grid)
            {
                _grid = grid.Pointer;
                _gridRadius = grid._onRadius;
            }

            grid._onRadius = _gridRadius * CullFactor(preset);
            gridNote = $"object grid radius {_gridRadius:F0} -> {grid._onRadius:F0} m";
        }

        var greebleNote = Greebles(CullFactor(preset));
        var grassNote = _refreshGrass == null ? "grass controls unavailable" : "grass not loaded yet";
        if (_refreshGrass != null && _grassArgs != null)
        {
            try
            {
                var grass = _grassInstance!.Invoke(null, null) as Object;
                if (grass != null)
                {
                    var args = new object[13];
                    for (var i = 0; i < _grassArgs.Length; i++) args[i] = _grassArgs[i];
                    args[12] = _grassUseLodMesh;
                    _refreshGrass.Invoke(grass, args);
                    grassNote = $"grass x{GrassFactor(preset):F2}";
                }
            }
            catch (Exception error)
            {
                RLog.Error($"[{ModMain.ModName}] Grass refresh failed: {error}");
                grassNote = "grass refresh failed";
            }
        }

        var message = $"LOD preset {preset}: ranges x{factor:F2}, small objects x{SmallFactor(preset):F2}, fade-in x{FadeFactor(preset):F2}, lodBias {QualitySettings.lodBias:F2}, {grassNote}, {cullNote}, {gridNote}, {greebleNote}.";
        RLog.Msg($"[{ModMain.ModName}] {message}");
        return message;
    }

    private static string Greebles(float factor)
    {
        var zones = Object.FindObjectsOfType<GreebleZone>();
        var lowest = float.MaxValue;
        var highest = 0f;
        foreach (var zone in zones)
        {
            if (!GreebleOriginals.TryGetValue(zone.Pointer, out var original))
            {
                original = zone.ToggleDistance;
                GreebleOriginals[zone.Pointer] = original;
            }

            zone.ToggleDistance = original * factor;
            lowest = Mathf.Min(lowest, original);
            highest = Mathf.Max(highest, original);
        }

        return zones.Length == 0 ? "no scatter zones loaded" : $"{zones.Length} scatter zones spawn from {lowest:F0}-{highest:F0} m -> x{factor:F2}";
    }

    private static int ApplyCull(CullDistanceManager cull, float factor)
    {
        var count = Scale(cull._settingsAsset, factor);
        cull.UpdateCullDistances();
        return count;
    }

    private static int Scale(CullDistanceSettings? settings, float factor)
    {
        if (settings == null || settings._settings == null)
        {
            return 0;
        }

        var list = new List<string>();
        foreach (var layer in settings._settings)
        {
            if (layer == null)
            {
                continue;
            }

            if (!CullOriginals.TryGetValue(layer.Pointer, out var original))
            {
                original = (layer.Renderer, layer.Shadows);
                CullOriginals[layer.Pointer] = original;
            }

            layer.Renderer = original.Renderer * factor;
            layer.Shadows = original.Shadows * factor;
            list.Add($"{LayerMask.LayerToName(layer.LayerIndex)} {original.Renderer:F0}->{layer.Renderer:F0} m");
        }

        if (!_cullLogged)
        {
            _cullLogged = true;
            RLog.Msg($"[{ModMain.ModName}] Prop cull distances in '{settings.name}': {string.Join(", ", list)}.");
        }

        return list.Count;
    }

    private static float[] Copy(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float> source)
    {
        var copy = new float[source.Length];
        for (var i = 0; i < copy.Length; i++)
        {
            copy[i] = source[i];
        }

        return copy;
    }

    private static void Scale(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float> target, float[] original, float factor)
    {
        for (var i = 0; i < original.Length && i < target.Length; i++)
        {
            target[i] = original[i] * factor;
        }
    }
}

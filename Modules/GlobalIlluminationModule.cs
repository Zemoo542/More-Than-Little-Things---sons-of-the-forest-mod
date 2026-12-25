using System;
using System.Collections.Generic;
using RedLoader;
using Sons.Weapon;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace MoreThanLittleThings.Modules;

internal sealed class GlobalIlluminationModule : IModule
{
    internal static readonly string[] Presets = { "Off", "Low", "Normal", "High", "Overhauled" };

    private const string Prefix = "MTLT_GI_";
    private const int PoolSize = 20;
    private const float SceneLightRadius = 25f;
    private const float ShadowRadius = 15f;
    private const float SunSampleRadius = 18f;
    private const float MaxLocalLumen = 1800f;
    private const float MaxSunLumen = 5000f;
    private const float SceneScanInterval = 4f;

    private static readonly Tier[] Tiers =
    {
        new(0, 0, 0, 0f),
        new(2, 3, 0, 6f),
        new(3, 5, 0, 8f),
        new(4, 7, 1, 10f),
        new(7, 12, 2, 15f)
    };

    private static readonly List<Bounce> Pool = new();
    private static readonly List<Light> SceneLights = new();
    private static readonly Dictionary<IntPtr, (Light Light, LightShadows Original)> ShadowOverrides = new();
    private static float _nextRay;
    private static float _nextScan;
    private static bool _active;

    public string Name => "Global Illumination";

    public bool Enabled => true;

    public void Install(HarmonyLib.Harmony harmony)
    {
    }

    public void OnGameStart(string modFolder)
    {
        if (Pool.Count > 0)
        {
            return;
        }

        for (var i = 0; i < PoolSize; i++)
        {
            var go = new GameObject($"{Prefix}{i}");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var data = go.AddHDLight(HDLightTypeAndShape.Point);
            data.EnableShadows(false);
            data.affectsVolumetric = false;
            data.affectSpecular = false;
            data.SetRange(8f);
            data.SetIntensity(0f, LightUnit.Lumen);
            go.SetActive(false);
            Pool.Add(new Bounce(go, data));
        }

        RLog.Msg($"[{ModMain.ModName}] Global illumination pool ready ({PoolSize} bounce lights).");
    }

    public void OnSceneChanged(bool inGame)
    {
        if (_active)
        {
            Shutdown();
        }

        SceneLights.Clear();
        ShadowOverrides.Clear();
        _active = false;
    }

    public void Update()
    {
        var tierIndex = Math.Max(0, Array.IndexOf(Presets, Settings.Graphics.GlobalIllumination.Value));
        var tier = Tiers[tierIndex];
        if (tierIndex == 0 || Pool.Count == 0)
        {
            if (_active)
            {
                Shutdown();
            }

            return;
        }

        _active = true;
        var now = Time.time;
        if (now >= _nextScan)
        {
            _nextScan = now + SceneScanInterval;
            ScanSceneLights();
        }

        if (now >= _nextRay)
        {
            _nextRay = now + 1f / tier.RayHz;
            Sample(tier);
            ApplyShadows(tier.Shadows);
        }

        var blend = Mathf.Clamp01(Time.deltaTime * 6f);
        foreach (var bounce in Pool)
        {
            bounce.Step(blend);
        }

    }

    private static void Shutdown()
    {
        _active = false;
        foreach (var bounce in Pool)
        {
            bounce.Off();
        }

        ApplyShadows(0);

        RLog.Msg($"[{ModMain.ModName}] Global illumination off.");
    }

    private static void ScanSceneLights()
    {
        SceneLights.Clear();
        var center = LocalPlayer.Transform.position;
        foreach (var light in UnityEngine.Object.FindObjectsOfType<Light>())
        {
            if (light == null || !light.enabled || light.intensity <= 0f || light.type == LightType.Directional)
            {
                continue;
            }

            var go = light.gameObject;
            if (go.name.StartsWith(Prefix, StringComparison.Ordinal) || (light.transform.position - center).sqrMagnitude > SceneLightRadius * SceneLightRadius)
            {
                continue;
            }

            SceneLights.Add(light);
        }

        SceneLights.Sort((a, b) => (a.transform.position - center).sqrMagnitude.CompareTo((b.transform.position - center).sqrMagnitude));
    }

    private static void Sample(Tier tier)
    {
        var used = 0;
        var strength = Settings.Graphics.GiStrength.Value;
        var sun = RenderSettings.sun;
        if (sun != null && sun.enabled)
        {
            var sunData = sun.GetComponent<HDAdditionalLightData>();
            var lux = sunData == null ? sun.intensity : sunData.intensity;
            var center = LocalPlayer.Transform.position;
            var direction = sun.transform.forward;
            var offset = Time.frameCount * 0.37f;
            for (var i = 0; i < tier.Sun; i++)
            {
                var angle = offset + i * Mathf.PI * 2f / tier.Sun;
                var radius = Mathf.Lerp(6f, SunSampleRadius, (i % 3) / 2f);
                var origin = center + new Vector3(Mathf.Cos(angle) * radius, 30f, Mathf.Sin(angle) * radius);
                if (!Physics.Raycast(origin, Vector3.down, out var hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || IsPlayer(hit.collider))
                {
                    continue;
                }

                if (Physics.Raycast(hit.point + hit.normal * 0.2f, -direction, 300f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                if (LayerMask.LayerToName(hit.collider.gameObject.layer).Contains("Water", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var tint = Color.Lerp(Color.white, SurfaceTint(hit.collider), 0.35f);
                var lumen = Mathf.Min(lux * 0.05f * tint.maxColorComponent, MaxSunLumen) * strength;
                Pool[used++].Target(hit.point + hit.normal * 2f, sun.color * tint, lumen, Mathf.Lerp(7f, 11f, (i % 2)));
            }
        }

        for (var i = 0; i < SceneLights.Count && i < tier.Local && used < Pool.Count; i++)
        {
            var light = SceneLights[i];
            if (light == null || !light.enabled)
            {
                continue;
            }

            var source = light.transform.position;
            var direction = light.type == LightType.Spot ? light.transform.forward : Vector3.down;
            if (!Physics.Raycast(source + direction * 0.3f, direction, out var hit, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || IsPlayer(hit.collider))
            {
                continue;
            }

            var tint = SurfaceTint(hit.collider);
            var color = Color.Lerp(light.color, light.color * tint, 0.5f);
            var lumen = Mathf.Min(SourceLumen(light) * 0.15f, MaxLocalLumen) * strength;
            var range = Mathf.Lerp(10f, 6f, Mathf.Clamp01(hit.distance / 12f));
            Pool[used++].Target(hit.point + hit.normal * 0.6f, color, lumen, range);
        }

        for (var i = used; i < Pool.Count; i++)
        {
            Pool[i].FadeOut();
        }
    }

    private static void ApplyShadows(int count)
    {
        var center = LocalPlayer.Transform == null ? Vector3.zero : LocalPlayer.Transform.position;
        var chosen = new HashSet<IntPtr>();
        foreach (var light in SceneLights)
        {
            if (chosen.Count >= count)
            {
                break;
            }

            if (light == null || light.type != LightType.Point || !IsFire(light) || (light.transform.position - center).sqrMagnitude > ShadowRadius * ShadowRadius)
            {
                continue;
            }

            chosen.Add(light.Pointer);
            if (!ShadowOverrides.ContainsKey(light.Pointer))
            {
                ShadowOverrides[light.Pointer] = (light, light.shadows);
                light.shadows = LightShadows.Soft;
            }
        }

        var release = new List<IntPtr>();
        foreach (var pair in ShadowOverrides)
        {
            if (!chosen.Contains(pair.Key))
            {
                if (pair.Value.Light != null)
                {
                    pair.Value.Light.shadows = pair.Value.Original;
                }

                release.Add(pair.Key);
            }
        }

        foreach (var key in release)
        {
            ShadowOverrides.Remove(key);
        }
    }

    private static bool IsPlayer(Collider collider) => LocalPlayer.Transform != null && collider.transform.IsChildOf(LocalPlayer.Transform);

    private static bool IsFire(Light light)
    {
        var color = light.color;
        return color.r > color.b * 1.4f && color.r > 0.5f;
    }

    private static float SourceLumen(Light light)
    {
        var data = light.GetComponent<HDAdditionalLightData>();
        if (data == null)
        {
            return light.intensity * 100f;
        }

        return data.lightUnit switch
        {
            LightUnit.Lumen => data.intensity,
            LightUnit.Candela => data.intensity * 4f * Mathf.PI,
            _ => 3000f
        };
    }

    private static Color SurfaceTint(Collider collider) => UnderfootSurfaceDetector.GetSurfaceType(collider) switch
    {
        UnderfootSurfaceDetector.SurfaceType.Snow or UnderfootSurfaceDetector.SurfaceType.Ice => new Color(0.9f, 0.92f, 0.96f),
        UnderfootSurfaceDetector.SurfaceType.Grass or UnderfootSurfaceDetector.SurfaceType.Leaves => new Color(0.45f, 0.6f, 0.3f),
        UnderfootSurfaceDetector.SurfaceType.Dirt or UnderfootSurfaceDetector.SurfaceType.Mud or UnderfootSurfaceDetector.SurfaceType.Gravel => new Color(0.55f, 0.45f, 0.35f),
        UnderfootSurfaceDetector.SurfaceType.Sand => new Color(0.85f, 0.75f, 0.55f),
        UnderfootSurfaceDetector.SurfaceType.Wood => new Color(0.6f, 0.45f, 0.3f),
        UnderfootSurfaceDetector.SurfaceType.Rock => new Color(0.55f, 0.55f, 0.55f),
        _ => new Color(0.6f, 0.6f, 0.6f)
    };

    private readonly record struct Tier(int Sun, int Local, int Shadows, float RayHz);

    private sealed class Bounce
    {
        private readonly GameObject _go;
        private readonly HDAdditionalLightData _data;
        private Vector3 _position;
        private Color _color = Color.black;
        private float _lumen;
        private float _range = 8f;
        private Vector3 _targetPosition;
        private Color _targetColor = Color.black;
        private float _targetLumen;
        private float _targetRange = 8f;

        internal Bounce(GameObject go, HDAdditionalLightData data)
        {
            _go = go;
            _data = data;
        }

        internal void Target(Vector3 position, Color color, float lumen, float range)
        {
            if (!_go.activeSelf || _lumen < 1f)
            {
                _position = position;
            }

            _targetPosition = position;
            _targetColor = color;
            _targetLumen = lumen;
            _targetRange = range;
        }

        internal void FadeOut() => _targetLumen = 0f;

        internal void Off()
        {
            _lumen = 0f;
            _targetLumen = 0f;
            _go.SetActive(false);
        }

        internal void Step(float blend)
        {
            if (_targetLumen <= 0f && _lumen < 1f)
            {
                if (_go.activeSelf)
                {
                    _go.SetActive(false);
                }

                return;
            }

            if (!_go.activeSelf)
            {
                _go.SetActive(true);
            }

            _position = Vector3.Lerp(_position, _targetPosition, blend);
            _color = Color.Lerp(_color, _targetColor, blend);
            _lumen = Mathf.Lerp(_lumen, _targetLumen, blend);
            _range = Mathf.Lerp(_range, _targetRange, blend);
            _go.transform.position = _position;
            _data.SetColor(_color);
            _data.SetIntensity(_lumen, LightUnit.Lumen);
            _data.SetRange(_range);
        }
    }
}

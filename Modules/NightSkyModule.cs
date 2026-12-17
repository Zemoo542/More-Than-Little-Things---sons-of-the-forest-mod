using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using RedLoader;
using Sons.Environment;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace MoreThanLittleThings.Modules;

internal sealed class NightSkyModule : IModule
{
    internal static readonly string[] Presets = { "Off", "Overhauled" };

    private static readonly Dictionary<IntPtr, (PhysicallyBasedSky Sky, float Original)> Skies = new();
    private static readonly List<Meteor> Meteors = new();
    private static Material? _meteorMaterial;
    private static bool _materialFailed;
    private static string _applied = "";
    private static float _appliedBrightness = -1f;
    private static float _nextMeteor;

    public string Name => "Night Sky";

    public bool Enabled => true;

    public void Install(HarmonyLib.Harmony harmony)
    {
    }

    public void OnGameStart(string modFolder)
    {
        _applied = "";
    }

    public void OnSceneChanged(bool inGame)
    {
        Skies.Clear();
        Meteors.Clear();
        _applied = "";
    }

    public void Update()
    {
        var overhauled = Settings.Graphics.NightSky.Value == "Overhauled";
        if (Settings.Graphics.NightSky.Value != _applied || !Mathf.Approximately(_appliedBrightness, Settings.Graphics.StarBrightness.Value))
        {
            ApplyStars(overhauled);
        }

        for (var i = Meteors.Count - 1; i >= 0; i--)
        {
            if (!Meteors[i].Step(Time.deltaTime))
            {
                Meteors.RemoveAt(i);
            }
        }

        if (!overhauled || !TimeOfDayHolder.IsNight() || Time.time < _nextMeteor)
        {
            return;
        }

        _nextMeteor = Time.time + Settings.Graphics.MeteorInterval.Value * UnityEngine.Random.Range(0.4f, 1.6f);
        SpawnMeteor();
    }

    private static void ApplyStars(bool overhauled)
    {
        _applied = Settings.Graphics.NightSky.Value;
        _appliedBrightness = Settings.Graphics.StarBrightness.Value;
        foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<VolumeProfile>()))
        {
            var profile = found.TryCast<VolumeProfile>();
            if (profile == null)
            {
                continue;
            }

            foreach (var component in profile.components)
            {
                var sky = component == null ? null : component.TryCast<PhysicallyBasedSky>();
                if (sky != null && !Skies.ContainsKey(sky.Pointer))
                {
                    Skies[sky.Pointer] = (sky, sky.spaceEmissionMultiplier.value);
                }
            }
        }

        foreach (var (sky, original) in Skies.Values)
        {
            if (sky == null)
            {
                continue;
            }

            sky.spaceEmissionMultiplier.overrideState = true;
            sky.spaceEmissionMultiplier.value = overhauled ? original * _appliedBrightness : original;
        }

        RLog.Msg($"[{ModMain.ModName}] Night sky {_applied}: star layer x{(overhauled ? _appliedBrightness : 1f):F1} on {Skies.Count} sky setting(s).");
    }

    internal static string SpawnMeteor()
    {
        var camera = Camera.main;
        if (camera == null)
        {
            return "No game camera.";
        }

        if (_meteorMaterial == null && !_materialFailed)
        {
            var shader = Shader.Find("HDRP/Unlit");
            if (shader == null)
            {
                _materialFailed = true;
                RLog.Error($"[{ModMain.ModName}] HDRP/Unlit shader not found, shooting stars are disabled.");
            }
            else
            {
                _meteorMaterial = new Material(shader);
                _meteorMaterial.SetColor("_UnlitColor", new Color(1f, 0.95f, 0.85f) * 6f);
            }
        }

        if (_meteorMaterial == null)
        {
            return "Shooting stars are unavailable (no shader).";
        }

        var distance = Mathf.Min(900f, camera.farClipPlane * 0.8f);
        var heading = UnityEngine.Random.Range(0f, 360f);
        var elevation = UnityEngine.Random.Range(35f, 70f);
        var direction = Quaternion.Euler(-elevation, heading, 0f) * Vector3.forward;
        var start = camera.transform.position + direction * distance;
        var across = Vector3.Cross(direction, Vector3.up).normalized;
        var velocity = (across * (UnityEngine.Random.value < 0.5f ? -1f : 1f) + Vector3.down * UnityEngine.Random.Range(0.2f, 0.6f)).normalized * UnityEngine.Random.Range(250f, 450f);
        var go = new GameObject("MTLT_Meteor");
        go.transform.position = start;
        var trail = go.AddComponent<TrailRenderer>();
        trail.material = _meteorMaterial;
        trail.time = 0.45f;
        trail.minVertexDistance = 2f;
        var width = distance * 0.004f;
        trail.startWidth = width;
        trail.endWidth = 0f;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        Meteors.Add(new Meteor(go, trail, velocity, UnityEngine.Random.Range(0.8f, 1.6f)));
        return $"Shooting star at {elevation:F0} degrees up, heading {heading:F0}.";
    }

    private sealed class Meteor
    {
        private readonly GameObject _go;
        private readonly TrailRenderer _trail;
        private readonly Vector3 _velocity;
        private readonly float _burn;
        private float _age;

        internal Meteor(GameObject go, TrailRenderer trail, Vector3 velocity, float burn)
        {
            _go = go;
            _trail = trail;
            _velocity = velocity;
            _burn = burn;
        }

        internal bool Step(float deltaTime)
        {
            if (_go == null)
            {
                return false;
            }

            _age += deltaTime;
            if (_age < _burn)
            {
                _go.transform.position += _velocity * deltaTime;
                var left = 1f - _age / _burn;
                _trail.widthMultiplier = Mathf.Clamp01(left * 3f);
                return true;
            }

            _trail.emitting = false;
            if (_age < _burn + _trail.time)
            {
                return true;
            }

            UnityEngine.Object.Destroy(_go);
            return false;
        }
    }
}

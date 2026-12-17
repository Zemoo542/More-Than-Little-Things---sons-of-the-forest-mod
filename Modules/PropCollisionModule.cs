using System;
using Ballistics;
using Construction.Utils;
using HarmonyLib;
using RedLoader;
using Sons.TerrainDetail;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed class PropCollisionModule : IModule
{
    private const string ColliderName = "MoreThanLittleThings_Collision";
    private readonly record struct Stick(Vector3 Center, Vector3 Axis, float Height, float Radius);

    private static readonly System.Collections.Generic.Dictionary<string, Stick[]> Sticks = new()
    {
        ["StickTentA"] = new[]
        {
            new Stick(new Vector3(-0.093f, 0.266f, 0.456f), new Vector3(0.154f, 0.920f, -0.361f), 1.127f, 0.028f),
            new Stick(new Vector3(0.039f, 1.150f, 0.103f), new Vector3(0.131f, 0.917f, -0.376f), 1.092f, 0.027f),
            new Stick(new Vector3(0.442f, 0.468f, 0.049f), new Vector3(-0.367f, 0.930f, -0.002f), 1.239f, 0.035f),
            new Stick(new Vector3(0.034f, 1.474f, 0.056f), new Vector3(-0.395f, 0.918f, 0.008f), 1.270f, 0.036f),
            new Stick(new Vector3(0.333f, 0.369f, 0.302f), new Vector3(-0.278f, 0.923f, -0.266f), 0.965f, 0.031f),
            new Stick(new Vector3(0.158f, 1.114f, 0.130f), new Vector3(-0.161f, 0.969f, -0.189f), 0.919f, 0.034f),
            new Stick(new Vector3(-0.292f, 0.231f, 0.317f), new Vector3(0.205f, 0.962f, -0.182f), 0.920f, 0.034f),
            new Stick(new Vector3(-0.086f, 0.967f, 0.142f), new Vector3(0.307f, 0.910f, -0.280f), 0.967f, 0.032f),
            new Stick(new Vector3(-0.321f, 0.255f, -0.450f), new Vector3(0.269f, 0.898f, 0.347f), 1.064f, 0.032f),
            new Stick(new Vector3(-0.066f, 1.076f, -0.145f), new Vector3(0.291f, 0.899f, 0.327f), 1.087f, 0.034f),
            new Stick(new Vector3(-0.106f, 0.286f, -0.450f), new Vector3(0.313f, 0.845f, 0.433f), 0.954f, 0.037f),
            new Stick(new Vector3(0.117f, 1.015f, -0.098f), new Vector3(0.261f, 0.870f, 0.419f), 1.053f, 0.038f),
            new Stick(new Vector3(0.203f, 0.443f, -0.443f), new Vector3(-0.076f, 0.902f, 0.425f), 1.150f, 0.031f),
            new Stick(new Vector3(0.118f, 1.335f, -0.037f), new Vector3(-0.081f, 0.904f, 0.421f), 1.136f, 0.033f),
            new Stick(new Vector3(-0.552f, 0.177f, 0.236f), new Vector3(0.434f, 0.887f, -0.158f), 0.886f, 0.029f),
            new Stick(new Vector3(-0.215f, 0.851f, 0.103f), new Vector3(0.435f, 0.886f, -0.161f), 0.940f, 0.028f),
            new Stick(new Vector3(-0.411f, 0.408f, -0.285f), new Vector3(0.397f, 0.848f, 0.350f), 1.135f, 0.031f),
            new Stick(new Vector3(-0.041f, 1.239f, 0.052f), new Vector3(0.391f, 0.851f, 0.350f), 1.121f, 0.033f),
            new Stick(new Vector3(-0.412f, 0.636f, 0.035f), new Vector3(0.605f, 0.795f, -0.035f), 1.602f, 0.040f),
            new Stick(new Vector3(0.436f, 1.732f, -0.000f), new Vector3(0.604f, 0.796f, -0.038f), 1.512f, 0.041f),
            new Stick(new Vector3(0.539f, 0.404f, -0.416f), new Vector3(-0.331f, 0.849f, 0.412f), 1.107f, 0.034f),
            new Stick(new Vector3(0.239f, 1.201f, -0.038f), new Vector3(-0.306f, 0.862f, 0.404f), 1.080f, 0.031f),
            new Stick(new Vector3(0.552f, 0.339f, 0.381f), new Vector3(-0.327f, 0.908f, -0.261f), 1.064f, 0.032f),
            new Stick(new Vector3(0.265f, 1.168f, 0.133f), new Vector3(-0.303f, 0.912f, -0.277f), 1.087f, 0.034f),
            new Stick(new Vector3(0.134f, 0.185f, -0.285f), new Vector3(0.051f, 0.975f, 0.217f), 1.502f, 0.033f),
            new Stick(new Vector3(0.207f, 1.510f, -0.029f), new Vector3(0.039f, 0.990f, 0.138f), 1.533f, 0.044f),
        },
        ["StickTentB"] = new[]
        {
            new Stick(new Vector3(-0.445f, 0.378f, 0.364f), new Vector3(0.466f, 0.817f, -0.339f), 1.196f, 0.029f),
            new Stick(new Vector3(0.056f, 1.210f, 0.032f), new Vector3(0.550f, 0.772f, -0.318f), 1.173f, 0.037f),
            new Stick(new Vector3(0.572f, 0.318f, 0.408f), new Vector3(-0.604f, 0.701f, -0.379f), 1.365f, 0.035f),
            new Stick(new Vector3(-0.173f, 1.168f, -0.045f), new Vector3(-0.627f, 0.686f, -0.370f), 1.400f, 0.036f),
            new Stick(new Vector3(-0.155f, 0.210f, 0.436f), new Vector3(0.011f, 0.884f, -0.468f), 0.803f, 0.034f),
            new Stick(new Vector3(-0.105f, 0.821f, 0.154f), new Vector3(0.151f, 0.913f, -0.378f), 0.850f, 0.031f),
            new Stick(new Vector3(0.447f, 0.298f, 0.002f), new Vector3(-0.536f, 0.842f, 0.060f), 0.850f, 0.031f),
            new Stick(new Vector3(0.127f, 0.887f, 0.079f), new Vector3(-0.404f, 0.903f, 0.146f), 0.803f, 0.034f),
            new Stick(new Vector3(0.095f, 0.310f, -0.568f), new Vector3(-0.194f, 0.825f, 0.530f), 0.920f, 0.034f),
            new Stick(new Vector3(-0.020f, 0.985f, -0.186f), new Vector3(-0.113f, 0.897f, 0.426f), 0.967f, 0.032f),
            new Stick(new Vector3(0.599f, 0.132f, 0.142f), new Vector3(-0.584f, 0.797f, 0.157f), 0.696f, 0.025f),
            new Stick(new Vector3(0.297f, 0.552f, 0.224f), new Vector3(-0.530f, 0.834f, 0.154f), 0.643f, 0.025f),
            new Stick(new Vector3(0.445f, 0.361f, -0.250f), new Vector3(-0.391f, 0.902f, 0.185f), 0.982f, 0.032f),
            new Stick(new Vector3(0.135f, 1.115f, -0.097f), new Vector3(-0.362f, 0.913f, 0.190f), 1.005f, 0.034f),
            new Stick(new Vector3(0.287f, 0.086f, 0.611f), new Vector3(-0.210f, 0.862f, -0.461f), 0.954f, 0.037f),
            new Stick(new Vector3(0.101f, 0.786f, 0.187f), new Vector3(-0.224f, 0.831f, -0.510f), 1.053f, 0.038f),
            new Stick(new Vector3(-0.366f, 0.469f, -0.179f), new Vector3(0.440f, 0.876f, 0.196f), 1.274f, 0.032f),
            new Stick(new Vector3(0.142f, 1.426f, 0.029f), new Vector3(0.530f, 0.824f, 0.203f), 1.266f, 0.037f),
            new Stick(new Vector3(-0.452f, 0.309f, -0.411f), new Vector3(0.387f, 0.879f, 0.279f), 0.968f, 0.036f),
            new Stick(new Vector3(-0.121f, 1.037f, -0.184f), new Vector3(0.384f, 0.881f, 0.275f), 1.020f, 0.033f),
            new Stick(new Vector3(-0.182f, 0.424f, -0.473f), new Vector3(0.193f, 0.880f, 0.434f), 1.134f, 0.031f),
            new Stick(new Vector3(-0.008f, 1.285f, -0.060f), new Vector3(0.179f, 0.879f, 0.443f), 1.122f, 0.033f),
            new Stick(new Vector3(-0.519f, 0.408f, 0.103f), new Vector3(0.635f, 0.771f, -0.037f), 1.499f, 0.035f),
            new Stick(new Vector3(0.368f, 1.471f, 0.036f), new Vector3(0.636f, 0.771f, -0.040f), 1.589f, 0.033f),
            new Stick(new Vector3(-0.408f, 0.548f, 0.205f), new Vector3(0.361f, 0.882f, -0.302f), 1.441f, 0.034f),
            new Stick(new Vector3(0.061f, 1.665f, -0.185f), new Vector3(0.380f, 0.873f, -0.307f), 1.396f, 0.032f),
            new Stick(new Vector3(-0.214f, 0.317f, 0.036f), new Vector3(0.647f, 0.751f, 0.130f), 1.204f, 0.034f),
            new Stick(new Vector3(0.451f, 1.105f, 0.167f), new Vector3(0.632f, 0.766f, 0.114f), 1.184f, 0.031f),
            new Stick(new Vector3(-0.530f, 0.465f, -0.171f), new Vector3(0.516f, 0.803f, 0.297f), 1.415f, 0.028f),
            new Stick(new Vector3(0.154f, 1.406f, 0.230f), new Vector3(0.625f, 0.682f, 0.380f), 1.369f, 0.044f),
            new Stick(new Vector3(-0.091f, 0.328f, -0.499f), new Vector3(-0.067f, 0.888f, 0.455f), 1.332f, 0.028f),
            new Stick(new Vector3(-0.168f, 1.391f, 0.009f), new Vector3(-0.082f, 0.919f, 0.386f), 1.343f, 0.037f),
            new Stick(new Vector3(0.501f, 0.524f, 0.026f), new Vector3(-0.470f, 0.876f, -0.109f), 1.253f, 0.036f),
            new Stick(new Vector3(0.054f, 1.481f, -0.094f), new Vector3(-0.395f, 0.912f, -0.113f), 1.196f, 0.034f),
        },
    };
    private static readonly System.Collections.Generic.Dictionary<IntPtr, bool> Checked = new();
    private static bool _reported;
    private static bool _hookSeen;
    private static float _sweepAt = -1f;
    private static BallisticMaterial? _wood;

    public string Name => "Prop Collision";

    public bool Enabled => Settings.Props.TeepeeCollision.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(WorldObjectLocator), nameof(WorldObjectLocator.OnRefreshedLods)),
            postfix: new HarmonyMethod(typeof(PropCollisionModule), nameof(RefreshedPostfix)));
    }

    public void OnGameStart(string modFolder)
    {
        _sweepAt = Time.time + 8f;
    }

    public void OnSceneChanged(bool inGame)
    {
        Checked.Clear();
    }

    public void Update()
    {
        if (_sweepAt < 0f || Time.time < _sweepAt)
        {
            return;
        }

        _sweepAt = -1f;
        var count = 0;
        foreach (var renderer in Object.FindObjectsOfType<MeshRenderer>())
        {
            if (renderer.name.StartsWith("StickTent", StringComparison.Ordinal) && AddCollision(renderer.transform, renderer))
            {
                count++;
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Gave {count} loaded stick teepee(s) collision.");
    }

    private static BallisticMaterial? Wood()
    {
        if (_wood != null)
        {
            return _wood;
        }

        var handler = BulletHandler._instance;
        var fallback = handler == null || handler.ballisticSettings == null ? null : handler.ballisticSettings.DefaultBallisticMaterial;
        if (fallback == null)
        {
            return null;
        }

        _wood = Object.Instantiate(fallback);
        _wood.name = "MoreThanLittleThings_SolidWood";
        _wood.stopOnImpact = true;
        _wood.ricochetProbabilityMin = 0f;
        _wood.ricochetProbabilityMax = 0f;
        Object.DontDestroyOnLoad(_wood);
        RLog.Msg($"[{ModMain.ModName}] Teepees stop bullets and arrows with a copy of '{fallback.name}'.");
        return _wood;
    }

    private static bool AddCollision(Transform lod, MeshRenderer renderer)
    {
        var key = renderer.name.Length >= 10 ? renderer.name.Substring(0, 10) : renderer.name;
        if (!Sticks.TryGetValue(key, out var sticks) || renderer.transform.Find(ColliderName) != null)
        {
            return false;
        }

        var holder = new GameObject(ColliderName);
        holder.transform.SetParent(renderer.transform, false);
        var material = Wood();
        foreach (var stick in sticks)
        {
            var piece = new GameObject(ColliderName);
            piece.layer = Layers.Prop;
            piece.transform.SetParent(holder.transform, false);
            piece.transform.localPosition = stick.Center;
            piece.transform.localRotation = Quaternion.FromToRotation(Vector3.up, stick.Axis);
            var capsule = piece.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.height = stick.Height;
            capsule.radius = stick.Radius;
            if (material != null)
            {
                piece.AddComponent<BallisticObject>().ballisticMaterial = material;
            }
        }

        if (!_reported)
        {
            _reported = true;
            RLog.Msg($"[{ModMain.ModName}] Gave stick teepee '{lod.name}' {sticks.Length} stick colliders.");
        }

        return true;
    }

    private static void RefreshedPostfix(WorldObjectLocator __instance)
    {
        if (!Settings.Props.TeepeeCollision.Value)
        {
            return;
        }

        var currentLodTransform = __instance._currentLodTransform;
        if (currentLodTransform == null)
        {
            return;
        }

        if (!_hookSeen)
        {
            _hookSeen = true;
            RLog.Msg($"[{ModMain.ModName}] World object spawn hook is active (first: '{currentLodTransform.name}').");
        }

        var key = currentLodTransform.Pointer;
        if (Checked.TryGetValue(key, out var done) && done)
        {
            return;
        }

        try
        {
            var renderer = currentLodTransform.GetComponentInChildren<MeshRenderer>(true);
            var isTent = renderer != null && renderer.name.StartsWith("StickTent", StringComparison.Ordinal);
            Checked[key] = true;
            if (renderer == null || !isTent)
            {
                return;
            }

            AddCollision(currentLodTransform, renderer);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Teepee collision failed: {exception}");
        }
    }
}

using System;
using System.Collections.Generic;
using Construction.Utils;
using Il2CppInterop.Runtime;
using RedLoader;
using Sons.Weapon;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace MoreThanLittleThings.Modules;

internal sealed class WetFootprintsModule : IModule
{
    private const float WadeWetness = 0.7f;
    private const int MaxMarks = 90;
    private const float StepLength = 0.75f;
    private const float FireScanInterval = 2f;

    private static readonly Queue<Mark> Marks = new();
    private static readonly List<Mark> Live = new();
    private static Material? _printMaterial;
    private static Material? _dropMaterial;
    private static bool _materialFailed;
    private static float _soaked;
    private static bool _wasInWater;
    private static UnderfootSurfaceDetector? _detector;
    private static bool _layerLogged;
    private static readonly HashSet<UnderfootSurfaceDetector.SurfaceType> _rejected = new();
    private static Vector3 _lastStep;
    private static bool _leftFoot;
    private static float _nextDrip;
    private static float _nextFireScan;
    private static bool _nearFire;
    private static bool _logged;

    public string Name => "Wet Footprints";

    public bool Enabled => Settings.Wet.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Marks.Clear();
        Live.Clear();
        _soaked = 0f;
    }

    public void Update()
    {
        if (LocalPlayer.Transform == null)
        {
            return;
        }

        var now = Time.time;
        Fade(now);
        var inWater = LocalPlayer.InWater;
        var feet = LocalPlayer.Transform.position;
        var wading = !inWater && Physics.Raycast(feet + Vector3.up * 1.5f, Vector3.down, out var water, 2f, Layers.WaterMask, QueryTriggerInteraction.Collide) && water.point.y > feet.y + 0.02f;
        if (inWater || wading)
        {
            _soaked = Mathf.Max(_soaked, inWater ? 1f : WadeWetness);
            _wasInWater = true;
            _lastStep = LocalPlayer.Transform.position;
            return;
        }

        if (_wasInWater)
        {
            _wasInWater = false;
            RLog.Msg($"[{ModMain.ModName}] Left the water soaked, leaving wet footprints until dry.");
        }

        if (now >= _nextFireScan)
        {
            _nextFireScan = now + FireScanInterval;
            _nearFire = NearLitFire();
        }

        var gameWetness = LocalPlayer.Stats == null ? 0f : Mathf.Clamp01(LocalPlayer.Stats.GetWetness());
        _soaked = Mathf.Max(_soaked - Time.deltaTime / Settings.Wet.DrySeconds.Value * (_nearFire ? 4f : 1f), 0f);
        var wetness = Mathf.Max(_soaked, LocalPlayer.IsInCaves || IsSheltered() ? gameWetness : 0f);
        if (wetness < 0.12f)
        {
            return;
        }

        var position = LocalPlayer.Transform.position;
        var flat = position - _lastStep;
        flat.y = 0f;
        if (flat.magnitude >= StepLength)
        {
            _lastStep = position;
            _leftFoot = !_leftFoot;
            var side = Vector3.Cross(Vector3.up, flat.normalized) * (_leftFoot ? -0.11f : 0.11f);
            Place(position + side, flat.normalized, wetness, true);
        }

        if (now >= _nextDrip)
        {
            _nextDrip = now + Mathf.Lerp(2.5f, 0.6f, wetness) * UnityEngine.Random.Range(0.7f, 1.3f);
            var drip = position + new Vector3(UnityEngine.Random.Range(-0.25f, 0.25f), 0f, UnityEngine.Random.Range(-0.25f, 0.25f));
            Place(drip, LocalPlayer.Transform.forward, wetness, false);
        }
    }

    internal static string Soak()
    {
        _soaked = 1f;
        return "You are now soaked. Walk on wood, rock or a bunker floor to leave wet footprints.";
    }

    private static bool IsSheltered() => Physics.Raycast(LocalPlayer.MainCamTr.position, Vector3.up, 25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

    private static bool NearLitFire()
    {
        return FireRegistry.LitWithin(LocalPlayer.Transform.position, 4f).Count > 0;
    }

    private static UnderfootSurfaceDetector.SurfaceType Surface(Collider collider)
    {
        if (_detector == null && LocalPlayer.Transform != null)
        {
            _detector = LocalPlayer.Transform.GetComponentInChildren<UnderfootSurfaceDetector>(true);
        }

        return _detector != null ? _detector.Surface : UnderfootSurfaceDetector.GetSurfaceType(collider);
    }

    private static bool HardSurface(UnderfootSurfaceDetector.SurfaceType surface) => surface switch
    {
        UnderfootSurfaceDetector.SurfaceType.Wood or UnderfootSurfaceDetector.SurfaceType.Rock or UnderfootSurfaceDetector.SurfaceType.Metal
            or UnderfootSurfaceDetector.SurfaceType.MetalGrate or UnderfootSurfaceDetector.SurfaceType.Carpet or UnderfootSurfaceDetector.SurfaceType.Plastic
            or UnderfootSurfaceDetector.SurfaceType.PlasticBed or UnderfootSurfaceDetector.SurfaceType.Epoxy or UnderfootSurfaceDetector.SurfaceType.Default => true,
        _ => false
    };

    private static void Place(Vector3 point, Vector3 forward, float wetness, bool print)
    {
        if (!Physics.Raycast(point + Vector3.up * 0.4f, Vector3.down, out var hit, 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            return;
        }

        var surface = Surface(hit.collider);
        if (LocalPlayer.Transform != null && hit.collider.transform.IsChildOf(LocalPlayer.Transform))
        {
            return;
        }

        if (!HardSurface(surface))
        {
            if (_rejected.Add(surface))
            {
                RLog.Msg($"[{ModMain.ModName}] No wet footprints on {surface} ('{hit.collider.name}').");
            }

            return;
        }

        if (!Materials())
        {
            return;
        }

        var mark = Marks.Count >= MaxMarks ? Marks.Dequeue() : Create();
        if (mark.Decal == null)
        {
            Live.Remove(mark);
            mark = Create();
        }

        var decal = mark.Decal;
        var transform = decal.transform;
        transform.position = hit.point;
        transform.rotation = Quaternion.LookRotation(-hit.normal, Vector3.ProjectOnPlane(forward, hit.normal).normalized);
        var size = print ? new Vector3(0.12f, 0.28f, 0.3f) : Vector3.one * UnityEngine.Random.Range(0.08f, 0.18f) + new Vector3(0f, 0f, 0.3f);
        decal.size = size;
        if (FootprintModule.VanillaDecal != null)
        {
            decal.decalLayerMask = FootprintModule.VanillaDecal.decalLayerMask;
            decal.scaleMode = FootprintModule.VanillaDecal.scaleMode;
            if (!_layerLogged)
            {
                _layerLogged = true;
                RLog.Msg($"[{ModMain.ModName}] Wet footprints use the decal layer of the game's footprints ({decal.decalLayerMask}).");
            }
        }

        decal.material = print ? _printMaterial : _dropMaterial;
        decal.gameObject.SetActive(true);
        mark.Born = Time.time;
        mark.Life = Settings.Wet.MarkSeconds.Value * Mathf.Lerp(0.5f, 1f, wetness);
        mark.Strength = Mathf.Lerp(0.45f, 1f, wetness);
        decal.fadeFactor = mark.Strength;
        Marks.Enqueue(mark);
        if (!Live.Contains(mark))
        {
            Live.Add(mark);
        }

        if (!_logged)
        {
            _logged = true;
            RLog.Msg($"[{ModMain.ModName}] First wet {(print ? "footprint" : "drip")} on {surface} at {hit.point}.");
        }
    }

    private static void Fade(float now)
    {
        foreach (var mark in Live)
        {
            if (mark.Decal == null || !mark.Decal.gameObject.activeSelf)
            {
                continue;
            }

            var left = 1f - (now - mark.Born) / mark.Life;
            if (left <= 0f)
            {
                mark.Decal.gameObject.SetActive(false);
                continue;
            }

            mark.Decal.fadeFactor = mark.Strength * Mathf.Clamp01(left * 3f);
        }
    }

    private static Mark Create()
    {
        var go = new GameObject($"{ModMain.ModName}_WetMark");
        var decal = go.AddComponent<DecalProjector>();
        decal.pivot = Vector3.zero;
        decal.drawDistance = 60f;
        return new Mark { Decal = decal };
    }

    private static bool Materials()
    {
        if (_printMaterial != null && _dropMaterial != null)
        {
            return true;
        }

        if (_materialFailed)
        {
            return false;
        }

        var shader = Shader.Find("HDRP/Decal");
        if (shader == null)
        {
            _materialFailed = true;
            RLog.Error($"[{ModMain.ModName}] HDRP/Decal shader not found, wet footprints are disabled.");
            return false;
        }

        var template = GameDecal(shader);
        _printMaterial = MakeMaterial(shader, template, Footprint());
        _dropMaterial = MakeMaterial(shader, template, Blob(64));
        RLog.Msg($"[{ModMain.ModName}] Wet footprint decals copy the game decal '{(template == null ? "none, built from scratch" : template.name)}'.");
        return true;
    }

    private static Material? GameDecal(Shader shader)
    {
        foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>()))
        {
            var material = found.TryCast<Material>();
            if (material != null && material.shader == shader && material.IsKeywordEnabled("_COLORMAP") && material.HasProperty("_AffectAlbedo") && material.GetFloat("_AffectAlbedo") > 0.5f)
            {
                return material;
            }
        }

        return null;
    }

    private static Material MakeMaterial(Shader shader, Material? template, Texture2D texture)
    {
        var material = template != null ? new Material(template) : new Material(shader);
        if (material.HasProperty("_NormalMap"))
        {
            material.SetTexture("_NormalMap", null);
        }

        if (material.HasProperty("_MaskMap"))
        {
            material.SetTexture("_MaskMap", null);
        }

        material.SetColor("_BaseColor", new Color(0.03f, 0.03f, 0.03f, 0.55f));
        material.SetTexture("_BaseColorMap", texture);
        material.EnableKeyword("_COLORMAP");
        material.SetFloat("_DecalBlend", 0.55f);
        material.enableInstancing = true;
        return material;
    }

    private static Texture2D Blob(int size)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var noise = UnityEngine.Random.Range(0f, 100f);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var u = x / (size - 1f) * 2f - 1f;
                var v = y / (size - 1f) * 2f - 1f;
                var edge = 0.75f + Mathf.PerlinNoise(noise + x * 0.15f, noise + y * 0.15f) * 0.25f;
                var alpha = Mathf.Clamp01((edge - Mathf.Sqrt(u * u + v * v)) * 6f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        return texture;
    }

    private static Texture2D Footprint()
    {
        const int width = 32;
        const int height = 80;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var u = x / (width - 1f) * 2f - 1f;
                var v = y / (height - 1f);
                var sole = Shape(u, v, 0.62f, 0.26f, 0.85f);
                var heel = Shape(u, v, 0.17f, 0.15f, 0.7f);
                var alpha = Mathf.Max(sole, heel) * (0.75f + Mathf.PerlinNoise(x * 0.3f, y * 0.3f) * 0.25f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        return texture;
    }

    private static float Shape(float u, float v, float center, float radius, float widthScale)
    {
        var du = u / widthScale;
        var dv = (v - center) / radius;
        return Mathf.Clamp01((1f - Mathf.Sqrt(du * du + dv * dv)) * 4f);
    }

    private sealed class Mark
    {
        public DecalProjector Decal = null!;
        public float Born;
        public float Life;
        public float Strength;
    }
}

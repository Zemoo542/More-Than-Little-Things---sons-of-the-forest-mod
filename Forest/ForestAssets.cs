using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RedLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Forest;

internal sealed class ForestVisual
{
    internal readonly List<(Mesh Mesh, int[] Materials)> Parts = new();
    internal bool NoShadow;
    internal Material[] Materials = Array.Empty<Material>();
    internal Bounds Bounds;
}

internal static class ForestAssets
{
    internal static readonly HashSet<string> NoShadowKeys = new();
    internal const string ModelName = "MoreThanLittleThings_ForestModel";

    private static readonly Dictionary<string, ForestModel> Models = new();
    private static readonly Dictionary<string, ForestVisual> Visuals = new();
    private static ForestExtractor? _extractor;
    private static string _cacheFolder = "";
    private static Texture2D? _mask;

    internal static string? DataFolder { get; private set; }

    internal static bool Available => DataFolder != null;

    internal static void Initialize(string modFolder)
    {
        _cacheFolder = Path.Combine(modFolder, "Cache");
        DataFolder = ForestLocator.Find(modFolder, Settings.Forest.DataPath.Value);
        RLog.Msg(DataFolder != null
            ? $"[{ModMain.ModName}] The Forest data found through {ForestLocator.Source}: {DataFolder}"
            : $"[{ModMain.ModName}] The Forest installation was not detected. The Forest items are off, every other feature stays on. Install The Forest on Steam or put its TheForest_Data folder in Mods\\{ModMain.ModName}\\ to turn them on.");
    }

    internal static ForestModel? Model(string key, string file, string objectName, string[] skip, string[] force)
    {
        if (Models.TryGetValue(key, out var model))
        {
            return model;
        }

        var path = Path.Combine(_cacheFolder, key + ".bin");
        try
        {
            model = ForestModel.Load(path);
            if (model == null)
            {
                if (DataFolder == null)
                {
                    return null;
                }

                _extractor ??= new ForestExtractor(DataFolder);
                model = _extractor.Extract(file, objectName, skip, force);
                model.Save(path);
                RLog.Msg($"[{ModMain.ModName}] Extracted {objectName} from The Forest: {model.Parts.Count} parts, {model.Textures.Count} textures. Cached in {path}.");
                foreach (var warning in model.Warnings)
                {
                    RLog.Warning($"[{ModMain.ModName}] {objectName}: {warning}");
                }
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not load {objectName} from The Forest: {exception}");
            return null;
        }

        Models[key] = model;
        return model;
    }

    internal static void ReleaseExtractor()
    {
        _extractor?.Dispose();
        _extractor = null;
    }

    internal static ForestVisual? Visual(string key, Material baseMaterial)
    {
        if (Visuals.TryGetValue(key, out var visual))
        {
            return visual;
        }

        if (!Models.TryGetValue(key, out var model))
        {
            return null;
        }

        try
        {
            visual = Build(model, baseMaterial);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not build the {model.Name} model: {exception}");
            return null;
        }

        visual.NoShadow = NoShadowKeys.Contains(key);
        Visuals[key] = visual;
        return visual;
    }

    internal static GameObject? Attach(Transform loaded, string key, float scale, Vector3 turn, Transform? surface = null)
    {
        Renderer? source = null;
        Mesh? sourceMesh = null;
        foreach (var renderer in loaded.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name == ModelName || renderer.transform.parent?.name == ModelName)
            {
                return null;
            }

            var mesh = renderer.TryCast<SkinnedMeshRenderer>()?.sharedMesh ?? renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null)
            {
                continue;
            }

            renderer.forceRenderingOff = true;
            if (sourceMesh == null || mesh.bounds.size.sqrMagnitude > sourceMesh.bounds.size.sqrMagnitude)
            {
                source = renderer;
                sourceMesh = mesh;
            }
        }

        if (source == null || sourceMesh == null)
        {
            return null;
        }

        var visual = Visual(key, source.sharedMaterial);
        if (visual == null)
        {
            source.forceRenderingOff = false;
            return null;
        }

        var target = sourceMesh.bounds;
        var model = visual.Bounds;
        var extraTurn = Quaternion.Euler(turn);
        var turned = Rotate(model, extraTurn);
        var rotation = Quaternion.FromToRotation(LongestAxis(turned.size), LongestAxis(target.size)) * extraTurn;
        var fit = Max(target.size) / Mathf.Max(Max(model.size), 0.0001f) * scale;
        var root = new GameObject(ModelName);
        root.layer = source.gameObject.layer;
        root.transform.SetParent(source.transform, false);
        root.transform.localScale = Vector3.one * fit;
        if (surface != null)
        {
            root.transform.rotation = surface.rotation;
            var contact = new Vector3(model.center.x, model.center.y, model.min.z);
            root.transform.position += surface.position - root.transform.TransformPoint(contact);
        }
        else
        {
            root.transform.localRotation = rotation;
            root.transform.localPosition = target.center - rotation * (model.center * fit);
        }
        AddParts(root, visual);
        return root;
    }

    internal static GameObject? AttachSized(Transform target, string key, float worldSize, Vector3 turn)
    {
        var hidden = new List<Renderer>();
        var bounds = new Bounds(target.position, Vector3.zero);
        foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name == ModelName || renderer.transform.parent?.name == ModelName)
            {
                return null;
            }

            var mesh = renderer.TryCast<SkinnedMeshRenderer>()?.sharedMesh ?? renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null || !renderer.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (hidden.Count == 0)
            {
                bounds = renderer.bounds;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }

            hidden.Add(renderer);
        }

        Visuals.TryGetValue(key, out var visual);
        if (visual == null && hidden.Count > 0)
        {
            visual = Visual(key, hidden[0].sharedMaterial);
        }

        if (visual == null)
        {
            return null;
        }

        foreach (var renderer in hidden)
        {
            renderer.forceRenderingOff = true;
        }

        var size = worldSize / Mathf.Max(Max(visual.Bounds.size), 0.0001f);
        var root = new GameObject(ModelName);
        root.layer = hidden.Count > 0 ? hidden[0].gameObject.layer : target.gameObject.layer;
        root.transform.SetParent(target, false);
        root.transform.rotation = target.rotation * Quaternion.Euler(turn);
        root.transform.localScale = Vector3.one * (size / Mathf.Max(target.lossyScale.x, 0.0001f));
        root.transform.position = bounds.center - root.transform.rotation * (visual.Bounds.center * size);
        AddParts(root, visual);
        return root;
    }

    private static void AddParts(GameObject root, ForestVisual visual, Mesh? only = null)
    {
        foreach (var (mesh, materials) in visual.Parts)
        {
            if (only != null && mesh != only)
            {
                continue;
            }

            var part = new GameObject(mesh.name);
            part.layer = root.layer;
            part.transform.SetParent(root.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var shared = new Material[materials.Length];
            for (var i = 0; i < materials.Length; i++)
            {
                shared[i] = materials[i] >= 0 ? visual.Materials[materials[i]] : visual.Materials[0];
            }

            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = shared;
            if (visual.NoShadow)
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }

    internal static void LayToolOnMat(Transform model, Transform slot, string key, bool axe)
    {
        var bounds = Visuals[key].Bounds;
        var rotation = axe ? Quaternion.LookRotation(Vector3.right, Vector3.forward) : Quaternion.Euler(90f, 0f, 0f);
        var width = axe ? 0.34f : 0.68f;
        model.rotation = slot.rotation * rotation;
        model.localScale = Vector3.one * (width * slot.lossyScale.x / (bounds.size.y * Mathf.Max(0.0001f, model.parent.lossyScale.x)));
        var contact = bounds.center;
        if (axe)
        {
            contact.x = bounds.min.x;
        }
        else
        {
            contact.z = bounds.max.z;
        }

        model.position += slot.position - model.TransformPoint(contact);
    }

    internal static void StandBootsOnMat(Transform model, Transform slot, string key)
    {
        model.rotation = slot.parent.rotation * Quaternion.Euler(0f, 180f, 0f);
        model.localScale = Vector3.one * (0.165f * slot.lossyScale.x / Mathf.Max(0.0001f, model.parent.lossyScale.x));
        model.position = slot.position;
        foreach (var part in Models[key].Parts)
        {
            var boot = model.Find(part.Name);
            if (boot == null)
            {
                continue;
            }

            var m = part.Matrix;
            var orientation = Quaternion.LookRotation(new Vector3(m[2], m[6], m[10]), new Vector3(m[1], m[5], m[9]));
            var sole = float.MaxValue;
            for (var i = 1; i < part.Positions.Length; i += 3)
            {
                sole = Mathf.Min(sole, part.Positions[i]);
            }

            boot.localRotation = Quaternion.Inverse(orientation);
            var spacing = part.Name == "RabbitFurBoot_Left_OFFSET" ? -0.05f : 0.05f;
            boot.localPosition = new Vector3(spacing, -sole, 0f) - boot.localRotation * new Vector3(m[3], m[7], m[11]);
        }
    }

    internal static GameObject WearBoot(Transform foot, string key, ForestVisual visual, bool left, int layer)
    {
        var name = left ? "RabbitFurBoot_Left_OFFSET" : "Inv_RabbitFurBoots_OFFSET";
        var index = visual.Parts.FindIndex(part => part.Mesh.name == name);
        var mesh = visual.Parts[index].Mesh;
        var matrix = Models[key].Parts[index].Matrix;
        var forward = new Vector3(matrix[2], matrix[6], matrix[10]);
        var up = new Vector3(matrix[1], matrix[5], matrix[9]);
        var rotation = left ? Quaternion.identity : Quaternion.Euler(180f, 0f, 0f);
        var boot = new GameObject("MTLT_RabbitBoot") { layer = layer };
        var tr = boot.transform;
        tr.SetParent(foot, false);
        tr.localRotation = rotation * Quaternion.Inverse(Quaternion.LookRotation(forward, up));
        tr.localScale = Vector3.one * 0.9f;
        tr.localPosition = rotation * new Vector3(0f, 0.105f, 0.18f) - tr.localRotation * (mesh.bounds.center * 0.9f);
        AddParts(boot, visual, mesh);
        return boot;
    }

    private static ForestVisual Build(ForestModel model, Material baseMaterial)
    {
        var textures = new Texture2D?[model.Textures.Count];
        var normalMaps = new HashSet<int>();
        foreach (var material in model.Materials)
        {
            if (material.Normal >= 0)
            {
                normalMaps.Add(material.Normal);
            }
        }

        for (var i = 0; i < model.Textures.Count; i++)
        {
            var source = model.Textures[i];
            var texture = new Texture2D(source.Width, source.Height, source.Format == 12 ? TextureFormat.DXT5 : TextureFormat.DXT1, source.Mips, normalMaps.Contains(i)) { name = "MTLT_" + source.Name };
            texture.LoadRawTextureData((Il2CppStructArray<byte>)source.Data);
            texture.Apply(false, true);
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            textures[i] = texture;
        }

        var visual = new ForestVisual { Materials = new Material[Math.Max(model.Materials.Count, 1)] };
        for (var i = 0; i < model.Materials.Count; i++)
        {
            visual.Materials[i] = Convert(model.Materials[i], baseMaterial, textures);
        }

        if (model.Materials.Count == 0)
        {
            visual.Materials[0] = new Material(baseMaterial) { name = "MTLT_Base" };
        }

        foreach (var material in visual.Materials)
        {
            material.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        var first = true;
        foreach (var part in model.Parts)
        {
            var mesh = BuildMesh(part);
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            visual.Parts.Add((mesh, part.Materials.ToArray()));
            if (first)
            {
                visual.Bounds = mesh.bounds;
                first = false;
            }
            else
            {
                visual.Bounds.Encapsulate(mesh.bounds);
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Built the {model.Name} model on the '{baseMaterial.shader.name}' shader, size {visual.Bounds.size}.");
        return visual;
    }

    private static Material Convert(ForestMaterial source, Material baseMaterial, Texture2D?[] textures)
    {
        var material = new Material(baseMaterial) { name = "MTLT_" + source.Name };
        var albedo = source.Albedo >= 0 ? textures[source.Albedo] : null;
        var normal = source.Normal >= 0 ? textures[source.Normal] : null;
        material.SetTexture("_BaseColorMap", albedo != null ? albedo : Texture2D.whiteTexture);
        material.SetColor("_BaseColor", new Color(source.Color[0], source.Color[1], source.Color[2], 1f));
        material.SetTexture("_NormalMap", normal);
        material.SetFloat("_NormalScale", 1f);
        material.SetTexture("_MaskMap", Mask());
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_MetallicRemapMin", 0f);
        material.SetFloat("_MetallicRemapMax", 0f);
        material.SetFloat("_Smoothness", source.Smoothness);
        material.SetFloat("_SmoothnessRemapMin", source.Smoothness);
        material.SetFloat("_SmoothnessRemapMax", source.Smoothness);
        material.SetFloat("_AORemapMin", 1f);
        material.SetFloat("_AORemapMax", 1f);
        material.SetTexture("_DetailMap", null);
        material.SetTexture("_EmissiveColorMap", null);
        material.SetColor("_EmissiveColor", Color.black);
        material.DisableKeyword("_DETAIL_MAP");
        material.DisableKeyword("_EMISSIVE_COLOR_MAP");
        material.EnableKeyword("_MASKMAP");
        if (normal != null)
        {
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        }
        else
        {
            material.DisableKeyword("_NORMALMAP");
        }

        if (source.Cutout)
        {
            material.SetFloat("_AlphaCutoffEnable", 1f);
            material.SetFloat("_AlphaCutoff", source.Cutoff);
            material.EnableKeyword("_ALPHATEST_ON");
        }

        Object.DontDestroyOnLoad(material);
        return material;
    }

    private static Texture2D Mask()
    {
        if (_mask != null)
        {
            return _mask;
        }

        _mask = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "MTLT_ForestMask", hideFlags = HideFlags.DontUnloadUnusedAsset };
        var pixels = new Color[16];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color(0f, 1f, 0f, 1f);
        }

        _mask.SetPixels(pixels);
        _mask.Apply(false, true);
        Object.DontDestroyOnLoad(_mask);
        return _mask;
    }

    internal static Texture2D? Icon(string key)
    {
        const int size = 256;
        const int margin = 16;
        if (!Models.TryGetValue(key, out var model))
        {
            return null;
        }

        var points = new List<Vector3>();
        var triangles = new List<int>();
        foreach (var part in model.Parts)
        {
            var m = part.Matrix;
            var offset = points.Count;
            for (var i = 0; i < part.Positions.Length / 3; i++)
            {
                float x = part.Positions[i * 3], y = part.Positions[i * 3 + 1], z = part.Positions[i * 3 + 2];
                points.Add(new Vector3(m[0] * x + m[1] * y + m[2] * z + m[3], m[4] * x + m[5] * y + m[6] * z + m[7], m[8] * x + m[9] * y + m[10] * z + m[11]));
            }

            foreach (var list in part.Triangles)
            {
                foreach (var index in list)
                {
                    triangles.Add(offset + index);
                }
            }
        }

        if (points.Count == 0 || triangles.Count < 3)
        {
            return null;
        }

        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (var point in points)
        {
            bounds.Encapsulate(point);
        }

        var extent = bounds.size;
        var flat = extent.x <= extent.y && extent.x <= extent.z ? 0 : extent.y <= extent.z ? 1 : 2;
        var across = flat == 0 ? 2 : 0;
        var up = flat == 1 ? 2 : 1;
        var scale = (size - margin * 2) / Mathf.Max(Mathf.Max(extent[across], extent[up]), 0.0001f);
        var center = bounds.center;
        var flat2 = new Vector2[points.Count];
        for (var i = 0; i < points.Count; i++)
        {
            flat2[i] = new Vector2((points[i][across] - center[across]) * scale + size * 0.5f, (points[i][up] - center[up]) * scale + size * 0.5f);
        }

        var mask = new bool[size * size];
        for (var t = 0; t + 2 < triangles.Count; t += 3)
        {
            Vector2 a = flat2[triangles[t]], b = flat2[triangles[t + 1]], c = flat2[triangles[t + 2]];
            var area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            if (Mathf.Abs(area) < 0.0001f)
            {
                continue;
            }

            var minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            var maxX = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            var minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            var maxY = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    var w0 = ((b.x - p.x) * (c.y - p.y) - (b.y - p.y) * (c.x - p.x)) / area;
                    var w1 = ((c.x - p.x) * (a.y - p.y) - (c.y - p.y) * (a.x - p.x)) / area;
                    if (w0 >= 0f && w1 >= 0f && w0 + w1 <= 1f)
                    {
                        mask[y * size + x] = true;
                    }
                }
            }
        }

        var pixels = new Color32[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (!mask[y * size + x])
                {
                    continue;
                }

                var edge = false;
                for (var dy = -3; dy <= 3 && !edge; dy++)
                {
                    for (var dx = -3; dx <= 3 && !edge; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        edge = nx < 0 || ny < 0 || nx >= size || ny >= size || !mask[ny * size + nx];
                    }
                }

                pixels[y * size + x] = new Color32(255, 255, 255, edge ? (byte)255 : (byte)70);
            }
        }

        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "MTLT_Icon_" + key, hideFlags = HideFlags.DontUnloadUnusedAsset };
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        return texture;
    }

    private static Mesh BuildMesh(ForestPart part)
    {
        var m = part.Matrix;
        var count = part.Positions.Length / 3;
        var positions = new Vector3[count];
        for (var i = 0; i < count; i++)
        {
            float x = part.Positions[i * 3], y = part.Positions[i * 3 + 1], z = part.Positions[i * 3 + 2];
            positions[i] = new Vector3(m[0] * x + m[1] * y + m[2] * z + m[3], m[4] * x + m[5] * y + m[6] * z + m[7], m[8] * x + m[9] * y + m[10] * z + m[11]);
        }

        var mesh = new Mesh { name = part.Name };
        mesh.vertices = positions;
        if (part.Uvs.Length == count * 2)
        {
            var uvs = new Vector2[count];
            for (var i = 0; i < count; i++)
            {
                uvs[i] = new Vector2(part.Uvs[i * 2], part.Uvs[i * 2 + 1]);
            }

            mesh.uv = uvs;
        }

        if (part.Normals.Length == count * 3)
        {
            var normals = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                normals[i] = Direction(m, part.Normals[i * 3], part.Normals[i * 3 + 1], part.Normals[i * 3 + 2]);
            }

            mesh.normals = normals;
        }

        if (part.Tangents.Length == count * 4)
        {
            var tangents = new Vector4[count];
            for (var i = 0; i < count; i++)
            {
                var direction = Direction(m, part.Tangents[i * 4], part.Tangents[i * 4 + 1], part.Tangents[i * 4 + 2]);
                tangents[i] = new Vector4(direction.x, direction.y, direction.z, part.Tangents[i * 4 + 3]);
            }

            mesh.tangents = tangents;
        }

        mesh.subMeshCount = part.Triangles.Count;
        for (var i = 0; i < part.Triangles.Count; i++)
        {
            mesh.SetTriangles(part.Triangles[i], i);
        }

        if (part.Normals.Length != count * 3)
        {
            mesh.RecalculateNormals();
        }

        if (part.Tangents.Length != count * 4)
        {
            mesh.RecalculateTangents();
        }

        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }

    private static Vector3 Direction(float[] m, float x, float y, float z) =>
        new Vector3(m[0] * x + m[1] * y + m[2] * z, m[4] * x + m[5] * y + m[6] * z, m[8] * x + m[9] * y + m[10] * z).normalized;

    private static Bounds Rotate(Bounds bounds, Quaternion rotation)
    {
        var result = new Bounds(rotation * bounds.center, Vector3.zero);
        for (var i = 0; i < 8; i++)
        {
            var corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            result.Encapsulate(rotation * corner);
        }

        return result;
    }

    private static Vector3 LongestAxis(Vector3 size) => size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;

    private static float Max(Vector3 size) => Mathf.Max(size.x, Mathf.Max(size.y, size.z));
}

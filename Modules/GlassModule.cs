using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Weapon;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class GlassModule : IModule
{
    private const string ShardPrefix = "MTLT_GlassShard";
    private const string SmashEvent = "event:/combat/bottle_smash";
    private const string CrunchEvent = "event:/player/foley/new_pickups/pickup_bottle_glass";
    private const int MaxShards = 300;
    private const int MeshVariants = 6;
    private const float CrunchRadius = 0.45f;
    private const float CrunchCooldown = 0.3f;
    private const float SmallestShard = 0.012f;
    private const float Thickness = 0.06f;

    private static readonly string[] GlassWords = { "glass", "window", "bottle", "jar", "vitrine", "display", "case", "mirror" };
    private static readonly Color[] Tints =
    {
        new(0.62f, 0.7f, 0.72f, 1f),
        new(0.55f, 0.66f, 0.62f, 1f),
        new(0.16f, 0.34f, 0.17f, 1f),
        new(0.42f, 0.4f, 0.2f, 1f)
    };

    private static readonly Queue<(GameObject Shard, float DieAt)> Shards = new();
    private static readonly List<(Rigidbody Body, float SettleAt)> Settling = new();
    private static readonly List<Mesh> Meshes = new();
    private static readonly List<Material> Materials = new();
    private static readonly Il2CppReferenceArray<Collider> Overlap = new(32);
    private static string? _glassTag;
    private static bool _tagLookedUp;
    private static float _nextCrunch;
    private static Vector3 _lastFeet;
    private static int _logged;

    public string Name => "Glass Shattering";

    public bool Enabled => Settings.Glass.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Molotov), nameof(Molotov.BreakBottleReal)),
            prefix: new HarmonyMethod(typeof(GlassModule), nameof(MolotovPrefix)));
        harmony.Patch(AccessTools.Method(typeof(BreakableObject), nameof(BreakableObject.OnBreak)),
            postfix: new HarmonyMethod(typeof(GlassModule), nameof(BreakablePostfix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Shards.Clear();
        Settling.Clear();
    }

    public void Update()
    {
        var now = Time.time;
        while (Shards.Count > 0 && (Shards.Peek().DieAt <= now || Shards.Peek().Shard == null || Shards.Count > MaxShards))
        {
            var shard = Shards.Dequeue().Shard;
            if (shard != null)
            {
                UnityEngine.Object.Destroy(shard);
            }
        }

        for (var i = Settling.Count - 1; i >= 0; i--)
        {
            var (body, settleAt) = Settling[i];
            if (body == null)
            {
                Settling.RemoveAt(i);
                continue;
            }

            if (now >= settleAt)
            {
                body.isKinematic = true;
                Settling.RemoveAt(i);
            }
        }

        if (Shards.Count == 0 || now < _nextCrunch || LocalPlayer.Transform == null)
        {
            return;
        }

        var feet = LocalPlayer.Transform.position;
        var moved = (feet - _lastFeet).sqrMagnitude > 0.01f;
        _lastFeet = feet;
        if (!moved)
        {
            return;
        }

        var crushed = 0;
        var count = Physics.OverlapSphereNonAlloc(feet, CrunchRadius, Overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        for (var i = 0; i < count; i++)
        {
            var collider = Overlap[i];
            if (collider != null && collider.name.StartsWith(ShardPrefix, StringComparison.Ordinal))
            {
                Crush(collider.gameObject, now);
                crushed++;
            }
        }

        if (crushed == 0)
        {
            return;
        }

        _nextCrunch = now + CrunchCooldown;
        GameTools.PlayEvent(CrunchEvent, feet);
        VailAudioManager.SpawnNoise(feet, VailAudioManager.Noise.Soft);
        var damage = Settings.Glass.StepDamage.Value;
        var vitals = LocalPlayer.Vitals;
        if (damage > 0f && vitals != null && vitals.GetHealth() > damage + 1f)
        {
            vitals.SetTargetHealth(vitals.GetTargetHealthFactor() * vitals.GetMaxHealth() - damage);
            vitals.SetHealth(vitals.GetHealth() - damage);
        }
    }

    private static void MolotovPrefix(Molotov __instance)
    {
        if (!Settings.Glass.Enabled.Value || __instance == null || __instance.isLit || __instance._isBroken)
        {
            return;
        }

        var body = __instance.GetComponent<Rigidbody>();
        Shatter(__instance.transform.position + Vector3.up * 0.1f, body == null ? Vector3.zero : body.velocity * 0.3f, "unlit molotov", true);
    }

    private static void BreakablePostfix(BreakableObject __instance)
    {
        if (!Settings.Glass.Enabled.Value || __instance == null)
        {
            return;
        }

        var source = __instance._originalObject != null ? __instance._originalObject : __instance.gameObject;
        if (!IsGlass(__instance, source))
        {
            return;
        }

        var renderer = source.GetComponentInChildren<Renderer>(true);
        var center = renderer != null ? renderer.bounds.center : source.transform.position;
        Shatter(center, Vector3.zero, source.name, string.IsNullOrEmpty(__instance._breakEvent));
    }

    private static bool IsGlass(BreakableObject breakable, GameObject source)
    {
        var breakEvent = breakable._breakEvent ?? "";
        if (breakEvent.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        var name = source.name;
        foreach (var word in GlassWords)
        {
            if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void Shatter(Vector3 point, Vector3 velocity, string reason, bool playSound)
    {
        var lifetime = Settings.Glass.ShardLifetime.Value;
        var count = Settings.Glass.ShardsPerBreak.Value;
        var tint = UnityEngine.Random.Range(0, Tints.Length);
        for (var i = 0; i < count; i++)
        {
            var size = UnityEngine.Random.Range(0.025f, 0.07f);
            var shard = MakeShard(point + UnityEngine.Random.insideUnitSphere * 0.15f, UnityEngine.Random.rotation, size, tint, i);
            var body = shard.AddComponent<Rigidbody>();
            body.mass = 0.02f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.velocity = velocity + UnityEngine.Random.insideUnitSphere * 1.2f + Vector3.up * 0.5f;
            body.angularVelocity = UnityEngine.Random.insideUnitSphere * 10f;
            Settling.Add((body, Time.time + 3f));
            Shards.Enqueue((shard, Time.time + lifetime));
        }

        if (playSound)
        {
            GameTools.PlayEvent(SmashEvent, point);
        }

        VailAudioManager.SpawnNoise(point, VailAudioManager.Noise.Medium);
        if (_logged++ < 10)
        {
            RLog.Msg($"[{ModMain.ModName}] Glass shattered ({reason}) into {count} shards at {point}.");
        }
    }

    private static void Crush(GameObject shard, float now)
    {
        var size = shard.transform.localScale.x;
        var position = shard.transform.position;
        var tint = Math.Max(0, Materials.IndexOf(shard.GetComponent<MeshRenderer>().sharedMaterial));
        UnityEngine.Object.Destroy(shard);
        if (size * 0.5f < SmallestShard)
        {
            return;
        }

        for (var i = 0; i < 3; i++)
        {
            var offset = new Vector3(UnityEngine.Random.Range(-0.04f, 0.04f), 0f, UnityEngine.Random.Range(-0.04f, 0.04f));
            var piece = MakeShard(position + offset, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f), size * 0.5f, tint, i);
            piece.GetComponent<Collider>().isTrigger = true;
            Shards.Enqueue((piece, now + Settings.Glass.ShardLifetime.Value));
        }
    }

    private static GameObject MakeShard(Vector3 position, Quaternion rotation, float size, int tint, int index)
    {
        EnsureAssets();
        var shard = new GameObject($"{ShardPrefix}_{index}");
        var tag = GlassTag();
        if (tag != null)
        {
            try
            {
                shard.tag = tag;
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModMain.ModName}] Glass tag '{tag}' could not be used: {exception.Message}");
                _glassTag = null;
            }
        }

        shard.transform.SetPositionAndRotation(position, rotation);
        shard.transform.localScale = Vector3.one * size;
        shard.AddComponent<MeshFilter>().sharedMesh = Meshes[UnityEngine.Random.Range(0, Meshes.Count)];
        var renderer = shard.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = Materials[tint];
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var box = shard.AddComponent<BoxCollider>();
        box.size = new Vector3(box.size.x, 0.5f, box.size.z);
        return shard;
    }

    private static void EnsureAssets()
    {
        if (Meshes.Count > 0)
        {
            return;
        }

        for (var i = 0; i < MeshVariants; i++)
        {
            Meshes.Add(ShardMesh(UnityEngine.Random.Range(3, 6)));
        }

        var shader = Shader.Find("HDRP/Lit");
        foreach (var color in Tints)
        {
            var material = new Material(shader) { name = "MTLT_Glass" };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.97f);
            material.SetFloat("_Metallic", 0.3f);
            Materials.Add(material);
        }
    }

    private static Mesh ShardMesh(int corners)
    {
        var outline = new Vector3[corners];
        var start = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        for (var i = 0; i < corners; i++)
        {
            var angle = start + (i + UnityEngine.Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / corners;
            var radius = UnityEngine.Random.Range(0.35f, 1f);
            outline[i] = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius * UnityEngine.Random.Range(0.4f, 1f));
        }

        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var half = Vector3.up * Thickness * 0.5f;
        foreach (var point in outline)
        {
            vertices.Add(point + half);
        }

        foreach (var point in outline)
        {
            vertices.Add(point - half);
        }

        for (var i = 1; i < corners - 1; i++)
        {
            triangles.AddRange(new[] { 0, i + 1, i });
            triangles.AddRange(new[] { corners, corners + i, corners + i + 1 });
        }

        for (var i = 0; i < corners; i++)
        {
            var next = (i + 1) % corners;
            triangles.AddRange(new[] { i, next, corners + next, i, corners + next, corners + i });
        }

        var mesh = new Mesh { name = "MTLT_GlassShard" };
        mesh.vertices = vertices.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static string? GlassTag()
    {
        if (_tagLookedUp)
        {
            return _glassTag;
        }

        _tagLookedUp = true;
        try
        {
            foreach (var pair in UnderfootSurfaceDetector.GetSurfaceTags())
            {
                if (pair.Value == UnderfootSurfaceDetector.SurfaceType.BrokenGlass)
                {
                    _glassTag = pair.Key;
                    break;
                }
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not read the footstep surface tags: {exception}");
        }

        return _glassTag;
    }
}

using System;
using System.IO;
using System.Collections.Generic;
using HarmonyLib;
using TheForest.Player.Actions;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RedLoader;
using RedLoader.Utils;
using Sons.Ai.Vail;
using Sons.Characters;
using Sons.Gameplay;
using Sons.Items.Core;
using TheForest.Items.Utils;
using Sons.Utilities;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace MoreThanLittleThings.Modules;

internal sealed class SkinningModule : IModule
{
    private const float SharkScanInterval = 2f;
    private const int SharkMeat = 5;

    private static readonly Dictionary<int, (VailActor Shark, GameObject Helper, Transform[] Points, bool SpawnedByGame)> Sharks = new();
    private static readonly HashSet<int> SkinnedSharks = new();
    private static readonly HashSet<int> SkinnedNow = new();
    private static readonly List<(VailActor Shark, SkinnedMeshRenderer Body, Mesh Original)> Headless = new();
    private static float _nextSharkScan;

    public string Name => "Skinning";

    public bool Enabled => Settings.Frogs.Enabled.Value || Settings.Frogs.Sharks.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(SimpleFrog), nameof(SimpleFrog.CreateDeadInstance)),
            postfix: new HarmonyMethod(typeof(SkinningModule), nameof(DeadFrogPostfix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Sharks.Clear();
        SkinnedSharks.Clear();
        SkinnedNow.Clear();
        Headless.Clear();
        _nextSharkScan = 0f;
    }

    public void Update()
    {
        if (!Settings.Frogs.Sharks.Value)
        {
            return;
        }

        if (Time.time >= _nextSharkScan)
        {
            _nextSharkScan = Time.time + SharkScanInterval;
            RestoreDespawnedSharks();
            foreach (var actor in GameTools.ActiveActors())
            {
                var id = actor.GetInstanceID();
                if (actor.TypeId == VailActorTypeId.Shark && actor.IsDead() && !Sharks.ContainsKey(id) && !SkinnedSharks.Contains(id) && !actor.IsSkinned())
                {
                    PrepareShark(actor);
                }
            }
        }

        foreach (var (id, (shark, helper, points, spawnedByGame)) in new List<KeyValuePair<int, (VailActor, GameObject, Transform[], bool)>>(Sharks))
        {
            if (shark == null)
            {
                Sharks.Remove(id);
                continue;
            }

            if (!SkinnedNow.Remove(id) && (!shark.gameObject.activeInHierarchy || (helper != null && helper.activeInHierarchy)))
            {
                PlaceMeatPoints(shark, points);
                continue;
            }

            Sharks.Remove(id);
            SkinnedSharks.Add(id);
            FinishShark(shark, points, spawnedByGame);
        }
    }

    private static void DeadFrogPostfix(GameObject __result)
    {
        if (!Settings.Frogs.Enabled.Value || __result == null)
        {
            return;
        }

        try
        {
            MakeSkinnable(__result);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Making a dead frog skinnable failed: {exception}");
        }
    }

    private static void MakeSkinnable(GameObject deadFrog)
    {
        var anchor = deadFrog.GetComponentInChildren<Rigidbody>()?.transform ?? deadFrog.transform;
        var added = AddSkinningHelper(anchor, deadFrog, VailActorTypeId.Squirrel, Array.Empty<Transform>(), HeadTrophyModule.FrogHeadId);
        if (added is not { } skinning)
        {
            return;
        }

        skinning.Gather.OnGatheringComplete.AddListener((UnityAction)(() =>
        {
            if (anchor != null)
            {
                DropHead(HeadTrophyModule.FrogHeadId, anchor.position + Vector3.up * 0.1f, anchor.rotation);
            }
        }));

        var timer = deadFrog.GetComponent<DestroyAfter>();
        if (timer != null)
        {
            Object.Destroy(timer);
        }

        RLog.Msg($"[{ModMain.ModName}] Dead frog at {anchor.position} can be skinned with a knife.");
    }

    internal static (GameObject Helper, GatherablePickup Gather)? AddSkinningHelper(Transform anchor, GameObject? destroyTarget, VailActorTypeId animationFrom, Transform[] attachPoints, int headId)
    {
        var squirrel = ActorTools.GetPrefab(VailActorTypeId.Squirrel)?._skinningPickup;
        var template = animationFrom == VailActorTypeId.Squirrel ? squirrel : ActorTools.GetPrefab(animationFrom)?._skinningPickup;
        if (template == null || squirrel == null)
        {
            RLog.Warning($"[{ModMain.ModName}] The {animationFrom} skinning pickup is not loaded, nothing new can be skinned right now.");
            return null;
        }

        var holder = new GameObject($"{ModMain.ModName}_SkinningHolder");
        holder.SetActive(false);
        var helper = Object.Instantiate(template, holder.transform);
        helper.name = $"{ModMain.ModName}_SkinningPickup";
        var gather = helper.GetComponent<GatherablePickup>();
        gather._itemId = ItemTools.Identifiers.Meat;
        gather._gatheredItem = GatheringPrefabsDefinition.Prefab.Meat;
        gather._gatheredItemAnimatedPrefab = squirrel.GetComponent<GatherablePickup>()._gatheredItemAnimatedPrefab;
        gather._additionalItems?.Clear();
        gather._forceAutoEquip = false;
        gather._preventAutoEquip = true;
        gather._attachPoints = new Il2CppReferenceArray<Transform>(attachPoints);
        gather._spawnAfterPickupPrefab = null;
        gather._spawnAfterPickupPrefab2 = null;
        gather._destroyTarget = destroyTarget ?? helper;
        gather._disableInsteadOfDestroy = false;
        gather._poolManagerDespawnCreature = false;
        if (gather._amount != null)
        {
            gather._amount._min = 1;
            gather._amount._max = 1;
        }

        var body = helper.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = true;
        }

        helper.transform.SetParent(anchor, false);
        helper.transform.localPosition = Vector3.zero;
        helper.transform.localRotation = Quaternion.identity;
        Object.Destroy(holder);
        helper.SetActive(true);
        return (helper, gather);
    }

    private static void PrepareShark(VailActor shark)
    {
        var anchor = shark.GetComponentInChildren<Rigidbody>()?.transform ?? shark.transform;
        var points = MeatPoints(shark);
        var added = AddSkinningHelper(anchor, null, VailActorTypeId.Moose, points, HeadTrophyModule.SharkHeadId);
        if (added is not { } skinning)
        {
            return;
        }

        var id = shark.GetInstanceID();
        Sharks[id] = (shark, skinning.Helper, points, skinning.Gather._spawnAttachedPrefab != null);
        try
        {
            skinning.Gather.OnGatheringComplete.AddListener((UnityAction)(() => SkinnedNow.Add(id)));
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not watch the shark skinning: {exception}");
        }

        RLog.Msg($"[{ModMain.ModName}] Dead shark at {anchor.position} can be skinned with a knife ({(skinning.Gather._spawnAttachedPrefab != null ? $"meat pieces from '{skinning.Gather._spawnAttachedPrefab.name}'" : "meat pieces placed by the mod")}).");
    }

    private static Transform[] MeatPoints(VailActor shark)
    {
        var points = new Transform[SharkMeat - 1];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new GameObject($"{ModMain.ModName}_SharkMeatPoint").transform;
            points[i].rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        }

        PlaceMeatPoints(shark, points);
        return points;
    }

    private static void PlaceMeatPoints(VailActor shark, Transform[] points)
    {
        var bones = shark.GetComponentsInChildren<Rigidbody>();
        for (var i = 0; i < points.Length; i++)
        {
            if (points[i] == null)
            {
                continue;
            }

            var bone = bones.Length == 0 ? shark.transform : bones[i * bones.Length / points.Length].transform;
            var top = bone.position + Vector3.up * 0.35f;
            var best = float.MinValue;
            foreach (var hit in Physics.RaycastAll(bone.position + Vector3.up * 3f, Vector3.down, 4f, Physics.AllLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(shark.transform) && hit.point.y > best)
                {
                    best = hit.point.y;
                    top = hit.point + Vector3.up * 0.05f;
                }
            }

            points[i].position = top;
        }
    }

    private static void FinishShark(VailActor shark, Transform[] points, bool spawnedByGame)
    {
        try
        {
            shark.SetSkinned(true);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not show the shark as skinned: {exception}");
        }

        if (!spawnedByGame)
        {
            var meat = ItemDatabaseManager.ItemById(ItemTools.Identifiers.Meat);
            foreach (var point in points)
            {
                if (point == null)
                {
                    continue;
                }

                var spawned = ItemUtils.SpawnItemPickup(meat, point.position, point.rotation, Vector3.zero, shouldDespawn: false);
                if (spawned == null)
                {
                    continue;
                }

                foreach (var pieceBody in spawned.gameObject.GetComponentsInChildren<Rigidbody>(true))
                {
                    pieceBody.isKinematic = true;
                }

                spawned.gameObject.transform.SetParent(point, true);
            }
        }

        AddGore(shark);
        RemoveSharkHead(shark);
        RLog.Msg($"[{ModMain.ModName}] Shark skinned: 1 meat, {points.Length} more on the body.");
    }

    private static Mesh? _headlessShark;

    private static void RemoveSharkHead(VailActor shark)
    {
        SkinnedMeshRenderer? body = null;
        foreach (var skin in shark.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (skin.name == "C1:SharkBody")
            {
                body = skin;
            }
            else
            {
                skin.forceRenderingOff = true;
            }
        }

        if (body == null)
        {
            RLog.Warning($"[{ModMain.ModName}] The skinned shark has no 'C1:SharkBody' mesh, it keeps its head.");
            return;
        }

        foreach (var bone in body.bones)
        {
            if (bone != null && bone.name == "C1:C_head_JNT")
            {
                DropHead(HeadTrophyModule.SharkHeadId, bone.position + Vector3.up * 0.6f, Quaternion.LookRotation(bone.forward, Vector3.up));
                break;
            }
        }

        _headlessShark ??= LoadHeadlessShark();
        if (_headlessShark == null)
        {
            return;
        }

        var lods = shark.GetComponentInChildren<LODGroup>(true);
        if (lods != null)
        {
            lods.enabled = false;
        }

        Headless.Add((shark, body, body.sharedMesh));
        body.sharedMesh = _headlessShark;
        body.forceRenderingOff = false;
    }

    private static void RestoreDespawnedSharks()
    {
        for (var i = Headless.Count - 1; i >= 0; i--)
        {
            var (shark, body, original) = Headless[i];
            if (shark != null && shark.gameObject.activeInHierarchy && shark.IsDead())
            {
                continue;
            }

            Headless.RemoveAt(i);
            if (shark == null || body == null)
            {
                continue;
            }

            body.sharedMesh = original;
            foreach (var skin in shark.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.forceRenderingOff = false;
            }

            var lods = shark.GetComponentInChildren<LODGroup>(true);
            if (lods != null)
            {
                lods.enabled = true;
            }

            SkinnedSharks.Remove(shark.GetInstanceID());
        }
    }

    private static Mesh? LoadHeadlessShark()
    {
        try
        {
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(LoaderEnvironment.ModsDirectory, ModMain.ModName, "Heads", "SharkBody.bin")));
            var count = reader.ReadInt32();
            var indexCount = reader.ReadInt32();
            var boneCount = reader.ReadInt32();
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var uvs = new Vector2[count];
            var weights = new BoneWeight[count];
            for (var i = 0; i < count; i++)
            {
                vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            }

            for (var i = 0; i < count; i++)
            {
                normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            }

            for (var i = 0; i < count; i++)
            {
                uvs[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }

            var w = new float[count * 4];
            for (var i = 0; i < w.Length; i++)
            {
                w[i] = reader.ReadSingle();
            }

            for (var i = 0; i < count; i++)
            {
                weights[i] = new BoneWeight
                {
                    boneIndex0 = reader.ReadInt32(), boneIndex1 = reader.ReadInt32(), boneIndex2 = reader.ReadInt32(), boneIndex3 = reader.ReadInt32(),
                    weight0 = w[i * 4], weight1 = w[i * 4 + 1], weight2 = w[i * 4 + 2], weight3 = w[i * 4 + 3]
                };
            }

            var triangles = new int[indexCount];
            for (var i = 0; i < indexCount; i++)
            {
                triangles[i] = reader.ReadInt32();
            }

            var bindposes = new Matrix4x4[boneCount];
            for (var i = 0; i < boneCount; i++)
            {
                var columns = new Vector4[4];
                for (var c = 0; c < 4; c++)
                {
                    columns[c] = new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                }

                bindposes[i] = new Matrix4x4(columns[0], columns[1], columns[2], columns[3]);
            }

            var mesh = new Mesh { name = "HeadlessShark" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            RLog.Msg($"[{ModMain.ModName}] Loaded the headless shark body ({count} vertices).");
            return mesh;
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Loading the headless shark body failed: {exception}");
            return null;
        }
    }

    internal static void DropHead(int headId, Vector3 position, Quaternion rotation)
    {
        if (HeadTrophyModule.PickupFor(headId) == null)
        {
            return;
        }

        var spawned = ItemUtils.SpawnItemPickup(ItemDatabaseManager.ItemById(headId), position, rotation, Vector3.up, shouldDespawn: false);
        RLog.Msg(spawned != null
            ? $"[{ModMain.ModName}] Dropped a {HeadTrophyModule.TitleFor(headId)} at {position}."
            : $"[{ModMain.ModName}] The game refused to spawn head item {headId}.");
    }

    private static void AddGore(VailActor shark)
    {
        var blood = shark.GetComponentInChildren<CharacterBloodRevealProxy>(true);
        if (blood == null)
        {
            RLog.Warning($"[{ModMain.ModName}] This shark has no blood layer, it keeps its clean skin.");
            return;
        }

        blood.ApplyBloodToAllSections(1f);
        RLog.Msg($"[{ModMain.ModName}] Skinned shark is now covered in blood ({blood.GetBloodinessPercentage():P0}).");
    }

    internal static string SpawnFrog()
    {
        var template = GameTools.FindLoaded<SimpleFrog>();
        if (template == null)
        {
            return "No frog is loaded. Go near a pond or lake shore and try again.";
        }

        var position = LocalPlayer.Transform.position + LocalPlayer.Transform.forward * 4f;
        if (Physics.Raycast(position + Vector3.up * 5f, Vector3.down, out var ground, 20f, Construction.Utils.Layers.GroundMask, QueryTriggerInteraction.Ignore))
        {
            position = ground.point;
        }

        var frog = Object.Instantiate(template.gameObject, position, Quaternion.LookRotation(-LocalPlayer.Transform.forward));
        frog.SetActive(true);
        return "Frog spawned 4 m ahead. Kill it, then hold a combat knife and skin it.";
    }
}

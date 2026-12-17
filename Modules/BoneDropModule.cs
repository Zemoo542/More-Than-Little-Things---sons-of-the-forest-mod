using System;
using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Items.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class BoneDropModule : IModule
{
    private const float ScanInterval = 1f;
    private const float SettleSeconds = 1.5f;
    private const float GiveUpSeconds = 8f;
    private const float SearchRadius = 4f;

    private static readonly Dictionary<int, (VailActor Actor, float DiedAt)> Dead = new();
    private static readonly HashSet<int> Done = new();
    private static float _nextScan;
    private static int _reports;

    public string Name => "Bone Drops";

    public bool Enabled => Settings.Props.BoneDrops.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Dead.Clear();
        Done.Clear();
    }

    public void Update()
    {
        if (Time.time < _nextScan)
        {
            return;
        }

        _nextScan = Time.time + ScanInterval;
        foreach (var actor in GameTools.ActiveActors())
        {
            var id = actor.GetInstanceID();
            if (actor.ClassId != VailActorClassId.Cannibal)
            {
                continue;
            }

            if (!actor.IsDead())
            {
                Done.Remove(id);
                continue;
            }

            if (!Done.Contains(id) && !Dead.ContainsKey(id))
            {
                Dead[id] = (actor, Time.time);
            }
        }

        var finished = new List<int>();
        foreach (var (id, entry) in Dead)
        {
            var age = Time.time - entry.DiedAt;
            if (entry.Actor == null || age > GiveUpSeconds)
            {
                finished.Add(id);
                continue;
            }

            if (age >= SettleSeconds && ReplaceBone(entry.Actor))
            {
                finished.Add(id);
            }
        }

        foreach (var id in finished)
        {
            Dead.Remove(id);
            Done.Add(id);
        }
    }

    private static bool ReplaceBone(VailActor actor)
    {
        var center = actor.transform.position;
        var seen = new List<string>();
        var bodies = new HashSet<int>();
        foreach (var collider in Physics.OverlapSphere(center, SearchRadius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            var body = collider.attachedRigidbody;
            if (body == null || body.isKinematic || !bodies.Add(body.GetInstanceID()))
            {
                continue;
            }

            var mesh = BoneMesh(body);
            seen.Add($"{body.name}{(mesh == null ? string.Empty : $" [{mesh}]")}");
            if (mesh == null)
            {
                continue;
            }

            var transform = body.transform;
            var spawned = ItemUtils.SpawnItemPickup(ItemDatabaseManager.ItemById(ItemTools.Identifiers.Bone), transform.position, transform.rotation, body.velocity, shouldDespawn: false);
            if (spawned == null)
            {
                RLog.Msg($"[{ModMain.ModName}] The game refused to spawn a bone pickup for '{body.name}'.");
                return true;
            }

            body.gameObject.SetActive(false);
            RLog.Msg($"[{ModMain.ModName}] '{actor.name}' dropped bone weapon '{body.name}' ({mesh}), replaced with a bone pickup.");
            return true;
        }

        if (_reports < 6)
        {
            _reports++;
            RLog.Msg($"[{ModMain.ModName}] No bone weapon near dead '{actor.name}' yet. Loose physics objects within {SearchRadius:F0} m: {string.Join(", ", seen)}");
        }

        return false;
    }

    private static string? BoneMesh(Rigidbody body)
    {
        if (body.GetComponentsInChildren<Rigidbody>(true).Length != 1 || body.GetComponentInParent<Sons.Gameplay.PickUp>() != null)
        {
            return null;
        }

        foreach (var filter in body.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh == null)
            {
                continue;
            }

            var name = mesh.name;
            if (name.Contains("Bone", StringComparison.OrdinalIgnoreCase) && !name.Contains("armo", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }

        return null;
    }
}

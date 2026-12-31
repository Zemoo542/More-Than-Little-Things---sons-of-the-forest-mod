using System;
using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Items.Core;
using SonsSdk;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class CannibalDropsModule : IModule
{
    private const float ScanInterval = 0.5f;
    private const float GiveUpSeconds = 10f;
    private const float SearchRadius = 4f;

    private static readonly Dictionary<int, (VailActor Actor, float DiedAt)> Dead = new();
    private static readonly HashSet<int> Done = new();
    private static readonly HashSet<string> UnmatchedWeapons = new();
    private static float _nextScan;

    public string Name => "Cannibal Drops";

    public bool Enabled => Settings.Props.BoneDrops.Value || Settings.BruteClub.Enabled.Value;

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
        UnmatchedWeapons.Clear();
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
            if (actor.ClassId != VailActorClassId.Cannibal && actor.TypeId != VailActorTypeId.HeavyMale)
            {
                continue;
            }

            if (!actor.IsDead())
            {
                Dead.Remove(id);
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
            if (entry.Actor == null || age > GiveUpSeconds || ReplaceWeapon(entry.Actor))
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

    private static bool ReplaceWeapon(VailActor actor)
    {
        var bodies = new HashSet<int>();
        foreach (var collider in Physics.OverlapSphere(actor.transform.position, SearchRadius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            var body = collider.attachedRigidbody;
            if (body == null || !bodies.Add(body.GetInstanceID()) || body.GetComponentInParent<Sons.Gameplay.PickUp>() != null ||
                body.GetComponentsInChildren<Rigidbody>(true).Length != 1)
            {
                continue;
            }

            var owner = body.GetComponentInParent<VailActor>();
            if (owner != null && !owner.IsDead())
            {
                continue;
            }

            foreach (var filter in body.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                var name = mesh.name;
                var club = BruteClubModule.IsClub(mesh);
                if (club && ExecutionEffects.Disarmed(actor)) return true;
                var bone = !body.isKinematic && Settings.Props.BoneDrops.Value &&
                    name.Contains("Bone", StringComparison.OrdinalIgnoreCase) && !name.Contains("armo", StringComparison.OrdinalIgnoreCase);
                if (!club && !bone)
                {
                    if (body.name == "Weapon" && UnmatchedWeapons.Add(name))
                    {
                        RLog.Msg($"[{ModMain.ModName}] Unconverted weapon near {actor.TypeId} '{actor.name}': mesh '{name}'.");
                    }

                    continue;
                }

                var id = club ? BruteClubModule.ClubId : ItemTools.Identifiers.Bone;
                var position = body.position + (club ? Vector3.up * 0.1f : Vector3.zero);
                var pickup = GameTools.SpawnPickup(ItemDatabaseManager.ItemById(id), position, body.rotation, club ? Vector3.up : body.velocity);
                if (pickup == null)
                {
                    RLog.Warning($"[{ModMain.ModName}] Could not spawn pickup {id} for {actor.TypeId} weapon '{name}'.");
                    return true;
                }

                body.gameObject.SetActive(false);
                RLog.Msg($"[{ModMain.ModName}] {actor.TypeId} dropped '{name}', replaced with a {(club ? "Brute Club" : "bone")} pickup.");
                return true;
            }
        }

        return false;
    }
}

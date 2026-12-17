using System.Collections.Generic;
using Ballistics;
using MoreThanLittleThings.Modules.HeliShootdown;
using Sons.Gameplay.TreeCutting;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class FireSpreadModule : IModule
{
    private const float TorchSettleSeconds = 1.5f;
    private const float TorchSearchRadius = 5f;

    private sealed class Cluster
    {
        public readonly List<BurnableFoliage> Nodes = new();
        public float Started;
        public float NextSpread;
        public bool Forest;
    }

    private sealed class BurningTree
    {
        public Vector3 Position;
        public float Since;
        public readonly List<GameObject> Flames = new();
    }

    private static readonly List<BurningTree> BurningTrees = new();
    private static readonly List<Vector3> BurntTrees = new();

    private static readonly List<Cluster> Clusters = new();
    private static readonly List<Vector3> PendingIgnitions = new();
    private static bool _holdingLitTorch;
    private static float _torchDroppedAt = -1f;

    public string Name => "Fire Spread";

    public bool Enabled => Settings.Fire.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(FireArrowController), nameof(FireArrowController.OnImpact)),
            postfix: new HarmonyMethod(typeof(FireSpreadModule), nameof(FireArrowPostfix)));
        harmony.Patch(AccessTools.Method(typeof(Molotov), "BreakBottleReal"),
            postfix: new HarmonyMethod(typeof(FireSpreadModule), nameof(MolotovPostfix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Clusters.Clear();
        PendingIgnitions.Clear();
        BurningTrees.Clear();
        BurntTrees.Clear();
        _holdingLitTorch = false;
        _torchDroppedAt = -1f;
    }

    public void Update()
    {
        foreach (var point in PendingIgnitions)
        {
            Ignite(point);
        }

        PendingIgnitions.Clear();
        TrackDroppedTorch();
        SpreadClusters();
        BurnTrees();
    }

    private static void FireArrowPostfix(FireArrowController __instance, SurfaceImpactInfo impactInfo)
    {
        if (Settings.Fire.Enabled.Value && __instance.IsBurning)
        {
            PendingIgnitions.Add(impactInfo.rayHit.point);
        }
    }

    private static void MolotovPostfix(Molotov __instance)
    {
        if (Settings.Fire.Enabled.Value && __instance.isLit)
        {
            PendingIgnitions.Add(__instance.transform.position);
        }
    }

    private static void TrackDroppedTorch()
    {
        var item = LocalPlayer.Inventory == null ? null : LocalPlayer.Inventory.RightHandItem;
        var torch = item == null || item._itemID != ItemTools.Identifiers.Torch || item.ItemObject == null ? null : item.ItemObject.GetComponentInChildren<TorchWeaponController>(true);
        var litNow = torch != null && torch.IsBurning;
        if (_holdingLitTorch && item == null)
        {
            _torchDroppedAt = Time.time;
        }

        _holdingLitTorch = litNow;
        if (_torchDroppedAt < 0f || Time.time - _torchDroppedAt < TorchSettleSeconds)
        {
            return;
        }

        _torchDroppedAt = -1f;
        var dropped = GameTools.PickupsNear(LocalPlayer.Transform.position, TorchSearchRadius, ItemTools.Identifiers.Torch);
        if (dropped.Count > 0)
        {
            RLog.Msg($"[{ModMain.ModName}] Dropped lit torch set the ground alight.");
            Ignite(dropped[0].transform.position);
        }
    }

    internal static void Ignite(Vector3 point)
    {
        var foliage = Object.FindObjectsOfType<BurnableFoliage>();
        var radius = Settings.Fire.IgniteRadius.Value;
        var cluster = new Cluster { Started = Time.time, NextSpread = Time.time + Settings.Fire.SpreadInterval.Value };
        foreach (var bush in foliage)
        {
            if (cluster.Nodes.Count >= Settings.Fire.MaxNodesPerCluster.Value)
            {
                break;
            }

            if (bush != null && !bush.IsBurning && (bush.transform.position - point).sqrMagnitude < radius * radius && !InAnyCluster(bush))
            {
                bush.Burn();
                cluster.Nodes.Add(bush);
            }
        }

        if (cluster.Nodes.Count == 0)
        {
            return;
        }

        Clusters.Add(cluster);
        RLog.Msg($"[{ModMain.ModName}] Fire caught {cluster.Nodes.Count} bush(es) at {point}.");
    }

    private static void SpreadClusters()
    {
        if (Clusters.Count == 0)
        {
            return;
        }

        BurnableFoliage[]? foliage = null;
        var finished = new List<Cluster>();
        foreach (var cluster in Clusters)
        {
            var scale = cluster.Forest ? 4f : 1f;
            if (Time.time - cluster.Started > Settings.Fire.ClusterLifetime.Value * scale || cluster.Nodes.Count >= Settings.Fire.MaxNodesPerCluster.Value * (cluster.Forest ? 5f : 1f))
            {
                finished.Add(cluster);
                continue;
            }

            if (Time.time < cluster.NextSpread)
            {
                continue;
            }

            cluster.NextSpread = Time.time + Settings.Fire.SpreadInterval.Value;
            foliage ??= Object.FindObjectsOfType<BurnableFoliage>();
            if (!SpreadOnce(cluster, foliage))
            {
                finished.Add(cluster);
            }
        }

        foreach (var cluster in finished)
        {
            Clusters.Remove(cluster);
        }
    }

    private static bool SpreadOnce(Cluster cluster, BurnableFoliage[] foliage)
    {
        var radius = Settings.Fire.SpreadRadius.Value;
        var sources = new List<Vector3>();
        foreach (var node in cluster.Nodes)
        {
            if (node != null && node.IsBurning)
            {
                sources.Add(node.transform.position);
            }
        }

        foreach (var tree in BurningTrees)
        {
            sources.Add(tree.Position);
        }

        if (sources.Count == 0)
        {
            return false;
        }

        var source = sources[Random.Range(0, sources.Count)];
        if (Settings.Fire.ForestFires.Value && IgniteTreeNear(source, radius))
        {
            cluster.Forest = true;
        }

        foreach (var bush in foliage)
        {
            if (bush == null || bush.IsBurning || InAnyCluster(bush) || (bush.transform.position - source).sqrMagnitude > radius * radius)
            {
                continue;
            }

            bush.Burn();
            cluster.Nodes.Add(bush);
            return true;
        }

        return true;
    }

    private static bool IgniteTreeNear(Vector3 source, float radius)
    {
        var tree = TreeAt(source, radius);
        if (tree == null)
        {
            return false;
        }

        var position = tree.transform.position;
        if (BurntTrees.Exists(burnt => (burnt - position).sqrMagnitude < 4f))
        {
            return false;
        }

        BurntTrees.Add(position);
        var burning = new BurningTree { Position = position, Since = Time.time };
        var anchor = new GameObject($"{ModMain.ModName}_TreeFire").transform;
        anchor.position = position;
        burning.Flames.Add(anchor.gameObject);
        burning.Flames.AddRange(CrashEffects.AttachFire(anchor, Vector3.up * 1.5f, 5f));
        burning.Flames.AddRange(CrashEffects.AttachFire(anchor, Vector3.up * 4.5f, 4f));
        burning.Flames.AddRange(CrashEffects.AttachSmoke(anchor, Vector3.up * 6f, 3f, 0.6f, 2f));
        BurningTrees.Add(burning);
        RLog.Msg($"[{ModMain.ModName}] A tree caught fire at {position}.");
        return true;
    }

    private static TreeSwapper? TreeAt(Vector3 point, float radius)
    {
        TreeSwapper? best = null;
        var bestDistance = radius * radius;
        foreach (var collider in Physics.OverlapSphere(point, radius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            var tree = collider.GetComponentInParent<TreeSwapper>();
            if (tree == null)
            {
                continue;
            }

            var offset = tree.transform.position - point;
            offset.y = 0f;
            if (offset.sqrMagnitude <= bestDistance)
            {
                best = tree;
                bestDistance = offset.sqrMagnitude;
            }
        }

        return best;
    }

    private static void BurnTrees()
    {
        for (var i = BurningTrees.Count - 1; i >= 0; i--)
        {
            var burning = BurningTrees[i];
            if (Time.time - burning.Since < Settings.Fire.TreeBurnSeconds.Value)
            {
                continue;
            }

            BurningTrees.RemoveAt(i);
            foreach (var flame in burning.Flames)
            {
                if (flame == null)
                {
                    continue;
                }

                foreach (var system in flame.GetComponentsInChildren<ParticleSystem>(true))
                {
                    system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }

                Object.Destroy(flame, 8f);
            }

            var tree = TreeAt(burning.Position, 1f);
            if (tree != null)
            {
                var direction = Random.onUnitSphere;
                direction.y = 0f;
                tree.InstantCutForceFall(direction.sqrMagnitude > 0.01f ? direction.normalized : Vector3.forward);
            }
        }
    }

    private static bool InAnyCluster(BurnableFoliage bush)
    {
        foreach (var cluster in Clusters)
        {
            if (cluster.Nodes.Contains(bush))
            {
                return true;
            }
        }

        return false;
    }
}

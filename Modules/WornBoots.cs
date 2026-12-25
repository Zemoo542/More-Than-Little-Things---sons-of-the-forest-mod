using System.Collections.Generic;
using MoreThanLittleThings.Forest;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal static class WornBoots
{
    private static readonly Dictionary<int, (GameObject Left, GameObject Right)> Pairs = new();
    private static readonly HashSet<int> Visible = new();

    internal static bool Any => Pairs.Count > 0;

    internal static void Clear()
    {
        foreach (var pair in Pairs.Values)
        {
            Object.Destroy(pair.Left);
            Object.Destroy(pair.Right);
        }

        Pairs.Clear();
    }

    internal static void Update(HashSet<ulong> wearers)
    {
        Visible.Clear();
        if (ForestBehaviours.BootsOn && LocalPlayer.Animator != null)
        {
            Show(LocalPlayer.Animator.transform);
        }

        foreach (var id in wearers)
        {
            var entity = BoltNetwork.FindEntity(new Bolt.NetworkId(id));
            if (entity != null && entity != LocalPlayer.Entity)
            {
                Show(entity.transform.Find("PlayerAnimator"));
            }
        }

        if (Pairs.Count == Visible.Count)
        {
            return;
        }

        foreach (var (id, pair) in Pairs)
        {
            if (!Visible.Contains(id))
            {
                Object.Destroy(pair.Left);
                Object.Destroy(pair.Right);
                Pairs.Remove(id);
            }
        }
    }

    private static void Show(Transform animator)
    {
        if (animator == null)
        {
            return;
        }

        var id = animator.GetInstanceID();
        if (Pairs.TryGetValue(id, out var pair) && pair.Left != null && pair.Right != null)
        {
            Visible.Add(id);
            return;
        }

        var item = ForestItemsModule.Find(ForestItemsModule.FurBootsId);
        var left = animator.Find("Root/Hips/LeftUpLeg/LeftLeg/LeftFoot");
        var right = animator.Find("Root/Hips/RightUpLeg/RightLeg/RightFoot");
        var skin = animator.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (item == null || left == null || right == null || skin == null || skin.sharedMaterial == null)
        {
            return;
        }

        var visual = ForestAssets.Visual(item.Key, skin.sharedMaterial);
        if (visual == null)
        {
            return;
        }

        Object.Destroy(pair.Left);
        Object.Destroy(pair.Right);
        var layer = skin.gameObject.layer;
        Pairs[id] = (ForestAssets.WearBoot(left, item.Key, visual, true, layer),
            ForestAssets.WearBoot(right, item.Key, visual, false, layer));
        Visible.Add(id);
    }
}

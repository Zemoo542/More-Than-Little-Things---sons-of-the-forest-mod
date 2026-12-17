using System;
using System.Collections.Generic;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Items.Utils;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed class TurtleModule : IModule
{
    private const float ScanInterval = 2f;
    private const int TurtleShellId = 506;

    private static readonly Dictionary<int, VailActor> Prepared = new();
    private static readonly Dictionary<int, VailActor> Hidden = new();
    private static float _nextScan;
    private static bool _bonesLogged;
    private static readonly List<(GameObject Pickup, GameObject Shell, float Until)> Shells = new();
    private static readonly string[] OffBones = { "neck", "head", "jaw", "eye", "tail", "leg", "arm", "foot", "toe", "finger", "hand", "claw", "_l0", "_r0", "_l1", "_r1", "_l2", "_r2" };

    public string Name => "Turtle Skinning";

    public bool Enabled => Settings.Frogs.Turtles.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Prepared.Clear();
        Hidden.Clear();
        Shells.Clear();
        _nextScan = 0f;
    }

    public void Update()
    {
        HideShellPickups();
        if (!Settings.Frogs.Turtles.Value || Time.time < _nextScan)
        {
            return;
        }

        _nextScan = Time.time + ScanInterval;
        RestoreReused();
        foreach (var actor in GameTools.ActiveActors())
        {
            var id = actor.GetInstanceID();
            if (actor.TypeId == VailActorTypeId.LandTurtle && actor.IsDead() && !Prepared.ContainsKey(id) && !Hidden.ContainsKey(id) && !actor.IsSkinned())
            {
                Prepare(actor);
            }
        }
    }

    private static void Prepare(VailActor turtle)
    {
        var id = turtle.GetInstanceID();
        Prepared[id] = turtle;
        var anchor = turtle.GetComponentInChildren<Rigidbody>()?.transform ?? turtle.transform;
        var gather = turtle._skinningPickup != null ? turtle._skinningPickup.GetComponent<GatherablePickup>() : null;
        if (gather == null)
        {
            RLog.Warning($"[{ModMain.ModName}] The dead turtle has no skinning of its own, no shell or head is added.");
            return;
        }

        var items = new List<int> { gather._itemId };
        if (gather._additionalItems != null)
        {
            foreach (var extra in gather._additionalItems)
            {
                items.Add(extra._itemId);
            }
        }

        var giveShell = !items.Contains(TurtleShellId);
        try
        {
            gather.OnGatheringComplete.AddListener((UnityAction)(() => Finish(turtle, anchor, giveShell)));
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not watch the turtle skinning: {exception}");
            return;
        }

        RLog.Msg($"[{ModMain.ModName}] Dead turtle at {anchor.position}: its own skinning gives items {string.Join(", ", items)}, the mod adds {(giveShell ? "its shell" : "nothing")}.");
    }

    private static void Finish(VailActor turtle, Transform anchor, bool giveShell)
    {
        if (turtle == null || anchor == null)
        {
            return;
        }

        var id = turtle.GetInstanceID();
        if (!Prepared.Remove(id))
        {
            return;
        }

        var position = anchor.position + Vector3.up * 0.15f;
        if (giveShell)
        {
            var pickup = ItemUtils.SpawnItemPickup(ItemDatabaseManager.ItemById(TurtleShellId), position, anchor.rotation, Vector3.up, shouldDespawn: false);
            if (pickup != null)
            {
                DressShell(pickup, turtle);
            }
        }

        SetVisible(turtle, false);
        Hidden[id] = turtle;
        RLog.Msg($"[{ModMain.ModName}] Turtle skinned: {(giveShell ? "the mod added its shell" : "the game gave the shell")}, the game gives its head.");
    }

    private static void DressShell(GameObject pickup, VailActor turtle)
    {
        SkinnedMeshRenderer? body = null;
        foreach (var renderer in turtle.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer.sharedMesh != null && (body == null || renderer.sharedMesh.vertexCount > body.sharedMesh.vertexCount))
            {
                body = renderer;
            }
        }

        if (body == null || body.rootBone == null)
        {
            RLog.Warning($"[{ModMain.ModName}] No skinned turtle body found, the shell keeps the normal turtle shell look.");
            return;
        }

        try
        {
            var top = HeadTrophyModule.SkeletonTop(body, turtle.transform);
            var holder = new GameObject($"{ModMain.ModName}_ShellHolder");
            holder.SetActive(false);
            var shell = new GameObject($"{ModMain.ModName}_FreshwaterTurtleShell");
            shell.transform.SetParent(holder.transform, false);
            var rig = Object.Instantiate(top.gameObject, top.position, top.rotation, shell.transform);
            rig.name = top.name;
            foreach (var joint in rig.GetComponentsInChildren<Joint>(true))
            {
                Object.DestroyImmediate(joint);
            }

            foreach (var collider in rig.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(collider);
            }

            foreach (var rigidbody in rig.GetComponentsInChildren<Rigidbody>(true))
            {
                Object.DestroyImmediate(rigidbody);
            }

            foreach (var behaviour in rig.GetComponentsInChildren<Behaviour>(true))
            {
                Object.DestroyImmediate(behaviour);
            }

            foreach (var renderer in rig.GetComponentsInChildren<Renderer>(true))
            {
                Object.DestroyImmediate(renderer);
            }

            var byName = new Dictionary<string, Transform>();
            foreach (var part in rig.GetComponentsInChildren<Transform>(true))
            {
                byName.TryAdd(part.name, part);
            }

            var bones = new Transform[body.bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                var source = body.bones[i];
                if (source == null || !byName.TryGetValue(source.name, out var mapped))
                {
                    Object.Destroy(holder);
                    RLog.Warning($"[{ModMain.ModName}] Turtle bone '{(source == null ? "-" : source.name)}' is outside its skeleton, the shell keeps the normal look.");
                    return;
                }

                bones[i] = mapped;
            }

            var collapsed = new List<string>();
            foreach (var part in rig.GetComponentsInChildren<Transform>(true))
            {
                if (IsOffBone(part) && (part.parent == null || !IsOffBone(part.parent)))
                {
                    part.localScale = Vector3.zero;
                    collapsed.Add(part.name);
                }
            }

            var skin = shell.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = body.sharedMesh;
            skin.sharedMaterials = body.sharedMaterials;
            skin.bones = bones;
            skin.rootBone = byName.TryGetValue(body.rootBone.name, out var root) ? root : rig.transform;
            skin.updateWhenOffscreen = true;

            var pickupRoot = pickup.transform;
            pickupRoot.SetPositionAndRotation(skin.rootBone.position, turtle.transform.rotation);
            foreach (var rigidbody in pickup.GetComponentsInChildren<Rigidbody>(true))
            {
                rigidbody.velocity = Vector3.zero;
                rigidbody.isKinematic = true;
            }

            shell.transform.SetParent(pickupRoot, true);
            foreach (var part in shell.GetComponentsInChildren<Transform>(true))
            {
                part.gameObject.layer = pickup.layer;
            }

            Object.Destroy(holder);
            Shells.Add((pickup, shell, Time.time + 5f));
            if (!_bonesLogged)
            {
                _bonesLogged = true;
                var names = new List<string>();
                foreach (var bone in body.bones)
                {
                    names.Add(bone == null ? "-" : bone.name);
                }

                RLog.Msg($"[{ModMain.ModName}] Shell pickup uses the turtle's own shell (hidden parts: {string.Join(", ", collapsed)}; bones: {string.Join(", ", names)}).");
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Building the freshwater turtle shell look failed: {exception}");
        }
    }

    private static bool IsOffBone(Transform bone)
    {
        var name = bone.name.ToLowerInvariant();
        return Array.Exists(OffBones, word => name.Contains(word));
    }

    private static void HideShellPickups()
    {
        for (var i = Shells.Count - 1; i >= 0; i--)
        {
            var (pickup, shell, until) = Shells[i];
            if (pickup == null || shell == null || Time.time > until)
            {
                Shells.RemoveAt(i);
                continue;
            }

            foreach (var renderer in pickup.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.transform.IsChildOf(shell.transform))
                {
                    renderer.forceRenderingOff = true;
                }
            }
        }
    }

    private static void RestoreReused()
    {
        foreach (var (id, turtle) in new List<KeyValuePair<int, VailActor>>(Hidden))
        {
            if (turtle != null && turtle.gameObject.activeInHierarchy && turtle.IsDead())
            {
                continue;
            }

            Hidden.Remove(id);
            if (turtle != null)
            {
                SetVisible(turtle, true);
            }
        }

        foreach (var (id, turtle) in new List<KeyValuePair<int, VailActor>>(Prepared))
        {
            if (turtle == null || !turtle.gameObject.activeInHierarchy || !turtle.IsDead())
            {
                Prepared.Remove(id);
            }
        }
    }

    private static void SetVisible(VailActor turtle, bool visible)
    {
        foreach (var renderer in turtle.GetComponentsInChildren<Renderer>(true))
        {
            renderer.forceRenderingOff = !visible;
        }

        foreach (var collider in turtle.GetComponentsInChildren<Collider>(true))
        {
            if (!collider.isTrigger)
            {
                collider.enabled = visible;
            }
        }
    }
}

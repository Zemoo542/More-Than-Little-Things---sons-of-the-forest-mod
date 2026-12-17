using SonsSdk;
using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Gameplay.CarryBody;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class SledCorpseModule : IModule
{
    private const int SlotsPerSled = 2;
    private const float LookReach = 4.5f;
    private const float SettleSeconds = 1.2f;
    private const float TargetSeconds = 4f;
    private const float TargetRadius = 1.6f;
    private const float LostDistance = 4f;

    private static readonly List<Loaded> Bodies = new();
    private static LogSledController? _target;
    private static float _targetUntil;

    public string Name => "Corpses In Log Sleds";

    public bool Enabled => Settings.Sleds.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(CarryBody), nameof(CarryBody.DropBodyLocal)),
            prefix: new HarmonyMethod(typeof(SledCorpseModule), nameof(DropPrefix)));
        harmony.Patch(AccessTools.Method(typeof(CarryBody), nameof(CarryBody.ApplyThrowPoseAndVelocity)),
            postfix: new HarmonyMethod(typeof(SledCorpseModule), nameof(ThrowPostfix)));
        harmony.Patch(AccessTools.Method(typeof(CarryBody), nameof(CarryBody.PickupBodyLocal)),
            prefix: new HarmonyMethod(typeof(SledCorpseModule), nameof(PickupPrefix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Bodies.Clear();
        _target = null;
    }

    public void Update()
    {
        var now = Time.time;
        for (var i = Bodies.Count - 1; i >= 0; i--)
        {
            var loaded = Bodies[i];
            if (loaded.Body == null || loaded.Sled == null || !SledPresent(loaded.Sled) || !loaded.Body.IsDead())
            {
                Unload(loaded, "the sled or body went away");
                Bodies.RemoveAt(i);
                continue;
            }

            var bed = Bed(loaded.Sled);
            if (!loaded.Frozen)
            {
                if (now >= loaded.SettleAt)
                {
                    Freeze(loaded, bed);
                }

                continue;
            }

            foreach (var (rigidbody, _) in loaded.Kinematic)
            {
                if (rigidbody != null && !rigidbody.isKinematic)
                {
                    rigidbody.isKinematic = true;
                }
            }

            var target = bed.TransformPoint(loaded.LocalPosition);
            if ((loaded.Hips.position - target).sqrMagnitude > LostDistance * LostDistance && (loaded.Hips.position - bed.position).sqrMagnitude > LostDistance * LostDistance)
            {
                Unload(loaded, "the body was pulled away from the sled");
                Bodies.RemoveAt(i);
                continue;
            }

            loaded.Hips.SetPositionAndRotation(target, bed.rotation * loaded.LocalRotation);
        }
    }

    private static Transform Bed(LogSledController sled) => sled._logsLayoutItemGroup != null ? sled._logsLayoutItemGroup.transform : sled.transform;

    private static void DropPrefix(CarryBody __instance)
    {
        _target = null;
        if (!Settings.Sleds.Enabled.Value || __instance != LocalPlayer.CarryBody || LocalPlayer.MainCamTr == null)
        {
            return;
        }

        var camera = LocalPlayer.MainCamTr;
        var aim = camera.position + camera.forward * LookReach;
        foreach (var hit in Physics.RaycastAll(camera.position, camera.forward, LookReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (!hit.collider.transform.IsChildOf(LocalPlayer.Transform) && (hit.point - camera.position).sqrMagnitude < (aim - camera.position).sqrMagnitude)
            {
                aim = hit.point;
            }
        }

        var best = float.MaxValue;
        foreach (var collider in Physics.OverlapSphere(aim, TargetRadius, Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            var sled = collider.GetComponentInParent<LogSledController>();
            var distance = sled == null ? float.MaxValue : (sled.transform.position - aim).sqrMagnitude;
            if (distance < best)
            {
                best = distance;
                _target = sled;
            }
        }

        _targetUntil = Time.time + TargetSeconds;
    }

    private static void ThrowPostfix(CarryBody __instance, VailActor deadBody)
    {
        var sled = _target;
        _target = null;
        if (sled == null || deadBody == null || Time.time > _targetUntil || __instance != LocalPlayer.CarryBody)
        {
            return;
        }

        var slot = 0;
        foreach (var loaded in Bodies)
        {
            if (loaded.Sled == sled)
            {
                slot++;
            }
        }

        if (slot >= SlotsPerSled)
        {
            SonsTools.ShowMessage("This sled already holds two bodies.", 4f);
            return;
        }

        Load(deadBody, sled, slot);
    }

    private static void PickupPrefix(GameObject parentObject)
    {
        if (parentObject == null)
        {
            return;
        }

        var actor = parentObject.GetComponentInParent<VailActor>();
        var index = Bodies.FindIndex(loaded => loaded.Body == actor);
        if (index < 0)
        {
            return;
        }

        Unload(Bodies[index], "picked up");
        Bodies.RemoveAt(index);
    }

    private static void Load(VailActor body, LogSledController sled, int slot)
    {
        var bed = Bed(sled);
        var rigidbodies = body.GetComponentsInChildren<Rigidbody>(true);
        var hips = rigidbodies.Length > 0 ? rigidbodies[0].transform : body.transform;
        var drop = bed.TransformPoint(new Vector3(slot == 0 ? -0.25f : 0.25f, 0.7f, 0f));
        hips.position = drop;

        var kinematic = new List<(Rigidbody Body, bool WasKinematic)>();
        foreach (var rigidbody in rigidbodies)
        {
            kinematic.Add((rigidbody, false));
            rigidbody.velocity = Vector3.zero;
            rigidbody.angularVelocity = Vector3.zero;
        }

        Bodies.Add(new Loaded(body, hips, sled, kinematic, Time.time + SettleSeconds));
        RLog.Msg($"[{ModMain.ModName}] Dropping a {body.TypeId} body into the log sled (slot {slot + 1}/{SlotsPerSled}).");
        SonsTools.ShowMessage("Body loaded into the sled. Pick it up again to unload it.", 4f);
    }

    private static void Freeze(Loaded loaded, Transform bed)
    {
        foreach (var (rigidbody, _) in loaded.Kinematic)
        {
            if (rigidbody != null)
            {
                rigidbody.velocity = Vector3.zero;
                rigidbody.angularVelocity = Vector3.zero;
                rigidbody.isKinematic = true;
            }
        }

        var sledColliders = loaded.Sled.GetComponentsInChildren<Collider>(true);
        foreach (var bodyCollider in loaded.Body.GetComponentsInChildren<Collider>(true))
        {
            foreach (var sledCollider in sledColliders)
            {
                Physics.IgnoreCollision(bodyCollider, sledCollider, true);
                loaded.Ignored.Add((bodyCollider, sledCollider));
            }
        }

        loaded.LocalPosition = bed.InverseTransformPoint(loaded.Hips.position);
        loaded.LocalRotation = Quaternion.Inverse(bed.rotation) * loaded.Hips.rotation;
        loaded.Frozen = true;
        RLog.Msg($"[{ModMain.ModName}] A {loaded.Body.TypeId} body settled in the log sled and now rides with it.");
    }

    private static bool SledPresent(LogSledController sled)
    {
        if (!sled.gameObject.activeInHierarchy)
        {
            return false;
        }

        foreach (var renderer in sled.GetComponentsInChildren<Renderer>())
        {
            if (renderer.enabled)
            {
                return true;
            }
        }

        return false;
    }

    private static void Unload(Loaded loaded, string reason)
    {
        if (loaded.Body != null && loaded.Sled != null && SledPresent(loaded.Sled))
        {
            loaded.Hips.position += loaded.Sled.transform.right * 1.2f + Vector3.up * 0.3f;
        }

        foreach (var (rigidbody, wasKinematic) in loaded.Kinematic)
        {
            if (rigidbody != null)
            {
                rigidbody.isKinematic = wasKinematic;
                rigidbody.WakeUp();
            }
        }

        foreach (var (a, b) in loaded.Ignored)
        {
            if (a != null && b != null)
            {
                Physics.IgnoreCollision(a, b, false);
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Unloaded a body from a log sled ({reason}).");
    }

    private sealed class Loaded
    {
        public Loaded(VailActor body, Transform hips, LogSledController sled, List<(Rigidbody Body, bool WasKinematic)> kinematic, float settleAt)
        {
            Body = body;
            Hips = hips;
            Sled = sled;
            Kinematic = kinematic;
            SettleAt = settleAt;
        }

        public VailActor Body { get; }
        public Transform Hips { get; }
        public LogSledController Sled { get; }
        public List<(Rigidbody Body, bool WasKinematic)> Kinematic { get; }
        public List<(Collider A, Collider B)> Ignored { get; } = new();
        public float SettleAt { get; }
        public bool Frozen { get; set; }
        public Vector3 LocalPosition { get; set; }
        public Quaternion LocalRotation { get; set; }
    }
}

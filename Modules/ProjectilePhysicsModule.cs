using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Ballistics;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Items.Core;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
using Construction.Utils;
using MoreThanLittleThings.Modules.HeliShootdown;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace MoreThanLittleThings.Modules;

internal sealed class ProjectilePhysicsModule : IModule
{
    private const float BacktrackDistance = 150f;
    private const float HangingScanRadius = 150f;
    private const float MaxRicochetSpeed = 9f;
    private const float HangingRescanInterval = 20f;
    private const float HangingMaxSize = 25f;
    private const float TreeUnitMaxSize = 6f;
    private static readonly string[] TreeNames = { "tree", "spruce", "pine", "cedar", "birch", "trunk", "branch", "bark", "leaves", "stump" };
    private const int HangingScanBatch = 400;

    private sealed class Hanging
    {
        public Transform Root = null!;
        public Bounds Bounds;
        public bool Vanilla;
        public bool StaticBatched;
        public bool OnTree;
    }

    private static readonly HashSet<int> Dropped = new();
    private static Dictionary<int, Hanging> _hanging = new();
    private static Dictionary<int, Hanging> _building = new();
    private static Il2CppArrayBase<Collider>? _scan;
    private static int _scanPosition;
    private static float _nextHangingScan;
    private static string[] _hangingNames = Array.Empty<string>();
    private static Vector3 _scanCenter;
    private static readonly Dictionary<int, Transform?> RootMemo = new();
    private static readonly List<(ProjectileImpactObject Projectile, Vector3 Point, Vector3 Normal, Vector3 Velocity)> PendingBounces = new();
    private static readonly List<(ProjectileImpactObject Projectile, Rigidbody Body, float Since)> Bounced = new();
    private static readonly Dictionary<int, (Vector3 Point, Vector3 Normal, Vector3 Velocity)> LastImpacts = new();

    private static readonly List<CutRope> Ropes = new();

    public string Name => "Projectile Physics";

    public bool Enabled => Settings.Projectiles.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ProjectileImpactObject), nameof(ProjectileImpactObject.Impact)),
            prefix: new HarmonyMethod(typeof(ProjectilePhysicsModule), nameof(ImpactPrefix)),
            postfix: new HarmonyMethod(typeof(ProjectilePhysicsModule), nameof(ImpactPostfix)));
        harmony.Patch(AccessTools.Method(typeof(ProjectileImpactObject), nameof(ProjectileImpactObject.StickToTarget)),
            prefix: new HarmonyMethod(typeof(ProjectilePhysicsModule), nameof(StickPrefix)));
        harmony.Patch(AccessTools.Method(typeof(MeleeWeaponController), nameof(MeleeWeaponController.OnSwingWeapon)),
            postfix: new HarmonyMethod(typeof(ProjectilePhysicsModule), nameof(SwingPostfix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Ropes.Clear();
        Dropped.Clear();
        LastImpacts.Clear();
        PendingBounces.Clear();
        Bounced.Clear();
        _hanging.Clear();
        _building.Clear();
        _scan = null;
        _nextHangingScan = 0f;
    }

    public void Update()
    {
        foreach (var (projectile, point, normal, velocity) in PendingBounces)
        {
            if (projectile != null)
            {
                Bounce(projectile, point, normal, velocity);
            }
        }

        PendingBounces.Clear();
        SettleBounced();
        if (Settings.Projectiles.RopeCutting.Value)
        {
            ScanHanging(HangingScanBatch);
        }
    }

    private static void ImpactPrefix(ProjectileImpactObject __instance, SurfaceImpactInfo surfaceImpactInfo)
    {
        var hit = surfaceImpactInfo.rayHit;
        LastImpacts[__instance.GetInstanceID()] = (hit.point, hit.normal, surfaceImpactInfo.impactVelocity);
    }

    private static void ImpactPostfix(ProjectileImpactObject __instance, SurfaceImpactInfo surfaceImpactInfo)
    {
        LastImpacts.Remove(__instance.GetInstanceID());
        if (!Settings.Projectiles.Enabled.Value)
        {
            return;
        }

        var hit = surfaceImpactInfo.rayHit;
        if (Settings.Projectiles.Ricochet.Value && hit.collider != null && IsMetal(hit.collider))
        {
            ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.Sparks, hit.point, Quaternion.LookRotation(hit.normal), Vector3.zero, false);
            HeliSounds.PlayMetalHit(hit.point);
            if (Random.value < 0.5f)
            {
                HeliSounds.PlayRicochet(hit.point);
            }
        }

        if (Settings.Projectiles.RopeCutting.Value)
        {
            HandleHangingShot(hit.point, surfaceImpactInfo.impactVelocity);
        }
    }

    private static void SwingPostfix()
    {
        if (!Settings.Projectiles.Enabled.Value || !Settings.Projectiles.RopeCutting.Value)
        {
            return;
        }

        var camera = LocalPlayer.MainCamTr;
        var reach = camera.position + camera.forward * 1.6f;
        foreach (var hanging in _hanging.Values)
        {
            if (hanging.Root == null || Dropped.Contains(hanging.Root.GetInstanceID()))
            {
                continue;
            }

            var bounds = hanging.Bounds;
            bounds.Expand(0.6f);
            if (bounds.SqrDistance(reach) < 1.2f)
            {
                Drop(hanging, camera.forward, reach);
                return;
            }
        }
    }

    private static void DropHangingTarget(Transform target, Vector3 direction, Vector3 point)
    {
        foreach (var hanging in _hanging.Values)
        {
            if (hanging.Root != null && !Dropped.Contains(hanging.Root.GetInstanceID()) && target.IsChildOf(hanging.Root))
            {
                Drop(hanging, direction, point);
                return;
            }
        }
    }

    private static bool StickPrefix(ProjectileImpactObject __instance, Transform attachTarget)
    {
        if (attachTarget != null && Settings.Projectiles.Enabled.Value && Settings.Projectiles.RopeCutting.Value && LastImpacts.TryGetValue(__instance.GetInstanceID(), out var stuck))
        {
            DropHangingTarget(attachTarget, stuck.Velocity.normalized, stuck.Point);
        }

        if (attachTarget == null || !Settings.Projectiles.Enabled.Value || !Settings.Projectiles.Ricochet.Value || !IsMetal(attachTarget)
            || !LastImpacts.TryGetValue(__instance.GetInstanceID(), out var impact))
        {
            return true;
        }

        var strength = Random.value <= Settings.Projectiles.RicochetChance.Value ? 1f : 0.15f;
        PendingBounces.Add((__instance, impact.Point, impact.Normal, impact.Velocity * strength));
        RLog.Msg($"[{ModMain.ModName}] Projectile ricocheted off metal '{attachTarget.name}'.");
        return false;
    }

    private static void Bounce(ProjectileImpactObject projectile, Vector3 point, Vector3 normal, Vector3 velocity)
    {
        var root = projectile.gameObject;
        var body = root.GetComponent<Rigidbody>() ?? root.AddComponent<Rigidbody>();
        root.AddComponent<SphereCollider>().radius = 0.06f;

        var reflected = Vector3.Reflect(velocity, normal) * Settings.Projectiles.RicochetSpeedKept.Value;
        reflected = Vector3.ClampMagnitude(reflected, MaxRicochetSpeed) + Random.insideUnitSphere * 0.8f;
        root.transform.SetParent(null, true);
        root.transform.SetPositionAndRotation(point + normal * 0.15f, Quaternion.LookRotation(reflected.sqrMagnitude > 0.01f ? reflected : normal));
        body.isKinematic = false;
        body.useGravity = true;
        body.detectCollisions = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.mass = 0.1f;
        body.drag = 0.3f;
        body.velocity = reflected;
        body.angularVelocity = Random.insideUnitSphere * 8f;
        Bounced.Add((projectile, body, Time.time));
    }

    private static void SettleBounced()
    {
        for (var i = Bounced.Count - 1; i >= 0; i--)
        {
            var (projectile, body, since) = Bounced[i];
            if (projectile == null || body == null)
            {
                Bounced.RemoveAt(i);
                continue;
            }

            var age = Time.time - since;
            var position = projectile.transform.position;
            if (!Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out var ground, 6f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (age > 6f)
                {
                    Bounced.RemoveAt(i);
                }

                continue;
            }

            var landed = position.y <= ground.point.y + 0.12f;
            if (age < 0.3f || (!landed && body.velocity.sqrMagnitude > 0.25f && age < 6f))
            {
                continue;
            }

            Bounced.RemoveAt(i);
            body.isKinematic = true;
            body.velocity = Vector3.zero;

            try
            {
                var lying = Vector3.ProjectOnPlane(projectile.transform.forward, ground.normal);
                if (lying.sqrMagnitude < 0.0001f)
                {
                    lying = Vector3.ProjectOnPlane(Random.onUnitSphere, ground.normal);
                }

                var rest = Quaternion.LookRotation(lying.normalized, ground.normal);
                projectile.transform.SetPositionAndRotation(ground.point + ground.normal * 0.03f, rest);
                projectile.StickToTarget(ground.transform, 0f);
                projectile.transform.SetPositionAndRotation(ground.point + ground.normal * 0.03f, rest);
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModMain.ModName}] A ricocheted projectile could not land as a pickup: {exception}");
            }
        }
    }

    private static bool IsMetal(Component target)
    {
        var surface = UnderfootSurfaceDetector.GetSurfaceType(target);
        var go = target.gameObject;
        return surface == UnderfootSurfaceDetector.SurfaceType.Metal || surface == UnderfootSurfaceDetector.SurfaceType.MetalGrate
            || go.CompareTag("UnderfootMetal") || go.CompareTag("UnderfootMetalGrate") || go.CompareTag("metalProp");
    }

    private static void HandleHangingShot(Vector3 point, Vector3 velocity)
    {
        if (velocity.sqrMagnitude < 0.01f || TryCutRope(point, velocity))
        {
            return;
        }

        var direction = velocity.normalized;
        var start = point - direction * BacktrackDistance;
        var ray = new Ray(start, direction);
        var radius = Settings.Projectiles.RopeHitRadius.Value;
        Hanging? best = null;
        var bestDistance = -1f;
        foreach (var hanging in _hanging.Values)
        {
            if (hanging.Root == null || Dropped.Contains(hanging.Root.GetInstanceID()))
            {
                continue;
            }

            var bounds = hanging.Bounds;
            bounds.Expand(radius * 2f);
            if (bounds.IntersectRay(ray, out var distance) && distance <= BacktrackDistance + 0.5f && distance > bestDistance)
            {
                best = hanging;
                bestDistance = distance;
            }
        }

        if (best != null)
        {
            Drop(best, direction, start + direction * bestDistance);
        }
    }

    private static bool TryCutRope(Vector3 point, Vector3 velocity)
    {
        if (Ropes.Count == 0)
        {
            return false;
        }

        var pathStart = point - velocity.normalized * BacktrackDistance;
        var radius = Settings.Projectiles.RopeHitRadius.Value;
        foreach (var rope in Ropes)
        {
            if (rope == null || rope._isCut || rope._rope == null)
            {
                continue;
            }

            var renderer = rope._rope.GetComponent<Renderer>();
            if (renderer == null)
            {
                continue;
            }

            var bounds = renderer.bounds;
            var top = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            var bottom = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var reach = radius + Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.5f;
            if (SegmentDistance(pathStart, point, bottom, top) > reach)
            {
                continue;
            }

            RLog.Msg($"[{ModMain.ModName}] Shot cut the rope '{rope.name}'.");
            rope.DoCutRope();
            return true;
        }

        return false;
    }

    private static bool IsTreeName(string name)
    {
        foreach (var part in TreeNames)
        {
            if (name.Contains(part, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static Transform? HangingRoot(Transform? transform)
    {
        if (transform == null)
        {
            return null;
        }

        var id = transform.GetInstanceID();
        if (RootMemo.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var above = HangingRoot(transform.parent);
        Transform? root = above;
        if (root == null)
        {
            var name = transform.name;
            foreach (var part in _hangingNames)
            {
                if (name.Contains(part, StringComparison.OrdinalIgnoreCase))
                {
                    root = transform;
                    break;
                }
            }
        }

        RootMemo[id] = root;
        return root;
    }

    private static void ScanHanging(int batch)
    {
        if (_scan == null)
        {
            if (Time.time < _nextHangingScan)
            {
                return;
            }

            _hangingNames = Settings.Projectiles.HangingNames.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            _scanCenter = LocalPlayer.Transform.position;
            _scan = Physics.OverlapSphere(_scanCenter, HangingScanRadius, Physics.AllLayers, QueryTriggerInteraction.Collide);
            Ropes.Clear();

            _scanPosition = 0;
            _building.Clear();
            RootMemo.Clear();
        }

        var end = Math.Min(_scan.Length, _scanPosition + batch);
        for (; _scanPosition < end; _scanPosition++)
        {
            var collider = _scan[_scanPosition];
            if (collider == null)
            {
                continue;
            }

            var rope = collider.GetComponentInParent<CutRope>();
            if (rope != null && !rope._isCut && !Ropes.Contains(rope))
            {
                Ropes.Add(rope);
            }

            var renderer = collider.GetComponent<Renderer>();
            var root = HangingRoot(collider.transform);
            if (root == null)
            {
                continue;
            }

            var onTree = false;
            if (IsTreeName(root.name))
            {
                if (IsTreeName(collider.name))
                {
                    continue;
                }

                var group = collider.GetComponentInParent<LODGroup>();
                var unit = group != null && group.transform != root && group.transform.IsChildOf(root) ? group.transform : collider.transform;
                if (IsTreeName(unit.name))
                {
                    continue;
                }

                root = unit;
                onTree = true;
            }

            var id = root.GetInstanceID();
            if (!_building.TryGetValue(id, out var hanging))
            {
                hanging = new Hanging { Root = root, Bounds = collider.bounds, OnTree = onTree, Vanilla = root.GetComponentInChildren<CutRope>(true) != null };
                _building[id] = hanging;
            }
            else
            {
                hanging.Bounds.Encapsulate(collider.bounds);
            }

            hanging.StaticBatched |= renderer != null && renderer.isPartOfStaticBatch;
        }

        if (_scanPosition < _scan.Length)
        {
            return;
        }

        var size = _hanging.Count;
        (_hanging, _building) = (_building, _hanging);
        _building.Clear();
        foreach (var (id, hanging) in new List<KeyValuePair<int, Hanging>>(_hanging))
        {
            var extents = hanging.Bounds.size;
            if (Mathf.Max(extents.x, extents.y, extents.z) > (hanging.OnTree ? TreeUnitMaxSize : HangingMaxSize))
            {
                _hanging.Remove(id);
            }
        }

        if (_hanging.Count != size)
        {
            RLog.Msg($"[{ModMain.ModName}] {_hanging.Count} hanging object(s) within {HangingScanRadius:F0} m can be shot down.");
        }

        _scan = null;
        RootMemo.Clear();
        _nextHangingScan = Time.time + HangingRescanInterval;
    }

    internal static string GotoHanging()
    {
        _scan = null;
        _nextHangingScan = 0f;
        ScanHanging(int.MaxValue);
        var player = LocalPlayer.Transform.position;
        Hanging? nearest = null;
        var best = float.MaxValue;
        foreach (var hanging in _hanging.Values)
        {
            var distance = (hanging.Bounds.center - player).sqrMagnitude;
            if (!hanging.Vanilla && hanging.Root != null && !Dropped.Contains(hanging.Root.GetInstanceID()) && distance > 25f && distance < best)
            {
                best = distance;
                nearest = hanging;
            }
        }

        if (nearest == null)
        {
            return $"No hanging object without a vanilla rope is loaded within {HangingScanRadius:F0} m ({_hanging.Count} found in total).";
        }

        var target = nearest.Bounds.center;
        var away = Vector3.ProjectOnPlane(player - target, Vector3.up).normalized;
        var stand = target + away * 10f;
        if (Physics.Raycast(stand + Vector3.up * 50f, Vector3.down, out var hit, 200f, Layers.TerrainMask, QueryTriggerInteraction.Ignore))
        {
            stand = hit.point + Vector3.up;
        }

        LocalPlayer.Transform.position = stand;
        return $"Teleported 10 m from '{nearest.Root.name}'{(nearest.StaticBatched ? " (static batched, it cannot move)" : string.Empty)}. Shoot it or the rope above it.";
    }

    private static void Drop(Hanging hanging, Vector3 direction, Vector3 point)
    {
        var root = hanging.Root;
        Dropped.Add(root.GetInstanceID());
        if (hanging.Vanilla)
        {
            var rope = root.GetComponentInChildren<CutRope>(true);
            if (rope != null && !rope._isCut)
            {
                rope.DoCutRope();
                RLog.Msg($"[{ModMain.ModName}] Cut the rope of '{root.name}'.");
            }

            return;
        }

        if (hanging.StaticBatched)
        {
            RLog.Warning($"[{ModMain.ModName}] '{root.name}' is static batched by the game, it cannot be moved.");
            return;
        }

        foreach (var child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child != root && child.name.Contains("rope", StringComparison.OrdinalIgnoreCase) && child.parent != null && !child.parent.name.Contains("rope", StringComparison.OrdinalIgnoreCase))
            {
                child.SetParent(root.parent, true);
            }
        }

        var solid = 0;
        foreach (var collider in root.GetComponentsInChildren<Collider>(true))
        {
            var mesh = collider.TryCast<MeshCollider>();
            if (mesh != null && !mesh.convex)
            {
                mesh.enabled = false;
            }
            else if (collider.enabled && !collider.isTrigger)
            {
                solid++;
            }
        }

        if (solid == 0)
        {
            var bounds = hanging.Bounds;
            var box = root.gameObject.AddComponent<BoxCollider>();
            var scale = root.lossyScale;
            box.center = root.InverseTransformPoint(bounds.center);
            box.size = new Vector3(bounds.size.x / Mathf.Max(0.01f, Mathf.Abs(scale.x)), bounds.size.y / Mathf.Max(0.01f, Mathf.Abs(scale.y)), bounds.size.z / Mathf.Max(0.01f, Mathf.Abs(scale.z)));
        }

        var own = root.GetComponentsInChildren<Collider>();
        var area = hanging.Bounds;
        foreach (var other in Physics.OverlapBox(area.center, area.extents + Vector3.one * 0.2f, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            if (other.transform.IsChildOf(root))
            {
                continue;
            }

            foreach (var mine in own)
            {
                Physics.IgnoreCollision(mine, other, true);
            }
        }

        var body = root.GetComponent<Rigidbody>() ?? root.gameObject.AddComponent<Rigidbody>();
        body.mass = 40f;
        body.drag = 0.2f;
        body.angularDrag = 1f;
        body.maxDepenetrationVelocity = 1f;
        body.isKinematic = false;
        body.useGravity = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.velocity = Vector3.zero;
        body.AddForceAtPosition(direction * 15f, point, ForceMode.Impulse);
        RLog.Msg($"[{ModMain.ModName}] Shot down hanging '{root.name}' ({(solid == 0 ? "box collider added" : $"{solid} colliders")}).");
        var reach = hanging.Bounds;
        reach.Expand(0.15f);
        foreach (var other in new List<Hanging>(_hanging.Values))
        {
            if (other.Root != null && !Dropped.Contains(other.Root.GetInstanceID()) && other.Bounds.Intersects(reach))
            {
                Drop(other, direction, other.Bounds.center);
            }
        }
    }

    private static float SegmentDistance(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
    {
        var u = a1 - a0;
        var v = b1 - b0;
        var w = a0 - b0;
        var a = Vector3.Dot(u, u);
        var b = Vector3.Dot(u, v);
        var c = Vector3.Dot(v, v);
        var d = Vector3.Dot(u, w);
        var e = Vector3.Dot(v, w);
        var denominator = a * c - b * b;
        var s = denominator < 1e-6f ? 0f : Mathf.Clamp01((b * e - c * d) / denominator);
        var t = c < 1e-6f ? 0f : Mathf.Clamp01((b * s + e) / c);
        s = a < 1e-6f ? 0f : Mathf.Clamp01((b * t - d) / a);
        return Vector3.Distance(a0 + u * s, b0 + v * t);
    }

}

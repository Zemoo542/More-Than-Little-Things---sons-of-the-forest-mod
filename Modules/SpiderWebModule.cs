using System;
using System.Collections.Generic;
using Ballistics;
using Construction.Utils;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Gameplay.TreeCutting;
using Sons.Weapon;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace MoreThanLittleThings.Modules;

internal sealed class SpiderWebModule : IModule
{
    private const float RefreshInterval = 0.5f;
    private const float TrackRadius = 40f;
    private const float TreeRadius = 1.5f;
    private const float TornSeconds = 0.7f;
    private const float DetachedSeconds = 30f;
    private const float SpiderFallSeconds = 1.2f;
    private const float SpiderRunSeconds = 9f;
    private const float MeleeReach = 2.6f;
    private const float ShotReach = 150f;
    private const float BodyThickness = 0.35f;

    private sealed class WebPlane
    {
        public SpiderWeb Web = null!;
        public Vector3 Center;
        public Vector3 Normal;
        public float Radius;
    }

    private sealed class Piece
    {
        public GameObject Object = null!;
        public float Born;
        public float Life;
        public bool Swinging;
        public Vector3 Scale;
    }

    private sealed class Fleeing
    {
        public Transform Spider = null!;
        public Rigidbody? Body;
        public float Born;
        public Vector3 Direction;
    }

    private static readonly List<WebPlane> Webs = new();
    private static readonly Dictionary<int, SpiderWeb> KnownWebs = new();
    private static readonly HashSet<int> Torn = new();
    private static readonly List<Piece> Pieces = new();
    private static readonly List<Fleeing> Spiders = new();
    private static bool _knownWebsLoaded;
    private static float _nextRefresh;
    private static Vector3 _lastPlayer;
    private static Vector3 _lastMove = Vector3.forward;

    public string Name => "Spider Webs";

    public bool Enabled => Settings.Webs.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(SpiderWeb), nameof(SpiderWeb.OnEnable)),
            postfix: new HarmonyMethod(typeof(SpiderWebModule), nameof(WebEnabledPostfix)));
        harmony.Patch(AccessTools.Method(typeof(SpiderWeb), nameof(SpiderWeb.OnDisable)),
            prefix: new HarmonyMethod(typeof(SpiderWebModule), nameof(WebDisabledPrefix)));
        harmony.Patch(AccessTools.Method(typeof(TreeSwapper), nameof(TreeSwapper.SwapInCuttableTree)),
            prefix: new HarmonyMethod(typeof(SpiderWebModule), nameof(TreeSwapPrefix)));
        harmony.Patch(AccessTools.Method(typeof(TreeCutManager), nameof(TreeCutManager.FellTree)),
            prefix: new HarmonyMethod(typeof(SpiderWebModule), nameof(FellTreePrefix)));
        harmony.Patch(AccessTools.Method(typeof(MeleeWeaponController), nameof(MeleeWeaponController.OnSwingWeapon)),
            postfix: new HarmonyMethod(typeof(SpiderWebModule), nameof(SwingPostfix)));
        harmony.Patch(AccessTools.Method(typeof(ProjectileImpactObject), nameof(ProjectileImpactObject.Impact)),
            postfix: new HarmonyMethod(typeof(SpiderWebModule), nameof(ShotPostfix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Webs.Clear();
        KnownWebs.Clear();
        Torn.Clear();
        Pieces.Clear();
        Spiders.Clear();
        _knownWebsLoaded = false;
        _nextRefresh = 0f;
    }

    public void Update()
    {
        var player = LocalPlayer.Transform.position;
        if (Time.time >= _nextRefresh)
        {
            _nextRefresh = Time.time + RefreshInterval;
            RefreshWebs(player);
        }

        var moved = Vector3.ProjectOnPlane(player - _lastPlayer, Vector3.up);
        _lastPlayer = player;
        if (moved.sqrMagnitude > 0.000001f && moved.sqrMagnitude < 4f)
        {
            _lastMove = moved.normalized;
        }

        if (Settings.Webs.BreakOnWalk.Value)
        {
            foreach (var plane in Webs.ToArray())
            {
                if (Touches(plane, player + Vector3.up * 0.3f, BodyThickness, 0f) || Touches(plane, player + Vector3.up * 1f, BodyThickness, 0f) || Touches(plane, player + Vector3.up * 1.6f, BodyThickness, 0f))
                {
                    Tear(plane.Web, "walked through");
                }
            }
        }

        UpdatePieces();
        UpdateSpiders(player);
    }

    private static void RefreshWebs(Vector3 player)
    {
        if (!_knownWebsLoaded)
        {
            _knownWebsLoaded = true;
            foreach (var found in Object.FindObjectsOfType<SpiderWeb>())
            {
                KnownWebs[found.GetInstanceID()] = found;
            }
        }

        Webs.Clear();
        foreach (var web in KnownWebs.Values)
        {
            var renderer = web == null ? null : web._meshRenderer;
            if (renderer == null || !renderer.enabled || renderer.forceRenderingOff || Torn.Contains(web!.GetInstanceID()) || (renderer.bounds.center - player).sqrMagnitude > TrackRadius * TrackRadius)
            {
                continue;
            }

            var plane = Plane(web);
            if (plane != null)
            {
                Webs.Add(plane);
            }
        }
    }

    private static WebPlane? Plane(SpiderWeb web)
    {
        var mesh = web._meshFilter == null ? null : web._meshFilter.sharedMesh;
        if (mesh == null)
        {
            return null;
        }

        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        if (vertices.Length < 3 || triangles.Length < 3)
        {
            return null;
        }

        var transform = web._meshRenderer.transform;
        var normal = Vector3.zero;
        for (var i = 0; i + 2 < triangles.Length && i < 60; i += 3)
        {
            var a = transform.TransformPoint(vertices[triangles[i]]);
            var cross = Vector3.Cross(transform.TransformPoint(vertices[triangles[i + 1]]) - a, transform.TransformPoint(vertices[triangles[i + 2]]) - a);
            if (cross.sqrMagnitude > normal.sqrMagnitude)
            {
                normal = cross;
            }
        }

        if (normal.sqrMagnitude < 0.000001f)
        {
            return null;
        }

        var center = web._meshRenderer.bounds.center;
        var radius = 0f;
        foreach (var vertex in vertices)
        {
            radius = Mathf.Max(radius, Vector3.ProjectOnPlane(transform.TransformPoint(vertex) - center, normal).magnitude);
        }

        return new WebPlane { Web = web, Center = center, Normal = normal.normalized, Radius = radius };
    }

    private static bool Touches(WebPlane plane, Vector3 point, float thickness, float margin)
    {
        var offset = point - plane.Center;
        return Mathf.Abs(Vector3.Dot(offset, plane.Normal)) < thickness && Vector3.ProjectOnPlane(offset, plane.Normal).magnitude < plane.Radius + margin;
    }

    private static void SwingPostfix()
    {
        if (!Settings.Webs.Enabled.Value || !Settings.Webs.BreakOnHit.Value)
        {
            return;
        }

        var camera = LocalPlayer.MainCamTr;
        var reach = MeleeReach;
        if (Physics.Raycast(camera.position, camera.forward, out var solid, MeleeReach, ~Layers.PlayerMask, QueryTriggerInteraction.Ignore))
        {
            reach = solid.distance + 0.1f;
        }

        foreach (var plane in Webs.ToArray())
        {
            if (Crosses(plane, camera.position, camera.forward, reach, 0.25f))
            {
                _lastMove = camera.forward;
                Tear(plane.Web, "hit");
            }
        }
    }

    private static bool Crosses(WebPlane plane, Vector3 origin, Vector3 direction, float length, float margin)
    {
        var facing = Vector3.Dot(direction, plane.Normal);
        if (Mathf.Abs(facing) < 0.0001f)
        {
            return false;
        }

        var along = Vector3.Dot(plane.Center - origin, plane.Normal) / facing;
        return along >= 0f && along <= length && Touches(plane, origin + direction * along, 0.1f, margin);
    }

    private static void ShotPostfix(SurfaceImpactInfo surfaceImpactInfo)
    {
        var velocity = surfaceImpactInfo.impactVelocity;
        if (!Settings.Webs.Enabled.Value || !Settings.Webs.BreakOnHit.Value || velocity.sqrMagnitude < 0.01f)
        {
            return;
        }

        var direction = velocity.normalized;
        var origin = surfaceImpactInfo.rayHit.point - direction * ShotReach;
        foreach (var plane in Webs.ToArray())
        {
            if (Crosses(plane, origin, direction, ShotReach + 0.3f, 0.1f))
            {
                _lastMove = direction;
                Tear(plane.Web, "shot");
            }
        }
    }

    private static void WebEnabledPostfix(SpiderWeb __instance)
    {
        KnownWebs[__instance.GetInstanceID()] = __instance;
    }

    private static void WebDisabledPrefix(SpiderWeb __instance)
    {
        KnownWebs.Remove(__instance.GetInstanceID());
    }

    private static void TreeSwapPrefix(TreeSwapper __instance)
    {
        if (!Settings.Webs.Enabled.Value || !Settings.Webs.DetachOnTreeCut.Value)
        {
            return;
        }

        var tree = __instance.transform;
        foreach (var web in new List<SpiderWeb>(KnownWebs.Values))
        {
            if (web != null && web.transform.IsChildOf(tree))
            {
                web.transform.SetParent(tree.parent, true);
            }
        }
    }

    private static void FellTreePrefix(TreeCutManager __instance)
    {
        if (!Settings.Webs.Enabled.Value || !Settings.Webs.DetachOnTreeCut.Value)
        {
            return;
        }

        try
        {
            var tree = __instance.transform.position;
            foreach (var web in new List<SpiderWeb>(KnownWebs.Values))
            {
                var attached = web == null ? null : web._attachedObject;
                if (attached == null || Torn.Contains(web!.GetInstanceID()) || Vector3.ProjectOnPlane(attached.transform.position - tree, Vector3.up).sqrMagnitude > TreeRadius * TreeRadius)
                {
                    continue;
                }

                Detach(web, tree);
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Detaching webs from a felled tree failed: {exception}");
        }
    }

    internal static string GotoNearestWeb()
    {
        var player = LocalPlayer.Transform.position;
        SpiderWeb? nearest = null;
        var best = float.MaxValue;
        foreach (var web in KnownWebs.Values)
        {
            var renderer = web == null ? null : web._meshRenderer;
            if (renderer == null || !renderer.enabled || Torn.Contains(web!.GetInstanceID()))
            {
                continue;
            }

            var distance = (renderer.bounds.center - player).sqrMagnitude;
            if (distance > 9f && distance < best)
            {
                best = distance;
                nearest = web;
            }
        }

        if (nearest == null)
        {
            return "No intact spider web is loaded nearby. Webs only exist in some forest areas, try again somewhere else.";
        }

        var center = nearest._meshRenderer.bounds.center;
        var away = Vector3.ProjectOnPlane(player - center, Vector3.up);
        var stand = center + (away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) * 4f;
        if (Physics.Raycast(stand + Vector3.up * 30f, Vector3.down, out var ground, 80f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
        {
            stand = ground.point + Vector3.up * 0.1f;
        }

        LocalPlayer.Transform.position = stand;
        _nextRefresh = 0f;
        return $"Teleported 4 m from a spider web ({Mathf.Sqrt(best):F0} m away){(nearest._spawnedSpider != null ? " with a spider on it" : string.Empty)}.";
    }

    private static void Tear(SpiderWeb web, string how)
    {
        var renderer = web._meshRenderer;
        if (!Torn.Add(web.GetInstanceID()) || renderer == null || web._meshFilter == null || web._meshFilter.sharedMesh == null)
        {
            return;
        }

        Pieces.Add(new Piece { Object = CopyWeb(renderer, web._meshFilter.sharedMesh), Born = Time.time, Life = TornSeconds });
        Pieces[^1].Scale = Pieces[^1].Object.transform.localScale;
        Hide(renderer);
        DropSpider(web);
        Webs.RemoveAll(plane => plane.Web == web);
        RLog.Msg($"[{ModMain.ModName}] Web torn down ({how}).");
    }

    private static void Detach(SpiderWeb web, Vector3 treeSide)
    {
        var renderer = web._meshRenderer;
        var mesh = web._meshFilter == null ? null : web._meshFilter.sharedMesh;
        if (renderer == null || mesh == null || !Torn.Add(web.GetInstanceID()))
        {
            return;
        }

        var piece = CopyWeb(renderer, mesh);
        var far = Vector3.zero;
        var farWorld = piece.transform.position;
        var best = -1f;
        foreach (var vertex in mesh.vertices)
        {
            var world = piece.transform.TransformPoint(vertex);
            var distance = Vector3.ProjectOnPlane(world - treeSide, Vector3.up).sqrMagnitude;
            if (distance > best)
            {
                best = distance;
                far = vertex;
                farWorld = world;
            }
        }

        var body = piece.AddComponent<Rigidbody>();
        body.mass = 0.05f;
        body.drag = 1.5f;
        body.angularDrag = 3f;
        var joint = piece.AddComponent<HingeJoint>();
        joint.anchor = far;
        var across = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(farWorld - treeSide, Vector3.up));
        joint.axis = piece.transform.InverseTransformDirection(across.sqrMagnitude > 0.0001f ? across.normalized : Vector3.right);
        Pieces.Add(new Piece { Object = piece, Born = Time.time, Life = DetachedSeconds, Swinging = true, Scale = piece.transform.localScale });
        Hide(renderer);
        DropSpider(web);
        RLog.Msg($"[{ModMain.ModName}] A web came loose from a felled tree.");
    }

    private static GameObject CopyWeb(MeshRenderer renderer, Mesh mesh)
    {
        var source = renderer.transform;
        var piece = new GameObject($"{ModMain.ModName}_WebPiece");
        piece.transform.SetPositionAndRotation(source.position, source.rotation);
        piece.transform.localScale = source.lossyScale;
        piece.AddComponent<MeshFilter>().sharedMesh = Object.Instantiate(mesh);
        piece.AddComponent<MeshRenderer>().sharedMaterial = renderer.sharedMaterial;
        return piece;
    }

    private static void Hide(MeshRenderer renderer)
    {
        renderer.forceRenderingOff = true;
        renderer.enabled = false;
    }

    private static void UpdatePieces()
    {
        for (var i = Pieces.Count - 1; i >= 0; i--)
        {
            var piece = Pieces[i];
            var age = Time.time - piece.Born;
            if (piece.Object == null || age >= piece.Life)
            {
                if (piece.Object != null)
                {
                    Object.Destroy(piece.Object);
                }

                Pieces.RemoveAt(i);
                continue;
            }

            if (piece.Swinging)
            {
                var fade = piece.Life - age;
                if (fade < 1f)
                {
                    piece.Object.transform.localScale = piece.Scale * Mathf.Max(0.01f, fade);
                }

                continue;
            }

            var t = age / piece.Life;
            piece.Object.transform.localScale = new Vector3(piece.Scale.x * (1f - t * 0.6f), piece.Scale.y * Mathf.Max(0.02f, 1f - t), piece.Scale.z * (1f - t * 0.6f));
            piece.Object.transform.position += (_lastMove * 0.6f + Vector3.down * 1.2f) * Time.deltaTime;
        }
    }

    private static void DropSpider(SpiderWeb web)
    {
        var spawned = web._spawnedSpider;
        if (spawned == null || !spawned.gameObject.activeInHierarchy)
        {
            return;
        }

        var spider = spawned.transform;
        web._spawnedSpider = null;
        spider.SetParent(null, true);
        var mover = spider.GetComponentInChildren<SpiderMove>();
        if (mover != null)
        {
            mover.enabled = false;
        }

        var body = spider.GetComponentInChildren<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = false;
            body.useGravity = true;
        }

        var away = Vector3.ProjectOnPlane(spider.position - LocalPlayer.Transform.position, Vector3.up);
        if (away.sqrMagnitude < 0.01f)
        {
            away = Random.insideUnitSphere;
            away.y = 0f;
        }

        Spiders.Add(new Fleeing { Spider = spider, Body = body, Born = Time.time, Direction = away.normalized });
    }

    private static void UpdateSpiders(Vector3 player)
    {
        var speed = Settings.Webs.SpiderFleeSpeed.Value;
        for (var i = Spiders.Count - 1; i >= 0; i--)
        {
            var fleeing = Spiders[i];
            var age = Time.time - fleeing.Born;
            if (fleeing.Spider == null || age >= SpiderRunSeconds)
            {
                if (fleeing.Spider != null)
                {
                    Object.Destroy(fleeing.Spider.gameObject);
                }

                Spiders.RemoveAt(i);
                continue;
            }

            if (age < SpiderFallSeconds)
            {
                continue;
            }

            if (fleeing.Body != null && !fleeing.Body.isKinematic)
            {
                fleeing.Body.isKinematic = true;
            }

            var position = fleeing.Spider.position + fleeing.Direction * speed * Time.deltaTime;
            if (Physics.Raycast(position + Vector3.up, Vector3.down, out var ground, 3f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
            {
                position.y = ground.point.y;
            }

            fleeing.Spider.SetPositionAndRotation(position, Quaternion.LookRotation(fleeing.Direction));
        }
    }
}

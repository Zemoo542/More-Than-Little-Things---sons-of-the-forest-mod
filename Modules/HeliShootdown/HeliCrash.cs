using System;
using System.Collections.Generic;
using Construction.Utils;
using RedLoader;
using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;
using Random = UnityEngine.Random;

namespace MoreThanLittleThings.Modules.HeliShootdown;

public class HeliCrash : MonoBehaviour
{
    private const float CollisionGraceSeconds = 0.4f;
    private const float MaxFallSeconds = 25f;
    private const float MaxTumbleSeconds = 8f;
    private const float SecondaryExplosionDelay = 1.3f;
    private const float LootDelaySeconds = 2.5f;
    private const float SmokeFadeSeconds = 40f;
    private const float WreckSmokeLifetime = 3f;
    private const float SmokeClearGraceSeconds = 8f;

    private Rigidbody _rigidbody = null!;
    private Bounds _hull;
    private float _startTime;
    private float _impactTime;
    private Vector3 _impactPoint;
    private bool _impacted;
    private bool _settled;
    private bool _secondaryDone;
    private bool _lootSpawned;
    private bool _smokeStopped;
    private bool _realSite;
    private bool _splashed;
    private Vector3 _siteCenter;
    private readonly List<GameObject> _fires = new();

    public HeliCrash(IntPtr ptr) : base(ptr)
    {
    }

    internal static void Begin(HelicopterMover mover, Bounds hull)
    {
        var body = mover._chopperTransform;
        var wreck = new GameObject("HeliShootdownWreck");
        wreck.layer = Layers.Prop;
        wreck.transform.SetPositionAndRotation(body.position, body.rotation);
        wreck.transform.localScale = body.lossyScale;

        var crash = wreck.AddComponent<HeliCrash>();
        crash._hull = hull;
        crash._startTime = Time.time;
        var parts = crash.CopyHull(body);

        var box = wreck.AddComponent<BoxCollider>();
        box.center = hull.center;
        box.size = hull.size * 0.9f;

        var rigidbody = wreck.AddComponent<Rigidbody>();
        rigidbody.mass = 5000f;
        rigidbody.angularDrag = 0.8f;
        rigidbody.maxAngularVelocity = 20f;
        rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rigidbody.velocity = mover._velocity + body.forward * Settings.Heli.ForwardBoost.Value;
        crash._rigidbody = rigidbody;

        crash._fires.AddRange(CrashEffects.AttachSmoke(wreck.transform, crash.TailPoint(), 1.2f, 0.15f, 1f));
        crash._fires.AddRange(CrashEffects.AttachFire(wreck.transform, crash.TailPoint(), 6f));
        HeliSounds.StartFalling(wreck.transform.position);
        RLog.Msg($"[{ModMain.ModName}] Wreck built from {parts} mesh part(s).");

        var actor = mover.GetComponentInParent<VailActor>();
        VailActorManager.RemoveActor(actor);
    }

    private Vector3 TailPoint() => new(_hull.center.x, _hull.center.y + _hull.extents.y * 0.3f, _hull.center.z - _hull.extents.z * 0.85f);

    private int CopyHull(Transform body)
    {
        var rotors = HeliDamageable.FindRotors(body);
        var lowerLods = new HashSet<int>();
        foreach (var group in body.GetComponentsInChildren<LODGroup>(true))
        {
            var lods = group.GetLODs();
            for (var i = 1; i < lods.Length; i++)
            {
                foreach (var renderer in lods[i].renderers)
                {
                    if (renderer != null)
                    {
                        lowerLods.Add(renderer.GetInstanceID());
                    }
                }
            }
        }

        var count = 0;
        var bodyScale = body.lossyScale;
        var inverseRotation = Quaternion.Inverse(body.rotation);
        foreach (var renderer in body.GetComponentsInChildren<MeshRenderer>())
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (!renderer.enabled || filter == null || filter.sharedMesh == null || lowerLods.Contains(renderer.GetInstanceID()) || HeliDamageable.IsRotor(renderer.transform, rotors))
            {
                continue;
            }

            if (!HeliDamageable.IsSolid(renderer) && !_hull.Contains(body.InverseTransformPoint(renderer.bounds.center)))
            {
                continue;
            }

            var source = renderer.transform;
            var scale = source.lossyScale;
            var part = new GameObject(renderer.name);
            part.transform.SetParent(transform, false);
            part.transform.localPosition = body.InverseTransformPoint(source.position);
            part.transform.localRotation = inverseRotation * source.rotation;
            part.transform.localScale = new Vector3(scale.x / bodyScale.x, scale.y / bodyScale.y, scale.z / bodyScale.z);
            part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            count++;
        }

        return count;
    }

    private void FixedUpdate()
    {
        if (_settled)
        {
            return;
        }

        if (!_impacted)
        {
            _rigidbody.AddForce(Vector3.up * (-Physics.gravity.y * Settings.Heli.CrashLift.Value), ForceMode.Acceleration);
            var pitch = transform.forward.y > -0.6f ? Settings.Heli.PitchTorque.Value : 0f;
            _rigidbody.AddRelativeTorque(new Vector3(pitch, Settings.Heli.SpinTorque.Value, 0f), ForceMode.Acceleration);
            var center = transform.TransformPoint(_hull.center);
            if (!_splashed && GameTools.TryWaterDepth(center, out _, out var surface))
            {
                _splashed = true;
                Run("water splash", () => CrashEffects.Splash(new Vector3(center.x, surface, center.z), _hull.size.magnitude * 0.5f));
            }

            if (Time.time - _startTime > MaxFallSeconds)
            {
                Impact();
            }

            return;
        }

        var sinceImpact = Time.time - _impactTime;
        var resting = _rigidbody.velocity.sqrMagnitude < 0.2f && _rigidbody.angularVelocity.sqrMagnitude < 0.2f;
        if (sinceImpact > MaxTumbleSeconds || (sinceImpact > 1.5f && resting))
        {
            _settled = true;
            _rigidbody.isKinematic = true;
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!_impacted && (Time.time - _startTime >= CollisionGraceSeconds || (Layers.TerrainMask & (1 << collision.gameObject.layer)) != 0))
        {
            Impact();
        }
    }

    private void OnCollisionStay(Collision collision)
    {
        if (!_impacted && Time.time - _startTime >= CollisionGraceSeconds)
        {
            Impact();
        }
    }

    private void Update()
    {
        if (!_impacted)
        {
            HeliSounds.MoveFalling(transform.position);
            return;
        }

        var sinceImpact = Time.time - _impactTime;
        if (!_secondaryDone && sinceImpact > SecondaryExplosionDelay)
        {
            _secondaryDone = true;
            var center = _realSite ? _siteCenter : transform.TransformPoint(_hull.center);
            Run("secondary explosion", () => CrashEffects.Explode(center));
            Run("secondary camera shake", () => LocalPlayer.CameraShakeRadius(center, 60f, 0.6f));
        }

        if (!_realSite && !_lootSpawned && sinceImpact > LootDelaySeconds)
        {
            _lootSpawned = true;
            var scale = transform.lossyScale;
            var ring = Mathf.Max(_hull.extents.x * scale.x, _hull.extents.z * scale.z) + 3f;
            Run("loot", () => CrashEffects.SpawnLoot(_impactPoint, ring));
        }

        if (!_smokeStopped && (sinceImpact > Settings.Heli.BurnSeconds.Value || PlayerArrived(sinceImpact)))
        {
            _smokeStopped = true;
            StopSmoke(_fires);
        }
    }

    private void Impact()
    {
        _impacted = true;
        _impactTime = Time.time;

        var center = transform.TransformPoint(_hull.center);
        _impactPoint = center;
        var ground = "nothing";
        if (Physics.Raycast(center + Vector3.up * 20f, Vector3.down, out var hit, 200f, Layers.TerrainMask, QueryTriggerInteraction.Ignore))
        {
            _impactPoint = hit.point;
            ground = hit.collider.name;
        }

        var impactVelocity = _rigidbody.velocity;
        RLog.Msg($"[{ModMain.ModName}] Helicopter crashed at {_impactPoint} on '{ground}' at {impactVelocity.magnitude:F0} m/s.");
        Run("crash sound", () => HeliSounds.PlayCrash(center));
        Run("explosion", () => CrashEffects.Explode(center));
        Run("camera shake", () => LocalPlayer.CameraShakeRadius(center, 90f, 1f));
        Run("tree clearing", () => CrashEffects.FellTrees(_impactPoint, Settings.Heli.TreeClearRadius.Value));

        GameObject? site = null;
        var siteBounds = default(Bounds);
        var yaw = transform.eulerAngles.y;
        Run("crash site", () => site = CrashSite.Spawn(_impactPoint, yaw, out siteBounds));
        if (site != null)
        {
            ReplaceWithSite(site, siteBounds);
            return;
        }

        _rigidbody.velocity = impactVelocity * 0.55f + Vector3.up * 2f;
        _rigidbody.angularVelocity = _rigidbody.angularVelocity * 0.6f + Random.insideUnitSphere * 1.5f;
        _rigidbody.drag = 0.4f;
        _rigidbody.angularDrag = 1.5f;

        Run("tail break", () => BreakTail(impactVelocity));
        Run("scorching", () => Scorch(gameObject));
        Run("wreck smoke", () => _fires.AddRange(CrashEffects.AttachSmoke(transform, _hull.center + Vector3.up * _hull.extents.y * 0.5f, 2.5f, 0.6f, WreckSmokeLifetime)));
    }

    private bool PlayerArrived(float sinceImpact)
    {
        var radius = Settings.Heli.SmokeClearDistance.Value;
        if (radius <= 0f || sinceImpact < SmokeClearGraceSeconds || !LocalPlayer.IsInWorld)
        {
            return false;
        }

        var site = _realSite ? _siteCenter : transform.TransformPoint(_hull.center);
        return (LocalPlayer.Transform.position - site).sqrMagnitude < radius * radius;
    }

    private static void StopSmoke(List<GameObject> fires)
    {
        foreach (var fire in fires)
        {
            if (fire == null)
            {
                continue;
            }

            foreach (var system in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            Destroy(fire, SmokeFadeSeconds);
        }
    }

    private void ReplaceWithSite(GameObject site, Bounds siteBounds)
    {
        _realSite = true;
        _settled = true;
        _siteCenter = siteBounds.center;
        Destroy(_rigidbody);
        GetComponent<BoxCollider>().enabled = false;
        StopSmoke(_fires);
        _fires.Clear();
        foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
        {
            renderer.enabled = false;
        }

        var top = siteBounds.center + Vector3.up * siteBounds.extents.y * 0.5f;
        _fires.AddRange(CrashEffects.AttachSmoke(site.transform, site.transform.InverseTransformPoint(top), 2.5f, 0.6f, WreckSmokeLifetime));
    }

    private void BreakTail(Vector3 impactVelocity)
    {
        var cut = _hull.center.z - _hull.extents.z * 0.35f;
        var tailParts = new List<Transform>();
        foreach (var filter in GetComponentsInChildren<MeshFilter>())
        {
            var local = transform.InverseTransformPoint(filter.GetComponent<Renderer>().bounds.center);
            if (local.z < cut)
            {
                tailParts.Add(filter.transform);
            }
        }

        if (tailParts.Count == 0)
        {
            RLog.Msg($"[{ModMain.ModName}] Tail is part of the main hull mesh, it stays attached.");
            return;
        }

        var tail = new GameObject("HeliShootdownTail");
        tail.layer = Layers.Prop;
        tail.transform.SetPositionAndRotation(transform.position, transform.rotation);
        tail.transform.localScale = transform.lossyScale;

        var bounds = new Bounds();
        var first = true;
        foreach (var part in tailParts)
        {
            part.SetParent(tail.transform, true);
            var worldBounds = part.GetComponent<Renderer>().bounds;
            var local = tail.transform.InverseTransformPoint(worldBounds.center);
            var size = tail.transform.InverseTransformVector(worldBounds.size);
            var partBounds = new Bounds(local, new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
            if (first)
            {
                bounds = partBounds;
                first = false;
            }
            else
            {
                bounds.Encapsulate(partBounds);
            }
        }

        var box = tail.AddComponent<BoxCollider>();
        box.center = bounds.center;
        box.size = Vector3.Max(bounds.size * 0.8f, Vector3.one * 0.3f);
        var rigidbody = tail.AddComponent<Rigidbody>();
        rigidbody.mass = 600f;
        rigidbody.drag = 0.3f;
        rigidbody.angularDrag = 1f;
        rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rigidbody.velocity = impactVelocity * 0.4f + Vector3.up * 5f - transform.forward * 6f + Random.insideUnitSphere * 3f;
        rigidbody.angularVelocity = Random.insideUnitSphere * 4f;
        Physics.IgnoreCollision(box, GetComponent<BoxCollider>());

        Scorch(tail);
        RLog.Msg($"[{ModMain.ModName}] Tail boom broke off ({tailParts.Count} part(s)).");
    }

    private static void Scorch(GameObject root)
    {
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
        {
            foreach (var material in renderer.materials)
            {
                if (material.HasProperty("_BaseColor"))
                {
                    var color = material.GetColor("_BaseColor");
                    material.SetColor("_BaseColor", new Color(color.r * 0.3f, color.g * 0.3f, color.b * 0.3f, color.a));
                }

                if (material.HasProperty("_Smoothness"))
                {
                    material.SetFloat("_Smoothness", 0.05f);
                }
            }
        }
    }

    private static void Run(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Crash {step} failed: {exception}");
        }
    }
}

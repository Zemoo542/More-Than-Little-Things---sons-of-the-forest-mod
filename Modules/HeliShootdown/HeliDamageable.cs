using System;
using System.Collections.Generic;
using Construction.Utils;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Animation;
using Sons.Weapon;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules.HeliShootdown;

public class HeliDamageable : MonoBehaviour
{
    private const int TransparentQueue = 2500;
    private const float MolotovReach = 4f;

    private readonly List<GameObject> _fires = new();
    private float _burnDownAt = -1f;
    private HelicopterMover _mover = null!;
    private BoxCollider _box = null!;
    private Bounds _hull;
    private float _shots;

    public HeliDamageable(IntPtr ptr) : base(ptr)
    {
    }

    internal bool Downed { get; private set; }

    internal static void Track(HelicopterMover mover)
    {
        var body = mover._chopperTransform;
        var existing = body.GetComponentInChildren<HeliDamageable>(true);
        if (existing == null)
        {
            Attach(mover, body);
        }
        else if (existing.Downed)
        {
            existing.Revive();
        }
    }

    private static void Attach(HelicopterMover mover, Transform body)
    {
        if (!TryMeasureHull(body, out var hull))
        {
            RLog.Error($"[{ModMain.ModName}] Helicopter '{body.name}' has no hull meshes, it cannot be shot down.");
            return;
        }

        var hitbox = new GameObject("HeliShootdownHitbox");
        hitbox.layer = Layers.Prop;
        hitbox.transform.SetParent(body, false);
        var box = hitbox.AddComponent<BoxCollider>();
        box.center = hull.center;
        box.size = hull.size * Settings.Heli.HitboxScale.Value;
        var heli = hitbox.AddComponent<HeliDamageable>();
        GameTools.RegisterShotTarget(hitbox, data =>
        {
            if (Settings.Heli.Enabled.Value && heli != null)
            {
                heli.TakeHit(data);
            }
        });
        heli._mover = mover;
        heli._box = box;
        heli._hull = hull;
        heli.Revive();
        RLog.Msg($"[{ModMain.ModName}] Helicopter '{body.name}' can now be shot down ({box.size.x:F1} x {box.size.y:F1} x {box.size.z:F1} m hitbox).");
    }

    internal static bool IsRotor(Transform part, List<Transform> rotorRoots)
    {
        foreach (var root in rotorRoots)
        {
            if (part.IsChildOf(root))
            {
                return true;
            }
        }

        return false;
    }

    internal static List<Transform> FindRotors(Transform body)
    {
        var roots = new List<Transform>();
        foreach (var spin in body.GetComponentsInChildren<TailRotorSpin>(true))
        {
            roots.Add(spin.transform);
        }

        foreach (var fade in body.GetComponentsInChildren<HelicopterBladeFade>(true))
        {
            roots.Add(fade.transform);
        }

        return roots;
    }

    internal static bool IsSolid(MeshRenderer? renderer)
    {
        var material = renderer == null ? null : renderer.sharedMaterial;
        return material != null && material.renderQueue < TransparentQueue;
    }

    private static bool TryMeasureHull(Transform body, out Bounds hull)
    {
        hull = default;
        var found = false;
        var rotors = FindRotors(body);
        foreach (var filter in body.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || IsRotor(filter.transform, rotors) || !IsSolid(filter.GetComponent<MeshRenderer>()))
            {
                continue;
            }

            var meshBounds = mesh.bounds;
            for (var i = 0; i < 8; i++)
            {
                var sign = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                var corner = body.InverseTransformPoint(filter.transform.TransformPoint(meshBounds.center + Vector3.Scale(meshBounds.extents, sign)));
                if (found)
                {
                    hull.Encapsulate(corner);
                }
                else
                {
                    hull = new Bounds(corner, Vector3.zero);
                    found = true;
                }
            }
        }

        return found;
    }

    private void Revive()
    {
        _shots = 0f;
        _burnDownAt = -1f;
        foreach (var fire in _fires)
        {
            if (fire != null)
            {
                Destroy(fire);
            }
        }

        _fires.Clear();
        Downed = false;
        _box.enabled = true;
        CheckFlight();
    }

    private void CheckFlight()
    {
        var body = _mover._chopperTransform;
        var state = _mover._state;
        if (_mover._velocity.sqrMagnitude > 1f || state == HelicopterMover.ChopperState.Landing)
        {
            return;
        }

        if (state == HelicopterMover.ChopperState.OnGround)
        {
            if (!_mover._bladesActive)
            {
                _mover.TurnOn();
            }

            _mover.TakeOff();
            RLog.Msg($"[{ModMain.ModName}] Requested takeoff for the stationary helicopter.");
        }
        else if (!_mover._bladesActive)
        {
            _mover.TurnOn();
            if (!_mover._hasTarget && state != HelicopterMover.ChopperState.TakeOff)
            {
                _mover.Circle(body.position + body.right * 60f, 60f, 45f);
            }

            RLog.Msg($"[{ModMain.ModName}] Restarted the inactive helicopter in state {_mover._state}.");
        }
    }

    private void Update()
    {
        if (_burnDownAt > 0f && Time.time >= _burnDownAt)
        {
            _burnDownAt = -1f;
            RLog.Msg($"[{ModMain.ModName}] Burning helicopter is going down.");
            Down();
        }
    }

    internal static void MolotovBurst(Vector3 position)
    {
        foreach (var heli in FindObjectsOfType<HeliDamageable>())
        {
            if (!heli.Downed && heli._burnDownAt < 0f && Vector3.Distance(heli.ClosestHitboxPoint(position), position) <= MolotovReach)
            {
                heli.Ignite();
            }
        }
    }

    private void Ignite()
    {
        _burnDownAt = Time.time + Settings.Heli.MolotovBurnSeconds.Value;
        var size = _hull.size;
        var scale = Mathf.Max(size.x, size.y) * 0.6f;
        for (var i = 0; i < 5; i++)
        {
            var along = Mathf.Lerp(-0.35f, 0.35f, i / 4f);
            var spot = _hull.center + new Vector3((i % 2 == 0 ? -0.25f : 0.25f) * size.x, size.y * 0.35f, along * size.z);
            _fires.AddRange(CrashEffects.AttachFire(transform, spot, scale));
        }

        _fires.AddRange(CrashEffects.AttachSmoke(transform, _hull.center + Vector3.up * size.y * 0.5f, 1.5f, 0.25f, 1f));
        HeliSounds.PlayHit(transform.TransformPoint(_hull.center));
        RLog.Msg($"[{ModMain.ModName}] Helicopter caught fire from a molotov, going down in {Settings.Heli.MolotovBurnSeconds.Value:F0} s.");
    }

    internal void TakeHit(IImpactData impactData)
    {
        var type = impactData.ImpactType;
        if (Downed || (type != ImpactType.Projectile && type != ImpactType.Explosion))
        {
            return;
        }

        if (type == ImpactType.Explosion)
        {
            if (ExplosivesModule.FromMolotov)
            {
                return;
            }

            if (Settings.Heli.ExplosionsInstant.Value)
            {
                RLog.Msg($"[{ModMain.ModName}] Helicopter hit by an explosion ({impactData.ExplosionType}).");
                var blast = ClosestHitboxPoint(LocalPlayer.Transform.position);
                HeliSounds.PlayCrash(blast);
                CrashEffects.Explode(blast);
                Down();
                return;
            }

            _shots += Settings.Heli.ExplosionShots.Value / Settings.Heli.ShotsToDown.Value;
        }
        else
        {
            var arrow = impactData.ProjectileType == ImpactProjectileType.Arrow;
            _shots += 1f / (arrow ? Settings.Heli.ArrowHitsToDown.Value : Settings.Heli.ShotsToDown.Value);
            var shooter = LocalPlayer.Transform.position;
            CrashEffects.MetalHit(ClosestHitboxPoint(shooter), shooter);
        }

        RLog.Msg($"[{ModMain.ModName}] Helicopter hit by {type} {impactData.ProjectileType} ({impactData.OriginalRawDamage:F0} damage), {Mathf.Min(_shots, 1f) * 100f:F0}% down.");
        if (_shots >= 0.999f)
        {
            Down();
        }
    }

    internal void Down()
    {
        if (Downed)
        {
            return;
        }

        Downed = true;
        _box.enabled = false;
        RLog.Msg($"[{ModMain.ModName}] Helicopter '{_mover._chopperTransform.name}' is going down from {_mover._state}, blades {_mover._bladesActive}, speed {_mover._velocity.magnitude:F1} m/s.");
        HeliCrash.Begin(_mover, _hull);
    }

    private Vector3 ClosestHitboxPoint(Vector3 from)
    {
        var local = transform.InverseTransformPoint(from);
        var min = _box.center - _box.size * 0.5f;
        var max = _box.center + _box.size * 0.5f;
        return transform.TransformPoint(new Vector3(Mathf.Clamp(local.x, min.x, max.x), Mathf.Clamp(local.y, min.y, max.y), Mathf.Clamp(local.z, min.z, max.z)));
    }
}

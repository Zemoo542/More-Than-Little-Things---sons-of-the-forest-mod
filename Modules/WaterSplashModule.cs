using System;
using System.Collections.Generic;
using Ballistics;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RedLoader;
using Sons.Gameplay;
using Sons.Physics;
using Sons.Weapon;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class WaterSplashModule : IModule
{
    private const int SmallRockId = 476;
    private const float RepeatSeconds = 0.3f;
    private const float ScanInterval = 0.1f;
    private const float ScanRadius = 6f;
    private const float TrackSeconds = 12f;

    private sealed class Thrown
    {
        public Rigidbody Body = null!;
        public float Since;
        public float LastY;
        public int Skips;
        public bool Skipper;
    }

    private static readonly Dictionary<IntPtr, float> Recent = new();
    private static readonly Dictionary<IntPtr, Thrown> Tracked = new();
    private static readonly Il2CppReferenceArray<Collider> ScanBuffer = new(128);
    private static float _consumeCheckAt = -1f;
    private static int _rocksBefore;
    private static float _nextScan;
    private static bool _skipMode;
    private static int _logged;

    public string Name => "Water Splashes";

    public bool Enabled => Settings.Splashes.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Buoyancy), "OnTriggerEnter"),
            prefix: new HarmonyMethod(typeof(WaterSplashModule), nameof(BuoyancyEnterPrefix)),
            postfix: new HarmonyMethod(typeof(WaterSplashModule), nameof(BuoyancyEnterPostfix)));
        harmony.Patch(AccessTools.Method(typeof(Bullet), nameof(Bullet.SurfaceImpact)),
            postfix: new HarmonyMethod(typeof(WaterSplashModule), nameof(BulletSurfacePostfix)));
        harmony.Patch(AccessTools.Method(typeof(SmallRockWeaponController), nameof(SmallRockWeaponController.FireWeapon)),
            prefix: new HarmonyMethod(typeof(WaterSplashModule), nameof(ThrowStartPrefix)));
        harmony.Patch(AccessTools.Method(typeof(SmallRockWeaponController), nameof(SmallRockWeaponController.OnItemLeavesHandCallback)),
            prefix: new HarmonyMethod(typeof(WaterSplashModule), nameof(RockThrowPrefix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Recent.Clear();
        Tracked.Clear();
    }

    public void Update()
    {
        var now = Time.time;
        if (_consumeCheckAt > 0f && now >= _consumeCheckAt)
        {
            _consumeCheckAt = -1f;
            var inventory = LocalPlayer.Inventory;
            var after = inventory.AmountOf(SmallRockId, true, false);
            if (after >= _rocksBefore)
            {
                var removed = inventory.RemoveItem(SmallRockId, 1, false, false, false, null, false);
                RLog.Msg($"[{ModMain.ModName}] Skipping stone used up by the mod ({_rocksBefore} -> {inventory.AmountOf(SmallRockId, true, false)}, removed {removed}).");
            }
        }

        if (now >= _nextScan)
        {
            _nextScan = now + ScanInterval;
            ScanThrown(now);
        }

        if (Tracked.Count == 0)
        {
            return;
        }

        foreach (var (key, thrown) in new List<KeyValuePair<IntPtr, Thrown>>(Tracked))
        {
            if (thrown.Body == null || now - thrown.Since > TrackSeconds || thrown.Body.IsSleeping())
            {
                Tracked.Remove(key);
                continue;
            }

            var position = thrown.Body.position;
            var falling = position.y < thrown.LastY;
            thrown.LastY = position.y;
            if (!falling || !GameTools.TryWaterDepth(position, out var depth, out var surface) || depth < 0.4f || position.y > surface + 0.1f)
            {
                continue;
            }

            var point = new Vector3(position.x, surface, position.z);
            var velocity = thrown.Body.velocity;
            if (thrown.Skipper && TrySkip(thrown, point, velocity))
            {
                ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.WaterImpact, point, Quaternion.LookRotation(Vector3.up), Vector3.up * 1.5f, false);
                continue;
            }

            Tracked.Remove(key);
            Splash(key, thrown.Body.name, point, SizeOf(thrown.Body), velocity.magnitude);
        }
    }

    internal static void ToggleSkipMode()
    {
        if (!SessionSync.Active)
        {
            return;
        }

        if (!Settings.Splashes.Enabled.Value || !Settings.Splashes.SkippingStones.Value || !LocalPlayer.IsInWorld || !LocalPlayer.Inventory.IsRightHandHolding(SmallRockId))
        {
            return;
        }

        _skipMode = !_skipMode;
        SonsTools.ShowMessage(_skipMode ? "Skipping stone mode on: small rocks skip across the water." : "Skipping stone mode off.", 2.5f);
    }

    private static void ThrowStartPrefix()
    {
        _rocksBefore = LocalPlayer.Inventory.AmountOf(SmallRockId, true, false);
    }

    private static bool RockThrowPrefix(SmallRockWeaponController __instance)
    {
        if (!_skipMode || !Settings.Splashes.Enabled.Value || !Settings.Splashes.SkippingStones.Value)
        {
            return true;
        }

        try
        {
            var camera = LocalPlayer.MainCamTr;
            var start = camera.position + camera.forward * 0.9f - camera.up * 0.15f;
            var velocity = camera.forward * Settings.Splashes.ThrowSpeed.Value;
            var spawned = GameTools.SpawnPickup(ItemDatabaseManager.ItemById(SmallRockId), start, Quaternion.LookRotation(camera.forward), velocity);
            var body = spawned == null ? null : spawned.GetComponentInChildren<Rigidbody>(true);
            if (body == null)
            {
                RLog.Warning($"[{ModMain.ModName}] Could not throw a skipping stone, throwing a normal one instead.");
                return true;
            }

            body.isKinematic = false;
            body.velocity = velocity;
            Tracked[body.Pointer] = new Thrown { Body = body, Since = Time.time, LastY = body.position.y, Skipper = true };
            _consumeCheckAt = Time.time + 0.6f;
            return false;
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Skipping stone throw failed: {exception}");
            return true;
        }
    }

    private static void BulletSurfacePostfix(SurfaceImpactInfo surfaceImpactInfo)
    {
        if (!Settings.Splashes.Enabled.Value || !surfaceImpactInfo.isLiquid)
        {
            return;
        }

        var point = surfaceImpactInfo.rayHit.point;
        var speed = surfaceImpactInfo.impactVelocity.magnitude;
        ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.WaterImpact, point, Quaternion.LookRotation(Vector3.up), Vector3.up * Mathf.Clamp(speed * 0.1f, 1f, 4f), false);
        if (_logged < 10)
        {
            _logged++;
            RLog.Msg($"[{ModMain.ModName}] Projectile splash at {point} ({speed:F0} m/s).");
        }
    }

    private static void ScanThrown(float now)
    {
        var player = LocalPlayer.Transform;
        if (player == null)
        {
            return;
        }

        var playerRoot = player.root.Pointer;
        var count = Physics.OverlapSphereNonAlloc(player.position + Vector3.up, ScanRadius, ScanBuffer, Physics.AllLayers, QueryTriggerInteraction.Collide);
        for (var i = 0; i < count; i++)
        {
            var body = ScanBuffer[i].attachedRigidbody;
            if (body == null || body.isKinematic || body.velocity.sqrMagnitude < 16f)
            {
                continue;
            }

            var key = body.Pointer;
            if (Tracked.ContainsKey(key) || body.transform.root.Pointer == playerRoot)
            {
                continue;
            }

            var thrown = new Thrown { Body = body, Since = now, LastY = body.position.y, Skipper = _skipMode && IsSmallRock(body) };
            Tracked[key] = thrown;
            if (_logged < 10)
            {
                _logged++;
                RLog.Msg($"[{ModMain.ModName}] Following thrown '{body.name}' ({body.velocity.magnitude:F1} m/s{(thrown.Skipper ? ", skipping" : string.Empty)}).");
            }
        }
    }

    private static void BuoyancyEnterPrefix(Buoyancy __instance, out int __state)
    {
        __state = __instance.inWaterCounter;
    }

    private static void BuoyancyEnterPostfix(Buoyancy __instance, int __state)
    {
        if (!Settings.Splashes.Enabled.Value || __state > 0 || __instance.inWaterCounter <= 0 || __instance.isPlayer)
        {
            return;
        }

        try
        {
            var body = __instance.GetComponentInParent<Rigidbody>();
            if (body == null)
            {
                return;
            }

            var key = body.Pointer;
            if (Tracked.ContainsKey(key))
            {
                return;
            }

            var speed = Mathf.Max(__instance._LastWaterEnterSpeed_k__BackingField, body.velocity.magnitude);
            var position = body.position;
            var surface = GameTools.TryWaterDepth(position, out _, out var surfaceY) ? surfaceY : position.y;
            Splash(key, __instance.name, new Vector3(position.x, surface, position.z), SizeOf(body), speed);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Water splash failed: {exception}");
        }
    }

    private static void Splash(IntPtr key, string name, Vector3 point, float size, float speed)
    {
        var now = Time.time;
        if (speed < Settings.Splashes.MinSpeed.Value || (Recent.TryGetValue(key, out var last) && now - last < RepeatSeconds))
        {
            return;
        }

        Recent[key] = now;
        if (Recent.Count > 256)
        {
            Recent.Clear();
        }

        var lift = Vector3.up * Mathf.Clamp(speed * 0.3f, 1f, 6f);
        var up = Quaternion.LookRotation(Vector3.up);
        if (size < 0.4f)
        {
            ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.WaterImpact, point, up, lift, false);
        }
        else if (size < 1.5f || speed < 6f)
        {
            ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.BodyWaterImpact, point, up, lift, false);
        }
        else
        {
            GameTools.BigSplash(point, Mathf.Clamp(size * 0.6f, 1f, 4f));
        }

        if (_logged < 10)
        {
            _logged++;
            RLog.Msg($"[{ModMain.ModName}] Splash from '{name}' ({size:F2} m, {speed:F1} m/s).");
        }
    }

    private static float SizeOf(Rigidbody body)
    {
        var colliders = body.GetComponentsInChildren<Collider>();
        if (colliders.Length == 0)
        {
            return 0.2f;
        }

        var bounds = colliders[0].bounds;
        foreach (var collider in colliders)
        {
            bounds.Encapsulate(collider.bounds);
        }

        return bounds.size.magnitude;
    }

    private static bool IsSmallRock(Rigidbody body)
    {
        var pickup = body.GetComponentInParent<PickUp>();
        if (pickup != null)
        {
            return pickup._itemId == SmallRockId;
        }

        var name = body.name;
        return name.Contains("SmallRock", StringComparison.OrdinalIgnoreCase) || (name.Contains("Rock", StringComparison.OrdinalIgnoreCase) && SizeOf(body) < 0.4f);
    }

    private static bool TrySkip(Thrown thrown, Vector3 point, Vector3 velocity)
    {
        if (thrown.Skips >= Settings.Splashes.MaxSkips.Value)
        {
            return false;
        }

        var flat = new Vector3(velocity.x, 0f, velocity.z);
        var speed = flat.magnitude;
        if (speed < 2.5f)
        {
            return false;
        }

        thrown.Skips++;
        thrown.Body.position = point + Vector3.up * 0.05f;
        thrown.Body.velocity = flat * 0.75f + Vector3.up * Mathf.Clamp(speed * 0.25f, 1.5f, 5f);
        thrown.LastY = point.y + 0.05f;
        return true;
    }
}

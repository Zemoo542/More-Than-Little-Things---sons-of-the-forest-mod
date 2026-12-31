using System;
using System.Collections.Generic;
using Ballistics;
using Construction.Utils;
using HarmonyLib;
using Il2CppInterop.Runtime;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Gameplay;
using Sons.Items.Core;
using Sons.Utilities;
using Sons.Weapon;
using SonsSdk;
using TheForest.Items.Utils;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class WaterGoreAndSharksModule : IModule
{
    private const float CorpseScanInterval = 3f;
    private const float SinkSeconds = 6f;
    private const float RaftScanInterval = 4f;
    private const float RaftSearchRadius = 60f;

    private sealed class Corpse
    {
        public VailActor Actor = null!;
        public int Bites;
        public float SinkStarted = -1f;
        public float Surface;
        public GameObject? Bait;
        public bool BaitSpawned;
        public Vector3 Center;
        public bool NoBait;
        public float Since = Time.time;
    }

    private static float _bleedUntil;
    private static float _nextTrail;
    private static float _raisedFrom = -1f;
    private static float _nextCorpseScan;
    private static float _nextRaftScan;
    private static bool _raftArmed;
    private static bool _raftSunk;
    private static int _raftShots;
    private static Transform? _raft;
    private static PickUp? _floatingPistol;
    private static Vector3 _pistolSpot;
    private static Vector3 _raftSpot;
    private static float _nextPistolLook;
    private static Quaternion _pistolRotation;
    private static bool _pistolPreventEquip;
    private static bool _pistolForceEquip;
    private static Il2CppSystem.Collections.Generic.List<EquipmentSlot>? _noExcludedSlots;
    private static bool _ownsPistol;
    private static float _pistolLostAt = -1f;
    private static bool _pistolRespawned;
    private static bool _equipPistolOnLand;
    private static float _nextSharkHunger;
    private static float _nextBleedTick;
    private static int _raftHitFrame = -1;
    private static readonly HashSet<int> HungrySharks = new();
    private const float SharkHungerInterval = 10f;
    private const float FloatSettleSeconds = 2f;
    internal const string BaitName = "MoreThanLittleThings_SharkBait";
    private static readonly Dictionary<int, Corpse> Corpses = new();

    public string Name => "Water Gore And Sharks";

    public bool Enabled => Settings.WaterGore.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(PlayerStats), "OnImpact"),
            postfix: new HarmonyMethod(typeof(WaterGoreAndSharksModule), nameof(PlayerImpactPostfix)));
        harmony.Patch(AccessTools.Method(typeof(ItemUtils), nameof(ItemUtils.ApplyEffectsToPlayerStats), new[] { typeof(StatEffect), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(WaterGoreAndSharksModule), nameof(HealPostfix)));
        harmony.Patch(AccessTools.Method(typeof(ProjectileImpactObject), nameof(ProjectileImpactObject.Impact)),
            postfix: new HarmonyMethod(typeof(WaterGoreAndSharksModule), nameof(RaftProjectilePostfix)));
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        _bleedUntil = 0f;
        _raisedFrom = -1f;
        _raftArmed = false;
        _raftSunk = false;
        _raftShots = 0;
        _raft = null;
        _floatingPistol = null;
        _pistolSpot = Vector3.zero;
        _equipPistolOnLand = false;
        _pistolLostAt = -1f;
        _pistolRespawned = false;
        Corpses.Clear();
        HungrySharks.Clear();
    }

    public void Update()
    {
        UpdateBleeding();
        if (Settings.WaterGore.SharksEatCorpses.Value)
        {
            UpdateCorpses();
        }

        if (_floatingPistol != null)
        {
            FloatPistol(_floatingPistol);
        }

        if (_raftSunk && _raft != null && _floatingPistol == null && Time.time >= _nextPistolLook)
        {
            _nextPistolLook = Time.time + 2f;
            LookForPistol(_raft, false);
        }

        if (_raftSunk && _pistolSpot != Vector3.zero && LocalPlayer.Inventory != null)
        {
            TrackPistolPickup();
        }

        if (Settings.WaterGore.ShootableRaft.Value && !_raftArmed && Time.time >= _nextRaftScan)
        {
            _nextRaftScan = Time.time + RaftScanInterval;
            try
            {
                ArmRaft();
            }
            catch (Exception exception)
            {
                _raftArmed = true;
                RLog.Error($"[{ModMain.ModName}] Pistol raft setup failed, leaving the raft alone: {exception}");
            }
        }
    }

    internal static void ClearBleeding() => _bleedUntil=0;

    private static bool IsBleeding => Time.time < _bleedUntil;

    internal static float BleedSecondsLeft => Mathf.Max(0f, _bleedUntil - Time.time);

    internal static int TrackedCorpses => Corpses.Count;

    private static void PlayerImpactPostfix(IImpactSender sender, IImpactData data)
    {
        if (ExecutionPreview.Protected || LocalPlayer.Stats==null || LocalPlayer.Stats.IsDead() || LocalPlayer.Stats.IsDying() || !Settings.WaterGore.Enabled.Value || data == null || data.WasBlocked || !CausesBleeding(sender, data))
        {
            return;
        }

        var wasBleeding = IsBleeding;
        _bleedUntil = Time.time + Settings.WaterGore.BleedSeconds.Value;
        if (!wasBleeding)
        {
            LocalPlayer.Stats.GotBloody();
            RLog.Msg($"[{ModMain.ModName}] You are bleeding ({data.ImpactType}, melee {data.MeleeType}, projectile {data.ProjectileType}).");
        }
    }

    private static bool CausesBleeding(IImpactSender sender, IImpactData data)
    {
        switch (data.ImpactType)
        {
            case ImpactType.Projectile:
                return data.ProjectileType != ImpactProjectileType.NonLethal && data.ProjectileType != ImpactProjectileType.None;
            case ImpactType.Melee when data.MeleeType == ImpactMeleeType.Sharp || data.MeleeType == ImpactMeleeType.Axe:
                return true;
            case ImpactType.Melee when data.MeleeType == ImpactMeleeType.None:
                var root = sender == null ? null : sender.GetRootTransform();
                var actor = root == null ? null : root.GetComponentInParent<VailActor>();
                return actor != null && actor.ClassId != VailActorClassId.Cannibal;
            default:
                return false;
        }
    }

    private static void HealPostfix(StatEffect effect, bool addEffect)
    {
        if (!Settings.WaterGore.Enabled.Value || !addEffect || effect == null || effect._type != StatEffect.Types.Health || effect._amount <= 0f || !IsBleeding)
        {
            return;
        }

        _bleedUntil = 0f;
        RLog.Msg($"[{ModMain.ModName}] Healing stopped the bleeding.");
    }

    private static void UpdateBleeding()
    {
        var feet = LocalPlayer.Transform.position;
        var surface = 0f;
        var bleedingInWater = IsBleeding && GameTools.TryWaterDepth(feet + Vector3.up * 0.2f, out _, out surface) && surface > feet.y + 0.1f;
        UpdateSharkSight(bleedingInWater);
        if (!IsBleeding)
        {
            return;
        }

        var vitals = LocalPlayer.Vitals;
        if (vitals != null && Time.time >= _nextBleedTick)
        {
            _nextBleedTick = Time.time + 1f;
            var floor = vitals.GetMaxHealth() * Settings.WaterGore.BleedFloorPercent.Value / 100f;
            var damage = Mathf.Min(Settings.WaterGore.BleedDamagePerSecond.Value, vitals.GetHealth() - floor);
            if (damage > 0f)
            {
                vitals.ApplyDamage(damage);
            }
        }

        if (bleedingInWater && Time.time >= _nextTrail)
        {
            _nextTrail = Time.time + Settings.WaterGore.BloodTrailInterval.Value;
            var spot = UnityEngine.Random.insideUnitCircle * 0.8f;
            GameTools.BloodCloud(new Vector3(feet.x + spot.x, surface + 0.02f, feet.z + spot.y), 2);
        }
    }

    private static void UpdateSharkSight(bool raise)
    {
        var stimuli = LocalPlayer.PlayerStimuli;
        if (stimuli == null)
        {
            return;
        }

        if (raise)
        {
            var current = stimuli.GetVisibleRangeMultiplier();
            var target = Settings.WaterGore.SharkSightMultiplier.Value;
            if (current < target)
            {
                if (_raisedFrom < 0f)
                {
                    _raisedFrom = current;
                    RLog.Msg($"[{ModMain.ModName}] Blood in the water: AI detection range x{target:F1}.");
                }

                stimuli.SetVisibleRangeMultiplier(target);
            }

            return;
        }

        if (_raisedFrom >= 0f)
        {
            stimuli.SetVisibleRangeMultiplier(_raisedFrom);
            _raisedFrom = -1f;
        }
    }

    private static void UpdateCorpses()
    {
        if (Time.time >= _nextCorpseScan)
        {
            _nextCorpseScan = Time.time + CorpseScanInterval;
            ScanCorpses();
        }

        if (Corpses.Count == 0)
        {
            return;
        }

        var sharks = new List<VailActor>();
        var hunger = Time.time >= _nextSharkHunger;
        if (hunger)
        {
            _nextSharkHunger = Time.time + SharkHungerInterval;
        }

        foreach (var actor in ActorTools.GetActors(VailActorTypeId.Shark))
        {
            if (actor != null && !actor.IsDead())
            {
                sharks.Add(actor);
                if (hunger)
                {
                    GameTools.MakeHungry(actor, HungrySharks.Add(actor.GetInstanceID()));
                }
            }
        }

        var finished = new List<int>();
        foreach (var (id, corpse) in Corpses)
        {
            if (corpse.Actor == null)
            {
                DestroyBait(corpse);
                finished.Add(id);
                continue;
            }

            if (corpse.SinkStarted >= 0f)
            {
                Sink(corpse);
                if (Time.time - corpse.SinkStarted > SinkSeconds)
                {
                    finished.Add(id);
                    VailActorManager.RemoveActor(corpse.Actor);
                }

                continue;
            }

            Float(corpse);
            if (corpse.NoBait)
            {
                continue;
            }

            if (corpse.Bait != null)
            {
                corpse.Bait.transform.position = new Vector3(corpse.Center.x, corpse.Surface - 0.05f, corpse.Center.z);
                continue;
            }

            if (corpse.BaitSpawned)
            {
                corpse.Bites++;
                GameTools.BloodCloud(new Vector3(corpse.Center.x, corpse.Surface + 0.03f, corpse.Center.z), 10);
                RLog.Msg($"[{ModMain.ModName}] A shark bit '{corpse.Actor.name}' ({corpse.Bites}/{Mathf.RoundToInt(Settings.WaterGore.BitesBeforeSinking.Value)}).");
                if (corpse.Bites >= Settings.WaterGore.BitesBeforeSinking.Value)
                {
                    corpse.SinkStarted = Time.time;
                    RLog.Msg($"[{ModMain.ModName}] Sharks dragged '{corpse.Actor.name}' under.");
                    continue;
                }
            }

            SpawnBait(corpse);
        }

        foreach (var id in finished)
        {
            Corpses.Remove(id);
        }
    }

    private static void ScanCorpses()
    {
        var player = LocalPlayer.Transform.position;
        foreach (var actor in GameTools.ActiveActors())
        {
            if (!actor.IsDead() || Corpses.ContainsKey(actor.GetInstanceID()))
            {
                continue;
            }

            var position = actor.transform.position;
            if ((position - player).sqrMagnitude > 200f * 200f || !GameTools.TryWaterDepth(position, out var depth, out var surface) || depth < Settings.WaterGore.CorpseMinDepth.Value)
            {
                continue;
            }

            TrackCorpse(actor, surface);
        }
    }

    internal static void TrackCorpse(VailActor actor, float surface)
    {
        if (Corpses.ContainsKey(actor.GetInstanceID()))
        {
            return;
        }

        var shark = actor.TypeId == VailActorTypeId.Shark;
        Corpses[actor.GetInstanceID()] = new Corpse { Actor = actor, Surface = surface, Center = actor.transform.position, BaitSpawned = shark, NoBait = shark };
        RLog.Msg($"[{ModMain.ModName}] '{actor.name}' is floating at the surface{(shark ? string.Empty : " with shark bait on it")}.");
    }

    private static void Float(Corpse corpse)
    {
        var bodies = corpse.Actor.GetComponentsInChildren<Rigidbody>();
        if (bodies.Length == 0)
        {
            return;
        }

        var height = 0f;
        foreach (var body in bodies)
        {
            height += body.position.y;
        }

        var averageY = height / bodies.Length;
        corpse.Center = new Vector3(bodies[0].position.x, averageY, bodies[0].position.z);
        var settled = Time.time - corpse.Since > FloatSettleSeconds;
        var target = corpse.Surface - 0.15f + (settled ? Mathf.Sin(Time.time * 1.3f + corpse.Since) * 0.04f : 0f);
        var lift = target - averageY;
        foreach (var body in bodies)
        {
            if (settled)
            {
                body.isKinematic = true;
            }

            var parent = body.transform.parent;
            if (Mathf.Abs(lift) > 0.01f && (parent == null || parent.GetComponentInParent<Rigidbody>() == null))
            {
                body.transform.position += Vector3.up * (settled ? lift : Mathf.Max(lift, 0f));
            }
        }
    }

    private static void SpawnBait(Corpse corpse)
    {
        corpse.BaitSpawned = true;
        var meat = ItemDatabaseManager.ItemById(ItemTools.Identifiers.Meat);
        var position = new Vector3(corpse.Center.x, corpse.Surface - 0.05f, corpse.Center.z);
        var spawned = GameTools.SpawnPickup(meat, position, Quaternion.identity, Vector3.zero);
        if (spawned == null)
        {
            RLog.Warning($"[{ModMain.ModName}] Could not place shark bait on '{corpse.Actor.name}'.");
            return;
        }

        var bait = spawned.gameObject;
        bait.name = BaitName;
        foreach (var renderer in bait.GetComponentsInChildren<Renderer>(true))
        {
            renderer.enabled = false;
        }

        foreach (var body in bait.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
        }

        corpse.Bait = bait;
    }

    private static void DestroyBait(Corpse corpse)
    {
        if (corpse.Bait != null)
        {
            UnityEngine.Object.Destroy(corpse.Bait);
        }

        corpse.Bait = null;
    }

    private static void Sink(Corpse corpse)
    {
        foreach (var body in corpse.Actor.GetComponentsInChildren<Rigidbody>())
        {
            body.isKinematic = false;
            body.drag = 2f;
            body.AddForce(Vector3.down * 18f, ForceMode.Acceleration);
        }
    }

    private static void ArmRaft()
    {
        _raft ??= FindRaft(LocalPlayer.Transform.position);
        if (_raft == null)
        {
            return;
        }

        _raftArmed = true;
        var raft = _raft;
        var targets = 0;
        foreach (var collider in raft.GetComponentsInChildren<Collider>(true))
        {
            if (collider.isTrigger)
            {
                continue;
            }

            GameTools.RegisterShotTarget(collider.gameObject, data => OnRaftShot(raft, data));
            targets++;
            var body = collider.attachedRigidbody;
            if (body != null)
            {
                GameTools.RegisterShotTarget(body.gameObject, data => OnRaftShot(raft, data));
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Pistol raft '{raft.name}' at {raft.position} can be shot to sink it ({targets} surfaces).");
    }

    private static void RaftProjectilePostfix(SurfaceImpactInfo surfaceImpactInfo)
    {
        var collider = surfaceImpactInfo.rayHit.collider;
        if (_raft != null && !_raftSunk && Settings.WaterGore.Enabled.Value && collider != null && collider.transform.IsChildOf(_raft))
        {
            CountRaftHit(_raft, 1);
        }
    }

    private static void OnRaftShot(Transform raft, IImpactData data)
    {
        var damaging = data.ImpactType switch
        {
            ImpactType.Projectile => data.ProjectileType != ImpactProjectileType.NonLethal,
            ImpactType.Explosion => true,
            ImpactType.Melee => data.MeleeType == ImpactMeleeType.Sharp || data.MeleeType == ImpactMeleeType.Axe,
            _ => false
        };
        if (_raftSunk || !Settings.WaterGore.Enabled.Value || !damaging)
        {
            return;
        }

        CountRaftHit(raft, data.ImpactType == ImpactType.Explosion ? 99 : 1);
    }

    private static void CountRaftHit(Transform raft, int hits)
    {
        if (_raftSunk || Time.frameCount == _raftHitFrame)
        {
            return;
        }

        _raftHitFrame = Time.frameCount;
        _raftShots += hits;
        var needed = Mathf.RoundToInt(Settings.WaterGore.RaftShotsToSink.Value);
        RLog.Msg($"[{ModMain.ModName}] Raft hit {Mathf.Min(_raftShots, needed)}/{needed}.");
        if (_raftShots >= needed)
        {
            SinkRaft(raft);
        }
    }

    private static void SinkRaft(Transform raft)
    {
        if (_raftSunk)
        {
            return;
        }

        _raftSunk = true;
        _raftSpot = raft.position;
        _pistolSpot = GameTools.TryWaterDepth(_raftSpot, out _, out var surface) ? new Vector3(_raftSpot.x + 0.8f, surface + 0.04f, _raftSpot.z) : Vector3.zero;
        _ownsPistol = LocalPlayer.Inventory.Owns(ItemTools.Identifiers.CompactPistol, _noExcludedSlots ??= new Il2CppSystem.Collections.Generic.List<EquipmentSlot>());
        LookForPistol(raft, true);
        var bodies = raft.GetComponentsInChildren<Rigidbody>(true);
        Rigidbody? main = null;
        foreach (var body in bodies)
        {
            if (main == null || body.mass > main.mass)
            {
                main = body;
            }
        }

        var soldier = FindSoldier(raft.position);
        if (soldier != null && main != null && !soldier.IsChildOf(raft))
        {
            soldier.SetParent(main.transform, true);
        }

        foreach (var body in bodies)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.drag = 3f;
            body.angularDrag = 2f;
            body.velocity = Vector3.zero;
        }

        var removed = RemoveGps(raft) + (soldier == null ? 0 : RemoveGps(soldier));
        var birdSpots = RemoveNear<LandingSpotStimuli>(raft.position, 15f)
            + RemoveNear<PerchSpotStimuli>(raft.position, 15f)
            + RemoveNear<BirdFishingSpotStimuli>(raft.position, 15f);
        RLog.Msg($"[{ModMain.ModName}] Raft '{raft.name}' is sinking: {bodies.Length} rigidbodies released, soldier {(soldier == null ? "not found" : $"'{soldier.name}' goes down with it")}, {removed} GPS object(s) removed, {birdSpots} bird spot(s) removed.");
    }

    private static void LookForPistol(Transform raft, bool report)
    {
        var candidates = new List<PickUp>(raft.GetComponentsInChildren<PickUp>(true));
        candidates.AddRange(GameTools.PickupsNear(_raftSpot, 12f, ItemTools.Identifiers.CompactPistol));
        foreach (var pickup in candidates)
        {
            if (pickup != null && pickup._itemId == ItemTools.Identifiers.CompactPistol)
            {
                ReleasePistol(pickup, raft);
                return;
            }
        }

        if (report)
        {
            RLog.Msg($"[{ModMain.ModName}] No pistol pickup at the raft '{raft.name}' (already taken in this save, or you own a pistol). It will float here when the game brings it back.");
        }
    }

    private static void ReleasePistol(PickUp pickup, Transform raft)
    {
        if (_pistolSpot == Vector3.zero)
        {
            RLog.Msg($"[{ModMain.ModName}] The raft at {_raftSpot} is not over water, the pistol stays where it is.");
            return;
        }

        pickup.transform.SetParent(null, true);
        var raftColliders = raft.GetComponentsInChildren<Collider>(true);
        foreach (var own in pickup.GetComponentsInChildren<Collider>(true))
        {
            foreach (var other in raftColliders)
            {
                Physics.IgnoreCollision(own, other, true);
            }
        }

        foreach (var body in pickup.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.useGravity = false;
        }

        var cleanup = pickup.GetComponentInChildren<FloatingPickupCleanup>(true);
        if (cleanup != null)
        {
            cleanup.enabled = false;
        }

        pickup.SetPreventDecay(true);
        _pistolPreventEquip = pickup._preventAutoEquip;
        _pistolForceEquip = pickup._forceAutoEquip;
        pickup._blockWhileSwimming = false;
        _pistolRotation = pickup.transform.rotation;
        _floatingPistol = pickup;
        RLog.Msg($"[{ModMain.ModName}] The raft pistol '{pickup.name}' floats at {_pistolSpot} (active {pickup.gameObject.activeSelf}, hide if owned {pickup._hideIfAlreadyOwned}, destroy if owned {pickup._destroyIfAlreadyOwned}, disable instead of destroy {pickup._disableInsteadOfDestroy}).");
    }

    private static void FloatPistol(PickUp pickup)
    {
        var t = Time.time;
        var transform = pickup.transform;
        transform.position = _pistolSpot + new Vector3(Mathf.Sin(t * 0.31f) * 0.12f, Mathf.Sin(t * 1.3f) * 0.035f, Mathf.Cos(t * 0.27f) * 0.12f);
        transform.rotation = Quaternion.Euler(Mathf.Sin(t * 0.9f) * 5f, Mathf.Sin(t * 0.13f) * 20f, Mathf.Cos(t * 1.1f) * 5f) * _pistolRotation;

        var inWater = LocalPlayer.InWater;
        pickup._preventAutoEquip = _pistolPreventEquip || inWater;
        pickup._forceAutoEquip = _pistolForceEquip && !inWater;
    }

    private static void TrackPistolPickup()
    {
        var inWater = LocalPlayer.InWater;
        var inventory = LocalPlayer.Inventory;
        var owns = inventory.Owns(ItemTools.Identifiers.CompactPistol, _noExcludedSlots ??= new Il2CppSystem.Collections.Generic.List<EquipmentSlot>());
        if (owns && !_ownsPistol && inWater && (LocalPlayer.Transform.position - _pistolSpot).sqrMagnitude < 36f)
        {
            _equipPistolOnLand = true;
            RLog.Msg($"[{ModMain.ModName}] Took the floating pistol while swimming, it will be equipped on land.");
        }

        if (!owns && _ownsPistol)
        {
            _pistolLostAt = Time.time;
        }

        if (owns)
        {
            _pistolLostAt = -1f;
        }

        _ownsPistol = owns;
        if (_pistolLostAt > 0f && Time.time - _pistolLostAt > 1f)
        {
            _pistolLostAt = -1f;
            if (!_pistolRespawned && VirginiaNear())
            {
                _pistolRespawned = true;
                RespawnPistol();
            }
        }

        if (_equipPistolOnLand && !inWater)
        {
            _equipPistolOnLand = false;
            var firstLook = true;
            try
            {
                firstLook = !Sons.Player.PlayerState.TryGetInstance(out var state) || !state.HasPerformedFirstLook(ItemTools.Identifiers.CompactPistol);
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModMain.ModName}] Could not read the pistol first look state: {exception.Message}");
            }

            var equipped = inventory.TryEquip(ItemTools.Identifiers.CompactPistol, false, true, firstLook);
            RLog.Msg($"[{ModMain.ModName}] Out of the water, equipping the pistol ({equipped}, first look {firstLook}).");
        }
    }

    private static bool VirginiaNear()
    {
        var player = LocalPlayer.Transform.position;
        foreach (var actor in GameTools.ActiveActors())
        {
            if (actor.TypeId == VailActorTypeId.Virginia && (actor.transform.position - player).sqrMagnitude < 144f)
            {
                return true;
            }
        }

        return false;
    }

    private static void RespawnPistol()
    {
        var spawned = GameTools.SpawnPickup(ItemDatabaseManager.ItemById(ItemTools.Identifiers.CompactPistol), _pistolSpot, Quaternion.Euler(0f, 0f, 90f), Vector3.zero);
        var pickup = spawned == null ? null : spawned.gameObject.GetComponentInChildren<PickUp>(true);
        if (pickup == null || _raft == null)
        {
            RLog.Msg($"[{ModMain.ModName}] You gave your pistol to Virginia, but the game refused to spawn the replacement pistol.");
            return;
        }

        ReleasePistol(pickup, _raft);
        RLog.Msg($"[{ModMain.ModName}] You gave your pistol to Virginia, so a pistol floats at the raft spot again.");
    }

    internal static string GotoPistol()
    {
        if (_floatingPistol != null)
        {
            LocalPlayer.Transform.position = _floatingPistol.transform.position + new Vector3(2f, 0.3f, 0f);
            return "Teleported next to the floating pistol.";
        }

        _raft ??= FindRaft(LocalPlayer.Transform.position);
        if (_raftSunk && _pistolSpot != Vector3.zero)
        {
            LocalPlayer.Transform.position = _pistolSpot + new Vector3(2f, 0.3f, 0f);
            return "Teleported to where the raft sank. No pistol is floating there right now (you took it; give it to Virginia and one comes back).";
        }

        var raft = GameObject.Find("RaftDiorama");
        if (raft == null)
        {
            return "The pistol raft is not loaded. It sits off the beach near the start.";
        }

        LocalPlayer.Transform.position = raft.transform.position + new Vector3(3f, 0.5f, 0f);
        return "Teleported next to the pistol raft.";
    }

    private static Transform? FindSoldier(Vector3 raftPosition)
    {
        foreach (var collider in Physics.OverlapSphere(raftPosition, 8f, Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            for (var t = collider.transform; t != null; t = t.parent)
            {
                if (t.name.StartsWith("Tacticool"))
                {
                    return t;
                }
            }
        }

        return null;
    }

    private static int RemoveGps(Transform root)
    {
        var removed = 0;
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child != null && child != root && child.name.Contains("gps", StringComparison.OrdinalIgnoreCase))
            {
                UnityEngine.Object.Destroy(child.gameObject);
                removed++;
            }
        }

        return removed;
    }

    private static int RemoveNear<T>(Vector3 center, float radius) where T : Component
    {
        var removed = 0;
        foreach (var component in UnityEngine.Object.FindObjectsOfType<T>())
        {
            if ((component.transform.position - center).sqrMagnitude <= radius * radius)
            {
                UnityEngine.Object.Destroy(component);
                removed++;
            }
        }

        return removed;
    }

    private static Transform? FindRaft(Vector3 player)
    {
        foreach (var collider in Physics.OverlapSphere(player, RaftSearchRadius, Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            if (!collider.name.StartsWith("RaftDiorama") && !collider.name.StartsWith("RaftTopCollision"))
            {
                continue;
            }

            var raft = collider.transform;
            while (raft.parent != null && raft.parent.name.Contains("Raft"))
            {
                raft = raft.parent;
            }

            return raft;
        }

        return null;
    }
}

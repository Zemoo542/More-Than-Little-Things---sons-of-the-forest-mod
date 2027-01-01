using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MoreThanLittleThings.Forest;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Item;
using Sons.Items.Core;
using Sons.Weapon;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using TheForest.Utils.Settings;
using UnityEngine;
using UnityEngine.InputSystem;
using GameInput = Sons.Input.InputSystem;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal static class ForestBehaviours
{
    private const float LandWatchSeconds = 30f;
    private const float BodySearchRadius = 5f;
    private const float ThrownLookSeconds = 1.5f;
    private const float IgniteCooldown = 2f;
    private const float BootsStealth = 0.15f;
    private const float BootsColdFactor = 0.6f;
    private const float HeadBombWindow = 12f;
    private const float HeadBombRadius = 1.3f;
    private const float HeadBombDamage = 1.25f;
    private const float RacketSearchRadius = 15f;
    private const float AxeScanInterval = 10f;
    private const float AxeSearchRadius = 80f;
    private const float FastThrowSpeed = 1.6f;
    private const float FastThrowSeconds = 1.5f;

    private sealed class Landing
    {
        internal ForestItem Item = null!;
        internal ForestItem Into = null!;
        internal bool Lit;
        internal float Since;
        internal Transform? Body;
        internal Vector3 LastBodyPosition;
        internal float Moved;
        internal readonly HashSet<int> Before = new();
    }

    private static readonly Regex GolfCartName = new(@"^WorldGolfCart\d*(\s*\((\d+|Clone)\))?$", RegexOptions.CultureInvariant);
    private static readonly List<Landing> Landings = new();
    private static readonly HashSet<int> RacketCarts = new();
    private static readonly HashSet<int> AxeGuns = new();
    private static GameObject? _fireTemplate;
    private static readonly List<GameObject> _flameParts = new();
    private static bool _templatesSearched;
    private static int _lastRightId;
    private static int _lastAmount;
    private static bool _lit;
    private static GameObject? _flame;
    private static float _litAt = -1f;
    private static float _equipLighterUntil = -1f;
    private static bool _ignitePrompt;
    private static float _nextIgnite;
    private static float _headBombAt = -100f;
    private static float _savedRadius;
    private static float _savedDamage;
    private static VailAudioManager.Noise _savedNoise;
    private static global::Explode? _tweaked;
    private static bool _bootsOn;
    private static float _savedSnow;
    private static float _savedFrost;
    private static float _setFrost;
    private static float _retryRacketsAt;
    private static float _nextAxeScan;
    private static float _fastThrowUntil = -1f;
    private static float _savedAnimatorSpeed = 1f;
    private static int _fastThrowAmount;
    private static readonly Dictionary<int, List<string>> ProjectileNames = new();
    private static ForestItem? _thrown;
    private static float _thrownAt = -100f;
    private static Transform? _scanBody;
    private static float _scanAt = -1f;
    private const float MuffleSeconds = 1f;
    private const float MuffleRadius = 8f;
    private const float MuffleVolume = 0.55f;
    private const float MuffleCutoff = 900f;
    private const float FilterSeconds = 20f;
    private static readonly List<FMOD.Studio.EventDescription> BlastSounds = new();
    private static readonly HashSet<IntPtr> Muffled = new();
    private static readonly List<(FMOD.ChannelGroup Group, FMOD.DSP Filter, float At)> Filters = new();
    private static bool _blastSoundsListed;
    private static Vector3 _blastAt;
    private static float _muffleUntil = -1f;

    internal static void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(weaponInfo), "DoImpact"),
            postfix: new HarmonyMethod(typeof(ForestBehaviours), nameof(MeleeImpactPostfix)));
        harmony.Patch(AccessTools.Method(typeof(Ballistics.Bullet), nameof(Ballistics.Bullet.SurfaceImpact)),
            prefix: new HarmonyMethod(typeof(ForestBehaviours), nameof(SpearImpactPrefix)));
        harmony.Patch(AccessTools.Method(typeof(GrenadeWeaponController), "OnItemLeavesHandCallback"),
            prefix: new HarmonyMethod(typeof(ForestBehaviours), nameof(LeavesHandPrefix)),
            postfix: new HarmonyMethod(typeof(ForestBehaviours), nameof(LeavesHandPostfix)));
        harmony.Patch(AccessTools.Method(typeof(global::Explode), "OnEnable"),
            prefix: new HarmonyMethod(typeof(ForestBehaviours), nameof(ExplodePrefix)),
            postfix: new HarmonyMethod(typeof(ForestBehaviours), nameof(ExplodePostfix)));
    }

    internal static void OnSceneChanged()
    {
        Landings.Clear();
        _thrown = null;
        RacketCarts.Clear();
        _retryRacketsAt = 0f;
        AxeGuns.Clear();
        EndFastThrow("scene changed");
        _lastRightId = 0;
        ClearFlame();
        if (_ignitePrompt && Sons.Gui.UiManager._instance != null)
        {
            Sons.Gui.UiManager.SetActive("item.ignite", false);
        }

        _ignitePrompt = false;
        _nextIgnite = 0f;
        _headBombAt = -100f;
        _tweaked = null;
        RemoveBoots();
        WornBoots.Clear();
    }

    internal static void Update(int rightId)
    {
        FastThrow(rightId);
        TrackHand(rightId);
        UpdateIgnition(rightId);
        WatchLandings();
        DressThrown();
        ScanThrown();
        Muffle();
    }

    private static void ScanThrown()
    {
        if (_scanAt < 0f || Time.time < _scanAt)
        {
            return;
        }

        _scanAt = -1f;
        if (_scanBody == null)
        {
            return;
        }

        var near = new List<string>();
        foreach (var renderer in Object.FindObjectsOfType<Renderer>())
        {
            if ((renderer.bounds.center - _scanBody.position).sqrMagnitude < 2.25f)
            {
                near.Add($"{renderer.transform.root.name}/{renderer.name} ({renderer.GetIl2CppType().Name}, visible {renderer.enabled && !renderer.forceRenderingOff}, size {renderer.bounds.size})");
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Renderers within 1.5 m of the flying head bomb: {(near.Count == 0 ? "none" : string.Join("; ", near))}.");
        _scanBody = null;
    }

    private static void Muffle()
    {
        for (var i = Filters.Count - 1; i >= 0; i--)
        {
            if (Time.time - Filters[i].At > FilterSeconds)
            {
                Filters[i].Group.removeDSP(Filters[i].Filter);
                Filters[i].Filter.release();
                Filters.RemoveAt(i);
            }
        }

        if (Time.time > _muffleUntil || Time.frameCount % 3 != 0 || !FMOD_StudioSystem.TryGetInstance(out var studio))
        {
            return;
        }

        if (!_blastSoundsListed)
        {
            _blastSoundsListed = true;
            ListBlastSounds(studio.System);
        }

        foreach (var description in BlastSounds)
        {
            if (description.getInstanceList(out Il2CppStructArray<FMOD.Studio.EventInstance> instances) != FMOD.RESULT.OK || instances == null)
            {
                continue;
            }

            for (var i = 0; i < instances.Length; i++)
            {
                var instance = instances[i];
                if (Muffled.Contains(instance.handle) || instance.get3DAttributes(out var attributes) != FMOD.RESULT.OK)
                {
                    continue;
                }

                var position = new Vector3(attributes.position.x, attributes.position.y, attributes.position.z);
                if ((position - _blastAt).sqrMagnitude > MuffleRadius * MuffleRadius)
                {
                    continue;
                }

                instance.setVolume(MuffleVolume);
                if (instance.getChannelGroup(out var group) != FMOD.RESULT.OK || group.handle == IntPtr.Zero || studio.CoreSystem.createDSPByType(FMOD.DSP_TYPE.LOWPASS_SIMPLE, out var filter) != FMOD.RESULT.OK)
                {
                    continue;
                }

                filter.setParameterFloat((int)FMOD.DSP_LOWPASS_SIMPLE.CUTOFF, MuffleCutoff);
                if (group.addDSP(FMOD.CHANNELCONTROL_DSP_INDEX.HEAD, filter) != FMOD.RESULT.OK)
                {
                    filter.release();
                    continue;
                }

                Muffled.Add(instance.handle);
                Filters.Add((group, filter, Time.time));
                description.getPath(out string path);
                RLog.Msg($"[{ModMain.ModName}] Muffled the head bomb blast sound '{path}' (volume {MuffleVolume:F2}, cutoff {MuffleCutoff:F0} Hz).");
            }
        }
    }

    private static void ListBlastSounds(FMOD.Studio.System system)
    {
        if (system.getBankList(out Il2CppStructArray<FMOD.Studio.Bank> banks) != FMOD.RESULT.OK || banks == null)
        {
            return;
        }

        for (var b = 0; b < banks.Length; b++)
        {
            if (!banks[b].isValid() || banks[b].getEventList(out Il2CppStructArray<FMOD.Studio.EventDescription> events) != FMOD.RESULT.OK || events == null)
            {
                continue;
            }

            for (var e = 0; e < events.Length; e++)
            {
                if (events[e].getPath(out string path) == FMOD.RESULT.OK && path != null && (path.Contains("xplo", StringComparison.OrdinalIgnoreCase) || path.Contains("grenade", StringComparison.OrdinalIgnoreCase)))
                {
                    BlastSounds.Add(events[e]);
                }
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Head bomb muffling watches {BlastSounds.Count} explosion sound(s).");
    }

    private static List<string> NamesFor(ForestItem item)
    {
        if (ProjectileNames.TryGetValue(item.Id, out var names))
        {
            return names;
        }

        names = new List<string>();
        var template = ItemDatabaseManager.ItemById(item.Template);
        var sources = new List<ItemData> { template, item.Data! };
        if (template._compatibleAmmo != null)
        {
            foreach (var ammo in template._compatibleAmmo)
            {
                if (ItemDatabaseManager._itemsCache.ContainsKey(ammo._itemId))
                {
                    sources.Add(ItemDatabaseManager.ItemById(ammo._itemId));
                }
            }
        }

        foreach (var source in sources)
        {
            var projectile = source._ammoProperties?.Prefabs?.Default;
            if (projectile != null && !names.Contains(projectile.name))
            {
                names.Add(projectile.name);
            }
        }

        ProjectileNames[item.Id] = names;
        RLog.Msg($"[{ModMain.ModName}] Thrown {item.Title} is looked for as: {(names.Count == 0 ? "nothing, it has no projectile" : string.Join(", ", names))}.");
        return names;
    }

    private static void DressThrown()
    {
        if (_thrown == null || Time.time - _thrownAt > ThrownLookSeconds)
        {
            return;
        }

        var names = NamesFor(_thrown);
        if (names.Count == 0)
        {
            return;
        }

        var player = LocalPlayer.Transform.position;
        foreach (var body in Object.FindObjectsOfType<Rigidbody>())
        {
            if (body.velocity.sqrMagnitude < 4f || (body.position - player).sqrMagnitude > 3600f || !names.Exists(name => body.name.StartsWith(name, StringComparison.Ordinal)))
            {
                continue;
            }

            var keeper = body.GetComponent<ForestModelKeeper>();
            if (keeper != null && keeper.ItemId != _thrown.Id)
            {
                keeper.Strip();
                keeper = null;
            }

            keeper ??= body.gameObject.AddComponent<ForestModelKeeper>();
            keeper.ItemId = _thrown.Id;
            keeper.Temporary = true;
            keeper.Until = Time.time + LandWatchSeconds;
            ForestModelKeeper.Dress(body.transform, _thrown);
            var landing = Landings.FindLast(entry => entry.Item == _thrown && entry.Body == null);
            if (landing != null)
            {
                landing.Body = body.transform;
            }

            RLog.Msg($"[{ModMain.ModName}] Thrown {_thrown.Title} '{body.name}' flying at {body.velocity.magnitude:F1} m/s now shows its own model.");
            if (_thrown.Id == ForestItemsModule.HeadBombId)
            {
                var near = new List<string>();
                foreach (var other in Object.FindObjectsOfType<Rigidbody>())
                {
                    if (other != body && (other.position - body.position).sqrMagnitude < 9f)
                    {
                        near.Add(other.name);
                    }
                }

                RLog.Msg($"[{ModMain.ModName}] Thrown head bomb parts: {ForestModelKeeper.Describe(body.transform)}. Bodies within 3 m: {(near.Count == 0 ? "none" : string.Join(", ", near))}.");
                _scanBody = body.transform;
                _scanAt = Time.time + 0.4f;
            }

            _thrown = null;
            return;
        }
    }

    internal static bool BootsOn => _bootsOn;

    internal static void RemoveBoots()
    {
        if (_bootsOn)
        {
            SetBoots(false);
            SessionSync.Refresh();
        }
    }

    internal static void ToggleBoots()
    {
        if (LocalPlayer.Inventory.AmountOf(ForestItemsModule.FurBootsId) > 0)
        {
            SetBoots(!_bootsOn);
            SessionSync.Refresh();
        }
    }

    internal static void Slow()
    {
        if (_bootsOn && LocalPlayer.Inventory.AmountOf(ForestItemsModule.FurBootsId) == 0)
        {
            RemoveBoots();
        }
        else if (_bootsOn)
        {
            KeepBoots();
        }

        if (Time.time >= _retryRacketsAt)
        {
            try
            {
                SpawnRackets();
            }
            catch (Exception exception)
            {
                _retryRacketsAt = Time.time + 30f;
                RLog.Error($"[{ModMain.ModName}] Tennis racket scan failed. Retrying in 30 seconds. Other Forest items remain active. {exception}");
            }
        }

        if (Time.time >= _nextAxeScan)
        {
            _nextAxeScan = Time.time + AxeScanInterval;
            SpawnClimbingAxe();
        }
    }

    private static void TrackHand(int rightId)
    {
        var amount = rightId != 0 ? LocalPlayer.Inventory.AmountOf(rightId) : 0;
        if (rightId != _lastRightId)
        {
            var left = ForestItemsModule.Find(_lastRightId);
            if (left != null && (left.Throwable || left.Id == ForestItemsModule.HeadBombId) && LocalPlayer.Inventory.AmountOf(left.Id) < _lastAmount)
            {
                _thrown = left;
                _thrownAt = Time.time;
            }

            if (left != null && left.Throwable && LocalPlayer.Inventory.AmountOf(left.Id) < _lastAmount &&
                !Landings.Exists(entry => entry.Item == left && Time.time - entry.Since < 3f))
            {
                StartLanding(left, _lit && left.Id == ForestItemsModule.IncendiarySpearId);
            }

            if (left != null && left.Id == ForestItemsModule.HeadBombId && LocalPlayer.Inventory.AmountOf(left.Id) < _lastAmount)
            {
                _headBombAt = Time.time;

                RLog.Msg($"[{ModMain.ModName}] Head bomb thrown.");
            }

            ClearFlame();
        }

        _lastRightId = rightId;
        _lastAmount = amount;
    }

    private static void ClearFlame()
    {
        if (_flame != null)
        {
            Object.Destroy(_flame);
            _flame = null;
        }

        _lit = false;
        _litAt = -1f;
        _equipLighterUntil = -1f;
    }

    private static void UpdateIgnition(int id)
    {
        var inventory = LocalPlayer.Inventory;
        var lightable = id == ForestItemsModule.IncendiarySpearId || id == ForestItemsModule.UpgradedRockId;
        var ready = lightable && !_lit && inventory.CurrentView == PlayerInventory.PlayerViews.World;
        var show = ready && _litAt < 0f && _equipLighterUntil < 0f;
        if (show != _ignitePrompt)
        {
            Sons.Gui.UiManager.SetActive("item.ignite", show);
            _ignitePrompt = show;
        }

        if (!ready)
        {
            _litAt = -1f;
            _equipLighterUntil = -1f;
            return;
        }

        const int lighterId = ItemTools.Identifiers.PlasmaLighter;
        if (show)
        {
            var ignite = GameInput.GetInputActionFromName(GameInput.Actions.IgniteObject);
            if (ignite == null || !ignite.WasPerformedThisFrame())
            {
                return;
            }

            if (!inventory.IsLeftHandHolding(lighterId) && !inventory.TryEquip(lighterId, false))
            {
                return;
            }

            _equipLighterUntil = Time.time + 4f;
        }

        if (_equipLighterUntil >= 0f)
        {
            if (Time.time > _equipLighterUntil)
            {
                _equipLighterUntil = -1f;
                RLog.Warning($"[{ModMain.ModName}] Lighter did not become ready for item {id}.");
                return;
            }

            var lighter = inventory.LeftHandItem?.ItemObject?.GetComponentInChildren<PlasmaLighterController>();
            if (lighter == null || !lighter.IsItemIdle())
            {
                return;
            }

            _equipLighterUntil = -1f;
            lighter.LightHeldItem();
            _litAt = Time.time + lighter._durationToHoldFlameToItem;
        }

        if (_litAt >= 0f && Time.time >= _litAt)
        {
            _litAt = -1f;
            if (inventory.IsLeftHandHolding(lighterId))
            {
                Light(id);
            }
        }
    }

    private static void Light(int rightId)
    {
        var right = LocalPlayer.Inventory.RightHandItem;
        if (right == null || right._itemID != rightId || right.ItemObject == null)
        {
            return;
        }

        FindTemplates();
        _lit = true;
        Transform anchor = right.ItemObject.transform;
        foreach (var renderer in right.ItemObject.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.name.IndexOf("cloth", StringComparison.OrdinalIgnoreCase) >= 0 && renderer.transform.parent != null && renderer.transform.parent.name == ForestAssets.ModelName)
            {
                anchor = renderer.transform;
                break;
            }
        }

        var center = anchor.GetComponent<MeshRenderer>()?.bounds.center ?? anchor.position;
        _flame = new GameObject($"{ModMain.ModName}_ForestFlame");
        _flame.transform.SetParent(anchor, false);
        _flame.transform.position = center;
        _flame.transform.rotation = anchor.rotation;
        _flame.transform.localScale = Vector3.one / Mathf.Max(anchor.lossyScale.x, 0.0001f);
        foreach (var part in _flameParts)
        {
            var copy = Object.Instantiate(part, _flame.transform, false);
            copy.transform.localPosition = Vector3.zero;
            copy.SetActive(true);
            foreach (var child in copy.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.SetActive(true);
            }

            foreach (var particles in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                particles.Play();
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Lit the held item {rightId} ({_flameParts.Count} flame part(s)) on '{anchor.name}' at {center}, item scale {right.ItemObject.transform.lossyScale.x:F3}.");
    }

    private static void MeleeImpactPostfix(weaponInfo __instance, Collider other)
    {
        if (__instance._isSpear && !__instance.remotePlayer && __instance._cachedMeleeImpactData != null)
        {
            RLog.Msg($"[{ModMain.ModName}] Spear {__instance._itemID} {__instance._swingType} raw damage {__instance._cachedMeleeImpactData.OriginalRawDamage:F2}.");
        }

        if (!_lit || Time.time < _nextIgnite || __instance.remotePlayer || other == null)
        {
            return;
        }

        var held = LocalPlayer.Inventory.RightHandItem?.ItemObject;
        if (held == null || !__instance.transform.IsChildOf(held.transform))
        {
            return;
        }

        _nextIgnite = Time.time + IgniteCooldown;
        Ignite(other.ClosestPointOnBounds(__instance.transform.position), "melee impact");
    }

    private static void SpearImpactPrefix(Ballistics.Bullet __instance, Ballistics.SurfaceImpactInfo surfaceImpactInfo)
    {
        if (Landings.Count == 0)
        {
            return;
        }

        var body = __instance.transform;
        foreach (var landing in Landings)
        {
            if (!landing.Lit || landing.Body != body)
            {
                continue;
            }

            landing.Lit = false;
            landing.LastBodyPosition = surfaceImpactInfo.rayHit.point;
            if (!surfaceImpactInfo.isLiquid)
            {
                Ignite(landing.LastBodyPosition, "incendiary spear impact");
            }

            break;
        }
    }

    private static Landing StartLanding(ForestItem item, bool lit)
    {
        var into = item.Id == ForestItemsModule.IncendiarySpearId ? ForestItemsModule.Find(ForestItemsModule.EmptyIncendiarySpearId) ?? item : item;
        var landing = new Landing { Item = item, Into = into, Lit = lit, Since = Time.time };
        foreach (var id in new[] { item.Template, item.Id })
        {
            foreach (var pickup in GameTools.PickupsNear(LocalPlayer.Transform.position, 60f, id))
            {
                landing.Before.Add(pickup.GetInstanceID());
            }
        }

        Landings.Add(landing);
        return landing;
    }

    internal static void ProjectileSpawned(Transform body, int id)
    {
        var item = ForestItemsModule.Find(id);
        if (item == null)
        {
            return;
        }

        var keeper = body.GetComponent<ForestModelKeeper>() ?? body.gameObject.AddComponent<ForestModelKeeper>();
        keeper.ItemId = id;
        keeper.Temporary = true;
        keeper.Until = Time.time + LandWatchSeconds;
        var landing = Landings.FindLast(entry => entry.Item == item && entry.Body == null && Time.time - entry.Since < 3f) ?? StartLanding(item, _lit && item.Id == ForestItemsModule.IncendiarySpearId);
        if (landing.Lit)
        {
            ClearFlame();
        }

        landing.Body = body;
        landing.LastBodyPosition = body.position;
        landing.Moved = Time.time;

        RLog.Msg($"[{ModMain.ModName}] Thrown {item.Title} projectile '{body.name}' spawned and shows its own model.");
    }

    private static void WatchLandings()
    {
        if (Landings.Count == 0)
        {
            return;
        }

        var done = new List<Landing>();
        foreach (var landing in Landings)
        {
            if (Time.time - landing.Since > LandWatchSeconds)
            {
                RLog.Msg($"[{ModMain.ModName}] The thrown {landing.Item.Title} never turned into a pickup nearby.");
                done.Add(landing);
                continue;
            }

            if (landing.Body != null && landing.Body.gameObject.activeInHierarchy)
            {
                if ((landing.Body.position - landing.LastBodyPosition).sqrMagnitude > 0.0001f)
                {
                    landing.Moved = Time.time;
                }

                landing.LastBodyPosition = landing.Body.position;
            }

            if (landing.LastBodyPosition == Vector3.zero)
            {
                if (Time.time - landing.Since > ThrownLookSeconds + 0.5f)
                {
                    RLog.Msg($"[{ModMain.ModName}] The thrown {landing.Item.Title} was not seen flying, its landing is not tracked.");
                    done.Add(landing);
                }

                continue;
            }

            if (Time.time - landing.Moved < 0.3f)
            {
                continue;
            }

            var found = GameTools.PickupsNear(landing.LastBodyPosition, BodySearchRadius, landing.Item.Template);
            found.AddRange(GameTools.PickupsNear(landing.LastBodyPosition, BodySearchRadius, landing.Item.Id));
            foreach (var pickup in found)
            {
                if (landing.Before.Contains(pickup.GetInstanceID()))
                {
                    continue;
                }

                var spot = pickup.transform;
                var spawned = GameTools.SpawnPickup(ItemDatabaseManager.ItemById(landing.Into.Id), spot.position, spot.rotation, Vector3.zero);
                if (spawned != null)
                {
                    pickup.gameObject.SetActive(false);
                    if (landing.Body != null)
                    {
                        landing.Body.GetComponent<ForestModelKeeper>()?.Strip();
                    }
                }

                RLog.Msg($"[{ModMain.ModName}] The thrown {landing.Item.Title} landed at {spot.position} and {(spawned != null ? "became" : "could not become")} the {landing.Into.Title}.");

                done.Add(landing);
                break;
            }
        }

        foreach (var landing in done)
        {
            Landings.Remove(landing);
        }
    }

    internal static void Ignite(Vector3 point, string reason)
    {
        FindTemplates();
        if (_fireTemplate != null)
        {
            var fire = Object.Instantiate(_fireTemplate, point, Quaternion.identity);
            fire.SetActive(true);
            foreach (var particles in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                particles.Play();
            }
        }

        if (Settings.Fire.Enabled.Value)
        {
            FireSpreadModule.Ignite(point);
        }

        RLog.Msg($"[{ModMain.ModName}] Incendiary fire from {reason} at {point} ({(_fireTemplate != null ? "molotov fire" : "no fire template found")}).");
    }

    internal static void PreviewFlame(Transform anchor)
    {
        FindTemplates();
        anchor.gameObject.SetActive(false);
        var count = 0;
        foreach (var part in _flameParts)
        {
            if (part == null || part.GetComponent<ParticleSystem>() == null || part.GetComponentInChildren<Collider>(true) != null)
            {
                continue;
            }
            var copy = Object.Instantiate(part, anchor, false);
            copy.transform.localPosition = Vector3.zero;
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null)
                {
                    Object.DestroyImmediate(behaviour);
                }
            }
            copy.SetActive(true);
            count++;
        }
        anchor.gameObject.SetActive(true);
        foreach (var system in anchor.GetComponentsInChildren<ParticleSystem>(true))
        {
            system.gameObject.SetActive(true);
            var main = system.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            system.Play();
        }
        RLog.Msg($"[{ModMain.ModName}] Attached {count} visual flame sources to {anchor.name}.");
    }

    private static void FindTemplates()
    {
        if (_templatesSearched)
        {
            return;
        }

        try
        {
            var held = ItemDatabaseManager.ItemById(ItemTools.Identifiers.Molotov)._heldPrefab;
            var controller = held != null ? held.GetComponentInChildren<MolotovWeaponController>(true) : null;
            if (_flameParts.Count == 0)
            {
                var active = controller?._effectController?._activeObjects;
                if (active != null)
                {
                    foreach (var part in active)
                    {
                        if (part != null && part.GetComponentInChildren<MolotovWeaponController>(true) == null)
                        {
                            _flameParts.Add(part);
                        }
                    }
                }
            }

            if (_fireTemplate == null)
            {
                var molotov = controller?._litAmmo?.ProjectileInfo?.impactObject?.GetComponent<global::Molotov>();
                _fireTemplate = molotov?._explosion;
            }

            _templatesSearched = _flameParts.Count > 0 && _fireTemplate != null;
            RLog.Msg($"[{ModMain.ModName}] Incendiary templates: {_flameParts.Count} flame part(s) [{string.Join(", ", _flameParts.ConvertAll(part => part.name))}], fire '{(_fireTemplate != null ? _fireTemplate.name : "missing lit Molotov impact")}'.");
        }
        catch (Exception exception)
        {
            _templatesSearched = true;
            RLog.Error($"[{ModMain.ModName}] Finding the molotov fire failed: {exception}");
        }
    }

    private static void ExplodePrefix(global::Explode __instance)
    {
        if (Time.time - _headBombAt > HeadBombWindow)
        {
            return;
        }

        _headBombAt = -100f;
        _tweaked = __instance;
        _blastAt = __instance.transform.position;
        _muffleUntil = Time.time + MuffleSeconds;
        Muffled.Clear();
        _savedRadius = __instance._radius;
        _savedNoise = __instance._noiseStimuli;
        __instance._radius = _savedRadius * HeadBombRadius;
        __instance._noiseStimuli = VailAudioManager.Noise.Medium;
        var info = __instance._ammoProperties?.ProjectileInfo;
        if (info != null)
        {
            _savedDamage = info._explosionDamage;
            info._explosionDamage = _savedDamage * HeadBombDamage;
        }

        RLog.Msg($"[{ModMain.ModName}] Head bomb blast: radius {_savedRadius:F1} -> {__instance._radius:F1} m, damage {_savedDamage:F0} -> {_savedDamage * HeadBombDamage:F0}, AI noise {_savedNoise} -> Medium.");
    }

    private static void ExplodePostfix(global::Explode __instance)
    {
        if (_tweaked == null || _tweaked != __instance)
        {
            return;
        }

        _tweaked = null;
        __instance._radius = _savedRadius;
        __instance._noiseStimuli = _savedNoise;
        var info = __instance._ammoProperties?.ProjectileInfo;
        if (info != null)
        {
            info._explosionDamage = _savedDamage;
        }
    }

    private static void SetBoots(bool on)
    {
        var survival = GameSettings.Survival;
        if (survival == null)
        {
            _bootsOn = false;
            return;
        }

        _bootsOn = on;
        if (on)
        {
            _savedSnow = survival.SnowWalkSpeedRatio;
            _savedFrost = survival.FrostSpeedRatio;
            _setFrost = _savedFrost * BootsColdFactor;
            survival.SnowWalkSpeedRatio = 1f;
            survival.FrostSpeedRatio = _setFrost;
            LocalPlayer.Stats.ModifyStealthRating(BootsStealth);
        }
        else
        {
            survival.SnowWalkSpeedRatio = _savedSnow;
            survival.FrostSpeedRatio = _savedFrost;
            if (LocalPlayer.Stats != null)
            {
                LocalPlayer.Stats.ModifyStealthRating(-BootsStealth);
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Rabbit fur boots {(on ? "on" : "off")}: snow walk speed {survival.SnowWalkSpeedRatio:F2}, cold speed {survival.FrostSpeedRatio:F2}, stealth {(LocalPlayer.Stats != null ? LocalPlayer.Stats.StealthRatingClamped : 0f):F2}.");
    }

    private static void KeepBoots()
    {
        var survival = GameSettings.Survival;
        if (survival == null)
        {
            return;
        }

        if (survival.SnowWalkSpeedRatio != 1f)
        {
            _savedSnow = survival.SnowWalkSpeedRatio;
            survival.SnowWalkSpeedRatio = 1f;
        }

        if (survival.FrostSpeedRatio != _setFrost)
        {
            _savedFrost = survival.FrostSpeedRatio;
            _setFrost = _savedFrost * BootsColdFactor;
            survival.FrostSpeedRatio = _setFrost;
        }
    }

    private static void SpawnRackets()
    {
        if (ForestItemsModule.Find(ForestItemsModule.TennisRacketId) == null || LocalPlayer.Inventory.AmountOf(ForestItemsModule.TennisRacketId) > 0)
        {
            return;
        }

        var racketData = ItemDatabaseManager.ItemById(ForestItemsModule.TennisRacketId);
        if (racketData == null)
        {
            _retryRacketsAt = Time.time + 30f;
            return;
        }

        var player = LocalPlayer.Transform.position;
        foreach (var collider in Physics.OverlapSphere(player, RacketSearchRadius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            var body = collider.attachedRigidbody;
            if (body == null)
            {
                continue;
            }

            var cart = GolfCartName.IsMatch(body.name) ? body.transform : GolfCartName.IsMatch(body.transform.root.name) ? body.transform.root : null;
            if (cart == null || RacketCarts.Contains(cart.GetInstanceID()))
            {
                continue;
            }

            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var renderer in cart.GetComponentsInChildren<MeshRenderer>())
            {
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (!renderer.enabled || mesh == null)
                {
                    continue;
                }

                var local = mesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var sign = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    var corner = local.center + Vector3.Scale(local.extents, sign);
                    bounds.Encapsulate(cart.InverseTransformPoint(renderer.transform.TransformPoint(corner)));
                }
            }

            if (bounds.size.y < 1f)
            {
                continue;
            }

            var side = Vector3.Dot(player - cart.position, cart.right) >= 0f ? 1f : -1f;
            var top = cart.TransformPoint(new Vector3(bounds.center.x + side * 0.28f, bounds.max.y + 0.003f, bounds.center.z));
            var cartId = cart.GetInstanceID();
            RacketCarts.Add(cartId);
            GameObject? racket;
            try
            {
                racket = GameTools.SpawnPickup(racketData, top,
                    Quaternion.LookRotation(cart.up, cart.forward), Vector3.zero, isDynamic: false);
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModMain.ModName}] Tennis racket spawn failed on cart {cartId} at {top}. Skipping this cart until reload. {exception}");
                continue;
            }

            if (racket == null)
            {
                RLog.Warning($"[{ModMain.ModName}] No tennis racket pickup returned for cart {cartId} at {top}. Skipping this cart until reload.");
                continue;
            }

            var cartColliders = cart.GetComponentsInChildren<Collider>();
            foreach (var own in racket.GetComponentsInChildren<Collider>())
            {
                foreach (var other in cartColliders)
                {
                    Physics.IgnoreCollision(own, other, true);
                }
            }

            racket.transform.SetParent(cart, true);
            RLog.Msg($"[{ModMain.ModName}] Placed a static Tennis Racket on '{cart.name}' at {top}, cart at {cart.position}.");
        }
    }

    private static void FastThrow(int rightId)
    {
        var animator = LocalPlayer.Animator;
        if (animator == null)
        {
            return;
        }

        if (_fastThrowUntil > 0f)
        {
            if (rightId != ForestItemsModule.HeadBombId)
            {
                EndFastThrow("bomb left the hand");
            }
            else if (LocalPlayer.Inventory.AmountOf(ForestItemsModule.HeadBombId) < _fastThrowAmount)
            {
                EndFastThrow("bomb thrown");
            }
            else if (Time.time > _fastThrowUntil)
            {
                EndFastThrow("time ran out");
            }

            return;
        }

        var mouse = Mouse.current;
        if (rightId != ForestItemsModule.HeadBombId || mouse == null || !mouse.leftButton.wasPressedThisFrame || LocalPlayer.Inventory.CurrentView != PlayerInventory.PlayerViews.World)
        {
            return;
        }

        _savedAnimatorSpeed = animator.speed;
        _fastThrowAmount = LocalPlayer.Inventory.AmountOf(ForestItemsModule.HeadBombId);
        _fastThrowUntil = Time.time + FastThrowSeconds;
        animator.speed = FastThrowSpeed;
        RLog.Msg($"[{ModMain.ModName}] Head bomb throw sped up {FastThrowSpeed}x to skip the pin pull.");
    }

    private static void EndFastThrow(string reason)
    {
        if (_fastThrowUntil < 0f)
        {
            return;
        }

        _fastThrowUntil = -1f;
        var animator = LocalPlayer.Animator;
        if (animator != null)
        {
            animator.speed = _savedAnimatorSpeed;
        }

        RLog.Msg($"[{ModMain.ModName}] Head bomb throw back to normal speed: {reason}.");
    }

    private static void LeavesHandPrefix(out (int Bombs, int Grenades) __state)
    {
        var inventory = LocalPlayer.Inventory;
        __state = inventory.RightHandItem?._itemID == ForestItemsModule.HeadBombId
            ? (inventory.AmountOf(ForestItemsModule.HeadBombId), inventory.AmountOf(ItemTools.Identifiers.GrenadeAmmo))
            : (-1, -1);
    }

    private static void LeavesHandPostfix((int Bombs, int Grenades) __state)
    {
        if (__state.Bombs < 0)
        {
            return;
        }

        var inventory = LocalPlayer.Inventory;
        var usedGrenades = __state.Grenades - inventory.AmountOf(ItemTools.Identifiers.GrenadeAmmo);
        if (usedGrenades > 0)
        {
            inventory.AddItem(ItemTools.Identifiers.GrenadeAmmo, usedGrenades, true);
        }

        var removed = inventory.AmountOf(ForestItemsModule.HeadBombId) < __state.Bombs;
        if (!removed)
        {
            inventory.RemoveItem(ForestItemsModule.HeadBombId, 1, false, true, true, null, false);
        }

        RLog.Msg($"[{ModMain.ModName}] Head bomb left the hand: {(removed ? "the game took the head" : "took the head")}, {(usedGrenades > 0 ? $"gave back {usedGrenades} grenade(s)" : "no grenades used")}.");
    }

    private static void SpawnClimbingAxe()
    {
        if (ForestItemsModule.Find(ForestItemsModule.ClimbingAxeId) == null || LocalPlayer.Inventory.AmountOf(ForestItemsModule.ClimbingAxeId) > 0)
        {
            return;
        }

        foreach (var gun in GameTools.PickupsNear(LocalPlayer.Transform.position, AxeSearchRadius, ItemTools.Identifiers.RopeGun))
        {
            if (!AxeGuns.Add(gun.GetInstanceID()) || GameTools.PickupsNear(gun.transform.position, 4f, ForestItemsModule.ClimbingAxeId).Count > 0)
            {
                continue;
            }

            var spot = gun.transform.position + gun.transform.right * 0.8f + Vector3.up * 0.5f;
            if (Physics.Raycast(spot, Vector3.down, out var ground, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                spot = ground.point + Vector3.up * 0.1f;
            }

            if (GameTools.SpawnPickup(ItemDatabaseManager.ItemById(ForestItemsModule.ClimbingAxeId), spot, Quaternion.Euler(0f, gun.transform.eulerAngles.y, 90f), Vector3.zero) != null)
            {
                RLog.Msg($"[{ModMain.ModName}] Placed a Climbing Axe beside the rope gun at {spot}.");
            }
        }
    }
}

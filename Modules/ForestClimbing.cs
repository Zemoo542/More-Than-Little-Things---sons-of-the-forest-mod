using HarmonyLib;
using RedLoader;
using TheForest.Items.Inventory;
using Sons.Weapon;
using SonsSdk;
using TheForest;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreThanLittleThings.Modules;

internal static class ForestClimbing
{
    private const float Reach = 1.7f;
    private const float Steepness = 0.6f;
    private const float WallSearch = 2.2f;
    private const float WallDistance = 0.5f;
    private const float ClimbSpeed = 2.2f;
    private const float SideSpeed = 1.8f;
    private const float PullSpeed = 3f;
    private const float StaminaPerSecond = 5f;
    private const float LatchStamina = 3f;
    private const float JumpOff = 4f;
    private const float PullSeconds = 1.5f;
    private const float LostGrace = 0.35f;
    private const float StrainInterval = 1.2f;
    private const string StrainEvent = "event:/player/foley/climb/climb_strain";
    private static readonly System.Text.RegularExpressions.Regex TreeHeight = new(@"^_Tree[A-Za-z]+?(\d+)M", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly int ClubIdle = Animator.StringToHash("upperBody.Weapons.Club.IdleClub");
    private static bool _climbing;
    private static bool _pulling;
    private static Vector3 _normal;
    private static Collider? _wall;
    private static Vector3 _ledge;
    private static float _pullStarted;
    private static float _lostSince = -1f;
    private static float _treeTop = -1f;
    private static float _treeRadius;
    private static bool _axeHeld;
    private static float _nextBlockLog;
    private static float _nextStrain;
    private static bool _allowedFallDamage;
    private static bool _usedGravity;

    internal static void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.Open)),
            prefix: new HarmonyMethod(typeof(ForestClimbing), nameof(OpenPrefix)));
        harmony.Patch(AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.Close)),
            prefix: new HarmonyMethod(typeof(ForestClimbing), nameof(ClosePrefix)));
        harmony.Patch(AccessTools.Method(typeof(FirstPersonCharacter), nameof(FirstPersonCharacter.FixedUpdate)),
            prefix: new HarmonyMethod(typeof(ForestClimbing), nameof(FixedPrefix)));
        harmony.Patch(AccessTools.Method(typeof(ClubWeaponController), nameof(ClubWeaponController.IsItemIdle)),
            postfix: new HarmonyMethod(typeof(ForestClimbing), nameof(HeldIdlePostfix)));
        harmony.Patch(AccessTools.Method(typeof(SpearWeaponController), nameof(SpearWeaponController.IsItemIdle)),
            postfix: new HarmonyMethod(typeof(ForestClimbing), nameof(HeldIdlePostfix)));
        harmony.Patch(AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.IsInventoryToggleBlocked)),
            postfix: new HarmonyMethod(typeof(ForestClimbing), nameof(ToggleBlockedPostfix)));
        harmony.Patch(AccessTools.Method(typeof(MeleeWeaponController), nameof(MeleeWeaponController.Update)),
            prefix: new HarmonyMethod(typeof(ForestClimbing), nameof(MeleeUpdatePrefix)));
    }

    internal static void Reset()
    {
        if (_climbing)
        {
            Release(Vector3.zero, "scene changed");
        }

        _axeHeld = false;
    }

    internal static void Update(int rightId)
    {
        var holding = rightId == ForestItemsModule.ClimbingAxeId;
        if (_climbing && (!holding || LocalPlayer.Inventory.CurrentView != PlayerInventory.PlayerViews.World))
        {
            Release(Vector3.zero, "put the axe away");
        }

        var character = LocalPlayer.FpCharacter;
        if (character != null && holding != _axeHeld)
        {
            _axeHeld = holding;
            if (holding)
            {
                _allowedFallDamage = character._allowFallDamage;
                character._allowFallDamage = false;
            }
            else
            {
                character.ClearFallDamageFlag();
                character._allowFallDamage = _allowedFallDamage;
            }
        }
        else if (holding && character != null)
        {
            character._allowFallDamage = false;
        }

        var mouse = Mouse.current;
        var keyboard = Keyboard.current;
        var vitals = LocalPlayer.Vitals;
        if (!holding || mouse == null || keyboard == null || vitals == null || LocalPlayer.Inventory.CurrentView != PlayerInventory.PlayerViews.World)
        {
            return;
        }

        if (!_climbing)
        {
            if (mouse.leftButton.wasPressedThisFrame)
            {
                TryLatch(vitals);
            }

            return;
        }

        if (keyboard.spaceKey.wasPressedThisFrame && !_pulling)
        {
            Release(_normal * JumpOff + Vector3.up * JumpOff * 0.5f, "jumped off");
            return;
        }

        if ((keyboard.wKey.isPressed || keyboard.sKey.isPressed) && Time.time >= _nextStrain)
        {
            _nextStrain = Time.time + StrainInterval;
            GameTools.PlayEvent(StrainEvent, LocalPlayer.Transform.position);
        }

        vitals.AdjustStamina(-StaminaPerSecond * Time.deltaTime);
        if (vitals.GetStamina() <= 0.5f && !_pulling)
        {
            Release(Vector3.zero, "out of stamina");
            SonsTools.ShowMessage("Too tired to hold on.", 3f);
        }
    }

    private static void TryLatch(Vitals vitals)
    {
        var camera = LocalPlayer.MainCamTr;
        var body = LocalPlayer.Rigidbody;
        var character = LocalPlayer.FpCharacter;
        if (camera == null || body == null || character == null || !FindWall(camera.position, camera.forward, Reach, out var hit))
        {
            return;
        }

        if (vitals.GetStamina() < LatchStamina)
        {
            SonsTools.ShowMessage("Too tired to climb.", 3f);
            return;
        }

        vitals.AdjustStamina(-LatchStamina);
        _climbing = true;
        _pulling = false;
        _lostSince = -1f;
        _normal = hit.normal;
        _wall = hit.collider;
        _treeTop = -1f;
        var height = TreeHeight.Match(hit.collider.name);
        if (height.Success)
        {
            var bounds = hit.collider.bounds;
            _treeTop = bounds.min.y + float.Parse(height.Groups[1].Value) * 0.8f;
            _treeRadius = Mathf.Min(bounds.extents.x, bounds.extents.z);
        }

        _usedGravity = body.useGravity;
        character.SetDisabledGravity(true);
        body.useGravity = false;
        body.velocity = Vector3.zero;
        _nextStrain = Time.time + StrainInterval;
        GameTools.PlayEvent(StrainEvent, hit.point);
        RLog.Msg($"[{ModMain.ModName}] Climbing axe latched onto '{hit.collider.name}' (slope {Vector3.Angle(hit.normal, Vector3.up):F0} degrees{(_treeTop > 0f ? $", tree climbable up to {_treeTop:F1}" : "")}).");
    }

    private static void Release(Vector3 push, string reason)
    {
        RLog.Msg($"[{ModMain.ModName}] Climbing axe let go: {reason}.");
        _climbing = false;
        _wall = null;
        _pulling = false;
        var body = LocalPlayer.Rigidbody;
        var character = LocalPlayer.FpCharacter;
        if (body == null || character == null)
        {
            return;
        }

        character.SetDisabledGravity(false);
        body.useGravity = _usedGravity;
        character.ClearFallDamageFlag();
        body.velocity = push;
    }

    private static bool FindWall(Vector3 origin, Vector3 direction, float distance, out RaycastHit hit)
    {
        if (!Physics.Raycast(origin, direction, out hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.collider.transform.IsChildOf(LocalPlayer.Transform))
        {
            return false;
        }

        return hit.normal.y < Steepness && hit.normal.y > -0.5f && !LayerMask.LayerToName(hit.collider.gameObject.layer).Contains("Water", System.StringComparison.OrdinalIgnoreCase);
    }

    private static bool WallAhead(Vector3 origin, out RaycastHit hit)
    {
        hit = default;
        if (_wall == null || !_wall.enabled)
        {
            return false;
        }

        var center = _wall.bounds.center;
        var toCenter = new Vector3(center.x - origin.x, 0f, center.z - origin.z);
        return HitsWall(new Ray(origin, -_normal), out hit) || (toCenter.sqrMagnitude > 0.01f && HitsWall(new Ray(origin, toCenter.normalized), out hit));
    }

    private static bool HitsWall(Ray ray, out RaycastHit hit) => _wall!.Raycast(ray, out hit, WallSearch) && hit.normal.y < Steepness;

    private static bool FixedPrefix(FirstPersonCharacter __instance)
    {
        if (!_climbing || __instance != LocalPlayer.FpCharacter)
        {
            return true;
        }

        var body = LocalPlayer.Rigidbody;
        var camera = LocalPlayer.MainCamTr;
        var keyboard = Keyboard.current;
        if (body == null || camera == null || keyboard == null || body.isKinematic)
        {
            Release(Vector3.zero, body != null && body.isKinematic ? "the player body went kinematic" : "no player body");
            return true;
        }

        if (_pulling)
        {
            var toLedge = _ledge - body.position;
            if (toLedge.sqrMagnitude < 0.04f)
            {
                Release(Vector3.zero, "reached the ledge");
                return true;
            }

            if (Time.time - _pullStarted > PullSeconds)
            {
                Release(Vector3.zero, "could not reach the ledge");
                return true;
            }

            body.velocity = toLedge.normalized * Mathf.Min(PullSpeed, toLedge.magnitude / Time.fixedDeltaTime);
            return false;
        }

        var vertical = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
        var sideways = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        if (_treeTop > 0f && _wall != null)
        {
            var axis = _wall.bounds.center;
            var outward = new Vector3(camera.position.x - axis.x, 0f, camera.position.z - axis.z);
            if (outward.sqrMagnitude < 0.0001f)
            {
                outward = _normal;
            }

            var away = outward.magnitude - _treeRadius;
            _normal = outward.normalized;
            if (away > WallSearch)
            {
                Release(Vector3.zero, "pushed away from the tree");
                return true;
            }

            if (camera.position.y >= _treeTop && vertical > 0f)
            {
                vertical = 0f;
            }

            var around = Vector3.Cross(_normal, Vector3.up).normalized;
            if (Vector3.Dot(around, camera.right) < 0f)
            {
                around = -around;
            }

            body.velocity = Vector3.up * (vertical * ClimbSpeed) + around * (sideways * SideSpeed) - _normal * ((away - WallDistance) * 6f);
            return false;
        }
        if (!WallAhead(camera.position, out var hit) && !WallAhead(camera.position - Vector3.up * 0.5f, out hit))
        {
            if (vertical > 0f && TryPullUp(body, camera))
            {
                return false;
            }

            if (_lostSince < 0f)
            {
                _lostSince = Time.time;
            }

            if (Time.time - _lostSince < LostGrace)
            {
                body.velocity = Vector3.zero;
                return false;
            }

            var gap = _wall != null ? Vector3.Distance(camera.position, _wall.ClosestPointOnBounds(camera.position)) : -1f;
            Release(Vector3.zero, $"no wall in front any more (wall {(_wall == null ? "gone" : _wall.enabled ? "enabled" : "disabled")}, {gap:F2} m from its bounds)");
            return true;
        }

        _lostSince = -1f;

        _normal = hit.normal;
        var up = Vector3.ProjectOnPlane(Vector3.up, _normal).normalized;
        var side = Vector3.Cross(_normal, Vector3.up).normalized;
        if (Vector3.Dot(side, camera.right) < 0f)
        {
            side = -side;
        }

        var hold = -_normal * ((hit.distance - WallDistance) * 6f);
        body.velocity = up * (vertical * ClimbSpeed) + side * (sideways * SideSpeed) + hold;
        return false;
    }

    private static bool TryPullUp(Rigidbody body, Transform camera)
    {
        var over = camera.position + Vector3.up * 0.8f - _normal * 0.9f;
        var collider = body.GetComponentInChildren<CapsuleCollider>();
        var feet = collider != null ? body.position.y - collider.bounds.min.y : 0f;
        if (!Physics.Raycast(over, Vector3.down, out var top, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || top.normal.y < Steepness || top.collider.transform.IsChildOf(LocalPlayer.Transform) || top.point.y < body.position.y - feet + 0.3f)
        {
            return false;
        }

        _ledge = top.point + Vector3.up * (feet + 0.1f);
        _pulling = true;
        _pullStarted = Time.time;
        RLog.Msg($"[{ModMain.ModName}] Climbing axe pulls up onto the ledge at {top.point}.");
        return true;
    }

    private static void HeldIdlePostfix(HeldControllerBase __instance, ref bool __result)
    {
        if (__result || !SessionSync.Active || _climbing || __instance.IsStashing || __instance.IsUnequipping || __instance.IsFirstLookRunning)
        {
            return;
        }
        var item = __instance._itemInstance;
        if (item == null) return;
        var animator = __instance._playerAnimator;
        var template = BruteClubModule.AnimationTemplate(item._itemID);
        if (template == 0 || animator == null || animator != LocalPlayer.Animator ||
            LocalPlayer.Inventory == null || LocalPlayer.Inventory.RightHandItem?.Pointer != item.Pointer ||
            LocalPlayer.Inventory._currentEquipState != PlayerInventory.HandEquipState.Idle)
        {
            return;
        }

        var layer = animator.GetLayerIndex("upperBody");
        if (layer < 0 || animator.IsInTransition(layer) || animator.GetInteger("RightHandHeldItemId") != template) return;
        var state = animator.GetCurrentAnimatorStateInfo(layer);
        if (template != ItemTools.Identifiers.CraftedSpear)
        {
            __result = state.fullPathHash == ClubIdle || state.shortNameHash == Sons.Animation.AnimationHashes.IdleClubHash ||
                state.shortNameHash == Sons.Animation.AnimationHashes.MoveClubHash;
            return;
        }

        var spear = __instance.TryCast<SpearWeaponController>();
        if (spear == null || spear._isThrowing || spear._inMidThrow || spear._isHoldingAttack ||
            spear._isHoldingBlocking || spear._attackWorker != null || spear._itemWasThrown) return;
        var pose = state.shortNameHash;
        __result = pose == Sons.Animation.AnimationHashes.spearIdleHash ||
            pose == Sons.Animation.AnimationHashes.spearIdleHighHash ||
            pose == Sons.Animation.AnimationHashes.CraftedSpearIdleHash ||
            ((pose == Sons.Animation.AnimationHashes.spearStab1Hash || pose == Sons.Animation.AnimationHashes.spearStabHigh1Hash) &&
             state.normalizedTime >= 1f && Time.time - spear._lastAttackTime > .65f);
    }

    private static void ToggleBlockedPostfix(PlayerInventory __instance, bool __result)
    {
        if (!__result || !SessionSync.Active || _climbing || Time.time < _nextBlockLog || __instance != LocalPlayer.Inventory)
        {
            return;
        }

        var item = __instance.RightHandItem;
        if (item == null || BruteClubModule.AnimationTemplate(item._itemID) == 0)
        {
            return;
        }

        _nextBlockLog = Time.time + 5f;
        var animator = LocalPlayer.Animator;
        var animation = animator == null ? -1 : animator.GetInteger("RightHandHeldItemId");
        var layer = animator == null ? -1 : animator.GetLayerIndex("upperBody");
        var pose = "unknown";
        if (animator != null && layer >= 0)
        {
            var upperBody = animator.GetCurrentAnimatorStateInfo(layer);
            pose = $"{upperBody.shortNameHash} at {upperBody.normalizedTime:F2}, transitioning {animator.IsInTransition(layer)}";
        }
        var blend = animator == null ? -1f : animator.GetFloat("RightHandHeldItemIdFloat");
        var controller = item.ItemObject == null ? null : item.ItemObject.GetComponentInChildren<HeldControllerBase>(true);
        var spear = controller?.TryCast<SpearWeaponController>();
        if (spear != null)
            RLog.Msg($"[{ModMain.ModName}] Spear block, throw {spear._isThrowing}/{spear._inMidThrow}/{spear._itemWasThrown}, attack {spear._attackWorker != null}/{spear._isHoldingAttack}, block {spear._isHoldingBlocking}, stash {spear.IsStashing}.");
        var state = controller == null ? "no held controller" : $"first look {controller.IsFirstLookRunning}, idle {controller.IsItemIdle()}";
        RLog.Msg($"[{ModMain.ModName}] Inventory blocked with item {item._itemID}, animator {animation}/{blend}, pose {pose}, {state}, equip state {__instance._currentEquipState}, toggle lock {__instance.BlockTogglingInventory}, view {__instance.CurrentView}.");
    }

    private static bool HoldingAxe(PlayerInventory inventory) =>
        SessionSync.Active && Settings.Forest.Enabled.Value && inventory != null &&
        inventory.RightHandItem?._itemID == ForestItemsModule.ClimbingAxeId;

    private static bool MeleeUpdatePrefix(MeleeWeaponController __instance) =>
        __instance._playerAnimator != LocalPlayer.Animator || !HoldingAxe(LocalPlayer.Inventory);

    private static void ClosePrefix(PlayerInventory __instance)
    {
        if (!SessionSync.Active || __instance != LocalPlayer.Inventory) return;
        var hud = HudGui._instance;
        if (hud != null && BruteClubModule.AnimationTemplate(hud.GetHoveredItemInstance()?._itemID ?? 0) != 0)
            hud.ClearHoveredItemInstance();
    }

    private static void OpenPrefix(PlayerInventory __instance)
    {
        if (!SessionSync.Active || __instance != LocalPlayer.Inventory) return;
        var held = __instance.RightHandItem?._itemID ?? 0;
        if (BruteClubModule.AnimationTemplate(held) == 0)
        {
            return;
        }
        if (_climbing)
        {
            Release(Vector3.zero, "opened inventory");
        }
        __instance.StashRightHandItem(false, true, true);
        if (__instance.RightHandItem == null)
            BruteClubModule.EndHeldAnimation(held);
        RLog.Msg($"[{ModMain.ModName}] Inventory opening after stashing {held}, right hand {__instance.RightHandItem?._itemID ?? 0}.");
    }
}

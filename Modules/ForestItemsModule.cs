using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Injection;
using MoreThanLittleThings.Forest;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Crafting;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using Sons.Player;
using Sons.Weapon;
using SonsSdk;
using SonsSdk.Networking;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;
using Types = Sons.Items.Core.Types;

namespace MoreThanLittleThings.Modules;

internal sealed class ForestPickupVisual : MonoBehaviour
{
    public ForestPickupVisual(IntPtr pointer) : base(pointer)
    {
    }

    private void OnEnable()
    {
        if (name.EndsWith("(Clone)", StringComparison.Ordinal) && ForestItemsModule.ProjectileOwners.TryGetValue(name.Substring(0, name.Length - 7), out var id))
        {
            ForestBehaviours.ProjectileSpawned(transform, id);
        }
    }

    private void Start()
    {
        var pickup = GetComponentInChildren<PickUp>(true);
        if (pickup != null)
        {
            ForestItemsModule.Watch(gameObject, pickup._itemId);
            return;
        }

        foreach (var renderable in GetComponentsInChildren<ItemRenderable>(true))
        {
            if (ForestItemsModule.Find(renderable.ItemId) != null)
            {
                ForestItemsModule.Watch(gameObject, renderable.ItemId);
                return;
            }
        }
    }
}

internal sealed class ForestModelKeeper : MonoBehaviour
{
    public ForestModelKeeper(IntPtr pointer) : base(pointer)
    {
    }

    internal int ItemId;
    internal bool Temporary;
    internal float Until;
    internal ItemRenderable? Owner;
    internal int OwnerItem;
    internal Transform? Face;
    internal Vector3 Front;
    internal Vector3 Up;
    private Vector3 _faceCenter;
    private bool _centered;
    private static readonly HashSet<string> Described = new();

    internal static string Describe(Transform target)
    {
        var parts = new List<string>();
        foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
        {
            parts.Add($"{renderer.name} ({renderer.GetIl2CppType().Name}, active {renderer.gameObject.activeInHierarchy}, hidden {renderer.forceRenderingOff}, size {renderer.bounds.size})");
        }

        return string.Join("; ", parts);
    }

    private void OnDisable()
    {
        if (Temporary)
        {
            Strip();
        }
    }

    internal void Strip()
    {
        foreach (var child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name == ForestAssets.ModelName)
            {
                Destroy(child.gameObject);
            }
        }

        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            renderer.forceRenderingOff = false;
        }

        Destroy(this);
    }

    private void LateUpdate()
    {
        if (Face != null)
        {
            var inventory = LocalPlayer.Inventory;
            var shown = inventory != null && inventory.RightHandItem?._itemID == ItemId && inventory.CurrentView == PlayerInventory.PlayerViews.World;
            if (Face.gameObject.activeSelf != shown)
            {
                Face.gameObject.SetActive(shown);
            }

            if (shown)
            {
                TurnToCamera(Face);
            }

            return;
        }

        if (Owner != null)
        {
            var owner = GetComponentInParent<ItemRenderable>();
            if (owner == null || owner.Pointer != Owner.Pointer || owner.ItemId != OwnerItem)
            {
                RLog.Msg($"[{ModMain.ModName}] A reused '{name}' left the {ForestItemsModule.Find(ItemId)?.Title} slot, its model was removed.");
                Strip();
            }

            return;
        }

        if (Temporary && Time.time > Until)
        {
            Strip();
            return;
        }

        if (Time.frameCount % 5 != 0)
        {
            return;
        }

        var item = ForestItemsModule.Find(ItemId);
        if (item == null)
        {
            return;
        }

        var dressed = false;
        foreach (var renderable in GetComponentsInChildren<ItemRenderable>(true))
        {
            if (item.Sized <= 0f && renderable._cachedLoadedObject != null)
            {
                Dress(renderable._cachedLoadedObject.transform, item);
                dressed = true;
            }
        }

        if (!dressed)
        {
            Dress(transform, item);
        }
    }

    private void TurnToCamera(Transform face)
    {
        var camera = LocalPlayer.MainCamTr;
        if (camera == null)
        {
            return;
        }

        if (!_centered)
        {
            var bounds = new Bounds(face.position, Vector3.zero);
            var first = true;
            foreach (var renderer in face.GetComponentsInChildren<Renderer>(true))
            {
                if (first)
                {
                    bounds = renderer.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            _faceCenter = face.InverseTransformPoint(bounds.center);
            _centered = true;
        }

        var center = face.TransformPoint(_faceCenter);
        var toCamera = camera.position - center;
        if (toCamera.sqrMagnitude < 0.0001f)
        {
            return;
        }

        face.rotation = Quaternion.LookRotation(toCamera, camera.up) * Quaternion.Inverse(Quaternion.LookRotation(Front, Up));
        face.position += center - face.TransformPoint(_faceCenter);
    }

    internal static void Dress(Transform target, ForestItem item)
    {
        Transform? model = null;
        foreach (var child in target.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == ForestAssets.ModelName)
            {
                model = child;
                break;
            }
        }

        if (model == null)
        {
            var attached = ForestItemsModule.AttachTo(target, item, false);
            if (item.Sized > 0f && attached != null && Described.Add(target.name))
            {
                RLog.Msg($"[{ModMain.ModName}] {item.Title} model on '{target.name}' at {target.position}: {Describe(target)}");
            }

            return;
        }


        foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.forceRenderingOff && !renderer.transform.IsChildOf(model) && (renderer.TryCast<MeshRenderer>() != null || renderer.TryCast<SkinnedMeshRenderer>() != null))
            {
                renderer.forceRenderingOff = true;
            }
        }
    }
}

internal sealed class ForestItem
{
    internal int Id;
    internal string Title = "";
    internal string Description = "";
    internal int Template;
    internal string Object = "";
    internal string[] Skip = Array.Empty<string>();
    internal string[] Force = Array.Empty<string>();
    internal (int Id, int Count)[] Recipe = Array.Empty<(int, int)>();
    internal (int Id, int Count)[][] Alternates = Array.Empty<(int, int)[]>();
    internal string Animation = ItemTools.CraftAnimations.HerbMix;
    internal float Damage = 1f;
    internal float Speed = 1f;
    internal float Block = 1f;
    internal float Scale = 1f;
    internal Vector3 Turn;
    internal int MaxAmount;
    internal int Result;
    internal bool IsSpear => Template == ItemTools.Identifiers.CraftedSpear;
    internal bool Throwable;
    internal int[] Holds = Array.Empty<int>();
    internal int Capacity;
    internal float Sized;
    internal bool OwnIcon;
    internal float HeldSized;
    internal int Max;
    internal bool NoShadow;
    internal Vector3 Front;
    internal Vector3 Up;

    internal bool IsBag => Holds.Length > 0;
    internal ItemData? Data;
    internal readonly List<CraftingRecipe?> CraftingRecipes = new();
    internal CraftingRecipe? Disassembly;

    internal IEnumerable<(int Id, int Count)[]> AllRecipes()
    {
        if (Recipe.Length > 0)
        {
            yield return Recipe;
        }

        foreach (var alternate in Alternates)
        {
            yield return alternate;
        }
    }

    internal string Key => Skip.Length == 0 ? $"Item{Id}_{Object}" : $"Item{Id}_{Object}_no_{string.Join("_", Skip).Replace(" ", "")}";
}

internal sealed class ForestItemsModule : IModule
{
    internal const int UpgradedRockId = 7720;
    internal const int UpgradedSpearId = 7721;
    internal const int IncendiarySpearId = 7722;
    internal const int HeadBombId = 7723;
    internal const int TennisRacketId = 7724;
    internal const int RabbitHideId = 7726;
    internal const int QuiverId = 7727;
    internal const int StickBagId = 7728;
    internal const int RockBagId = 7729;
    internal const int SmallRockBagId = 7730;
    internal const int SpearBagId = 7731;
    internal const int BerryPouchId = 7732;
    internal const int FurBootsId = 7733;
    internal const int EmptyIncendiarySpearId = 7734;
    internal const int ClimbingAxeId = 7735;
    private const int PrefabIdBase = 7710720;
    private const string DataFile = "globalgamemanagers.assets";
    private const int IngredientTemplateId = 449;
    private const int ResultTemplateId = 455;
    private const float ScanInterval = 1f;

    private static readonly int HeldItemIdParam = Animator.StringToHash("RightHandHeldItemId");
    private static readonly int HeldItemIdFloatParam = Animator.StringToHash("RightHandHeldItemIdFloat");

    internal static readonly ForestItem[] Items =
    {
        new()
        {
            Throwable = true, Id = UpgradedRockId, Title = "Upgraded Rock", Template = ItemTools.Identifiers.Rock, Object = "RockHeldUpgraded", Force = new[] { "cloth" },
            Description = "A rock wrapped in cloth for a better grip. Hits harder and blocks better than a plain rock.",
            Recipe = new[] { (ItemTools.Identifiers.Rock, 1), (ItemTools.Identifiers.Cloth, 1) }, Animation = ItemTools.CraftAnimations.CraftedClub,
            Damage = 1.6f, Block = 0.6f
        },
        new()
        {
            Throwable = true, Turn = new Vector3(180f, 0f, 0f), Id = UpgradedSpearId, Title = "Upgraded Spear", Template = ItemTools.Identifiers.CraftedSpear, Object = "spearHeldUpgraded", Skip = new[] { "IncendiaryUpgrade" },
            Description = "A crafted spear reinforced with bone and cloth. Stabs and flies harder than a crafted spear.",
            Recipe = new[] { (ItemTools.Identifiers.CraftedSpear, 1), (ItemTools.Identifiers.Cloth, 2), (ItemTools.Identifiers.Bone, 3) }, Animation = ItemTools.CraftAnimations.CraftedSpear,
            Damage = 1.5f
        },
        new()
        {
            Throwable = true, Turn = new Vector3(180f, 0f, 0f), Id = IncendiarySpearId, Title = "Incendiary Spear", Template = ItemTools.Identifiers.CraftedSpear, Object = "spearHeldUpgraded", Force = new[] { "IncendiaryUpgrade" },
            Description = "An upgraded spear with a booze bottle and a cloth wick tied to it.",
            Recipe = new[] { (UpgradedSpearId, 1), (ItemTools.Identifiers.Molotov, 1) },
            Alternates = new[] { new[] { (UpgradedSpearId, 1), (ItemTools.Identifiers.Cloth, 1), (ItemTools.Identifiers.VodkaBottle, 1) } }, Animation = ItemTools.CraftAnimations.CraftedSpear,
            Damage = 1.5f
        },
        new()
        {
            Throwable = true, Turn = new Vector3(180f, 0f, 0f), Id = EmptyIncendiarySpearId, Title = "Incendiary Spear (Empty)", Template = ItemTools.Identifiers.CraftedSpear, Object = "spearHeldUpgraded",
            Skip = new[] { "Bottle_Low", "Sticker", "Cloth_Low" }, Force = new[] { "IncendiaryUpgrade" },
            Description = "An incendiary spear whose bottle broke. Combine it with a molotov, or with cloth and a vodka bottle, to make it incendiary again.",
            Recipe = new[] { (EmptyIncendiarySpearId, 1), (ItemTools.Identifiers.Molotov, 1) }, Result = IncendiarySpearId,
            Alternates = new[] { new[] { (EmptyIncendiarySpearId, 1), (ItemTools.Identifiers.Cloth, 1), (ItemTools.Identifiers.VodkaBottle, 1) } }, Animation = ItemTools.CraftAnimations.CraftedSpear,
            Damage = 1.5f
        },
        new()
        {
            Sized = 0.3f, HeldSized = 0.35f, Max = 1, NoShadow = true, Front = new Vector3(0f, 1f, -1f), Up = new Vector3(0f, -1f, -1f), OwnIcon = true, Id = HeadBombId, Title = "Head Bomb", Template = ItemTools.Identifiers.Grenade, Object = "HeadBombHeld", Skip = new[] { "Bomb_", "Crafted_Bomb" },
            Description = "A severed head packed with a bomb. Throw it like a grenade.",
            Recipe = new[] { (ItemTools.Identifiers.SeveredHead, 1), (ItemTools.Identifiers.TimeBomb, 1) }, Animation = ItemTools.CraftAnimations.TimeBomb
        },
        new()
        {
            OwnIcon = true, Id = TennisRacketId, Title = "Tennis Racket", Template = ItemTools.Identifiers.CraftedClub, Object = "TennisRacketHeld",
            Description = "A tennis racket. Swings very fast and barely hurts anything.",
            Damage = 0.25f, Speed = 2.5f
        },
        new()
        {
            OwnIcon = true, Id = ClimbingAxeId, Title = "Climbing Axe", Template = ItemTools.Identifiers.CraftedClub, Object = "AxeClimbingHeld",
            Skip = new[] { "collide", "BillBoardPickUp", "BillBoardSheen" }, Scale = 0.5f,
            Description = "A climbing axe. Left click a steep rock or cliff to latch on, W and S to climb, A and D to move sideways, Space to let go. It cannot be used as a weapon."
        },
        new()
        {
            Id = RabbitHideId, Title = "Rabbit Hide", Template = ItemTools.Identifiers.DeerHide, Object = "RabbitSkin",
            Description = "A soft rabbit hide. Used to craft the quiver, bags, the berry pouch and fur boots.",
            Scale = 0.6f
        },
        new()
        {
            Id = QuiverId, Title = "Quiver", Template = ItemTools.Identifiers.DeerHide, Object = "Quiver", Skip = new[] { "Arrows_Inv" },
            Description = "A rabbit hide quiver. Applied when crafted: carry up to 100 arrows instead of 20.",
            Recipe = new[] { (RabbitHideId, 3), (ItemTools.Identifiers.Rope, 1) }, MaxAmount = 1, Scale = 0.8f, Holds = new[] { ItemTools.Identifiers.CraftedArrow }, Capacity = 100
        },
        new()
        {
            Id = StickBagId, Title = "Stick Bag", Template = ItemTools.Identifiers.DeerHide, Object = "StickBagk_Inv",
            Description = "A bag for sticks. Applied when crafted: carry up to 30 sticks instead of 20.",
            Recipe = new[] { (RabbitHideId, 1), (ItemTools.Identifiers.Rope, 2), (ItemTools.Identifiers.Cloth, 3) }, MaxAmount = 1, Scale = 0.6f, Holds = new[] { ItemTools.Identifiers.Stick }, Capacity = 30
        },
        new()
        {
            Id = RockBagId, Title = "Rock Bag", Template = ItemTools.Identifiers.DeerHide, Object = "RockBag_Inv",
            Description = "A bag for rocks. Applied when crafted: carry up to 20 rocks instead of 10.",
            Recipe = new[] { (ItemTools.Identifiers.DeerHide, 1), (ItemTools.Identifiers.Rope, 3), (ItemTools.Identifiers.Cloth, 1) }, MaxAmount = 1, Scale = 0.6f, Holds = new[] { ItemTools.Identifiers.Rock }, Capacity = 20
        },
        new()
        {
            Id = SmallRockBagId, Title = "Small Rock Bag", Template = ItemTools.Identifiers.DeerHide, Object = "RockBag_Inv",
            Description = "A small bag for small rocks. Applied when crafted: carry up to 50 small rocks instead of 30.",
            Recipe = new[] { (RabbitHideId, 1), (ItemTools.Identifiers.Rope, 1) }, MaxAmount = 1, Scale = 0.4f, Holds = new[] { ItemTools.Identifiers.SmallRock }, Capacity = 50
        },
        new()
        {
            Id = SpearBagId, Title = "Spear Bag", Template = ItemTools.Identifiers.DeerHide, Object = "SpearBag",
            Description = "A long bag for spears. Applied when crafted: carry 5 more spears.",
            Recipe = new[] { (ItemTools.Identifiers.DeerHide, 3), (ItemTools.Identifiers.Cloth, 2), (ItemTools.Identifiers.Bone, 3) }, MaxAmount = 1, Scale = 0.6f, Holds = new[] { ItemTools.Identifiers.CraftedSpear }, Capacity = 5
        },
        new()
        {
            Id = BerryPouchId, Title = "Berry Pouch", Template = ItemTools.Identifiers.DeerHide, Object = "Pouch",
            Description = "A rabbit hide pouch. Applied when crafted: carry up to 40 of each kind of berry instead of 20.",
            Recipe = new[] { (RabbitHideId, 2) }, MaxAmount = 1, Scale = 0.5f,
            Holds = new[] { ItemTools.Identifiers.Blueberries, ItemTools.Identifiers.Twinberries, ItemTools.Identifiers.Salmonberries, ItemTools.Identifiers.Snowberries }, Capacity = 40
        },
        new()
        {
            Id = FurBootsId, Title = "Rabbit Fur Boots", Template = ItemTools.Identifiers.DeerHide, Object = "Inv_RabbitFurBoots",
            Description = "Warm boots made of rabbit fur.",
            Recipe = new[] { (RabbitHideId, 3), (ItemTools.Identifiers.Rope, 3) }, MaxAmount = 1, Scale = 0.6f
        }
    };

    private static Transform? _store;
    private static bool _registered;
    private static bool _noticeDismissed;
    private static InventoryProps? _hookedProps;
    private static float _nextScan;
    private static float _traceUntil;
    private static readonly HashSet<int> RaisedItems = new();
    internal static readonly Dictionary<string, int> ProjectileOwners = new();
    private static readonly Dictionary<IntPtr, string> RecipeTitles = new();
    private static readonly HashSet<int> LimitLogged = new();

    private static readonly Dictionary<int, int> BaseMaxes = new();
    private static readonly HashSet<int> AppliedBags = new();
    private static readonly Dictionary<int, (string? Key, string Title, string Plural, string Shown, string ShownPlural)> OriginalTitles = new();
    private static bool _bagsChecked;
    private static string _lastTrace = "";
    private static GUIStyle? _noticeStyle;

    public string Name => "The Forest Items";

    public bool Enabled => Settings.Forest.Enabled.Value && _registered;

    internal static bool Registered => _registered;

    public void Install(HarmonyLib.Harmony harmony)
    {
        ClassInjector.RegisterTypeInIl2Cpp<ForestPickupVisual>();
        ClassInjector.RegisterTypeInIl2Cpp<ForestModelKeeper>();
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(CraftingSystem), nameof(CraftingSystem.HasSatisfiedRecipeWithCurrentIngredients)), postfix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(RecipePostfix)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(CraftingSystem), "CraftResultingItems"), postfix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(CraftedPostfix)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(Sons.UI.CraftingRecipeView), nameof(Sons.UI.CraftingRecipeView.Initialize)), postfix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(RecipeViewPostfix)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(HudGui), nameof(HudGui.ShowInventoryItemInfo)), postfix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(ItemInfoPostfix)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.GetMaxAmountOf)), postfix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(MaxAmountPostfix)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.HasRoomFor)), postfix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(HasRoomPostfix)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.GetAvailableSpaceForItem)), postfix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(SpacePostfix)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(GatherablePickup), nameof(GatherablePickup.OnGatheringCompleteCallback)), prefix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(RabbitSkinningPrefix)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(InventoryLayoutItemGroup), nameof(InventoryLayoutItemGroup.OnInteractWithItem)), prefix: new HarmonyLib.HarmonyMethod(typeof(ForestItemsModule), nameof(BootsInteractPrefix)));
        GlobalEvents.OnGUI.Subscribe(DrawNotice);
        try
        {
            ForestBehaviours.Install(harmony);
            ForestClimbing.Install(harmony);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] The Forest item behaviour hooks failed: {exception}");
        }
    }

    public void OnGameStart(string modFolder)
    {
        if (!_registered)
        {
            return;
        }

        try
        {
            var props = LocalPlayer.Inventory.InventoryProps;
            var slots = new List<string>();
            foreach (var item in Items)
            {
                if (item.Data == null)
                {
                    continue;
                }

                AddPropDefinition(props, item);
                if (!item.IsBag && AddInventoryGroup(item))
                {
                    slots.Add(item.Title);
                }
            }

            if (_hookedProps != props)
            {
                props.RegisterOnHeldItemInitialized((Il2CppSystem.Action<GameObject, InventoryProps.PropDefinition, ItemInstance>)new Action<GameObject, InventoryProps.PropDefinition, ItemInstance>(OnHeldItemInitialized));
                _hookedProps = props;
            }

            var crafting = SetupCrafting();
            RLog.Msg($"[{ModMain.ModName}] The Forest items ready. New inventory slots: {(slots.Count == 0 ? "none" : string.Join(", ", slots))}. Crafting: {crafting}.");
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] The Forest items setup failed: {exception}");
        }
    }

    public void OnSceneChanged(bool inGame)
    {
        if (ModMain.AtTitle)
        {
            OriginalLayout.Clear();
            AddedSlots.Clear();
            _packedLayout = null;
        }

        ForestBehaviours.OnSceneChanged();
        ForestClimbing.Reset();
        foreach (var id in new List<int>(OriginalTitles.Keys))
        {
            TagItem(id, null);
        }

        AppliedBags.Clear();
        RaisedItems.Clear();
        foreach (var (id, max) in BaseMaxes)
        {
            ItemDatabaseManager.ItemById(id)._maxAmount = max;
        }

        BaseMaxes.Clear();
        LimitLogged.Clear();
        _bagsChecked = false;
    }

    public void Update()
    {
        var right = LocalPlayer.Inventory.RightHandItem;
        var rightId = right != null ? right._itemID : 0;
        var animator = LocalPlayer.Animator;
        if (animator != null)
        {
            Trace(animator.GetInteger(HeldItemIdParam), rightId);
        }

        ForestBehaviours.Update(rightId);
        ForestClimbing.Update(rightId);
        if (Time.time < _nextScan)
        {
            return;
        }

        _nextScan = Time.time + ScanInterval;
        ApplyCapacity();
        ForestBehaviours.Slow();
    }

    private static void Trace(int raw, int rightId)
    {
        if (Find(rightId) != null)
        {
            _traceUntil = Time.time + 15f;
        }

        if (Time.time > _traceUntil)
        {
            return;
        }

        var active = new List<string>();
        foreach (var identifier in LocalPlayer.Transform.GetComponentsInChildren<HeldItemIdentifier>(false))
        {
            active.Add($"{identifier._itemId}:{identifier.name}");
        }

        var state = $"right hand {rightId} x{(rightId != 0 ? LocalPlayer.Inventory.AmountOf(rightId) : 0)}, animator item {raw}, empty {LocalPlayer.Inventory.IsRightHandEmpty()}, active held [{string.Join(", ", active)}]";
        if (state != _lastTrace)
        {
            _lastTrace = state;
            RLog.Msg($"[{ModMain.ModName}] Held trace: {state}.");
        }
    }

    internal static ForestItem? Find(int id) => id >= UpgradedRockId && id <= ClimbingAxeId ? Array.Find(Items, item => item.Id == id && item.Data != null) : null;

    internal static void TryRegister()
    {
        if (_registered || !Settings.Forest.Enabled.Value || !ForestAssets.Available)
        {
            return;
        }

        var cache = ItemDatabaseManager._itemsCache;
        if (ItemDatabaseManager._instance == null || cache == null || !cache.ContainsKey(ItemTools.Identifiers.DeerHide) || cache.ContainsKey(UpgradedRockId))
        {
            return;
        }

        _registered = true;
        _store = new GameObject($"{ModMain.ModName}_ForestPrefabs").transform;
        _store.gameObject.SetActive(false);
        Object.DontDestroyOnLoad(_store.gameObject);
        var done = new List<string>();
        for (var i = 0; i < Items.Length; i++)
        {
            var item = Items[i];
            try
            {
                if (Register(item, PrefabIdBase + i))
                {
                    done.Add($"{item.Title} ({item.Id})");
                }
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModMain.ModName}] Could not register the {item.Title}: {exception}");
            }
        }

        var ingredients = new HashSet<int>();
        foreach (var item in Items)
        {
            if (item.Data == null)
            {
                continue;
            }

            foreach (var recipe in item.AllRecipes())
            {
                foreach (var (id, _) in recipe)
                {
                    ingredients.Add(id);
                }
            }

            if (CanDisassemble(item))
            {
                ingredients.Add(item.Id);
            }
        }

        foreach (var item in Items)
        {
            if (item.Data != null && !ingredients.Contains(item.Id))
            {
                item.Data._type &= ~Types.CraftingMaterial;
                if (item.Data._uiData._rightClick == ItemUiData.RightClickCommands.Combine)
                {
                    item.Data._uiData._rightClick = ItemUiData.RightClickCommands.None;
                }
            }
        }

        ForestAssets.ReleaseExtractor();
        var combinable = new List<string>();
        foreach (var id in ingredients)
        {
            if (!ItemDatabaseManager._itemsCache.ContainsKey(id))
            {
                continue;
            }

            var ingredient = ItemDatabaseManager.ItemById(id);
            ingredient._type |= Types.CraftingMaterial;
            if (ingredient._uiData._rightClick != ItemUiData.RightClickCommands.Combine)
            {
                combinable.Add($"{ingredient._name} ({ingredient._uiData._rightClick})");
                ingredient._uiData._rightClick = ItemUiData.RightClickCommands.Combine;
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Right click set to Combine on: {(combinable.Count == 0 ? "none" : string.Join(", ", combinable))}.");
        RLog.Msg($"[{ModMain.ModName}] Registered The Forest items: {string.Join(", ", done)}.");
    }

    private static bool Register(ForestItem item, int prefabId)
    {
        if (item.NoShadow)
        {
            ForestAssets.NoShadowKeys.Add(item.Key);
        }

        if (ForestAssets.Model(item.Key, DataFile, item.Object, item.Skip, item.Force) == null)
        {
            return false;
        }

        var source = ItemDatabaseManager.ItemById(item.Template);
        var data = Object.Instantiate(source);
        var name = item.Title.Replace(" ", "");
        data.name = name + "ItemData";
        data._id = item.Id;
        data._name = name;
        data._editorName = item.Title;
        data._uiData._itemId = item.Id;
        data._uiData._title = item.Title;
        data._uiData._titlePlural = item.Title.EndsWith("s") ? item.Title : item.Title + "s";
        data._uiData._translationKey = null;
        data._uiData._description = item.Description;
        if (item.Id == FurBootsId)
        {
            data._uiData._leftClick = ItemUiData.LeftClickCommands.wear;
        }

        if (item.OwnIcon)
        {
            var icon = ForestAssets.Icon(item.Key);
            if (icon != null)
            {
                data._uiData._icon = icon;
                data._uiData._outlineIcon = icon;
            }
        }

        data._hasFirstLook = false;
        if (item.Max > 0)
        {
            data._maxAmount = item.Max;
        }

        data._playFirstLookAtBeforeEveryEquip = false;
        if (item.Recipe.Length > 0 && item.Result == 0)
        {
            data._type |= Types.Craftable;
        }

        if (item.MaxAmount > 0)
        {
            data._maxAmount = item.MaxAmount;
        }

        if (item.IsSpear)
        {
            data.AmmoDamageMult = source.AmmoDamageMult * item.Damage;
        }

        var melee = data.MeleeWeaponData;
        if (melee != null && (item.Damage != 1f || item.Speed != 1f || item.Block != 1f))
        {
            melee.Damage *= item.Damage;
            melee.ChargeAttackDamage *= item.Damage;
            melee.GroundSmashDamage *= item.Damage;
            melee.SwingSpeed *= item.Speed;
            melee.SwingSpeedTired *= item.Speed;
            melee.UISwingSpeed *= item.Speed;
            melee.BlockDamagePercent *= item.Block;
        }

        if (data._compatibleAmmo != null)
        {
            foreach (var ammo in data._compatibleAmmo)
            {
                if (ammo._itemId == item.Template)
                {
                    ammo._itemId = item.Id;
                }
            }
        }

        var projectile = data._ammoProperties?.Prefabs?.Default;
        if (projectile != null)
        {
            var thrown = Object.Instantiate(projectile, _store);
            thrown.name = name + "Projectile";
            ProjectileOwners[thrown.name] = item.Id;
            var pickups = 0;
            foreach (var pick in thrown.GetComponentsInChildren<PickUp>(true))
            {
                if (pick._itemId == item.Template)
                {
                    pick._itemId = item.Id;
                    pick._itemDataCached = null;
                    pickups++;
                }
            }

            foreach (var renderable in thrown.GetComponentsInChildren<ItemRenderable>(true))
            {
                if (renderable.ItemId == item.Template)
                {
                    renderable.SetItemId(item.Id);
                }
            }

            thrown.gameObject.AddComponent<ForestPickupVisual>();
            var model = ForestAssets.Attach(thrown, item.Key, item.Scale, item.Turn);
            if (model != null)
            {
                foreach (var renderer in thrown.GetComponentsInChildren<Renderer>(true))
                {
                    if ((renderer.TryCast<MeshRenderer>() != null || renderer.TryCast<SkinnedMeshRenderer>() != null) && !renderer.transform.IsChildOf(model.transform))
                    {
                        renderer.enabled = false;
                    }
                }
            }

            var entity = thrown.GetComponent<BoltEntity>();
            if (entity != null)
            {
                entity._prefabId = prefabId + 100;
                EntityManager.RegisterPrefab(thrown.gameObject, null);
            }

            data._ammoProperties = Object.Instantiate(data._ammoProperties!);
            data._ammoProperties.name = name + "Ammo";
            data._ammoProperties.Prefabs = new ItemPrefabs();
            data._ammoProperties.Prefabs.SetDefault(thrown);
            RLog.Msg($"[{ModMain.ModName}] The thrown {item.Title} uses a copy of '{projectile.name}' ({pickups} pickup(s), {(entity != null ? "networked" : "local")}, {(model != null ? "Forest model attached" : "model left to the item renderer")}).");
        }

        if (data._heldPrefab != null)
        {
            var held = Object.Instantiate(data._heldPrefab, _store);
            held.name = name + "HeldPrefab";
            foreach (var identifier in held.GetComponentsInChildren<HeldItemIdentifier>(true))
            {
                identifier._itemId = item.Id;
            }

            if (item.IsSpear)
            {
                foreach (var hit in held.GetComponentsInChildren<weaponInfo>(true))
                {
                    hit._itemID = item.Id;
                    hit._weaponDamage = data.MeleeWeaponData.Damage;
                }
            }

            foreach (var weapon in held.GetComponentsInChildren<RangedWeapon>(true))
            {
                if (weapon._weaponItemId == item.Template)
                {
                    weapon._weaponItemId = item.Id;
                }

                if (weapon._ammo != null && weapon._ammo._type == item.Template)
                {
                    weapon._ammo._type = item.Id;
                    if (item.IsSpear)
                    {
                        weapon._ammo.SetAmmoProperties(data._ammoProperties);
                    }
                }
            }

            data._heldPrefab = held;
        }

        if (data._pickupPrefab != null)
        {
            var pickup = Object.Instantiate(data._pickupPrefab, _store);
            pickup.name = name + "Pickup";
            var pick = pickup.GetComponent<PickUp>();
            pick._itemId = item.Id;
            pick._itemDataCached = null;
            pickup.gameObject.AddComponent<ForestPickupVisual>();
            var entity = pickup.GetComponent<BoltEntity>();
            if (entity != null)
            {
                entity._prefabId = prefabId;
                EntityManager.RegisterPrefab(pickup.gameObject, null);
            }

            data._pickupPrefab = pickup;
        }

        ItemTools.RegisterItem(data, true);
        item.Data = data;
        return true;
    }

    internal static GameObject? AttachTo(Transform target, ForestItem item, bool held)
    {
        Transform? surface = null;
        if (!held && item.Id == TennisRacketId)
        {
            var pickup = target.GetComponentInParent<ForestPickupVisual>();
            if (pickup != null && pickup.transform.parent != null && pickup.transform.parent.name.StartsWith("WorldGolfCart", StringComparison.Ordinal))
            {
                surface = pickup.transform;
            }
        }

        var model = held && item.HeldSized > 0f ? ForestAssets.AttachSized(target, item.Key, item.HeldSized, item.Turn)
            : !held && item.Sized > 0f ? ForestAssets.AttachSized(target, item.Key, item.Sized, item.Turn)
            : ForestAssets.Attach(target, item.Key, item.Scale, item.Turn, surface);
        if (!held && model != null && item.Id is TennisRacketId or ClimbingAxeId or FurBootsId)
        {
            var group = target.GetComponentInParent<InventoryLayoutItemGroup>(true);
            if (group != null && group._itemId == item.Id)
            {
                if (item.Id == FurBootsId)
                {
                    ForestAssets.StandBootsOnMat(model.transform, group.transform, item.Key);
                }
                else
                {
                    ForestAssets.LayToolOnMat(model.transform, group.transform, item.Key, item.Id == ClimbingAxeId);
                }
            }
        }

        if (model != null && item.NoShadow)
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
        if (held && item.HeldSized > 0f && model != null)
        {
            var keeper = target.GetComponent<ForestModelKeeper>() ?? target.gameObject.AddComponent<ForestModelKeeper>();
            keeper.ItemId = item.Id;
            keeper.Face = model.transform;
            keeper.Front = item.Front;
            keeper.Up = item.Up;
            RLog.Msg($"[{ModMain.ModName}] Held {item.Title} shown {item.HeldSized:F2} m big, turned to face the camera.");
            return model;
        }

        var owner = target.GetComponentInParent<ItemRenderable>();
        if (model != null && owner != null && target.GetComponent<ForestModelKeeper>() == null)
        {
            var guard = target.gameObject.AddComponent<ForestModelKeeper>();
            guard.ItemId = item.Id;
            guard.Owner = owner;
            guard.OwnerItem = owner.ItemId;
        }

        return model;
    }

    private static void AttachLoaded(Transform loaded, ForestItem item, bool held)
    {
        try
        {
            if (loaded != null)
            {
                AttachTo(loaded, item, held);
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not dress a loaded {item.Title} model: {exception}");
        }
    }

    internal static void Watch(GameObject root, int id, bool held = false)
    {
        var item = Find(id);
        if (item == null || (!held && item.Sized > 0f && root.GetComponent<ForestModelKeeper>() != null))
        {
            return;
        }

        foreach (var renderable in root.GetComponentsInChildren<ItemRenderable>(true))
        {
            renderable.AddOnRenderableLoadedListener((UnityAction<Transform>)new Action<Transform>(loaded => AttachLoaded(loaded, item, held)), true);
            if (renderable.IsObjectLoaded && renderable._cachedLoadedObject != null)
            {
                AttachTo(renderable._cachedLoadedObject.transform, item, held);
            }
        }
    }

    private static void OnHeldItemInitialized(GameObject held, InventoryProps.PropDefinition definition, ItemInstance itemInstance)
    {
        if (!SessionSync.Active)
        {
            return;
        }

        var item = itemInstance != null ? Find(itemInstance._itemID) : null;
        if (held != null && item != null)
        {
            Watch(held, item.Id, true);
            if (item.IsSpear)
            {
                var data = item.Data!;
                foreach (var hit in held.GetComponentsInChildren<weaponInfo>(true))
                {
                    hit._itemID = item.Id;
                    hit._itemData = data;
                    hit._meleeWeaponData = data.MeleeWeaponData;
                    hit.SetItemInstance(itemInstance);
                }
            }

            foreach (var weapon in held.GetComponentsInChildren<RangedWeapon>(true))
            {
                var before = $"weapon {weapon._weaponItemId}, ammo {(weapon._ammo != null ? weapon._ammo._type : -1)}";
                weapon._weaponItemId = item.Id;
                if (weapon._ammo != null && weapon._ammo._type == item.Template)
                {
                    weapon._ammo._type = item.Id;
                }

                if (item.IsSpear && weapon._ammo != null)
                {
                    var data = item.Data!;
                    weapon._ammo.SetAmmoProperties(data._ammoProperties);
                    RLog.Msg($"[{ModMain.ModName}] {item.Title} stab {data.MeleeWeaponData.Damage}, throw {data._ammoProperties.ProjectileInfo.muzzleDamage} x {weapon.GetProjectileDamageMultiplier()}.");
                }

                RLog.Msg($"[{ModMain.ModName}] Held {item.Title} throw set up ({before} before).");
            }
        }
    }

    private static void AddPropDefinition(InventoryProps props, ForestItem item)
    {
        InventoryProps.PropDefinition? source = null;
        foreach (var definition in props._propDefinitions)
        {
            if (definition._itemId == item.Id)
            {
                return;
            }

            if (definition._itemId == item.Template)
            {
                source = definition;
            }
        }

        if (source != null)
        {
            props._propDefinitions.Add(new InventoryProps.PropDefinition { _heldLocator = source._heldLocator, _itemId = item.Id });
        }
    }

    private static Transform? _packedLayout;
    private static readonly List<(Transform Slot, Vector3 Position, Vector3 Scale)> OriginalLayout = new();
    private static readonly List<GameObject> AddedSlots = new();

    internal static void DisableInventory()
    {
        foreach (var (slot, position, scale) in OriginalLayout)
        {
            if (slot != null)
            {
                slot.localPosition = position;
                slot.localScale = scale;
            }
        }

        foreach (var slot in AddedSlots)
        {
            if (slot != null)
            {
                slot.SetActive(false);
            }
        }

        if (_registered && LocalPlayer.IsInWorld && GameState.CraftingSystem != null)
        {
            var recipes = GameState.CraftingSystem._recipeDatabase._recipes;
            foreach (var item in Items)
            {
                foreach (var recipe in item.CraftingRecipes)
                {
                    if (recipe != null)
                    {
                        recipes.Remove(recipe);
                    }
                }
            }
        }
    }

    internal static void PositionOnMat(Transform slot, int id)
    {
        AddedSlots.Add(slot.gameObject);
        if (id == HeadBombId)
        {
            slot.localPosition += new Vector3(0.098f, 0f, 0.098f);
            return;
        }

        var layout = slot.parent;
        if (_packedLayout != layout)
        {
            foreach (var group in layout.GetComponentsInChildren<InventoryLayoutItemGroup>(true))
            {
                var tool = group.transform;
                if (tool.parent != layout || tool == slot)
                {
                    continue;
                }

                var (toolX, toolZ, toolScale) = group.name switch
                {
                    "CraftedSpearLayoutGroup" => (0.985f, 1.61f, 0.59f),
                    "TorchLayoutGroup" => (1.355f, 1.54f, 0.80f),
                    "CraftedAxeLayoutGroup" => (1.395f, 1.75f, 0.80f),
                    "CraftedClubLayoutGroup" => (1.45f, 1.56f, 0.78f),
                    "FireAxeLayoutGroup" => (1.625f, 1.66f, 0.78f),
                    "ModernAxeLayoutGroup" => (1.687f, 1.50f, 0.79f),
                    "PickaxeLayoutGroup" => (1.766f, 1.44f, 0.71f),
                    "GolfPutterLayoutGroup" => (1.85f, 1.61f, 0.71f),
                    "KatanaLayoutGroup" => (1.905f, 1.45f, 0.78f),
                    "ShovelLayoutGroup" => (1.97f, 1.75f, 0.72f),
                    _ => (0f, 0f, 0f)
                };
                if (toolScale > 0f)
                {
                    OriginalLayout.Add((tool, tool.localPosition, tool.localScale));
                    tool.localPosition = new Vector3(toolX, 0.025f, toolZ);
                    tool.localScale = Vector3.one * toolScale;
                }
            }

            _packedLayout = layout;
        }

        var (x, z, scale) = id switch
        {
            UpgradedSpearId => (1.075f, 1.61f, 0.59f),
            IncendiarySpearId => (1.17f, 1.61f, 0.59f),
            EmptyIncendiarySpearId => (1.27f, 1.61f, 0.59f),
            TennisRacketId => (1.369f, 1.071f, 0.55f),
            BruteClubModule.ClubId => (1.54f, 1.56f, 0.76f),
            ClimbingAxeId => (1.465f, 1.16f, 0.67f),
            UpgradedRockId => (1.70f, 1.16f, 0.62f),
            RabbitHideId => (1.90f, 1.16f, 0.71f),
            FurBootsId => (1.062f, 1.065f, 1.05f),
            HeadTrophyModule.FrogHeadId => (1.625f, 0.985f, 1f),
            HeadTrophyModule.TurtleHeadId => (1.735f, 0.985f, 1f),
            HeadTrophyModule.SharkHeadId => (1.88f, 0.99f, 0.43f),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
        if (id is TennisRacketId or ClimbingAxeId)
        {
            slot.localRotation = Quaternion.Euler(0f, -90f, 0f);
        }

        var height = id switch
        {
            TennisRacketId or ClimbingAxeId or FurBootsId => 0.008f,
            _ => z < 1.1f ? 0.06f : 0.025f
        };
        slot.localPosition = new Vector3(x, height, z);
        slot.localScale = Vector3.one * scale;
    }

    private static bool AddInventoryGroup(ForestItem item)
    {
        if (ItemTools.GetInventoryLayoutItemGroup(item.Id) != null)
        {
            return false;
        }

        var template = ItemTools.GetInventoryLayoutItemGroup(item.Template);
        if (template == null)
        {
            RLog.Warning($"[{ModMain.ModName}] No inventory slot to copy for the {item.Title}, it will not show in the inventory.");
            return false;
        }

        var wasActive = template.gameObject.activeSelf;
        template.gameObject.SetActive(false);
        var copy = Object.Instantiate(template.gameObject, template.transform.parent);
        template.gameObject.SetActive(wasActive);
        copy.name = item.Title.Replace(" ", "") + "LayoutGroup";
        PositionOnMat(copy.transform, item.Id);

        var group = copy.GetComponent<InventoryLayoutItemGroup>();
        group._itemId = item.Id;
        group._startDisabled = false;
        copy.AddComponent<ForestModelKeeper>().ItemId = item.Id;
        Watch(copy, item.Id);
        copy.SetActive(true);
        return true;
    }

    private static string SetupCrafting()
    {
        var created = new List<string>();
        var ingredients = new HashSet<int>();
        foreach (var item in Items)
        {
            if (item.Data == null)
            {
                continue;
            }

            foreach (var recipe in item.AllRecipes())
            {
                foreach (var (id, _) in recipe)
                {
                    ingredients.Add(id);
                }
            }

            if (CanDisassemble(item))
            {
                ingredients.Add(item.Id);
            }
        }

        var slot = 0;
        foreach (var id in ingredients)
        {
            if (ItemTools.GetIngredientLayoutItemGroup(id) == null && CreateIngredientGroup(id, slot++))
            {
                created.Add($"{ItemDatabaseManager.ItemById(id)._name} ingredient");
            }
        }

        var recipes = GameState.CraftingSystem._recipeDatabase._recipes;
        foreach (var item in Items)
        {
            if (item.Data == null || item.Recipe.Length == 0)
            {
                continue;
            }

            var result = item.Result != 0 ? Find(item.Result) : item;
            if (result == null)
            {
                continue;
            }

            if (ItemTools.GetCraftingResultLayoutItemGroup(result.Id) == null && CreateResultGroup(result.Id))
            {
                created.Add($"{result.Title} result");
            }

            var index = 0;
            foreach (var ingredientsOfRecipe in item.AllRecipes())
            {
                if (item.CraftingRecipes.Count <= index)
                {
                    item.CraftingRecipes.Add(null);
                }

                var existing = item.CraftingRecipes[index];
                if (existing == null || !recipes.Contains(existing))
                {
                    var recipe = new ItemTools.RecipeBuilder();
                    foreach (var (id, count) in ingredientsOfRecipe)
                    {
                        recipe.AddIngredient(id, count);
                    }

                    item.CraftingRecipes[index] = recipe.AddResult(result.Id).Animation(item.Animation).BuildAndAdd();
                    RecipeTitles[item.CraftingRecipes[index]!.Pointer] = result.Title;
                }

                index++;
            }

            if (!CanDisassemble(item) || item.Disassembly != null)
            {
                continue;
            }

            var reverse = new ItemTools.RecipeBuilder().AddIngredient(item.Id, 1);
            foreach (var (id, _) in item.Recipe)
            {
                if (ItemTools.GetCraftingResultLayoutItemGroup(id) == null && CreateResultGroup(id))
                {
                    created.Add($"{ItemDatabaseManager.ItemById(id)._name} result");
                }

                reverse.AddResult(id);
            }

            item.Disassembly = reverse.Animation(item.Animation).BuildAndAdd();
            recipes.Remove(item.Disassembly);
        }

        return created.Count == 0 ? "recipes added" : "recipes added, created " + string.Join(", ", created);
    }

    private static void RecipePostfix(CraftingSystem __instance, ref bool __result, ref CraftingRecipe recipeOut)
    {
        var onMat = new Dictionary<int, int>();
        foreach (var group in __instance._ingredientLayoutItemGroups)
        {
            var count = __instance.GetIngredientCount(group._itemId);
            if (count > 0)
            {
                onMat[group._itemId] = count;
            }
        }

        if (onMat.Count == 0)
        {
            return;
        }

        var database = __instance._recipeDatabase._recipes;
        var best = __result ? recipeOut : null;
        var bestSize = best != null ? best._ingredients.Count : 0;
        foreach (var item in Items)
        {
            var own = new List<CraftingRecipe?>(item.CraftingRecipes) { item.Disassembly };
            foreach (var recipe in own)
            {
                if (recipe == null || recipe._ingredients.Count <= bestSize || (recipe != item.Disassembly && !database.Contains(recipe)) || !Satisfied(recipe, onMat))
                {
                    continue;
                }

                best = recipe;
                bestSize = recipe._ingredients.Count;
            }
        }

        if (best != null && best != recipeOut)
        {
            recipeOut = best;
            __result = true;
        }

        if (!__result || recipeOut == null)
        {
            return;
        }

        var makesMolotov = false;
        foreach (var result in recipeOut._resultingItems)
        {
            makesMolotov |= result.Id == ItemTools.Identifiers.Molotov;
        }

        if (!makesMolotov)
        {
            return;
        }

        foreach (var id in onMat.Keys)
        {
            var used = false;
            foreach (var ingredient in recipeOut._ingredients)
            {
                used |= ingredient.ItemId == id;
            }

            if (!used)
            {
                __result = false;
                recipeOut = null!;
                return;
            }
        }
    }

    private static void RecipeViewPostfix(Sons.UI.CraftingRecipeView __instance, CraftingRecipe recipe)
    {
        if (recipe == null)
        {
            return;
        }


        if (__instance._recipeName != null && RecipeTitles.TryGetValue(recipe.Pointer, out var title))
        {
            __instance._recipeName.text = title;
        }
    }

    private static bool BootsInteractPrefix(InventoryLayoutItemGroup __instance, UnityEngine.InputSystem.InputAction.CallbackContext context)
    {
        if (__instance._itemId != FurBootsId)
        {
            return true;
        }

        if (context.performed && SessionSync.Active && Settings.Forest.Enabled.Value && HudGui._instance?.GetHoveredItemInstance()?._itemID == FurBootsId)
        {
            ForestBehaviours.ToggleBoots();
            ShowBootsAction(HudGui._instance);
        }

        return false;
    }

    private static void ShowBootsAction(HudGui hud)
    {
        var view = hud._inventoryItemInfoView;
        view._leftClickIcon.SetActive(true);
        view._leftClickText.text = ForestBehaviours.BootsOn ? "Take off" : "Wear";
    }

    private static void ItemInfoPostfix(HudGui __instance, ItemInstance itemInstance)
    {
        if (itemInstance?._itemID == FurBootsId && __instance._inventoryItemInfoView != null)
        {
            ShowBootsAction(__instance);
            return;
        }

        var title = __instance._inventoryItemInfoView?._title;
        if (itemInstance == null || title == null || !OriginalTitles.ContainsKey(itemInstance._itemID))
        {
            return;
        }

        title.text = ItemDatabaseManager.ItemById(itemInstance._itemID)._uiData._title;
        title.gameObject.SetActive(true);
    }

    private static int BagLimit(int itemId) => RaisedItems.Contains(itemId) ? ItemDatabaseManager.ItemById(itemId)._maxAmount : 0;

    private static void LogLimit(int itemId, string check, int gameValue, int bagValue)
    {
        if (LimitLogged.Add(itemId))
        {
            RLog.Msg($"[{ModMain.ModName}] The game's {check} limited {ItemDatabaseManager.ItemById(itemId)._name} to {gameValue}; the bag raises it to {bagValue}.");
        }
    }

    private static void MaxAmountPostfix(int itemId, ref int __result)
    {
        var limit = BagLimit(itemId);
        if (__result < limit)
        {
            LogLimit(itemId, "GetMaxAmountOf", __result, limit);
            __result = limit;
        }
    }

    private static void HasRoomPostfix(int itemId, int amount, ref bool __result)
    {
        var limit = BagLimit(itemId);
        if (!__result && limit > 0 && LocalPlayer.Inventory.AmountOf(itemId) + amount <= limit)
        {
            LogLimit(itemId, "HasRoomFor", LocalPlayer.Inventory.AmountOf(itemId), limit);
            __result = true;
        }
    }

    private static void SpacePostfix(int itemId, ref int __result)
    {
        var space = BagLimit(itemId) - LocalPlayer.Inventory.AmountOf(itemId);
        if (__result < space)
        {
            LogLimit(itemId, "GetAvailableSpaceForItem", __result, space);
            __result = space;
        }
    }

    private static void CraftedPostfix(CraftingRecipe recipe)
    {
        var item = Array.Find(Items, entry => entry.Disassembly != null && entry.Disassembly == recipe);
        if (item == null)
        {
            return;
        }

        var extra = new List<string>();
        foreach (var (id, count) in item.Recipe)
        {
            if (count > 1 && LocalPlayer.Inventory.AddItem(id, count - 1, true))
            {
                extra.Add($"{count - 1}x {ItemDatabaseManager.ItemById(id)._name}");
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Took apart the {item.Title}{(extra.Count == 0 ? "" : ", extra " + string.Join(", ", extra))}.");
    }

    private static bool Satisfied(CraftingRecipe recipe, Dictionary<int, int> onMat)
    {
        foreach (var ingredient in recipe._ingredients)
        {
            if (!onMat.TryGetValue(ingredient.ItemId, out var count) || count < ingredient.Count)
            {
                return false;
            }
        }

        return true;
    }

    private static bool CanDisassemble(ForestItem item) => item.Data != null && !item.IsBag && item.Result == 0 && item.Recipe.Length > 0;

    private static bool CreateIngredientGroup(int itemId, int slot)
    {
        var template = ItemTools.GetIngredientLayoutItemGroup(IngredientTemplateId);
        var source = ItemTools.GetInventoryLayoutItemGroup(itemId)?.GetComponentInChildren<ItemRenderable>(true);
        if (template == null || source == null)
        {
            RLog.Warning($"[{ModMain.ModName}] Could not create a crafting mat slot for item {itemId}.");
            return false;
        }

        var copy = Object.Instantiate(template.gameObject, template.transform.parent);
        copy.name = $"Forest{itemId}IngredientLayoutGroup";
        copy.GetComponent<IngredientLayoutItemGroup>()._itemId = itemId;
        copy.transform.localPosition = template.transform.localPosition + new Vector3(0.08f * (slot + 1), 0f, 0f);
        foreach (var renderable in copy.GetComponentsInChildren<ItemRenderable>(true))
        {
            renderable._baseRenderable = source._baseRenderable;
            renderable.SetItemId(itemId);
        }

        if (Find(itemId) != null)
        {
            copy.AddComponent<ForestModelKeeper>().ItemId = itemId;
        }

        Watch(copy, itemId);

        return true;
    }

    private static bool CreateResultGroup(int id)
    {
        var item = Find(id);
        var template = ItemTools.GetCraftingResultLayoutItemGroup(ResultTemplateId);
        var source = ItemTools.GetInventoryLayoutItemGroup(item != null && item.IsBag ? item.Template : id)?.GetComponentInChildren<ItemRenderable>(true);
        if (template == null || source == null)
        {
            RLog.Warning($"[{ModMain.ModName}] Could not create a crafting result for item {id}.");
            return false;
        }

        var copy = Object.Instantiate(template.gameObject, template.transform.parent);
        copy.name = $"Forest{id}ResultLayoutGroup";
        copy.GetComponent<CraftingResultLayoutItemGroup>()._itemId = id;
        foreach (var tag in copy.GetComponentsInChildren<ItemLocatorTag>(true))
        {
            tag._itemId = id;
            tag._name = ItemDatabaseManager.ItemById(id)._name;
        }

        foreach (var renderable in copy.GetComponentsInChildren<ItemRenderable>(true))
        {
            renderable._baseRenderable = source._baseRenderable;
            renderable.SetItemId(id);
        }

        if (item != null && !item.IsBag)
        {
            copy.AddComponent<ForestModelKeeper>().ItemId = id;
            Watch(copy, id);
        }

        return true;
    }

    private static void ApplyCapacity()
    {
        var inventory = LocalPlayer.Inventory;
        var manager = inventory._itemInstanceManager;
        if (manager == null || manager._itemsMap == null)
        {
            return;
        }

        var recipes = GameState.CraftingSystem._recipeDatabase._recipes;
        foreach (var bag in Items)
        {
            if (bag.Data == null || !bag.IsBag)
            {
                continue;
            }

            var owned = inventory.AmountOf(bag.Id) > 0;
            if (owned != AppliedBags.Contains(bag.Id))
            {
                if (owned)
                {
                    AppliedBags.Add(bag.Id);
                    if (_bagsChecked)
                    {
                        SonsTools.ShowMessage($"{bag.Title} applied!", 4f);
                    }
                }
                else
                {
                    AppliedBags.Remove(bag.Id);
                }

                foreach (var held in bag.Holds)
                {
                    TagItem(held, owned ? bag.Title : null);
                }

                foreach (var recipe in bag.CraftingRecipes)
                {
                    if (recipe == null)
                    {
                        continue;
                    }

                    if (owned)
                    {
                        recipes.Remove(recipe);
                    }
                    else if (!recipes.Contains(recipe))
                    {
                        recipes.Add(recipe);
                    }
                }
            }

            foreach (var held in bag.Holds)
            {
                var data = ItemDatabaseManager.ItemById(held);
                if (!BaseMaxes.TryGetValue(held, out var baseMax))
                {
                    baseMax = data._maxAmount;
                    BaseMaxes[held] = baseMax;
                }

                var target = owned ? (baseMax < bag.Capacity ? bag.Capacity : baseMax + bag.Capacity) : baseMax;
                if (data._maxAmount != target)
                {
                    data._maxAmount = target;
                    RLog.Msg($"[{ModMain.ModName}] {data._name} can now be carried up to {target} (normally {baseMax}).");
                }

                var current = manager._itemsMap.ContainsKey(held) ? manager._itemsMap[held].MaxCount : -1;
                if ((owned || RaisedItems.Contains(held)) && current != target)
                {
                    manager.SetItemMaxCount(held, target);
                    if (owned)
                    {
                        RaisedItems.Add(held);
                    }
                    else
                    {
                        RaisedItems.Remove(held);
                    }

                    RLog.Msg($"[{ModMain.ModName}] {bag.Title} {(owned ? "raises" : "returns")} item {held} max from {current} to {target} (item data max {baseMax}).");
                }
            }
        }

        _bagsChecked = true;
    }

    private static void TagItem(int itemId, string? bagTitle)
    {
        var ui = ItemDatabaseManager.ItemById(itemId)._uiData;
        if (!OriginalTitles.TryGetValue(itemId, out var original))
        {
            if (bagTitle == null)
            {
                return;
            }

            original = (ui._translationKey, ui._title, ui._titlePlural, ui.GetTitleLocalized(), ui.GetTitlePluralLocalized());
            OriginalTitles[itemId] = original;
        }

        if (bagTitle == null)
        {
            ui._translationKey = original.Key;
            ui._title = original.Title;
            ui._titlePlural = original.Plural;
            OriginalTitles.Remove(itemId);
            return;
        }

        ui._translationKey = null;
        ui._title = $"{original.Shown} ({bagTitle} equipped)";
        ui._titlePlural = $"{original.ShownPlural} ({bagTitle} equipped)";
    }

    private static void RabbitSkinningPrefix(GatherablePickup __instance)
    {
        if (!_registered || !Settings.Forest.Enabled.Value)
        {
            return;
        }

        var rabbit = __instance.GetComponentInParent<VailActor>();
        if (rabbit == null || rabbit.TypeId != VailActorTypeId.Rabbit || rabbit._skinningPickup != __instance.gameObject)
        {
            return;
        }

        var hide = Find(RabbitHideId)?.Data;
        if (hide == null)
        {
            RLog.Warning($"[{ModMain.ModName}] Rabbit skinned but Rabbit Hide is not registered.");
            return;
        }

        var anchor = __instance.transform;
        try
        {
            var pickup = GameTools.SpawnPickup(hide, anchor.position + Vector3.up * 0.15f, anchor.rotation, Vector3.up);
            if (pickup == null)
            {
                RLog.Warning($"[{ModMain.ModName}] Could not spawn Rabbit Hide at {anchor.position}.");
                return;
            }

            RLog.Msg($"[{ModMain.ModName}] Rabbit skinned: dropped one Rabbit Hide at {anchor.position}.");
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not spawn Rabbit Hide: {exception}");
        }
    }

    private static void DrawNotice()
    {
        if (!ModMain.AtTitle || ForestAssets.Available || _noticeDismissed || Settings.Forest.ShownMissingWarning.Value || !Settings.Forest.Enabled.Value)
        {
            return;
        }

        _noticeStyle ??= new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 15, alignment = TextAnchor.UpperLeft, normal = { textColor = new Color(0.86f, 0.84f, 0.78f) } };
        var width = Mathf.Min(560f, Screen.width * 0.5f);
        var box = new Rect(Screen.width - width - 28f, Screen.height - 178f, width, 150f);
        var previous = GUI.color;
        GUI.color = new Color(0.05f, 0.05f, 0.05f, 0.82f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = previous;
        GUI.Label(new Rect(box.x + 16f, box.y + 12f, box.width - 32f, 96f), "The Forest installation was not detected. The Forest-ported items are disabled, while all other features of More Than Little Things remain active.\nInstall The Forest on Steam or place its TheForest_Data folder in Mods\\MoreThanLittleThings\\ to enable them.", _noticeStyle);
        if (GUI.Button(new Rect(box.xMax - 106f, box.yMax - 40f, 90f, 28f), "OK"))
        {
            _noticeDismissed = true;
            Settings.Forest.ShownMissingWarning.Value = true;
            ConfigSystem.Save();
        }
    }
}

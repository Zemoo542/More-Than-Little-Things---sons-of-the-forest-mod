using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using Sons.Player;
using SonsSdk;
using SonsSdk.Networking;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed class ClubVisual : MonoBehaviour
{
    public ClubVisual(IntPtr pointer) : base(pointer)
    {
    }

    private void Start()
    {
        var pickup = GetComponent<PickUp>();
        var inventory = GetComponent<InventoryLayoutItemGroup>();
        var id = pickup != null ? pickup._itemId : inventory != null ? inventory._itemId : BruteClubModule.ClubId;
        if (id == BruteClubModule.ClubId)
        {
            BruteClubModule.Watch(gameObject);
        }
    }
}

internal sealed class BruteClubModule : IModule
{
    internal const int ClubId = 7713;
    private const int CraftedClubId = 477;
    private const int ClubPrefabId = 7710703;
    private const string ModelName = "MoreThanLittleThings_BruteClubModel";
    private static readonly string[] ClubWords = { "club", "weapon", "mace", "cudgel" };
    private static Transform? _store;
    private static Mesh? _mesh;
    private static Material[]? _materials;
    private static bool _registered;
    private static bool _modelSearched;
    private static InventoryProps? _hookedProps;

    public string Name => "Brute Club";

    public bool Enabled => Settings.BruteClub.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        ClassInjector.RegisterTypeInIl2Cpp<ClubVisual>();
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
            AddPropDefinition(props);
            AddInventoryGroup();
            if (_hookedProps != props)
            {
                props.RegisterOnHeldItemInitialized((Il2CppSystem.Action<GameObject, InventoryProps.PropDefinition, ItemInstance>)new Action<GameObject, InventoryProps.PropDefinition, ItemInstance>(OnHeldItemInitialized));
                _hookedProps = props;
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Brute club setup failed: {exception}");
        }
    }

    public void OnSceneChanged(bool inGame)
    {
    }

    public void Update()
    {
    }

    internal static bool UsesClubAnimation(int id) => id switch
    {
        ClubId => _registered && Settings.BruteClub.Enabled.Value,
        ForestItemsModule.TennisRacketId or ForestItemsModule.ClimbingAxeId =>
            ForestItemsModule.Registered && Settings.Forest.Enabled.Value,
        _ => false
    };

    private static readonly int HeldId = Animator.StringToHash("RightHandHeldItemId");
    private static readonly int HeldFloat = Animator.StringToHash("RightHandHeldItemIdFloat");

    internal static void SyncClubAnimation()
    {
        var animator = LocalPlayer.Animator;
        if (animator == null)
        {
            return;
        }
        var id = animator.GetInteger(HeldId);
        if (UsesClubAnimation(id))
        {
            animator.SetInteger(HeldId, CraftedClubId);
            animator.SetFloat(HeldFloat, CraftedClubId);
        }
        else if (id == CraftedClubId && UsesClubAnimation((int)animator.GetFloat(HeldFloat)))
        {
            animator.SetFloat(HeldFloat, CraftedClubId);
        }
    }

    internal static void TryRegister()
    {
        if (_registered || !Settings.BruteClub.Enabled.Value)
        {
            return;
        }

        var cache = ItemDatabaseManager._itemsCache;
        if (ItemDatabaseManager._instance == null || cache == null || !cache.ContainsKey(CraftedClubId) || cache.ContainsKey(ClubId))
        {
            return;
        }

        try
        {
            _store = new GameObject($"{ModMain.ModName}_ClubPrefabs").transform;
            _store.gameObject.SetActive(false);
            Object.DontDestroyOnLoad(_store.gameObject);

            var item = Object.Instantiate(ItemDatabaseManager.ItemById(CraftedClubId));
            item.name = "BruteClubItemData";
            item._id = ClubId;
            item._name = "BruteClub";
            item._editorName = "Brute Club";
            item._uiData._itemId = ClubId;
            item._uiData._title = "Brute Club";
            item._uiData._titlePlural = "Brute Clubs";
            item._uiData._translationKey = null;
            item._uiData._description = "A heavy club taken from a brute cannibal. Hits harder and blocks far better than a crafted club, but swings slower.";
            item._hasFirstLook = false;
            item._playFirstLookAtBeforeEveryEquip = false;

            var melee = item.MeleeWeaponData;
            if (melee != null)
            {
                melee.Damage *= 1.3f;
                melee.ChargeAttackDamage *= 1.3f;
                melee.GroundSmashDamage *= 1.3f;
                melee.SwingSpeed *= 0.9f;
                melee.SwingSpeedTired *= 0.9f;
                melee.UISwingSpeed *= 0.9f;
                melee.BlockDamagePercent *= 0.5f;
                RLog.Msg($"[{ModMain.ModName}] Brute club stats: damage {melee.Damage:F1}, swing speed {melee.SwingSpeed:F2}, block passes {melee.BlockDamagePercent:F2} of the damage.");
            }

            var held = Object.Instantiate(item._heldPrefab, _store);
            held.name = "BruteClubHeldPrefab";
            foreach (var identifier in held.GetComponentsInChildren<HeldItemIdentifier>(true))
            {
                identifier._itemId = ClubId;
            }

            item._heldPrefab = held;
            var pickup = Object.Instantiate(item._pickupPrefab, _store);
            pickup.name = "BruteClubPickup";
            var pick = pickup.GetComponent<PickUp>();
            pick._itemId = ClubId;
            pick._itemDataCached = null;
            pickup.gameObject.AddComponent<ClubVisual>();
            var entity = pickup.GetComponent<BoltEntity>();
            if (entity != null)
            {
                entity._prefabId = ClubPrefabId;
                EntityManager.RegisterPrefab(pickup.gameObject, null);
            }

            item._pickupPrefab = pickup;
            ItemTools.RegisterItem(item, true);
            _registered = true;
            RLog.Msg($"[{ModMain.ModName}] Registered the Brute Club as item {ClubId}.");
        }
        catch (Exception exception)
        {
            Settings.BruteClub.Enabled.Value = false;
            RLog.Error($"[{ModMain.ModName}] Brute club registration failed, it is off for this session: {exception}");
        }
    }

    internal static void Watch(GameObject root)
    {
        foreach (var renderable in root.GetComponentsInChildren<ItemRenderable>(true))
        {
            renderable.AddOnRenderableLoadedListener((UnityAction<Transform>)new Action<Transform>(Swap), true);
            if (renderable.IsObjectLoaded && renderable._cachedLoadedObject != null)
            {
                Swap(renderable._cachedLoadedObject.transform);
            }
        }
    }

    private static void OnHeldItemInitialized(GameObject held, InventoryProps.PropDefinition definition, ItemInstance itemInstance)
    {
        if (!SessionSync.Active)
        {
            return;
        }

        if (held != null && itemInstance != null && itemInstance._itemID == ClubId)
        {
            Watch(held);
        }
    }

    private static void AddPropDefinition(InventoryProps props)
    {
        InventoryProps.PropDefinition? source = null;
        foreach (var definition in props._propDefinitions)
        {
            if (definition._itemId == ClubId)
            {
                return;
            }

            if (definition._itemId == CraftedClubId)
            {
                source = definition;
            }
        }

        if (source == null)
        {
            RLog.Warning($"[{ModMain.ModName}] No held locator for the crafted club, the brute club cannot be held.");
            return;
        }

        props._propDefinitions.Add(new InventoryProps.PropDefinition { _heldLocator = source._heldLocator, _itemId = ClubId });
    }

    private static void AddInventoryGroup()
    {
        if (ItemTools.GetInventoryLayoutItemGroup(ClubId) != null)
        {
            return;
        }

        var template = ItemTools.GetInventoryLayoutItemGroup(CraftedClubId);
        if (template == null)
        {
            RLog.Warning($"[{ModMain.ModName}] No inventory slot for the crafted club, the brute club will not show in the inventory.");
            return;
        }

        var wasActive = template.gameObject.activeSelf;
        template.gameObject.SetActive(false);
        var copy = Object.Instantiate(template.gameObject, template.transform.parent);
        template.gameObject.SetActive(wasActive);
        copy.name = "BruteClubLayoutGroup";
        ForestItemsModule.PositionOnMat(copy.transform, ClubId);
        var group = copy.GetComponent<InventoryLayoutItemGroup>();
        group._itemId = ClubId;
        group._startDisabled = false;
        copy.AddComponent<ClubVisual>();
        copy.SetActive(true);
    }

    private static MeshRenderer? FindClubRenderer(Component root)
    {
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var name = renderer.name.ToLowerInvariant();
            if (Array.Exists(ClubWords, word => name.Contains(word)) && renderer.GetComponent<MeshFilter>()?.sharedMesh != null)
            {
                return renderer;
            }
        }

        return null;
    }

    private static bool FindModel()
    {
        if (_mesh != null)
        {
            return true;
        }

        if (_modelSearched)
        {
            return false;
        }

        var heavy = ActorTools.GetPrefab(VailActorTypeId.HeavyMale);
        if (heavy == null)
        {
            return false;
        }

        _modelSearched = true;
        var club = FindClubRenderer(heavy);
        if (club == null)
        {
            var names = new List<string>();
            foreach (var renderer in heavy.GetComponentsInChildren<MeshRenderer>(true))
            {
                names.Add(renderer.name);
            }

            RLog.Warning($"[{ModMain.ModName}] No club mesh found on the brute cannibal, the brute club looks like a crafted club. Mesh renderers: {string.Join(", ", names)}.");
            return false;
        }

        _mesh = club.GetComponent<MeshFilter>().sharedMesh;
        _materials = club.sharedMaterials;
        RLog.Msg($"[{ModMain.ModName}] Brute club model taken from '{club.name}' ({_mesh.name}).");
        return true;
    }

    private static void Swap(Transform loaded)
    {
        if (loaded == null || !FindModel())
        {
            return;
        }

        MeshFilter? source = null;
        foreach (var renderer in loaded.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name == ModelName)
            {
                return;
            }

            renderer.forceRenderingOff = true;
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null && (source == null || filter.sharedMesh.bounds.size.sqrMagnitude > source.sharedMesh.bounds.size.sqrMagnitude))
            {
                source = filter;
            }
        }

        if (source == null)
        {
            return;
        }

        var target = source.sharedMesh.bounds;
        var club = _mesh!.bounds;
        var targetAxis = LongestAxis(target.size);
        var clubAxis = LongestAxis(club.size);
        var turn = Quaternion.FromToRotation(clubAxis, targetAxis);
        var scale = Max(target.size) * 1.15f / Mathf.Max(Max(club.size), 0.0001f);
        var model = new GameObject(ModelName);
        model.layer = source.gameObject.layer;
        model.transform.SetParent(source.transform, false);
        model.transform.localRotation = turn;
        model.transform.localScale = Vector3.one * scale;
        model.transform.localPosition = target.center - turn * (club.center * scale);
        model.AddComponent<MeshFilter>().sharedMesh = _mesh;
        model.AddComponent<MeshRenderer>().sharedMaterials = _materials;
    }

    internal static bool IsClub(Mesh mesh)
    {
        return _registered && Settings.BruteClub.Enabled.Value &&
            (mesh.name.Contains("HeavyEnemyClub", StringComparison.OrdinalIgnoreCase) || (FindModel() && mesh == _mesh));
    }

    private static Vector3 LongestAxis(Vector3 size) => size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;

    private static float Max(Vector3 size) => Mathf.Max(size.x, Mathf.Max(size.y, size.z));
}

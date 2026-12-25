using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using RedLoader;
using RedLoader.Utils;
using Sons.Ai.Vail;
using Sons.Characters;
using Sons.Gameplay;
using Sons.Gameplay.GrabBag;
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

internal sealed class HeadVisual : MonoBehaviour
{
    public HeadVisual(IntPtr pointer) : base(pointer)
    {
    }

    private void Start()
    {
        var pickup = GetComponent<PickUp>();
        var inventory = GetComponent<InventoryLayoutItemGroup>();
        var world = GetComponent<InWorldLayoutItemGroup>();
        var bag = GetComponent<GrabBagLayoutItemGroup>();
        var id = pickup != null ? pickup._itemId : inventory != null ? inventory._itemId : world != null ? world._itemId : bag != null ? bag._itemId : 0;
        if (HeadTrophyModule.IsHead(id))
        {
            HeadTrophyModule.Watch(gameObject, id);
        }
    }
}

internal sealed class HeadTrophyModule : IModule
{
    internal const int FrogHeadId = 7710;
    internal const int SharkHeadId = 7711;
    internal const int TurtleHeadId = 7712;
    private const int SquirrelHeadId = 647;
    private const int DeerHeadId = 651;
    private const string ModelName = "MoreThanLittleThings_HeadModel";
    private static readonly int HeldItemIdParam = Animator.StringToHash("RightHandHeldItemId");
    private static readonly int HeldItemIdFloatParam = Animator.StringToHash("RightHandHeldItemIdFloat");

    private sealed class HeadKind
    {
        public int Id;
        public int SourceId;
        public string Title = string.Empty;
        public string Description = string.Empty;
        public int PrefabId;
        public GameObject? Pickup;
        public string File = string.Empty;
        public string SourceMesh = string.Empty;
        public bool TurnOffMount;
        public bool FitToMount;
        public Mesh? Mesh;
        public Material[]? Materials;
        public GameObject? Puppet;
        public Bounds PuppetBounds;
        public bool BuildFailed;
    }

    private static readonly HeadKind[] Kinds =
    {
        new() { Id = FrogHeadId, SourceId = SquirrelHeadId, Title = "Frog Head", Description = "The head of a frog. It can be mounted on an animal head trophy.", PrefabId = 7710700, File = "FrogHead.bin", SourceMesh = "SquirrelHeadTrophieAMeshLOD0", TurnOffMount = true },
        new() { Id = SharkHeadId, SourceId = DeerHeadId, Title = "Shark Head", Description = "The head of a shark. It can be mounted on an animal head trophy.", PrefabId = 7710701, File = "SharkHead.bin", SourceMesh = "HeadTrophyDeerAMeshLOD0" },
        new() { Id = TurtleHeadId, SourceId = SquirrelHeadId, Title = "Turtle Head", Description = "The head of a turtle. It can be mounted on an animal head trophy.", PrefabId = 7710702, SourceMesh = "SquirrelHeadTrophieAMeshLOD0", FitToMount = true }
    };

    private static readonly List<(Transform Loaded, int Id)> Pending = new();
    private static Transform? _store;
    private static InventoryProps? _hookedProps;
    private static bool _registered;
    private static readonly HashSet<string> LoggedSwaps = new();
    private static readonly Dictionary<IntPtr, Material[]> ModelMaterials = new();
    private static float _nextRetry;

    public string Name => "Head Trophies";

    public bool Enabled => Settings.Frogs.Heads.Value;

    internal static bool IsHead(int id) => Array.Exists(Kinds, kind => kind.Id == id);

    internal static string TitleFor(int id) => Array.Find(Kinds, kind => kind.Id == id)?.Title ?? $"item {id}";

    internal static GameObject? PickupFor(int id) => _registered && Settings.Frogs.Heads.Value ? Array.Find(Kinds, kind => kind.Id == id)?.Pickup : null;

    public void Install(HarmonyLib.Harmony harmony)
    {
        ClassInjector.RegisterTypeInIl2Cpp<HeadVisual>();
        harmony.Patch(AccessTools.Method(typeof(ItemStorageHookPoint), nameof(ItemStorageHookPoint.Awake)),
            prefix: new HarmonyMethod(typeof(HeadTrophyModule), nameof(HookPointPrefix)));
        harmony.Patch(AccessTools.Method(typeof(GrabBagController), nameof(GrabBagController.Open)),
            prefix: new HarmonyMethod(typeof(HeadTrophyModule), nameof(GrabBagOpenPrefix)));
        harmony.Patch(AccessTools.Method(typeof(GrabBagLayoutItem), nameof(GrabBagLayoutItem.GrayOutRenderable)),
            postfix: new HarmonyMethod(typeof(HeadTrophyModule), nameof(GrayOutPostfix)));
    }

    public void OnGameStart(string modFolder)
    {
        if (!_registered || !Settings.Frogs.Heads.Value)
        {
            return;
        }

        try
        {
            var props = LocalPlayer.Inventory.InventoryProps;
            foreach (var kind in Kinds)
            {
                AddPropDefinition(props, kind);
                AddInventoryGroup(kind);
            }

            if (_hookedProps != props)
            {
                props.RegisterOnHeldItemInitialized((Il2CppSystem.Action<GameObject, InventoryProps.PropDefinition, ItemInstance>)new Action<GameObject, InventoryProps.PropDefinition, ItemInstance>(OnHeldItemInitialized));
                _hookedProps = props;
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Head trophy setup failed: {exception}");
        }
    }

    public void OnSceneChanged(bool inGame)
    {
        Pending.Clear();
    }

    public void Update()
    {
        UseSourceAnimations();
        if (Pending.Count == 0 || Time.time < _nextRetry)
        {
            return;
        }

        _nextRetry = Time.time + 2f;
        foreach (var (loaded, id) in Pending.ToArray())
        {
            Pending.Remove((loaded, id));
            if (loaded != null)
            {
                Swap(loaded, id);
            }
        }
    }

    internal static void TryRegister()
    {
        if (!Settings.Frogs.Heads.Value)
        {
            return;
        }

        var cache = ItemDatabaseManager._itemsCache;
        if (ItemDatabaseManager._instance == null || cache == null || !cache.ContainsKey(SquirrelHeadId) || !cache.ContainsKey(DeerHeadId) || Array.TrueForAll(Kinds, kind => cache.ContainsKey(kind.Id)))
        {
            return;
        }

        try
        {
            if (_store == null)
            {
                _store = new GameObject($"{ModMain.ModName}_HeadPrefabs").transform;
                _store.gameObject.SetActive(false);
                Object.DontDestroyOnLoad(_store.gameObject);
            }

            foreach (var kind in Kinds)
            {
                if (!cache.ContainsKey(kind.Id))
                {
                    Register(kind);
                }
            }

            _registered = true;
            RLog.Msg($"[{ModMain.ModName}] Registered head items: {string.Join(", ", Array.ConvertAll(Kinds, kind => $"{kind.Id} ({kind.Title})"))}.");
        }
        catch (Exception exception)
        {
            Settings.Frogs.Heads.Value = false;
            RLog.Error($"[{ModMain.ModName}] Head item registration failed, frog and shark heads are off for this session: {exception}");
        }
    }

    private static void Register(HeadKind kind)
    {
        var item = Object.Instantiate(ItemDatabaseManager.ItemById(kind.SourceId));
        item.name = $"{kind.Title.Replace(" ", string.Empty)}ItemData";
        item._id = kind.Id;
        item._name = kind.Title.Replace(" ", string.Empty);
        item._editorName = kind.Title;
        item._uiData._itemId = kind.Id;
        item._uiData._title = kind.Title;
        item._uiData._titlePlural = kind.Title + "s";
        item._uiData._translationKey = null;
        item._uiData._description = kind.Description;
        RLog.Msg($"[{ModMain.ModName}] Source item {kind.SourceId}: first look {item._hasFirstLook}, every equip {item._playFirstLookAtBeforeEveryEquip}, prevent equip from inventory {item._preventEquipFromInventoryView}, slot {item._equipmentSlot}, both hands {item._requiresBothHands}.");
        item._hasFirstLook = false;
        item._playFirstLookAtBeforeEveryEquip = false;

        var sourceHeld = item._heldPrefab.name;
        var heldPrefab = Object.Instantiate(item._heldPrefab, _store);
        heldPrefab.name = $"{kind.Title.Replace(" ", string.Empty)}HeldPrefab";
        var identifiers = heldPrefab.GetComponentsInChildren<HeldItemIdentifier>(true);
        foreach (var identifier in identifiers)
        {
            identifier._itemId = kind.Id;
        }

        RLog.Msg($"[{ModMain.ModName}] {kind.Title} held prefab copied from '{sourceHeld}' with {identifiers.Length} held identifier(s).");
        item._heldPrefab = heldPrefab;

        var pickup = Object.Instantiate(item._pickupPrefab, _store);
        pickup.name = $"{kind.Title.Replace(" ", string.Empty)}Pickup";
        var pick = pickup.GetComponent<PickUp>();
        pick._itemId = kind.Id;
        pick._itemDataCached = null;
        pickup.gameObject.AddComponent<HeadVisual>();
        var entity = pickup.GetComponent<BoltEntity>();
        if (entity != null)
        {
            entity._prefabId = kind.PrefabId;
            EntityManager.RegisterPrefab(pickup.gameObject, null);
        }

        item._pickupPrefab = pickup;
        kind.Pickup = pickup.gameObject;
        ItemTools.RegisterItem(item, true);
    }

    private static GameObject CopyInactive(GameObject source)
    {
        var wasActive = source.activeSelf;
        source.SetActive(false);
        var copy = Object.Instantiate(source, source.transform.parent);
        source.SetActive(wasActive);
        return copy;
    }

    private static void AddPropDefinition(InventoryProps props, HeadKind kind)
    {
        InventoryProps.PropDefinition? source = null;
        foreach (var definition in props._propDefinitions)
        {
            if (definition._itemId == kind.Id)
            {
                return;
            }

            if (definition._itemId == kind.SourceId)
            {
                source = definition;
            }
        }

        if (source == null)
        {
            RLog.Warning($"[{ModMain.ModName}] No held locator for item {kind.SourceId}, the {kind.Title} cannot be held.");
            return;
        }

        props._propDefinitions.Add(new InventoryProps.PropDefinition { _heldLocator = source._heldLocator, _itemId = kind.Id });
    }

    private static void OnHeldItemInitialized(GameObject held, InventoryProps.PropDefinition definition, ItemInstance itemInstance)
    {
        if (!SessionSync.Active)
        {
            return;
        }

        if (held != null && itemInstance != null && IsHead(itemInstance._itemID))
        {
            RLog.Msg($"[{ModMain.ModName}] Head {itemInstance._itemID} is now held ('{held.name}').");
            Watch(held, itemInstance._itemID);
        }
    }

    private static void UseSourceAnimations()
    {
        var animator = LocalPlayer.Animator;
        if (animator == null)
        {
            return;
        }

        var held = animator.GetInteger(HeldItemIdParam);
        if (IsHead(held))
        {
            var source = Array.Find(Kinds, kind => kind.Id == held)!.SourceId;
            animator.SetInteger(HeldItemIdParam, source);
            animator.SetFloat(HeldItemIdFloatParam, source);
        }
    }

    private static void AddInventoryGroup(HeadKind kind)
    {
        if (ItemTools.GetInventoryLayoutItemGroup(kind.Id) != null)
        {
            return;
        }

        var template = ItemTools.GetInventoryLayoutItemGroup(kind.SourceId);
        if (template == null)
        {
            RLog.Warning($"[{ModMain.ModName}] No inventory slot for item {kind.SourceId}, the {kind.Title} will not show in the inventory.");
            return;
        }

        var copy = CopyInactive(template.gameObject);
        copy.name = $"{kind.Title.Replace(" ", string.Empty)}LayoutGroup";
        ForestItemsModule.PositionOnMat(copy.transform, kind.Id);
        var group = copy.GetComponent<InventoryLayoutItemGroup>();
        group._itemId = kind.Id;
        group._startDisabled = false;
        copy.AddComponent<HeadVisual>();
        copy.SetActive(true);
    }

    private static void HookPointPrefix(ItemStorageHookPoint __instance)
    {
        if (!_registered || !Settings.Frogs.Heads.Value)
        {
            return;
        }

        try
        {
            var groups = __instance._itemLayoutGroups;
            if (groups == null)
            {
                return;
            }

            InWorldLayoutItemGroup? template = null;
            foreach (var group in groups)
            {
                if (group == null)
                {
                    continue;
                }

                if (IsHead(group._itemId))
                {
                    return;
                }

                if (group._itemId == DeerHeadId)
                {
                    template = group;
                }
            }

            if (template == null)
            {
                return;
            }

            foreach (var kind in Kinds)
            {
                var copy = CopyInactive(template.gameObject);
                copy.name = $"{kind.Title.Replace(" ", string.Empty)}TrophyGroup";
                var group = copy.GetComponent<InWorldLayoutItemGroup>();
                group._itemId = kind.Id;
                groups.Add(group);
                copy.AddComponent<HeadVisual>();
                copy.SetActive(template.gameObject.activeSelf);
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Adding heads to a trophy mount failed: {exception}");
        }
    }

    internal static void Watch(GameObject root, int id)
    {
        foreach (var renderable in root.GetComponentsInChildren<ItemRenderable>(true))
        {
            renderable.AddOnRenderableLoadedListener((UnityAction<Transform>)new Action<Transform>(loaded => Swap(loaded, id)), true);
            if (renderable.IsObjectLoaded && renderable._cachedLoadedObject != null)
            {
                Swap(renderable._cachedLoadedObject.transform, id);
            }
            else if (root.GetComponent<GrabBagLayoutItemGroup>() != null && renderable.GetComponentInChildren<MeshRenderer>(true) != null)
            {
                Swap(renderable.transform, id);
            }
        }
    }

    private static void Swap(Transform loaded, int id)
    {
        if (loaded == null)
        {
            return;
        }

        var kind = Array.Find(Kinds, entry => entry.Id == id);
        if (kind == null || kind.BuildFailed)
        {
            return;
        }

        if (kind.Mesh == null && kind.Puppet == null && !BuildModel(kind))
        {
            if (!kind.BuildFailed)
            {
                Pending.Add((loaded, id));
            }

            return;
        }

        MeshRenderer? anchor = null;
        MeshRenderer? lod0 = null;
        var seen = new List<string>();
        foreach (var renderer in loaded.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name == ModelName)
            {
                return;
            }

            renderer.forceRenderingOff = true;
            var meshRenderer = renderer.TryCast<MeshRenderer>();
            var filter = meshRenderer == null ? null : meshRenderer.GetComponent<MeshFilter>();
            var meshName = filter == null || filter.sharedMesh == null ? "-" : filter.sharedMesh.name;
            seen.Add($"{renderer.name}:{meshName}");
            if (meshRenderer != null && anchor == null && meshName == kind.SourceMesh)
            {
                anchor = meshRenderer;
            }

            if (meshRenderer != null && (lod0 == null || renderer.name.Contains("LOD0")))
            {
                lod0 = meshRenderer;
            }
        }

        var onSource = anchor != null;
        anchor ??= lod0;

        if (LoggedSwaps.Add($"{kind.Id}:{loaded.root.name}/{loaded.name}"))
        {
            RLog.Msg($"[{ModMain.ModName}] {kind.Title} on '{loaded.root.name}/{loaded.name}': anchor {(anchor == null ? "none" : anchor.name)}, renderers {string.Join(", ", seen)}.");
        }

        if (anchor == null)
        {
            return;
        }

        GameObject model;
        if (kind.Puppet != null)
        {
            model = Object.Instantiate(kind.Puppet, anchor.transform, false);
            model.name = ModelName;
            foreach (var part in model.GetComponentsInChildren<Transform>(true))
            {
                part.gameObject.layer = anchor.gameObject.layer;
            }
        }
        else
        {
            model = new GameObject(ModelName);
            model.layer = anchor.gameObject.layer;
            model.transform.SetParent(anchor.transform, false);
        }

        if (kind.TurnOffMount && onSource)
        {
            var pivot = new Vector3(0f, 0.011f, -0.0035f);
            var turn = Quaternion.Euler(0f, loaded.GetComponentInParent<GrabBagLayoutItemGroup>() != null ? 90f : 180f, 0f);
            model.transform.localRotation = turn;
            model.transform.localPosition = pivot - turn * pivot;
        }

        if (kind.FitToMount && onSource)
        {
            var source = anchor.GetComponent<MeshFilter>().sharedMesh.bounds;
            var head = kind.Puppet != null ? kind.PuppetBounds : kind.Mesh!.bounds;
            var scale = Mathf.Max(source.size.x, source.size.y, source.size.z) / Mathf.Max(head.size.x, head.size.y, head.size.z, 0.0001f);
            var turn = Quaternion.Euler(0f, loaded.GetComponentInParent<GrabBagLayoutItemGroup>() != null ? 90f : 180f, 0f);
            model.transform.localRotation = turn;
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = source.center - turn * (head.center * scale);
        }

        if (kind.Puppet == null)
        {
            model.AddComponent<MeshFilter>().sharedMesh = kind.Mesh;
            model.AddComponent<MeshRenderer>().sharedMaterials = kind.Materials;
        }
    }

    private static bool BuildModel(HeadKind kind)
    {
        var materials = new List<Material>();
        if (kind.Id == TurtleHeadId)
        {
            return BuildTurtleModel(kind);
        }

        if (kind.Id == FrogHeadId)
        {
            var frog = GameTools.FindLoaded<SimpleFrog>();
            if (frog == null)
            {
                return false;
            }

            foreach (var renderer in frog.GetComponentsInChildren<Renderer>(true))
            {
                var name = renderer.name;
                if (name == "FrogBody" || name == "FrogEyes")
                {
                    materials.Insert(name == "FrogBody" ? 0 : materials.Count, renderer.sharedMaterial);
                }
            }
        }
        else
        {
            var shark = ActorTools.GetPrefab(VailActorTypeId.Shark);
            if (shark == null)
            {
                return false;
            }

            foreach (var renderer in shark.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.name == "C1:SharkBody")
                {
                    materials.Add(renderer.sharedMaterial);
                }
            }
        }

        try
        {
            var path = Path.Combine(LoaderEnvironment.ModsDirectory, ModMain.ModName, "Heads", kind.File);
            using var reader = new BinaryReader(File.OpenRead(path));
            var parts = reader.ReadInt32();
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var submeshes = new List<int[]>();
            for (var part = 0; part < parts; part++)
            {
                var count = reader.ReadInt32();
                var indexCount = reader.ReadInt32();
                var offset = vertices.Count;
                for (var i = 0; i < count; i++)
                {
                    vertices.Add(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                }

                for (var i = 0; i < count; i++)
                {
                    normals.Add(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                }

                for (var i = 0; i < count; i++)
                {
                    uvs.Add(new Vector2(reader.ReadSingle(), reader.ReadSingle()));
                }

                var indices = new int[indexCount];
                for (var i = 0; i < indexCount; i++)
                {
                    indices[i] = reader.ReadInt32() + offset;
                }

                submeshes.Add(indices);
            }

            if (materials.Count < submeshes.Count)
            {
                kind.BuildFailed = true;
                RLog.Warning($"[{ModMain.ModName}] Found {materials.Count} material(s) for the {kind.Title}, it needs {submeshes.Count}.");
                return false;
            }

            var mesh = new Mesh { name = kind.Title.Replace(" ", string.Empty) };
            mesh.SetVertices(vertices.ToArray());
            mesh.SetNormals(normals.ToArray());
            mesh.SetUVs(0, uvs.ToArray());
            mesh.subMeshCount = submeshes.Count;
            for (var i = 0; i < submeshes.Count; i++)
            {
                mesh.SetTriangles(submeshes[i], i);
            }

            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            kind.Mesh = mesh;
            kind.Materials = materials.GetRange(0, submeshes.Count).ToArray();
            RLog.Msg($"[{ModMain.ModName}] Loaded the {kind.Title} model ({vertices.Count} vertices, {submeshes.Count} part(s)).");
            return true;
        }
        catch (Exception exception)
        {
            kind.BuildFailed = true;
            RLog.Error($"[{ModMain.ModName}] Loading the {kind.Title} model failed: {exception}");
            return false;
        }
    }

    private static readonly string[] TurtleHeadBones = { "neck", "head", "jaw", "eye", "mouth", "beak", "tongue" };

    private static bool BuildTurtleModel(HeadKind kind)
    {
        var turtle = ActorTools.GetPrefab(VailActorTypeId.LandTurtle);
        if (turtle == null)
        {
            return false;
        }

        try
        {
            SkinnedMeshRenderer? body = null;
            foreach (var renderer in turtle.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh != null && (body == null || renderer.sharedMesh.vertexCount > body.sharedMesh.vertexCount))
                {
                    body = renderer;
                }
            }

            if (body == null || body.rootBone == null)
            {
                kind.BuildFailed = true;
                RLog.Warning($"[{ModMain.ModName}] No skinned turtle body was found, turtle heads show as squirrel heads.");
                return false;
            }

            var holder = new GameObject($"{ModMain.ModName}_TurtleHeadPuppet");
            holder.SetActive(false);
            Object.DontDestroyOnLoad(holder);
            var puppet = new GameObject(ModelName);
            puppet.transform.SetParent(holder.transform, false);
            var skeleton = SkeletonTop(body, turtle.transform);
            var rig = Object.Instantiate(skeleton.gameObject, puppet.transform);
            rig.name = skeleton.name;
            foreach (var joint in rig.GetComponentsInChildren<Joint>(true))
            {
                Object.DestroyImmediate(joint);
            }

            foreach (var collider in rig.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(collider);
            }

            foreach (var rigidbody in rig.GetComponentsInChildren<Rigidbody>(true))
            {
                Object.DestroyImmediate(rigidbody);
            }

            foreach (var behaviour in rig.GetComponentsInChildren<Behaviour>(true))
            {
                Object.DestroyImmediate(behaviour);
            }

            foreach (var renderer in rig.GetComponentsInChildren<Renderer>(true))
            {
                Object.DestroyImmediate(renderer);
            }

            var byName = new Dictionary<string, Transform>();
            foreach (var part in rig.GetComponentsInChildren<Transform>(true))
            {
                byName.TryAdd(part.name, part);
            }

            var sourceBones = body.bones;
            var bones = new Transform[sourceBones.Length];
            var names = new List<string>();
            for (var i = 0; i < sourceBones.Length; i++)
            {
                var name = sourceBones[i] == null ? "-" : sourceBones[i].name;
                names.Add(name);
                if (!byName.TryGetValue(name, out var mapped))
                {
                    Object.Destroy(holder);
                    kind.BuildFailed = true;
                    RLog.Warning($"[{ModMain.ModName}] Turtle bone '{name}' is outside its skeleton, turtle heads show as squirrel heads.");
                    return false;
                }

                bones[i] = mapped;
            }

            var tops = new List<Transform>();
            foreach (var part in rig.GetComponentsInChildren<Transform>(true))
            {
                if (IsTurtleHeadBone(part) && (part.parent == null || !IsTurtleHeadBone(part.parent)))
                {
                    tops.Add(part);
                }
            }

            if (tops.Count == 0)
            {
                Object.Destroy(holder);
                kind.BuildFailed = true;
                RLog.Warning($"[{ModMain.ModName}] No turtle head bone found, turtle heads show as squirrel heads. Bones: {string.Join(", ", names)}.");
                return false;
            }

            var skin = puppet.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = body.sharedMesh;
            skin.sharedMaterials = body.sharedMaterials;
            skin.bones = bones;
            skin.rootBone = tops[0];
            skin.updateWhenOffscreen = true;

            var neck = tops[0].parent.position;
            var bounds = new Bounds(neck, Vector3.zero);
            foreach (var top in tops)
            {
                foreach (var part in top.GetComponentsInChildren<Transform>(true))
                {
                    bounds.Encapsulate(part.position);
                }

                top.SetParent(puppet.transform, true);
            }

            rig.transform.position = neck;
            rig.transform.localScale = Vector3.zero;
            foreach (var child in new List<Transform>(puppet.GetComponentsInChildren<Transform>(true)))
            {
                if (child.parent == puppet.transform)
                {
                    child.position -= bounds.center;
                }
            }

            var size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) * 1.8f;
            kind.Puppet = puppet;
            kind.PuppetBounds = new Bounds(Vector3.zero, Vector3.one * Mathf.Max(size, 0.02f));
            RLog.Msg($"[{ModMain.ModName}] Built the Turtle Head from the turtle skeleton (head bones: {string.Join(", ", tops.ConvertAll(top => top.name))}, size {size:F2} m).");
            return true;
        }
        catch (Exception exception)
        {
            kind.BuildFailed = true;
            RLog.Error($"[{ModMain.ModName}] Building the turtle head model failed: {exception}");
            return false;
        }
    }

    internal static Transform SkeletonTop(SkinnedMeshRenderer body, Transform actor)
    {
        var top = body.rootBone;
        foreach (var bone in body.bones)
        {
            while (bone != null && !bone.IsChildOf(top) && top.parent != null && top.parent != actor)
            {
                top = top.parent;
            }
        }

        return top;
    }

    private static bool IsTurtleHeadBone(Transform bone)
    {
        var name = bone.name.ToLowerInvariant();
        return Array.Exists(TurtleHeadBones, word => name.Contains(word));
    }

    private static void GrayOutPostfix(GrabBagLayoutItem __instance, bool grayedOut)
    {
        var group = __instance.GetComponentInParent<GrabBagLayoutItemGroup>();
        if (group == null || !IsHead(group._itemId))
        {
            return;
        }

        var models = new List<Transform>();
        foreach (var part in __instance.GetComponentsInChildren<Transform>(true))
        {
            if (part.name == ModelName)
            {
                models.Add(part);
            }
        }

        if (models.Count == 0)
        {
            return;
        }

        Material? gray = null;
        foreach (var renderer in __instance.GetComponentsInChildren<Renderer>(true))
        {
            if (!models.Exists(model => renderer.transform.IsChildOf(model)) && renderer.sharedMaterial != null)
            {
                gray = renderer.sharedMaterial;
                break;
            }
        }

        foreach (var model in models)
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!ModelMaterials.TryGetValue(renderer.Pointer, out var original))
                {
                    original = renderer.sharedMaterials;
                    ModelMaterials[renderer.Pointer] = original;
                }

                if (grayedOut && gray != null)
                {
                    var materials = new Material[original.Length];
                    Array.Fill(materials, gray);
                    renderer.sharedMaterials = materials;
                }
                else
                {
                    renderer.sharedMaterials = original;
                }
            }
        }
    }

    private static void GrabBagOpenPrefix(GrabBagController __instance)
    {
        if (!_registered || !Settings.Frogs.Heads.Value)
        {
            return;
        }

        try
        {
            foreach (var category in __instance._categoryGroups)
            {
                if (category == null || category._categoryType != GrabBagCategory.HeadTrophies)
                {
                    continue;
                }

                var groups = category._layoutItemGroups;
                var templates = new Dictionary<int, GrabBagLayoutItemGroup>();
                var positions = new List<Vector3>();
                foreach (var group in groups)
                {
                    if (group == null)
                    {
                        continue;
                    }

                    if (IsHead(group._itemId))
                    {
                        return;
                    }

                    templates[group._itemId] = group;
                    positions.Add(group.transform.localPosition);
                }

                var added = 0;
                foreach (var kind in Kinds)
                {
                    if (!templates.TryGetValue(kind.SourceId, out var template))
                    {
                        RLog.Warning($"[{ModMain.ModName}] The head trophy grab bag has no item {kind.SourceId} to copy for the {kind.Title}.");
                        continue;
                    }

                    var copy = CopyInactive(template.gameObject);
                    copy.name = $"{kind.Title.Replace(" ", string.Empty)}GrabBagGroup";
                    copy.transform.localPosition = FreeSpot(positions, template.transform.localPosition);
                    positions.Add(copy.transform.localPosition);
                    var group = copy.GetComponent<GrabBagLayoutItemGroup>();
                    group._itemId = kind.Id;
                    groups.Add(group);
                    copy.AddComponent<HeadVisual>();
                    copy.SetActive(template.gameObject.activeSelf);
                    added++;
                }

                RLog.Msg($"[{ModMain.ModName}] Added {added} head(s) to the head trophy grab bag ({groups.Count} slots).");
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Adding heads to the head trophy grab bag failed: {exception}");
        }
    }

    private static Vector3 FreeSpot(List<Vector3> taken, Vector3 near)
    {
        var step = float.MaxValue;
        for (var i = 0; i < taken.Count; i++)
        {
            for (var j = i + 1; j < taken.Count; j++)
            {
                var distance = Vector3.Distance(taken[i], taken[j]);
                if (distance > 0.01f && distance < step)
                {
                    step = distance;
                }
            }
        }

        if (step == float.MaxValue)
        {
            step = 0.1f;
        }

        var directions = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back, Vector3.up, Vector3.down };
        for (var ring = 1; ring <= 4; ring++)
        {
            foreach (var direction in directions)
            {
                var spot = near + direction * step * ring;
                if (taken.TrueForAll(position => Vector3.Distance(position, spot) > step * 0.6f))
                {
                    return spot;
                }
            }
        }

        return near + Vector3.right * step;
    }
}

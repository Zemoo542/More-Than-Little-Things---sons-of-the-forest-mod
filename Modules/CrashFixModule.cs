using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Fields;
using RedLoader;
using SonsSdk;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class CrashFixModule : IModule
{
    private static IDictionary _injectedClasses = null!;
    private static int _bitfieldOffset;
    private static byte _hasReferencesMask;
    private static bool _active;

    public string Name => "Inventory Crash Fix";

    public bool Enabled => _active;

    public void Install(HarmonyLib.Harmony harmony)
    {
        if (!Settings.CrashFix.Enabled.Value)
        {
            return;
        }

        var loaded = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetName().Name ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (loaded.Contains("0InjectedGcFix") || loaded.Contains("InjectedGcFix"))
        {
            RLog.Msg($"[{ModMain.ModName}] InjectedGcFix is installed, its GC fix is used instead of the built-in one.");
        }
        else
        {
            InstallGcFix(harmony);
        }

        if (loaded.Contains("BlueprintPrefabFix"))
        {
            RLog.Msg($"[{ModMain.ModName}] BlueprintPrefabFix is installed, its prefab fix is used instead of the built-in one.");
        }
        else
        {
            _active = true;
            ClassInjector.RegisterTypeInIl2Cpp<SafePrefabEnabler>();
            harmony.Patch(AccessTools.Method(typeof(UnityUtils), nameof(UnityUtils.AsPrefab)),
                prefix: new HarmonyMethod(typeof(CrashFixModule), nameof(AsPrefabPrefix)));
            RLog.Msg($"[{ModMain.ModName}] SonsSdk AsPrefab now uses a GC-safe prefab enabler.");
        }
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void Update()
    {
    }

    public void OnSceneChanged(bool inGame)
    {
    }

    private static bool AsPrefabPrefix(GameObject go, MonoBehaviour[] compsToEnable)
    {
        go.DontDestroyOnLoad();
        SafePrefabEnabler.Attach(go, compsToEnable);
        return false;
    }

    private static void InstallGcFix(HarmonyLib.Harmony harmony)
    {
        ResolveLayout();
        if (!LayoutMatches())
        {
            RLog.Error($"[{ModMain.ModName}] Il2CppClass layout check failed, the GC fix was not applied.");
            return;
        }

        _active = true;
        var fixedCount = FixAll();
        var register = AccessTools.Method(typeof(ClassInjector), nameof(ClassInjector.RegisterTypeInIl2Cpp), new[] { typeof(Type), typeof(RegisterTypeOptions) });
        harmony.Patch(register, postfix: new HarmonyMethod(typeof(CrashFixModule), nameof(RegisterPostfix)));
        RLog.Msg($"[{ModMain.ModName}] Injected classes are now GC-scanned ({fixedCount} already registered, new ones fixed on registration).");
    }

    private static void RegisterPostfix() => FixAll();

    private static void ResolveLayout()
    {
        var interop = typeof(ClassInjector).Assembly;
        const BindingFlags staticFields = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var handler = interop.GetType("Il2CppInterop.Runtime.Runtime.UnityVersionHandler")!.GetField("classStructHandler", staticFields)!.GetValue(null)!;
        var nested = BindingFlags.Public | BindingFlags.NonPublic;
        var classStruct = handler.GetType().GetNestedTypes(nested).First(type => type.Name.StartsWith("Il2CppClass_"));
        var bitfield = classStruct.GetNestedTypes(nested).First(type => type.Name == "Bitfield0");
        _bitfieldOffset = Marshal.OffsetOf(classStruct, "_bitfield0").ToInt32();
        _hasReferencesMask = Convert.ToByte(Enum.Parse(bitfield, "has_references"));
        _injectedClasses = (IDictionary)interop.GetType("Il2CppInterop.Runtime.Injection.InjectorHelpers")!.GetField("s_InjectedClasses", staticFields)!.GetValue(null)!;
    }

    private static bool LayoutMatches()
    {
        var withReferences = Il2CppClassPointerStore<Il2CppSystem.Text.StringBuilder>.NativeClassPtr;
        var withoutReferences = Il2CppClassPointerStore<Il2CppSystem.Object>.NativeClassPtr;
        var expectedWith = IL2CPP.il2cpp_class_has_references(withReferences);
        var expectedWithout = IL2CPP.il2cpp_class_has_references(withoutReferences);
        return expectedWith && !expectedWithout
            && HasReferencesBit(withReferences) == expectedWith
            && HasReferencesBit(withoutReferences) == expectedWithout;
    }

    private static bool HasReferencesBit(IntPtr klass) => (Marshal.ReadByte(klass + _bitfieldOffset) & _hasReferencesMask) != 0;

    private static int FixAll()
    {
        var count = 0;
        foreach (var value in _injectedClasses.Values)
        {
            var klass = (IntPtr)value;
            if (klass == IntPtr.Zero || HasReferencesBit(klass))
            {
                continue;
            }

            Marshal.WriteByte(klass + _bitfieldOffset, (byte)(Marshal.ReadByte(klass + _bitfieldOffset) | _hasReferencesMask));
            count++;
        }

        return count;
    }
}

public class SafePrefabEnabler : MonoBehaviour
{
    private static readonly Dictionary<int, PrefabComponentLocator[]> Registry = new();
    private static int _nextId;

    public Il2CppValueField<int> PrefabId = null!;

    public SafePrefabEnabler(IntPtr ptr) : base(ptr)
    {
    }

    internal static void Attach(GameObject go, MonoBehaviour[] components)
    {
        var locators = new List<PrefabComponentLocator>();
        foreach (var component in components)
        {
            if (component == null)
            {
                continue;
            }

            var locator = PrefabComponentLocator.Create(go.transform, component);
            if (locator == null)
            {
                RLog.Warning($"[{ModMain.ModName}] {component.GetIl2CppType().Name} is not under prefab '{go.name}', it will not be enabled on clones.");
                continue;
            }

            locators.Add(locator);
        }

        var id = ++_nextId;
        Registry[id] = locators.ToArray();
        go.AddComponent<SafePrefabEnabler>().PrefabId.Set(id);
    }

    public void OnEnable()
    {
        if (gameObject.scene.name == "DontDestroyOnLoad")
        {
            return;
        }

        if (!Registry.TryGetValue(PrefabId.Get(), out var locators))
        {
            RLog.Warning($"[{ModMain.ModName}] No prefab data for '{gameObject.name}' (id {PrefabId.Get()}).");
            return;
        }

        foreach (var locator in locators)
        {
            var component = locator.Resolve(transform);
            if (component != null)
            {
                component.enabled = true;
            }
        }

        Destroy(this);
    }
}

internal sealed class PrefabComponentLocator
{
    private readonly int[] _siblingPath;
    private readonly Il2CppSystem.Type _type;
    private readonly int _index;

    private PrefabComponentLocator(int[] siblingPath, Il2CppSystem.Type type, int index)
    {
        _siblingPath = siblingPath;
        _type = type;
        _index = index;
    }

    public static PrefabComponentLocator? Create(Transform root, MonoBehaviour component)
    {
        var path = new List<int>();
        var current = component.transform;
        while (current != root)
        {
            if (current == null)
            {
                return null;
            }

            path.Insert(0, current.GetSiblingIndex());
            current = current.parent;
        }

        var type = component.GetIl2CppType();
        var matches = component.GetComponents(type);
        for (var i = 0; i < matches.Length; i++)
        {
            if (matches[i].Pointer == component.Pointer)
            {
                return new PrefabComponentLocator(path.ToArray(), type, i);
            }
        }

        return null;
    }

    public MonoBehaviour? Resolve(Transform root)
    {
        var current = root;
        foreach (var index in _siblingPath)
        {
            if (index >= current.childCount)
            {
                return null;
            }

            current = current.GetChild(index);
        }

        var matches = current.GetComponents(_type);
        return _index < matches.Length ? matches[_index].TryCast<MonoBehaviour>() : null;
    }
}

using System;
using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Gui;
using Sons.Gui.Options;
using Sons.UiElements;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MoreThanLittleThings.Modules;

internal sealed class GraphicsMenuModule : IModule
{
    private const string RowPrefix = "MTLT_";

    private static readonly Dictionary<string, string> Tooltips = new()
    {
        ["MTLT_Lod"] = "<color=#FFFF00>LOD</color> - CONTROLS HOW FAR AWAY OBJECTS, GRASS AND SMALL DETAILS REMAIN VISIBLE.",
        ["MTLT_GlobalIllumination"] = "<color=#FFFF00>GLOBAL ILLUMINATION</color> - ADDS BOUNCED LIGHT FROM THE SUN, MOON AND NEARBY LIGHT SOURCES.",
        ["MTLT_NightSky"] = "<color=#FFFF00>NIGHT SKY</color> - BRIGHTENS THE STARS AND ADDS SHOOTING STARS."
    };

    private static bool _loggedMissingAnchor;

    public string Name => "Graphics Menu";

    public bool Enabled => true;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(GraphicsOptionsGui), nameof(GraphicsOptionsGui.OnPostEnable)),
            postfix: new HarmonyMethod(typeof(GraphicsMenuModule), nameof(PostEnablePostfix)));
        harmony.Patch(AccessTools.Method(typeof(OptionsGui), nameof(OptionsGui.RefreshToolTip)),
            prefix: new HarmonyMethod(typeof(GraphicsMenuModule), nameof(RefreshTooltipPrefix)));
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

    private static void PostEnablePostfix(GraphicsOptionsGui __instance)
    {
        var dropdowns = new List<SonsDropdown>();
        foreach (var dropdown in __instance.GetComponentsInChildren<SonsDropdown>(true))
        {
            if (!IsOurs(dropdown.transform))
            {
                dropdowns.Add(dropdown);
            }
        }

        if (dropdowns.Count < 2)
        {
            if (!_loggedMissingAnchor)
            {
                _loggedMissingAnchor = true;
                RLog.Error($"[{ModMain.ModName}] Options > Graphics has {dropdowns.Count} selector row(s), the extra graphics rows were not added.");
            }

            return;
        }

        var first = dropdowns[0].transform;
        var container = CommonParent(first, dropdowns[1].transform);
        var source = RowUnder(container, first);
        if (container == null || source == null)
        {
            return;
        }

        var index = source.GetSiblingIndex();
        for (var i = index + 1; i < container.childCount; i++)
        {
            var sibling = container.GetChild(i);
            if (sibling.name.StartsWith(RowPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (sibling.GetComponentInChildren<Selectable>(true) == null)
            {
                break;
            }

            index = i;
        }
        Row(source, "MTLT_Lod", "LOD", Settings.Graphics.Lod, LodModule.Presets, index + 1);
        Row(source, "MTLT_GlobalIllumination", "Global Illumination", Settings.Graphics.GlobalIllumination, GlobalIlluminationModule.Presets, index + 2);
        Row(source, "MTLT_NightSky", "Night Sky", Settings.Graphics.NightSky, NightSkyModule.Presets, index + 3);
    }

    private static bool RefreshTooltipPrefix(OptionsGui __instance, Il2CppSystem.Collections.Generic.List<GameObject> __0)
    {
        if (__0 == null || __instance.TryCast<GraphicsOptionsGui>() == null)
        {
            return true;
        }

        var tooltip = __instance._tooltipController;
        if (tooltip == null || tooltip._text == null)
        {
            return true;
        }

        foreach (var match in __0)
        {
            for (var current = match == null ? null : match.transform; current != null; current = current.parent)
            {
                var key = current.name;
                if (!Tooltips.TryGetValue(key, out var message))
                {
                    continue;
                }

                tooltip._lastTooltipKey = key;
                if (tooltip._text.text != message)
                {
                    tooltip._text.text = message;
                }

                tooltip._persistenceTimer = tooltip._persistenceDuration;
                tooltip._alphaTarget = 1f;
                tooltip.RefreshVisibility();
                return false;
            }
        }

        return true;
    }

    private static void Row(Transform source, string name, string label, ConfigEntry<string> entry, string[] presets, int siblingIndex)
    {
        var parent = source.parent;
        var row = parent.Find(name);
        SonsDropdown? dropdown;
        if (row == null)
        {
            var holder = new GameObject("MTLT_RowHolder");
            holder.SetActive(false);
            var clone = UnityEngine.Object.Instantiate(source.gameObject, holder.transform);
            clone.name = name;
            foreach (var behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null && (behaviour.GetIl2CppType().Name.Contains("Locali", StringComparison.Ordinal) || behaviour.TryCast<EventTrigger>() != null || behaviour.TryCast<SonsDropdownGamepadHelper>() != null))
                {
                    UnityEngine.Object.DestroyImmediate(behaviour);
                }
            }

            dropdown = clone.GetComponentInChildren<SonsDropdown>(true);
            if (dropdown == null)
            {
                UnityEngine.Object.Destroy(holder);
                return;
            }

            foreach (var text in clone.GetComponentsInChildren<TMP_Text>(true))
            {
                if (!text.transform.IsChildOf(dropdown.transform))
                {
                    text.text = label.ToUpperInvariant();
                    break;
                }
            }

            var target = dropdown;
            target.onValueChanged = new TMP_Dropdown.DropdownEvent();
            dropdown.ClearOptions();
            var options = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var preset in presets)
            {
                options.Add(preset.ToUpperInvariant());
            }

            dropdown.AddOptions(options);
            var selector = clone.GetComponentInChildren<DropdownEventManager>(true);
            if (selector == null)
            {
                RLog.Warning($"[{ModMain.ModName}] Missing graphics selector for {label}.");
                UnityEngine.Object.Destroy(holder);
                return;
            }

            selector._target = target;
            selector._wrapAround = false;
            selector._invert = false;
            target.onValueChanged.AddListener((UnityAction<int>)new Action<int>(value =>
            {
                if (value >= 0 && value < presets.Length)
                {
                    selector.RefreshArrowSelectables(value, target.options);
                    entry.Value = presets[value];
                    RLog.Msg($"[{ModMain.ModName}] {label} set to {presets[value]} from the Graphics menu.");
                }
            }));

            clone.transform.SetParent(parent, false);
            UnityEngine.Object.Destroy(holder);
            row = clone.transform;
            RLog.Msg($"[{ModMain.ModName}] Added the {label} row to Options > Graphics (copied from '{source.name}').");
        }
        else
        {
            dropdown = row.GetComponentInChildren<SonsDropdown>(true);
        }

        row.SetSiblingIndex(siblingIndex);
        row.gameObject.SetActive(true);
        if (dropdown != null)
        {
            var value = Math.Max(0, Array.IndexOf(presets, entry.Value));
            dropdown.SetValueWithoutNotify(value);
            row.GetComponentInChildren<DropdownEventManager>(true)?.RefreshArrowSelectables(value, dropdown.options);
        }
    }

    private static bool IsOurs(Transform transform)
    {
        for (var current = transform; current != null; current = current.parent)
        {
            if (current.name.StartsWith(RowPrefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static Transform? CommonParent(Transform a, Transform b)
    {
        for (var current = a.parent; current != null; current = current.parent)
        {
            if (b.IsChildOf(current))
            {
                return current;
            }
        }

        return null;
    }

    private static Transform? RowUnder(Transform? container, Transform leaf)
    {
        for (var current = leaf; current != null; current = current.parent)
        {
            if (current.parent == container)
            {
                return current;
            }
        }

        return null;
    }
}

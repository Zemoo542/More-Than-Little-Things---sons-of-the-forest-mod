using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Gameplay.GrabBag;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreThanLittleThings.Modules;

internal sealed class TrophyMenuModule : IModule
{
    private const int DeerHeadId = 651;
    private const float HoldSeconds = 0.6f;
    private const int RingDots = 24;
    private const float PlaceTimeout = 4f;

    private static readonly List<Head> Heads = new();
    private static readonly Color KeyBackground = new(0.92f, 0.9f, 0.86f, 0.95f);
    private static readonly Color KeyText = new(0.12f, 0.11f, 0.1f, 1f);
    private static readonly Color Panel = new(0.06f, 0.06f, 0.055f, 0.82f);
    private static readonly Color Card = new(0.16f, 0.15f, 0.14f, 0.9f);
    private static readonly Color CardHover = new(0.28f, 0.26f, 0.23f, 0.95f);
    private static readonly Color Ink = new(0.9f, 0.88f, 0.83f, 1f);
    private static ItemStorageHookPoint? _target;
    private static GrabBagController? _bag;
    private static bool _noMountLogged;
    private static bool _bagLogged;
    private static bool _openLogged;
    private static float _bagOpenedAt;
    private static ItemStorageHookPoint? _placeOn;
    private static int _placeId;
    private static float _placeUntil;
    private static float _held;
    private static bool _open;
    private static bool _waitRelease;
    private static float _promptAlpha;
    private static GUIStyle? _key;
    private static GUIStyle? _label;
    private static GUIStyle? _title;
    private static GUIStyle? _name;

    public string Name => "Trophy Head Menu";

    public bool Enabled => Settings.TrophyMenu.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        GlobalEvents.OnGUI.Subscribe(Draw);
        harmony.Patch(AccessTools.Method(typeof(GrabBagController), nameof(GrabBagController.Open)),
            postfix: new HarmonyMethod(typeof(TrophyMenuModule), nameof(OpenStoragePostfix)));
    }

    private static void OpenStoragePostfix(GrabBagController __instance)
    {
        _bag = __instance;
        _bagLogged = false;
        _bagOpenedAt = Time.unscaledTime;
        if (!_openLogged)
        {
            _openLogged = true;
            RLog.Msg($"[{ModMain.ModName}] Trophy menu sees grab bags opening.");
        }
    }

    private static ItemStorageHookPoint? MountOf(GrabBagController bag)
    {
        var storage = bag._itemStorage;
        if (storage == null)
        {
            return null;
        }

        if (storage._selectedHookPoint != null && AcceptsHeads(storage._selectedHookPoint))
        {
            return storage._selectedHookPoint;
        }

        var camera = LocalPlayer.MainCamTr;
        ItemStorageHookPoint? best = null;
        var bestAngle = float.MaxValue;
        foreach (var hook in storage._hookPoints)
        {
            if (hook == null || !AcceptsHeads(hook))
            {
                continue;
            }

            var angle = camera == null ? 0f : Vector3.Angle(camera.forward, hook.transform.position - camera.position);
            if (angle < bestAngle)
            {
                bestAngle = angle;
                best = hook;
            }
        }

        return best;
    }

    private static bool AcceptsHeads(ItemStorageHookPoint hook)
    {
        if (hook._itemLayoutGroups == null)
        {
            return false;
        }

        foreach (var group in hook._itemLayoutGroups)
        {
            if (group != null && (group._itemId == DeerHeadId || HeadTrophyModule.IsHead(group._itemId)))
            {
                return true;
            }
        }

        return false;
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        if (_open)
        {
            Close();
        }

        _target = null;
        _bag = null;
        _placeOn = null;
    }

    public void Update()
    {
        PlacePending();
        var keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (_open)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                Close();
            }

            return;
        }

        if (_bag != null && Cursor.lockState == CursorLockMode.Locked && !Cursor.visible && Time.unscaledTime > _bagOpenedAt + 0.5f)
        {
            _bag = null;
        }

        var heads = _bag != null && _bag._activeCategory == GrabBagCategory.HeadTrophies;
        if (_bag != null && !_bagLogged && heads)
        {
            _bagLogged = true;
            var storage = _bag._itemStorage;
            RLog.Msg($"[{ModMain.ModName}] Grab bag open: category {_bag._activeCategory}, group {(_bag._activeCategoryGroup == null ? "none" : _bag._activeCategoryGroup._categoryType.ToString())}, storage {(storage == null ? "none" : storage.name)}, selected {(storage == null || storage._selectedHookPoint == null ? "none" : storage._selectedHookPoint.name)}.");
        }

        var found = heads ? MountOf(_bag!) : null;
        if (heads && found == null && !_noMountLogged)
        {
            _noMountLogged = true;
            RLog.Warning($"[{ModMain.ModName}] Head trophy selection is open but its mount was not found (storage {(_bag!._itemStorage == null ? "missing" : $"with {_bag._itemStorage._hookPoints.Count} hook(s)")}).");
        }
        if (found != null && _target == null)
        {
            RLog.Msg($"[{ModMain.ModName}] Head trophy selection open on '{found.name}': hold X for the head list.");
        }

        _target = found;

        if (_waitRelease)
        {
            _waitRelease = keyboard.xKey.isPressed;
            return;
        }

        if (_target == null || !keyboard.xKey.isPressed)
        {
            _held = 0f;
            return;
        }

        _held += Time.unscaledDeltaTime;
        if (_held >= HoldSeconds)
        {
            _held = 0f;
            _waitRelease = true;
            Open(_target);
        }
    }

    private static void PlacePending()
    {
        if (_placeOn == null)
        {
            return;
        }

        var held = LocalPlayer.Inventory.RightHandItem;
        if (held != null && held._itemID == _placeId)
        {
            var hook = _placeOn;
            _placeOn = null;
            var storage = hook._itemStorageController;
            if (storage == null)
            {
                return;
            }

            storage.InteractWithItemStorage(hook);
            RLog.Msg($"[{ModMain.ModName}] Trophy head menu: placed head {_placeId} on the mount.");
            return;
        }

        if (Time.time > _placeUntil)
        {
            _placeOn = null;
            SonsTools.ShowMessage("The head could not be placed, place it by hand.", 4f);
        }
    }

    private static void Open(ItemStorageHookPoint hook)
    {
        Heads.Clear();
        var seen = new HashSet<int>();
        foreach (var group in hook._itemLayoutGroups)
        {
            if (group == null || !seen.Add(group._itemId))
            {
                continue;
            }

            var count = LocalPlayer.Inventory.AmountOf(group._itemId);
            var item = count > 0 ? ItemDatabaseManager.ItemById(group._itemId) : null;
            if (item == null)
            {
                continue;
            }

            var ui = item._uiData;
            Heads.Add(new Head(group._itemId, ui == null || string.IsNullOrEmpty(ui._title) ? item._name : ui._title, ui?._icon, count));
        }

        if (Heads.Count == 0)
        {
            SonsTools.ShowMessage("You are not carrying any heads for this mount.", 4f);
            return;
        }

        _open = true;
        SonsTools.MenuMode(true);
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        RLog.Msg($"[{ModMain.ModName}] Trophy head menu opened with {Heads.Count} head type(s).");
    }

    private static void Close()
    {
        _open = false;
        SonsTools.MenuMode(false);
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }

    private static void Choose(Head head)
    {
        Close();
        var hook = _target;
        _bag?.Close();
        var equipped = LocalPlayer.Inventory.TryEquip(head.Id, false);
        if (!equipped || hook == null)
        {
            SonsTools.ShowMessage($"Could not take the {head.Title} out right now.", 4f);
            return;
        }

        _placeOn = hook;
        _placeId = head.Id;
        _placeUntil = Time.time + PlaceTimeout;
    }

    private static void Draw()
    {
        if (!SessionSync.Active)
        {
            return;
        }

        if (!Settings.TrophyMenu.Enabled.Value)
        {
            return;
        }

        if (_open)
        {
            DrawMenu();
            return;
        }

        if (Event.current.type == EventType.Repaint)
        {
            _promptAlpha = Mathf.MoveTowards(_promptAlpha, _target != null ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        }

        if (_promptAlpha > 0.01f)
        {
            DrawPrompt();
        }
    }

    private static void DrawPrompt()
    {
        var size = Screen.height * 0.034f;
        _key ??= new GUIStyle { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        _label ??= new GUIStyle { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
        _key.fontSize = Mathf.RoundToInt(size * 0.6f);
        _label.fontSize = Mathf.RoundToInt(size * 0.45f);
        var hold = new Rect(Screen.width * 0.5f - size * 3.6f, Screen.height * 0.84f, size * 1.6f, size);
        var key = new Rect(hold.xMax + size * 0.5f, hold.y, size, size);
        var label = new Rect(key.xMax + size * 0.6f, key.y, size * 6f, size);
        var previous = GUI.color;
        var center = key.center;
        var radius = size * 0.95f;
        var dot = size * 0.13f;
        var filled = Mathf.Clamp01(_held / HoldSeconds) * RingDots;
        for (var i = 0; i < RingDots; i++)
        {
            var angle = i / (float)RingDots * Mathf.PI * 2f;
            var amount = Mathf.Clamp01(filled - i);
            GUI.color = Fade(new Color(Ink.r, Ink.g, Ink.b, Mathf.Lerp(0.18f, 0.95f, amount)));
            GUI.DrawTexture(new Rect(center.x + Mathf.Sin(angle) * radius - dot * 0.5f, center.y - Mathf.Cos(angle) * radius - dot * 0.5f, dot, dot), Texture2D.whiteTexture);
        }

        GUI.color = Fade(KeyBackground);
        GUI.DrawTexture(key, Texture2D.whiteTexture);
        GUI.color = Color.white;
        _key.normal.textColor = Fade(KeyText);
        GUI.Label(key, "X", _key);
        _label.normal.textColor = Fade(Ink);
        GUI.Label(hold, "Hold", _label);
        GUI.Label(label, "Head list", _label);
        GUI.color = previous;
    }

    private static void DrawMenu()
    {
        var unit = Screen.height / 1080f;
        _title ??= new GUIStyle { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
        _name ??= new GUIStyle { alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Bold, wordWrap = true };
        _title.fontSize = Mathf.RoundToInt(30f * unit);
        _name.fontSize = Mathf.RoundToInt(18f * unit);
        _title.normal.textColor = Ink;
        _name.normal.textColor = Ink;
        var columns = Mathf.Min(4, Heads.Count);
        var rows = (Heads.Count + columns - 1) / columns;
        var cell = 170f * unit;
        var gap = 14f * unit;
        var margin = 28f * unit;
        var header = 60f * unit;
        var width = columns * cell + (columns - 1) * gap + margin * 2f;
        var height = header + rows * cell + (rows - 1) * gap + margin * 2f;
        var panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        var previous = GUI.color;
        GUI.color = Panel;
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = previous;
        GUI.Label(new Rect(panel.x + margin, panel.y + margin * 0.6f, panel.width - margin * 2f, header), "Choose a head", _title);
        for (var i = 0; i < Heads.Count; i++)
        {
            var head = Heads[i];
            var x = panel.x + margin + i % columns * (cell + gap);
            var y = panel.y + margin + header + i / columns * (cell + gap);
            var rect = new Rect(x, y, cell, cell);
            GUI.color = rect.Contains(Event.current.mousePosition) ? CardHover : Card;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (head.Icon != null)
            {
                var icon = cell * 0.62f;
                GUI.DrawTexture(new Rect(x + (cell - icon) * 0.5f, y + cell * 0.08f, icon, icon), head.Icon, ScaleMode.ScaleToFit, true);
            }

            GUI.Label(new Rect(x + 6f * unit, y, cell - 12f * unit, cell - 8f * unit), head.Count > 1 ? $"{head.Title}  x{head.Count}" : head.Title, _name);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                Choose(head);
                break;
            }
        }

        GUI.color = previous;
    }

    private static Color Fade(Color color)
    {
        color.a *= _promptAlpha;
        return color;
    }

    private sealed record Head(int Id, string Title, Texture? Icon, int Count);
}

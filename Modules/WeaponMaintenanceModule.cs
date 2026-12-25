using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Inventory;
using Sons.Items;
using Sons.Weapon;
using TheForest.Utils;
using TheForest.World;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class WeaponMaintenanceModule : IModule
{
    private const string BaseColorProperty = "_BaseColor";
    private const string SmoothnessProperty = "_Smoothness";
    private static readonly Color RustColor = new(0.42f, 0.2f, 0.08f, 1f);

    private static readonly Dictionary<int, float> Rust = new();
    private static int _heldItemId;
    private static GameObject? _heldObject;
    private static BloodOnItem? _blood;
    private static ItemPlatingItemInstanceModule? _plating;
    private static readonly List<(MeshRenderer Renderer, int Index)> TintedSlots = new();
    private static float _appliedRust = -1f;
    private static bool _wasInWater;
    private static bool _loggedBlood;
    private static MaterialPropertyBlock? _block;
    private static int _lastPenaltyImpact;

    public string Name => "Weapon Maintenance";

    internal static string Describe()
    {
        if (_heldObject == null)
        {
            return "No melee weapon in hand.";
        }

        var rust = Rust.TryGetValue(_heldItemId, out var value) ? value : 0f;
        return $"Held weapon {_heldItemId}: rust {rust:P0}, blood {(_blood == null ? "n/a" : _blood._channelWeights.ToString())}, rain {IsInRain()}, in water {LocalPlayer.InWater}.";
    }

    public bool Enabled => Settings.Weapons.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(MeleeWeaponController), "OnSwingWeapon"),
            postfix: new HarmonyMethod(typeof(WeaponMaintenanceModule), nameof(SwingPostfix)));
        harmony.Patch(AccessTools.Method(typeof(DamageNode), nameof(DamageNode.OnImpact)),
            prefix: new HarmonyMethod(typeof(WeaponMaintenanceModule), nameof(ImpactPrefix)));
    }

    internal static float DamageMultiplier()
    {
        var rust = _heldObject == null ? 0f : Rust.TryGetValue(_heldItemId, out var value) ? value : 0f;
        return rust >= Settings.Weapons.RustPenaltyThreshold.Value ? Settings.Weapons.RustDamageMultiplier.Value : 1f;
    }

    private static void ImpactPrefix(IImpactData impactData)
    {
        if (!Settings.Weapons.Enabled.Value || impactData == null || impactData.ImpactType != ImpactType.Melee || !impactData.IsPlayer)
        {
            return;
        }

        var multiplier = DamageMultiplier();
        var id = impactData.GetUniqueId();
        if (multiplier >= 1f || id == _lastPenaltyImpact)
        {
            return;
        }

        _lastPenaltyImpact = id;
        impactData.SetRemainingRawDamage(impactData.RemainingRawDamage * multiplier);
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        Rust.Clear();
        ReleaseHeld();
    }

    public void Update()
    {
        TrackHeldWeapon();
        if (_heldObject == null)
        {
            return;
        }

        var deltaTime = Time.deltaTime;
        var inWater = LocalPlayer.InWater;
        var inRain = IsInRain();
        if (_blood != null)
        {
            WashBlood(inWater, inRain, deltaTime);
        }

        _wasInWater = inWater;
        var bloody = _blood != null && _blood._channelWeights.maxColorComponent > 0.05f;
        if (inWater)
        {
            Rust.Remove(_heldItemId);
        }
        else if (inRain || bloody)
        {
            var rust = Rust.TryGetValue(_heldItemId, out var current) ? current : 0f;
            var rate = Settings.Weapons.RustPerMinute.Value / 60f * (inRain ? 1f : Settings.Weapons.BloodTarnishRate.Value);
            Rust[_heldItemId] = Mathf.Min(rust + rate * deltaTime, Settings.Weapons.RustMax.Value);
        }

        ApplyRustVisual();
    }

    private static bool IsInRain()
    {
        var weather = WeatherSystem.Instance;
        var camera = LocalPlayer.MainCamTr;
        return weather != null && weather.IsRaining && camera != null && !GameTools.HasRoofOverhead(camera.position);
    }

    private static void TrackHeldWeapon()
    {
        var item = LocalPlayer.Inventory == null ? null : LocalPlayer.Inventory.RightHandItem;
        var itemObject = item == null ? null : item.ItemObject;
        if (itemObject == _heldObject)
        {
            return;
        }

        ReleaseHeld();
        if (itemObject == null || itemObject.GetComponentInChildren<MeleeWeaponController>(true) == null)
        {
            return;
        }

        _heldObject = itemObject;
        _heldItemId = item!._itemID;
        _blood = itemObject.GetComponentInChildren<BloodOnItem>(true);
        if (item._modules != null)
        {
            foreach (var module in item._modules)
            {
                _plating = module.TryCast<ItemPlatingItemInstanceModule>();
                if (_plating != null)
                {
                    break;
                }
            }
        }

        _wasInWater = LocalPlayer.InWater;
        _appliedRust = -1f;
    }

    private static void ClearRustTint()
    {
        foreach (var (renderer, index) in TintedSlots)
        {
            if (renderer != null && index < renderer.sharedMaterials.Length)
            {
                renderer.SetPropertyBlock(null, index);
            }
        }

        TintedSlots.Clear();
    }

    private static void ReleaseHeld()
    {
        ClearRustTint();
        _plating = null;
        _heldObject = null;
        _blood = null;
        _heldItemId = 0;
        _appliedRust = -1f;
    }

    private static void WashBlood(bool inWater, bool inRain, float deltaTime)
    {
        var weights = _blood!._channelWeights;
        var amount = Mathf.Max(Mathf.Max(weights.r, weights.g), Mathf.Max(weights.b, weights.a));
        if (!_loggedBlood && amount > 0f)
        {
            _loggedBlood = true;
            RLog.Msg($"[{ModMain.ModName}] Weapon blood channels {weights}, current blood {_blood._currentBlood:F2}.");
        }

        if (amount <= 0.001f)
        {
            return;
        }

        if (inWater && !_wasInWater && amount >= Settings.Weapons.DropletThreshold.Value)
        {
            var tip = _blood.transform.position;
            ImpactEffectManager.SpawnBlood(tip, Quaternion.LookRotation(Vector3.down), Vector3.down * 0.5f, false);
        }

        var rate = inWater ? Settings.Weapons.WaterWashPerSecond.Value : inRain ? Settings.Weapons.RainWashPerSecond.Value : 0f;
        if (rate <= 0f)
        {
            return;
        }

        var keep = Mathf.Clamp01(1f - rate * deltaTime);
        var washed = new Color(weights.r * keep, weights.g * keep, weights.b * keep, weights.a * keep);
        if (amount * keep < 0.01f)
        {
            washed = new Color(0f, 0f, 0f, 0f);
        }

        _blood.ForceBloodAmounts(_blood.ItemInstance, washed);
    }

    private static void ApplyRustVisual()
    {
        var rust = Rust.TryGetValue(_heldItemId, out var current) ? current : 0f;
        var strength = rust * Settings.Weapons.RustTint.Value;
        if (strength <= 0f || _plating?.IsPlated == true)
        {
            if (TintedSlots.Count > 0)
            {
                ClearRustTint();
            }

            _appliedRust = 0f;
            return;
        }

        if (Mathf.Abs(rust - _appliedRust) < 0.01f)
        {
            return;
        }

        _appliedRust = rust;
        _block ??= new MaterialPropertyBlock();
        foreach (var renderer in _heldObject!.GetComponentsInChildren<MeshRenderer>(true))
        {
            var materials = renderer.sharedMaterials;
            for (var i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (material == null || !material.HasProperty(BaseColorProperty))
                {
                    continue;
                }

                if (!TintedSlots.Contains((renderer, i)))
                {
                    renderer.GetPropertyBlock(_block, i);
                    if (!_block.isEmpty)
                    {
                        continue;
                    }

                    TintedSlots.Add((renderer, i));
                }

                renderer.GetPropertyBlock(_block);
                var baseColor = material.GetColor(BaseColorProperty);
                _block.SetColor(BaseColorProperty, Color.Lerp(baseColor, RustColor * baseColor.maxColorComponent, strength));
                if (material.HasProperty(SmoothnessProperty))
                {
                    _block.SetFloat(SmoothnessProperty, material.GetFloat(SmoothnessProperty) * (1f - rust));
                }

                renderer.SetPropertyBlock(_block, i);
            }
        }
    }

    private static void SwingPostfix(MeleeWeaponController __instance)
    {
        if (!Settings.Weapons.Enabled.Value || _heldObject == null || __instance._itemInstance == null || __instance._itemInstance._itemID != _heldItemId)
        {
            return;
        }

        if (Rust.TryGetValue(_heldItemId, out var rust) && rust > 0f)
        {
            Rust[_heldItemId] = Mathf.Max(0f, rust - Settings.Weapons.RustWearPerSwing.Value);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using SonsSdk.Networking;
using Il2CppInterop.Runtime.Injection;
using MoreThanLittleThings.Forest;
using MoreThanLittleThings.Modules;
using MoreThanLittleThings.Modules.HeliShootdown;
using RedLoader;
using RedLoader.Utils;
using SonsSdk;
using SonsSdk.Attributes;
using SUI;
using TheForest.Utils;

namespace MoreThanLittleThings;

public class ModMain : SonsMod, IOnUpdateReceiver
{
    internal const string ModName = "MoreThanLittleThings";

    internal static bool AtTitle { get; private set; }

    private readonly List<IModule> _modules = new();
    private readonly HashSet<IModule> _failed = new();
    private readonly ExecutionPreview _preview = new();
    private readonly SessionSync _session = new();
    private readonly HarmonyLib.Harmony _harmony = new("Zemo.MoreThanLittleThings");
    private readonly List<(MethodBase Original, MethodInfo Patch, bool Prefix)> _suspended = new();
    private bool _pendingStart;
    private bool _inGame;
    private bool _worldLoading;

    [DebugCommand("execution")]
    private void ExecutionCommand(string args)
    {
        _preview.Command(args);
    }

    [DebugCommand("fly")]
    private void FlyCommand(string args)
    {
        RLog.Msg(SessionSync.Active ? FlyModule.Command(args) : "Fly unavailable while More Than Little Things is disabled.");
    }

    protected override void OnInitializeMod()
    {
        ClassInjector.RegisterTypeInIl2Cpp<HeliDamageable>();
        ClassInjector.RegisterTypeInIl2Cpp<HeliCrash>();
        Settings.Create();
        ForestAssets.Initialize(Path.Combine(LoaderEnvironment.ModsDirectory, ModName));

        _modules.Add(new FlyModule());
        _modules.Add(new CrashFixModule());
        _modules.Add(new HeliShootdownModule());
        _modules.Add(new WeaponMaintenanceModule());
        _modules.Add(new ProjectilePhysicsModule());
        _modules.Add(new WaterGoreAndSharksModule());
        _modules.Add(new WildlifeEcologyModule());
        _modules.Add(new FireSpreadModule());
        _modules.Add(new SpiderWebModule());
        _modules.Add(new SkinningModule());
        _modules.Add(new HeadTrophyModule());
        _modules.Add(new WaterSplashModule());
        _modules.Add(new ExplosivesModule());
        _modules.Add(new PropCollisionModule());
        _modules.Add(new NatureSoundsModule());
        _modules.Add(new RifleCapacityModule());
        _modules.Add(new AnimalFearModule());
        _modules.Add(new CannibalDropsModule());
        _modules.Add(new RadioModule());
        _modules.Add(new FootprintModule());
        _modules.Add(new LodModule());
        _modules.Add(new GraphicsMenuModule());
        _modules.Add(new GlobalIlluminationModule());
        _modules.Add(new NightSkyModule());
        _modules.Add(new TorchModule());
        _modules.Add(new TreeLagModule());
        _modules.Add(new GlassModule());
        _modules.Add(new TurtleModule());
        _modules.Add(new SledCorpseModule());
        _modules.Add(new BruteClubModule());
        _modules.Add(new SmokeModule());
        _modules.Add(new WetFootprintsModule());
        _modules.Add(new TrophyMenuModule());
        _modules.Add(new ForestItemsModule());

        var harmony = _harmony;
        try
        {
            ForestClimbing.Install(harmony);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModName}] Held item and climbing hook install failed: {exception}");
        }

        try
        {
            GameTools.InstallShotRouter(harmony);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModName}] Shot router install failed: {exception}");
        }

        try
        {
            _preview.Install(harmony);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModName}] Execution hook install failed: {exception}");
        }

        try
        {
            FireRegistry.Install(harmony);
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModName}] Campfire tracking install failed: {exception}");
        }

        foreach (var module in _modules)
        {
            try
            {
                module.Install(harmony);
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModName}] {module.Name} hook install failed: {exception}");
            }
        }
    }

    protected override void OnSdkInitialized()
    {
        FlyModule.RegisterAutocomplete();
        Packets.Register(_session);
        Packets.Register(_preview);
        GlobalEvents.OnLateUpdate.Subscribe(_preview.LateUpdate);
        GlobalEvents.OnGUI.Subscribe(_preview.Draw);
        Settings.Splashes.SkipKey.Notify(WaterSplashModule.ToggleSkipMode);
        SettingsRegistry.CreateSettings(this, null, typeof(SettingsMenu));
    }

    protected override void OnGameStart()
    {
        _session.Tick();
        _pendingStart = !SessionSync.Active;
        if (_pendingStart)
        {
            return;
        }

        var folder = Path.Combine(LoaderEnvironment.ModsDirectory, ModName);
        foreach (var module in _modules)
        {
            try
            {
                module.OnGameStart(folder);
            }
            catch (Exception exception)
            {
                RLog.Error($"[{ModName}] {module.Name} failed to start: {exception}");
            }
        }
    }

    protected override void OnSonsSceneInitialized(ESonsScene sonsScene)
    {
        _preview.Clear();
        ExecutionPreview.ResetEscapeCooldown();
        _inGame = sonsScene == ESonsScene.Game;
        _worldLoading = sonsScene != ESonsScene.Title;
        AtTitle = sonsScene == ESonsScene.Title;
        _failed.Clear();
        if (sonsScene == ESonsScene.Title)
        {
            _session.Reset();
            _pendingStart = false;
            foreach (var (original, patch, prefix) in _suspended)
            {
                var method = new HarmonyMethod(patch);
                _harmony.Patch(original, prefix ? method : null, prefix ? null : method);
            }

            _suspended.Clear();
            FireRegistry.Clear();
        }

        foreach (var module in _modules)
        {
            module.OnSceneChanged(_inGame);
        }
    }

    private void DisableSession()
    {
        foreach (var original in _harmony.GetPatchedMethods())
        {
            var patches = HarmonyLib.Harmony.GetPatchInfo(original);
            foreach (var patch in patches.Prefixes)
            {
                if (patch.owner == _harmony.Id)
                {
                    _suspended.Add((original, patch.PatchMethod, true));
                }
            }

            foreach (var patch in patches.Postfixes)
            {
                if (patch.owner == _harmony.Id)
                {
                    _suspended.Add((original, patch.PatchMethod, false));
                }
            }
        }

        _preview.Clear(false);
        _harmony.UnpatchSelf();
        FireRegistry.Clear();
        WornBoots.Clear();
        ForestItemsModule.DisableInventory();
        foreach (var module in _modules)
        {
            module.OnSceneChanged(false);
        }

        foreach (var hitbox in UnityEngine.Object.FindObjectsOfType<HeliDamageable>())
        {
            hitbox.gameObject.SetActive(false);
        }
    }

    public void OnUpdate()
    {
        _preview.Update();
        if (_worldLoading || BoltNetwork.isRunning)
        {
            _session.Tick();
        }

        if (!SessionSync.Active)
        {
            if (_session.Disabled && _suspended.Count == 0)
            {
                DisableSession();
            }

            return;
        }

        if (_worldLoading)
        {
            HeadTrophyModule.TryRegister();
            BruteClubModule.TryRegister();
            ForestItemsModule.TryRegister();
            if (_pendingStart && LocalPlayer.IsInWorld)
            {
                OnGameStart();
            }
        }

        if (!_inGame || !LocalPlayer.IsInWorld)
        {
            return;
        }

        BruteClubModule.SyncHeldAnimation();
        foreach (var module in _modules)
        {
            if (!module.Enabled || _failed.Contains(module))
            {
                continue;
            }

            try
            {
                module.Update();
            }
            catch (Exception exception)
            {
                _failed.Add(module);
                RLog.Error($"[{ModName}] {module.Name} stopped for this session after an error: {exception}");
            }
        }
    }
}

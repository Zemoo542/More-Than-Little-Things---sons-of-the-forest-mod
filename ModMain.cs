using System;
using System.Collections.Generic;
using System.IO;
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
    private bool _inGame;
    private bool _worldLoading;

    protected override void OnInitializeMod()
    {
        ClassInjector.RegisterTypeInIl2Cpp<HeliDamageable>();
        ClassInjector.RegisterTypeInIl2Cpp<HeliCrash>();
        Settings.Create();
        ForestAssets.Initialize(Path.Combine(LoaderEnvironment.ModsDirectory, ModName));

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

        var harmony = new HarmonyLib.Harmony("Zemo.MoreThanLittleThings");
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
        Settings.Splashes.SkipKey.Notify(WaterSplashModule.ToggleSkipMode);
        SettingsRegistry.CreateSettings(this, null, typeof(SettingsMenu));
    }

    protected override void OnGameStart()
    {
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
        _inGame = sonsScene == ESonsScene.Game;
        _worldLoading = sonsScene != ESonsScene.Title;
        AtTitle = sonsScene == ESonsScene.Title;
        _failed.Clear();
        if (sonsScene == ESonsScene.Title)
        {
            FireRegistry.Clear();
        }

        foreach (var module in _modules)
        {
            module.OnSceneChanged(_inGame);
        }
    }

    public void OnUpdate()
    {
        if (_worldLoading)
        {
            HeadTrophyModule.TryRegister();
            BruteClubModule.TryRegister();
            ForestItemsModule.TryRegister();
        }

        if (!_inGame || !LocalPlayer.IsInWorld)
        {
            return;
        }

        foreach (var module in _modules)
        {
            if (!module.Enabled || _failed.Contains(module))
            {
                continue;
            }

            var started = PerfMonitor.Start();
            try
            {
                module.Update();
            }
            catch (Exception exception)
            {
                _failed.Add(module);
                RLog.Error($"[{ModName}] {module.Name} stopped for this session after an error: {exception}");
            }

            PerfMonitor.Stop(module.Name, started);
        }

        PerfMonitor.EndFrame();
    }
}

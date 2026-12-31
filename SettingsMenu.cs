using RedLoader;
using SonsSdk.Attributes;

namespace MoreThanLittleThings;

public static class SettingsMenu
{
    [SettingsUiHeader("Heli Shootdown")]
    public static ConfigEntry<bool> HeliEnabled => Settings.Heli.Enabled;

    public static ConfigEntry<float> HeliShotsToDown => Settings.Heli.ShotsToDown;

    public static ConfigEntry<float> HeliExplosionShots => Settings.Heli.ExplosionShots;

    public static ConfigEntry<float> HeliHitboxScale => Settings.Heli.HitboxScale;

    public static ConfigEntry<string> HeliWreckStyle => Settings.Heli.WreckStyle;

    public static ConfigEntry<float> HeliForwardBoost => Settings.Heli.ForwardBoost;

    public static ConfigEntry<float> HeliSpinTorque => Settings.Heli.SpinTorque;

    public static ConfigEntry<float> HeliPitchTorque => Settings.Heli.PitchTorque;

    public static ConfigEntry<float> HeliCrashLift => Settings.Heli.CrashLift;

    public static ConfigEntry<float> HeliTreeClearRadius => Settings.Heli.TreeClearRadius;

    public static ConfigEntry<float> HeliBurnSeconds => Settings.Heli.BurnSeconds;

    public static ConfigEntry<float> HeliSmokeClearDistance => Settings.Heli.SmokeClearDistance;

    public static ConfigEntry<float> HeliLootMin => Settings.Heli.LootMin;

    public static ConfigEntry<float> HeliLootMax => Settings.Heli.LootMax;

    public static ConfigEntry<string> HeliLootTable => Settings.Heli.LootTable;

    public static ConfigEntry<float> HeliArrowHitsToDown => Settings.Heli.ArrowHitsToDown;

    public static ConfigEntry<bool> HeliExplosionsInstant => Settings.Heli.ExplosionsInstant;

    public static ConfigEntry<float> HeliMolotovBurnSeconds => Settings.Heli.MolotovBurnSeconds;

    [SettingsUiHeader("Weapon Maintenance")]
    public static ConfigEntry<bool> WeaponsEnabled => Settings.Weapons.Enabled;

    public static ConfigEntry<float> WeaponsWaterWashPerSecond => Settings.Weapons.WaterWashPerSecond;

    public static ConfigEntry<float> WeaponsRainWashPerSecond => Settings.Weapons.RainWashPerSecond;

    public static ConfigEntry<float> WeaponsDropletThreshold => Settings.Weapons.DropletThreshold;

    public static ConfigEntry<float> WeaponsRustPerMinute => Settings.Weapons.RustPerMinute;

    public static ConfigEntry<float> WeaponsRustWearPerSwing => Settings.Weapons.RustWearPerSwing;

    public static ConfigEntry<float> WeaponsRustMax => Settings.Weapons.RustMax;

    public static ConfigEntry<float> WeaponsRustTint => Settings.Weapons.RustTint;

    public static ConfigEntry<float> WeaponsRifleRounds => Settings.Weapons.RifleRounds;

    public static ConfigEntry<float> WeaponsRustDamageMultiplier => Settings.Weapons.RustDamageMultiplier;

    public static ConfigEntry<float> WeaponsRustPenaltyThreshold => Settings.Weapons.RustPenaltyThreshold;

    public static ConfigEntry<float> WeaponsBloodTarnishRate => Settings.Weapons.BloodTarnishRate;

    [SettingsUiHeader("Projectile Physics")]
    public static ConfigEntry<bool> ProjectilesEnabled => Settings.Projectiles.Enabled;

    public static ConfigEntry<bool> ProjectilesRicochet => Settings.Projectiles.Ricochet;

    public static ConfigEntry<float> ProjectilesRicochetSpeedKept => Settings.Projectiles.RicochetSpeedKept;

    public static ConfigEntry<float> ProjectilesRicochetChance => Settings.Projectiles.RicochetChance;

    public static ConfigEntry<bool> ProjectilesRopeCutting => Settings.Projectiles.RopeCutting;

    public static ConfigEntry<float> ProjectilesRopeHitRadius => Settings.Projectiles.RopeHitRadius;

    public static ConfigEntry<string> ProjectilesHangingNames => Settings.Projectiles.HangingNames;

    [SettingsUiHeader("Water Gore And Sharks")]
    public static ConfigEntry<bool> WaterGoreEnabled => Settings.WaterGore.Enabled;

    public static ConfigEntry<float> WaterGoreBleedSeconds => Settings.WaterGore.BleedSeconds;

    public static ConfigEntry<float> WaterGoreBleedDamagePerSecond => Settings.WaterGore.BleedDamagePerSecond;

    public static ConfigEntry<float> WaterGoreBleedFloorPercent => Settings.WaterGore.BleedFloorPercent;

    public static ConfigEntry<float> WaterGoreBloodTrailInterval => Settings.WaterGore.BloodTrailInterval;

    public static ConfigEntry<float> WaterGoreSharkSightMultiplier => Settings.WaterGore.SharkSightMultiplier;

    public static ConfigEntry<bool> WaterGoreSharksEatCorpses => Settings.WaterGore.SharksEatCorpses;

    public static ConfigEntry<float> WaterGoreCorpseMinDepth => Settings.WaterGore.CorpseMinDepth;

    public static ConfigEntry<float> WaterGoreBitesBeforeSinking => Settings.WaterGore.BitesBeforeSinking;

    public static ConfigEntry<bool> WaterGoreShootableRaft => Settings.WaterGore.ShootableRaft;

    public static ConfigEntry<float> WaterGoreRaftShotsToSink => Settings.WaterGore.RaftShotsToSink;

    [SettingsUiHeader("Wildlife Ecology")]
    public static ConfigEntry<bool> WildlifeEnabled => Settings.Wildlife.Enabled;

    public static ConfigEntry<bool> WildlifeMeatLures => Settings.Wildlife.MeatLures;

    public static ConfigEntry<float> WildlifeLureScanRadius => Settings.Wildlife.LureScanRadius;

    public static ConfigEntry<float> WildlifeLureSmellRadius => Settings.Wildlife.LureSmellRadius;

    public static ConfigEntry<float> WildlifePlayerTooCloseDistance => Settings.Wildlife.PlayerTooCloseDistance;

    public static ConfigEntry<float> WildlifeSprintScareDistance => Settings.Wildlife.SprintScareDistance;

    public static ConfigEntry<string> WildlifeLureAnimals => Settings.Wildlife.LureAnimals;

    public static ConfigEntry<string> WildlifeWalkingAnimals => Settings.Wildlife.WalkingAnimals;

    public static ConfigEntry<float> WildlifeEatSeconds => Settings.Wildlife.EatSeconds;

    public static ConfigEntry<bool> WildlifeCorpseBirds => Settings.Wildlife.CorpseBirds;

    public static ConfigEntry<float> WildlifeCorpseBirdDelay => Settings.Wildlife.CorpseBirdDelay;

    public static ConfigEntry<float> WildlifePatrolScareRadius => Settings.Wildlife.PatrolScareRadius;

    [SettingsUiHeader("Fire Spread")]
    public static ConfigEntry<bool> FireEnabled => Settings.Fire.Enabled;

    public static ConfigEntry<float> FireIgniteRadius => Settings.Fire.IgniteRadius;

    public static ConfigEntry<float> FireSpreadRadius => Settings.Fire.SpreadRadius;

    public static ConfigEntry<float> FireSpreadInterval => Settings.Fire.SpreadInterval;

    public static ConfigEntry<float> FireMaxNodesPerCluster => Settings.Fire.MaxNodesPerCluster;

    public static ConfigEntry<float> FireClusterLifetime => Settings.Fire.ClusterLifetime;

    public static ConfigEntry<bool> FireForestFires => Settings.Fire.ForestFires;

    public static ConfigEntry<float> FireTreeBurnSeconds => Settings.Fire.TreeBurnSeconds;

    [SettingsUiHeader("Spider Webs")]
    public static ConfigEntry<bool> WebsEnabled => Settings.Webs.Enabled;

    public static ConfigEntry<bool> WebsBreakOnWalk => Settings.Webs.BreakOnWalk;

    public static ConfigEntry<bool> WebsBreakOnHit => Settings.Webs.BreakOnHit;

    public static ConfigEntry<bool> WebsDetachOnTreeCut => Settings.Webs.DetachOnTreeCut;

    public static ConfigEntry<float> WebsSpiderFleeSpeed => Settings.Webs.SpiderFleeSpeed;

    [SettingsUiHeader("Skinning")]
    public static ConfigEntry<bool> FrogsEnabled => Settings.Frogs.Enabled;

    public static ConfigEntry<bool> FrogsSharks => Settings.Frogs.Sharks;

    public static ConfigEntry<bool> FrogsHeads => Settings.Frogs.Heads;
    public static ConfigEntry<bool> FrogsTurtles => Settings.Frogs.Turtles;

    [SettingsUiHeader("Water Splashes")]
    public static ConfigEntry<bool> SplashesEnabled => Settings.Splashes.Enabled;

    public static ConfigEntry<bool> SplashesSkippingStones => Settings.Splashes.SkippingStones;

    public static KeybindConfigEntry SplashesSkipKey => Settings.Splashes.SkipKey;

    public static ConfigEntry<float> SplashesMaxSkips => Settings.Splashes.MaxSkips;

    public static ConfigEntry<float> SplashesMinSpeed => Settings.Splashes.MinSpeed;

    public static ConfigEntry<float> SplashesThrowSpeed => Settings.Splashes.ThrowSpeed;

    [SettingsUiHeader("Explosives")]
    public static ConfigEntry<bool> ExplosivesEnabled => Settings.Explosives.Enabled;

    public static ConfigEntry<float> ExplosivesTreeRadius => Settings.Explosives.TreeRadius;

    public static ConfigEntry<float> ExplosivesBreakRadius => Settings.Explosives.BreakRadius;

    public static ConfigEntry<bool> ExplosivesDamageBuildings => Settings.Explosives.DamageBuildings;

    [SettingsUiHeader("Props")]
    public static ConfigEntry<bool> PropsTeepeeCollision => Settings.Props.TeepeeCollision;

    public static ConfigEntry<bool> PropsBoneDrops => Settings.Props.BoneDrops;

    [SettingsUiHeader("Nature Sounds")]
    public static ConfigEntry<bool> NatureEnabled => Settings.Nature.Enabled;

    public static ConfigEntry<float> NatureDangerRadius => Settings.Nature.DangerRadius;

    public static ConfigEntry<float> NatureMutedVolume => Settings.Nature.MutedVolume;

    public static ConfigEntry<float> NatureNightBoost => Settings.Nature.NightBoost;

    public static ConfigEntry<float> NatureReturnDelay => Settings.Nature.ReturnDelay;

    public static ConfigEntry<float> NatureGunshotRadius => Settings.Nature.GunshotRadius;

    public static ConfigEntry<float> NatureGunshotQuietSeconds => Settings.Nature.GunshotQuietSeconds;

    public static ConfigEntry<bool> NatureFishFlee => Settings.Nature.FishFlee;

    public static ConfigEntry<float> NatureFishFleeDistance => Settings.Nature.FishFleeDistance;

    public static ConfigEntry<float> NatureFishFleeSpeed => Settings.Nature.FishFleeSpeed;

    [SettingsUiHeader("Destructible Radios")]
    public static ConfigEntry<bool> RadiosEnabled => Settings.Radios.Enabled;

    public static ConfigEntry<bool> RadiosYieldToIndestructibleMods => Settings.Radios.YieldToIndestructibleMods;

    [SettingsUiHeader("Footprints")]
    public static ConfigEntry<bool> FootprintsEnabled => Settings.Footprints.Enabled;

    public static ConfigEntry<float> FootprintsLifetimeMultiplier => Settings.Footprints.LifetimeMultiplier;
    public static ConfigEntry<float> FootprintsVisibleDistance => Settings.Footprints.VisibleDistance;

    [SettingsUiHeader("Graphics")]
    public static ConfigEntry<string> GraphicsLod => Settings.Graphics.Lod;
    public static ConfigEntry<string> GraphicsGlobalIllumination => Settings.Graphics.GlobalIllumination;
    public static ConfigEntry<float> GraphicsGiStrength => Settings.Graphics.GiStrength;
    public static ConfigEntry<string> GraphicsNightSky => Settings.Graphics.NightSky;
    public static ConfigEntry<float> GraphicsStarBrightness => Settings.Graphics.StarBrightness;
    public static ConfigEntry<float> GraphicsMeteorInterval => Settings.Graphics.MeteorInterval;

    [SettingsUiHeader("Inventory Crash Fix")]
    public static ConfigEntry<bool> CrashFixEnabled => Settings.CrashFix.Enabled;

    [SettingsUiHeader("Torches Anywhere")]
    public static ConfigEntry<bool> TorchesEnabled => Settings.Torches.Enabled;

    [SettingsUiHeader("Tree Break Lag Fix")]
    public static ConfigEntry<bool> TreesEnabled => Settings.Trees.Enabled;
    public static ConfigEntry<int> TreesMaxChipBurstsPerFrame => Settings.Trees.MaxChipBurstsPerFrame;

    [SettingsUiHeader("Corpses In Log Sleds")]
    public static ConfigEntry<bool> SledsEnabled => Settings.Sleds.Enabled;

    [SettingsUiHeader("Brute Club")]
    public static ConfigEntry<bool> BruteClubEnabled => Settings.BruteClub.Enabled;

    [SettingsUiHeader("Smoke, Wind And Scent")]
    public static ConfigEntry<bool> SmokeEnabled => Settings.Smoke.Enabled;
    public static ConfigEntry<bool> SmokeSmokeEffects => Settings.Smoke.SmokeEffects;
    public static ConfigEntry<float> SmokeWindStrength => Settings.Smoke.WindStrength;
    public static ConfigEntry<bool> SmokeScent => Settings.Smoke.Scent;
    public static ConfigEntry<float> SmokeScentRange => Settings.Smoke.ScentRange;

    [SettingsUiHeader("Wet Footprints")]
    public static ConfigEntry<bool> WetEnabled => Settings.Wet.Enabled;
    public static ConfigEntry<float> WetDrySeconds => Settings.Wet.DrySeconds;
    public static ConfigEntry<float> WetMarkSeconds => Settings.Wet.MarkSeconds;

    [SettingsUiHeader("Trophy Head Menu")]
    public static ConfigEntry<bool> TrophyMenuEnabled => Settings.TrophyMenu.Enabled;

    [SettingsUiHeader("Executions")]
    public static ConfigEntry<bool> Executions => Settings.Executions;
    public static ConfigEntry<bool> ExecutionEscape => Settings.ExecutionEscape;
    public static ConfigEntry<bool> RecoveryImmunity => Settings.RecoveryImmunity;

    [SettingsUiHeader("The Forest Items")]
    public static ConfigEntry<bool> ForestEnabled => Settings.Forest.Enabled;
    public static ConfigEntry<string> ForestDataPath => Settings.Forest.DataPath;

    [SettingsUiHeader("Glass Shattering")]
    public static ConfigEntry<bool> GlassEnabled => Settings.Glass.Enabled;
    public static ConfigEntry<int> GlassShardsPerBreak => Settings.Glass.ShardsPerBreak;
    public static ConfigEntry<float> GlassShardLifetime => Settings.Glass.ShardLifetime;
    public static ConfigEntry<float> GlassStepDamage => Settings.Glass.StepDamage;
}

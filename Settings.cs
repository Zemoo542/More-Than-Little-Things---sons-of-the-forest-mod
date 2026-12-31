using System;
using System.IO;
using RedLoader;

namespace MoreThanLittleThings;

internal static class Settings
{
    private const string FileName = "MoreThanLittleThings\\MoreThanLittleThings.cfg";
    private const string OldFileName = "ItsTheLittleThings.cfg";

    internal static void Create()
    {
        MigrateOldConfig();
        Heli.Create();
        Weapons.Create();
        Projectiles.Create();
        WaterGore.Create();
        Wildlife.Create();
        Fire.Create();
        Webs.Create();
        Frogs.Create();
        Splashes.Create();
        Explosives.Create();
        Props.Create();
        Nature.Create();
        Radios.Create();
        Footprints.Create();
        Graphics.Create();
        CrashFix.Create();
        Torches.Create();
        Trees.Create();
        Glass.Create();
        Sleds.Create();
        BruteClub.Create();
        Smoke.Create();
        Wet.Create();
        TrophyMenu.Create();
        var executions=Category("Executions","Executions");
        Executions=executions.CreateEntry("Enabled",true,"Enemy Executions",
            "Play a finishing attack on lethal enemy hits. Teammates can interrupt the attacker.");
        ExecutionEscape=executions.CreateEntry("Escape",false,"Mash to Escape",
            "Mash left click or click once in green. A successful combat escape starts a shared 10-minute cooldown. Execution commands are exempt. The demon boss requires a teammate.");
        RecoveryImmunity=executions.CreateEntry("RecoveryImmunity",true,"Revive and Rope Protection",
            "Prevent damage during a multiplayer revive or rope escape and for 1.75 seconds afterward.");
        Forest.Create();
    }

    internal static ConfigEntry<bool> Executions = null!;
    internal static ConfigEntry<bool> RecoveryImmunity = null!;
    internal static ConfigEntry<bool> ExecutionEscape = null!;

    private static void MigrateOldConfig()
    {
        var newPath = ConfigSystem.GetFilePath(FileName);
        var oldPath = ConfigSystem.GetFilePath(OldFileName);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
            if (File.Exists(newPath) || !File.Exists(oldPath))
            {
                return;
            }

            File.WriteAllText(newPath, File.ReadAllText(oldPath).Replace("[ItsTheLittleThings_", "[MoreThanLittleThings_"));
            RLog.Msg($"[{ModMain.ModName}] Copied your settings from {OldFileName} to {FileName}.");
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not migrate {OldFileName}: {exception}");
        }
    }

    private static ConfigCategory Category(string id, string displayName) => ConfigSystem.CreateFileCategory($"MoreThanLittleThings_{id}", displayName, FileName);

    private static ConfigEntry<float> Range(ConfigCategory category, string id, float value, string name, string description, float min, float max)
    {
        var entry = category.CreateEntry(id, value, name, description);
        entry.SetRange(min, max);
        return entry;
    }

    internal static class Heli
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> ShotsToDown = null!;
        internal static ConfigEntry<float> ExplosionShots = null!;
        internal static ConfigEntry<float> HitboxScale = null!;
        internal static ConfigEntry<string> WreckStyle = null!;
        internal static ConfigEntry<float> ForwardBoost = null!;
        internal static ConfigEntry<float> SpinTorque = null!;
        internal static ConfigEntry<float> PitchTorque = null!;
        internal static ConfigEntry<float> CrashLift = null!;
        internal static ConfigEntry<float> TreeClearRadius = null!;
        internal static ConfigEntry<float> BurnSeconds = null!;
        internal static ConfigEntry<float> SmokeClearDistance = null!;
        internal static ConfigEntry<float> LootMin = null!;
        internal static ConfigEntry<float> LootMax = null!;
        internal static ConfigEntry<string> LootTable = null!;
        internal static ConfigEntry<float> ArrowHitsToDown = null!;
        internal static ConfigEntry<bool> ExplosionsInstant = null!;
        internal static ConfigEntry<float> MolotovBurnSeconds = null!;

        internal static void Create()
        {
            var category = Category("Heli", "Heli Shootdown");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Helicopters flying over the island can be shot down.");
            ShotsToDown = Range(category, "ShotsToDown", 3f, "Shots To Down", "Bullet hits on the helicopter body needed to bring it down.", 1f, 50f);
            ExplosionShots = Range(category, "ExplosionShots", 3f, "Explosion Hit Value", "How many shots one grenade, explosive arrow or other blast counts as.", 1f, 50f);
            HitboxScale = Range(category, "HitboxScale", 1.5f, "Hitbox Size", "Hitbox size compared to the helicopter body. Higher makes it easier to hit without a scope.", 1f, 3f);
            WreckStyle = category.CreateEntry("WreckStyle", "Snow", "Wreck Style", "Which intro crash site the helicopter turns into on impact: Snow, Tree or Ocean. It comes with that crash site's suitcases, cases and crates.");
            ForwardBoost = Range(category, "ForwardBoost", 12f, "Forward Momentum", "Extra forward speed in m/s when the helicopter starts falling, so it arcs instead of dropping straight down.", 0f, 40f);
            SpinTorque = Range(category, "SpinTorque", 3f, "Tailspin Strength", "How hard the falling helicopter spins around its rotor axis.", 0f, 10f);
            PitchTorque = Range(category, "PitchTorque", 0.6f, "Nose Dive Strength", "How hard the nose pitches down while falling.", 0f, 5f);
            CrashLift = Range(category, "CrashLift", 0.45f, "Remaining Lift", "Fraction of gravity still cancelled by the damaged rotor. Higher means a longer, slower fall.", 0f, 0.9f);
            TreeClearRadius = Range(category, "TreeClearRadius", 12f, "Tree Clear Radius", "Trees within this many metres of the impact are knocked down. 0 disables it.", 0f, 40f);
            BurnSeconds = Range(category, "BurnSeconds", 180f, "Smoke Time", "Seconds the wreck keeps smoking if you never go near it.", 10f, 1200f);
            SmokeClearDistance = Range(category, "SmokeClearDistance", 25f, "Smoke Clears Within", "The wreck stops smoking once you get this close in metres. 0 keeps it smoking for the full time.", 0f, 100f);
            LootMin = Range(category, "LootMin", 3f, "Fallback Loot Min", "Fewest loot pickups when the crash site wreck cannot be spawned.", 0f, 20f);
            LootMax = Range(category, "LootMax", 5f, "Fallback Loot Max", "Most loot pickups when the crash site wreck cannot be spawned.", 0f, 20f);
            LootTable = category.CreateEntry("LootTable", "370:1,371:1,372:1,457:1,553:2,416:1,418:2,419:1,440:2,387:6", "Fallback Loot Table", "Comma separated itemId:count pairs, used only when the crash site wreck cannot be spawned.");
            ArrowHitsToDown = Range(category, "ArrowHitsToDown", 5f, "Arrow Hits To Down", "Arrow hits on the helicopter body needed to bring it down. Bullets and arrows add up together.", 1f, 50f);
            ExplosionsInstant = category.CreateEntry("ExplosionsInstant", true, "Explosions Down Instantly", "An exploding explosive arrow, grenade or bomb brings the helicopter down at once. Off uses Explosion Hit Value instead.");
            MolotovBurnSeconds = Range(category, "MolotovBurnSeconds", 10f, "Molotov Burn Time", "Seconds a helicopter hit by a lit molotov burns before it goes down.", 1f, 120f);
        }
    }

    internal static class Weapons
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> WaterWashPerSecond = null!;
        internal static ConfigEntry<float> RainWashPerSecond = null!;
        internal static ConfigEntry<float> DropletThreshold = null!;
        internal static ConfigEntry<float> RustPerMinute = null!;
        internal static ConfigEntry<float> RustWearPerSwing = null!;
        internal static ConfigEntry<float> RustMax = null!;
        internal static ConfigEntry<float> RustTint = null!;
        internal static ConfigEntry<float> RifleRounds = null!;
        internal static ConfigEntry<float> RustDamageMultiplier = null!;
        internal static ConfigEntry<float> RustPenaltyThreshold = null!;
        internal static ConfigEntry<float> BloodTarnishRate = null!;

        internal static void Create()
        {
            var category = Category("Weapons", "Weapon Maintenance");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Blood washes off melee weapons in water and rain, and weapons rust in the rain until you use them.");
            WaterWashPerSecond = Range(category, "WaterWashPerSecond", 0.35f, "Water Wash Speed", "Share of the blood washed off per second while the weapon is in water.", 0f, 2f);
            RainWashPerSecond = Range(category, "RainWashPerSecond", 0.02f, "Rain Wash Speed", "Share of the blood washed off per second while standing in the rain.", 0f, 1f);
            DropletThreshold = Range(category, "DropletThreshold", 0.15f, "Blood Cloud Threshold", "How bloody the weapon must be to leave a red cloud when it first goes into water.", 0f, 1f);
            RustPerMinute = Range(category, "RustPerMinute", 0.08f, "Rust Per Minute", "Rust gained per minute in the rain. Entering water cleans the held weapon. Rust lasts for the session only.", 0f, 1f);
            RustWearPerSwing = Range(category, "RustWearPerSwing", 0.2f, "Rust Worn Off Per Swing", "Rust removed each time you swing the weapon.", 0f, 1f);
            RustMax = Range(category, "RustMax", 0.7f, "Maximum Rust", "Highest rust level a weapon can reach.", 0f, 1f);
            RustTint = Range(category, "RustTint", 0.6f, "Rust Colour Strength", "How strongly rust tints the weapon's colour at maximum rust.", 0f, 1f);
            RustDamageMultiplier = Range(category, "RustDamageMultiplier", 0.95f, "Rusty Blade Damage", "Melee damage multiplier while the held weapon is rusted or tarnished.", 0.5f, 1f);
            RustPenaltyThreshold = Range(category, "RustPenaltyThreshold", 0.2f, "Rust Penalty From", "Rust level at which the damage penalty starts.", 0.01f, 1f);
            BloodTarnishRate = Range(category, "BloodTarnishRate", 1f, "Blood Tarnish Speed", "How fast a blood-coated weapon tarnishes compared to rain. 0 disables tarnish from blood.", 0f, 3f);
            RifleRounds = Range(category, "RifleRounds", 5f, "Rifle Rounds", "Rounds the rifle holds at once (vanilla 4). A new rifle comes fully loaded.", 1f, 20f);
        }
    }

    internal static class Projectiles
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> Ricochet = null!;
        internal static ConfigEntry<float> RicochetSpeedKept = null!;
        internal static ConfigEntry<float> RicochetChance = null!;
        internal static ConfigEntry<bool> RopeCutting = null!;
        internal static ConfigEntry<float> RopeHitRadius = null!;
        internal static ConfigEntry<string> HangingNames = null!;

        internal static void Create()
        {
            var category = Category("Projectiles", "Projectile Physics");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Arrows ricochet off metal and arrows or bullets can cut the ropes of hanging bodies.");
            Ricochet = category.CreateEntry("Ricochet", true, "Arrow Ricochets", "Arrows bounce off metal with sparks and a metal hit sound instead of sticking.");
            RicochetSpeedKept = Range(category, "RicochetSpeedKept", 0.5f, "Ricochet Speed Kept", "Share of the arrow's speed kept after bouncing off metal.", 0.05f, 1f);
            RicochetChance = Range(category, "RicochetChance", 0.85f, "Ricochet Chance", "Chance a glancing hit on metal bounces. Head-on hits bounce less often.", 0f, 1f);
            RopeCutting = category.CreateEntry("RopeCutting", true, "Shoot Down Hanging Bodies", "Shooting a hanging body, limb, skeleton or its rope drops it to the ground.");
            RopeHitRadius = Range(category, "RopeHitRadius", 0.3f, "Rope Hit Radius", "How close in metres a shot must pass to a rope or hanging body to drop it.", 0.05f, 1.5f);
            HangingNames = category.CreateEntry("HangingNames", "Hanging,Hung", "Hanging Object Names", "Comma separated name parts that mark a scene object as something hanging that can be shot down.");
        }
    }

    internal static class WaterGore
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> BleedSeconds = null!;
        internal static ConfigEntry<float> BleedDamagePerSecond = null!;
        internal static ConfigEntry<float> BleedFloorPercent = null!;
        internal static ConfigEntry<float> BloodTrailInterval = null!;
        internal static ConfigEntry<float> SharkSightMultiplier = null!;
        internal static ConfigEntry<bool> SharksEatCorpses = null!;
        internal static ConfigEntry<float> CorpseMinDepth = null!;
        internal static ConfigEntry<float> BitesBeforeSinking = null!;
        internal static ConfigEntry<bool> ShootableRaft = null!;
        internal static ConfigEntry<float> RaftShotsToSink = null!;

        internal static void Create()
        {
            var category = Category("WaterGore", "Water Gore And Sharks");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Cuts, stabs, shots and bites make you bleed, and blood in the water draws sharks.");
            BleedSeconds = Range(category, "BleedSeconds", 45f, "Bleed Time", "Seconds an open wound bleeds. Eating or using anything that restores health stops it early.", 0f, 600f);
            BleedDamagePerSecond = Range(category, "BleedDamage", 1.5f, "Bleed Damage Per Second", "Health lost every second while bleeding.", 0f, 10f);
            BleedFloorPercent = Range(category, "BleedFloorPercent", 15f, "Bleeding Stops At", "Bleeding never takes you below this percent of your maximum health.", 0f, 100f);
            BloodTrailInterval = Range(category, "BloodTrailInterval", 0.6f, "Blood Trail Interval", "Seconds between red clouds while you bleed in water.", 0.1f, 5f);
            SharkSightMultiplier = Range(category, "SharkSightMultiplier", 3f, "Detection Range While Bleeding", "How much further away sharks and other AI notice you while you bleed in water.", 1f, 10f);
            SharksEatCorpses = category.CreateEntry("SharksEatCorpses", true, "Sharks Eat Corpses", "Bodies in deep water become shark food, get bitten with blood clouds and sink.");
            CorpseMinDepth = Range(category, "CorpseMinDepth", 2.5f, "Deep Water Depth", "Water depth in metres a body must be in to attract sharks.", 0.5f, 20f);
            BitesBeforeSinking = Range(category, "BitesBeforeSinking", 3f, "Bites Before Sinking", "Shark bites before a body is dragged under.", 1f, 20f);
            ShootableRaft = category.CreateEntry("ShootableRaft", true, "Shootable Pistol Raft", "The pistol life raft sinks with the dead soldier when you shoot it enough times. Its GPS marker and bird spots go with it.");
            RaftShotsToSink = Range(category, "RaftShotsToSink", 3f, "Raft Shots To Sink", "Bullet or arrow hits needed to sink the raft. An explosion sinks it at once. The pistol stays floating on the water where the raft went down.", 1f, 30f);
        }
    }

    internal static class Wildlife
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> MeatLures = null!;
        internal static ConfigEntry<float> LureScanRadius = null!;
        internal static ConfigEntry<float> LureSmellRadius = null!;
        internal static ConfigEntry<float> PlayerTooCloseDistance = null!;
        internal static ConfigEntry<float> SprintScareDistance = null!;
        internal static ConfigEntry<string> LureAnimals = null!;
        internal static ConfigEntry<string> WalkingAnimals = null!;
        internal static ConfigEntry<float> EatSeconds = null!;
        internal static ConfigEntry<bool> CorpseBirds = null!;
        internal static ConfigEntry<float> CorpseBirdDelay = null!;
        internal static ConfigEntry<float> PatrolScareRadius = null!;

        internal static void Create()
        {
            var category = Category("Wildlife", "Wildlife Ecology");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Small animals come for dropped meat and fish, and birds gather on bodies left outside.");
            MeatLures = category.CreateEntry("MeatLures", true, "Meat Lures", "Dropped raw meat and fish attract raccoons, squirrels and seagulls.");
            LureScanRadius = Range(category, "LureScanRadius", 40f, "Lure Scan Radius", "Dropped meat and fish within this many metres of you become lures.", 5f, 150f);
            LureSmellRadius = Range(category, "LureSmellRadius", 90f, "Lure Smell Radius", "Animals within this many metres of dropped food get hungry and go looking for it.", 5f, 300f);
            PlayerTooCloseDistance = Range(category, "PlayerTooCloseDistance", 4f, "Too Close Distance", "Animals ignore food while you stand within this many metres of it.", 0f, 30f);
            SprintScareDistance = Range(category, "SprintScareDistance", 20f, "Sprint Scare Distance", "Animals ignore food while you sprint within this many metres of it.", 0f, 100f);
            LureAnimals = category.CreateEntry("LureAnimalList", "Rabbit,Squirrel,Raccoon,Skunk,Deer,Moose,Duck,Bluebird,Eagle,LandTurtle,Turtle", "Lured Animals", "Comma separated animal types that get hungry near dropped meat and fish and come to eat it. Seagulls already do this in the base game.");
            WalkingAnimals = category.CreateEntry("WalkingAnimals", "Deer,Moose,Skunk,LandTurtle,Turtle,Duck,Bluebird", "Walked To Food", "Animals whose own AI never goes to dropped food. The mod takes over one at a time, walks it to the food, lets it eat and hands it back to its AI.");
            EatSeconds = Range(category, "EatSeconds", 4f, "Eating Time", "Seconds an animal spends at the food before it is gone.", 0.5f, 60f);
            CorpseBirds = category.CreateEntry("CorpseBirds", true, "Birds On Corpses", "Bodies left outdoors attract seagulls and small birds after a while.");
            CorpseBirdDelay = Range(category, "CorpseBirdDelay", 120f, "Corpse Bird Delay", "Seconds a body must lie outside before birds come.", 0f, 1800f);
            PatrolScareRadius = Range(category, "PatrolScareRadius", 20f, "Patrol Scare Radius", "Birds on a body scatter loudly when a living cannibal comes this close.", 2f, 100f);
        }
    }

    internal static class Fire
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> IgniteRadius = null!;
        internal static ConfigEntry<float> SpreadRadius = null!;
        internal static ConfigEntry<float> SpreadInterval = null!;
        internal static ConfigEntry<float> MaxNodesPerCluster = null!;
        internal static ConfigEntry<float> ClusterLifetime = null!;
        internal static ConfigEntry<bool> ForestFires = null!;
        internal static ConfigEntry<float> TreeBurnSeconds = null!;

        internal static void Create()
        {
            var category = Category("Fire", "Fire Spread");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Fire arrows, dropped lit torches and Molotovs set nearby bushes alight and the fire creeps to neighbouring bushes.");
            IgniteRadius = Range(category, "IgniteRadius", 3f, "Ignite Radius", "Bushes within this many metres of the fire source catch fire.", 0.5f, 15f);
            SpreadRadius = Range(category, "SpreadRadius", 4f, "Spread Radius", "How far in metres fire jumps from a burning bush to the next.", 0.5f, 15f);
            SpreadInterval = Range(category, "SpreadInterval", 4f, "Spread Interval", "Seconds between spread steps.", 0.5f, 60f);
            MaxNodesPerCluster = Range(category, "MaxNodesPerCluster", 12f, "Max Bushes Per Fire", "Most bushes one fire can burn before it stops spreading.", 1f, 100f);
            ClusterLifetime = Range(category, "ClusterLifetime", 90f, "Fire Lifetime", "Seconds after which a fire stops spreading.", 5f, 900f);
            ForestFires = category.CreateEntry("ForestFires", true, "Forest Fires", "Trees next to burning bushes catch fire, burn, spread the fire further and fall. Fires with trees in them keep going 4 times longer and can burn 5 times more.");
            TreeBurnSeconds = Range(category, "TreeBurnSeconds", 45f, "Tree Burn Time", "Seconds a tree burns before it falls.", 5f, 300f);
        }
    }

    internal static class Webs
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> BreakOnWalk = null!;
        internal static ConfigEntry<bool> BreakOnHit = null!;
        internal static ConfigEntry<bool> DetachOnTreeCut = null!;
        internal static ConfigEntry<float> SpiderFleeSpeed = null!;

        internal static void Create()
        {
            var category = Category("Webs", "Spider Webs");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Spider webs tear down when you hit them or walk through them, and the spider drops off and runs away.");
            BreakOnWalk = category.CreateEntry("BreakOnWalk", true, "Break When Walked Through", "Walking through a web tears it down.");
            BreakOnHit = category.CreateEntry("BreakOnHit", true, "Break When Hit", "Swinging a weapon at a web or shooting through it tears it down.");
            DetachOnTreeCut = category.CreateEntry("DetachOnTreeCut", true, "Detach On Tree Cut", "When the tree a web hangs from is cut, the web swings down from its other side instead of vanishing.");
            SpiderFleeSpeed = Range(category, "SpiderFleeSpeed", 1.6f, "Spider Flee Speed", "Metres per second a dropped spider runs away at.", 0.2f, 6f);
        }
    }

    internal static class Frogs
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> Sharks = null!;
        internal static ConfigEntry<bool> Heads = null!;
        internal static ConfigEntry<bool> Turtles = null!;

        internal static void Create()
        {
            var category = Category("Frogs", "Skinning");
            Enabled = category.CreateEntry("Enabled", true, "Skinnable Frogs", "Dead frogs stay where they fell and can be skinned with a knife like a squirrel for 1 meat.");
            Sharks = category.CreateEntry("Sharks", true, "Skinnable Sharks", "Dead sharks can be skinned with a knife for 5 meat.");
            Heads = category.CreateEntry("Heads", true, "Frog And Shark Heads", "Skinning a frog or a shark leaves its head, which can be carried, kept in the inventory and mounted on an animal head trophy. Needs a game restart to change.");
            Turtles = category.CreateEntry("Turtles", true, "Skinnable Turtles", "Dead freshwater turtles can be skinned with a knife for 1 meat, a Turtle Shell and a turtle head for the head trophy.");
        }
    }

    internal static class Splashes
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> SkippingStones = null!;
        internal static KeybindConfigEntry SkipKey = null!;
        internal static ConfigEntry<float> MaxSkips = null!;
        internal static ConfigEntry<float> MinSpeed = null!;
        internal static ConfigEntry<float> ThrowSpeed = null!;

        internal static void Create()
        {
            var category = Category("Splashes", "Water Splashes");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Anything with physics that lands in water splashes: thrown items, rocks, logs and bodies. Bigger and faster things make bigger splashes.");
            MinSpeed = Range(category, "MinSpeed", 1.5f, "Min Speed", "Things entering water slower than this many metres per second don't splash.", 0f, 10f);
            SkippingStones = category.CreateEntry("SkippingStones", true, "Skipping Stones", "Press the skipping stone key while holding small rocks to switch skipping stone mode on or off. In skipping mode every thrown small rock bounces off the water up to Max Skips times.");
            SkipKey = category.CreateKeybindEntry("SkipKey", "k", "Skipping Stone Key", "Switches skipping stone mode while holding small rocks.");
            MaxSkips = Range(category, "MaxSkips", 5f, "Max Skips", "Most times one stone bounces off the water.", 1f, 15f);
            ThrowSpeed = Range(category, "ThrowSpeed", 22f, "Skipping Throw Speed", "Metres per second a small rock leaves your hand at in skipping stone mode.", 8f, 40f);
        }
    }

    internal static class Explosives
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> TreeRadius = null!;
        internal static ConfigEntry<float> BreakRadius = null!;
        internal static ConfigEntry<bool> DamageBuildings = null!;

        internal static void Create()
        {
            var category = Category("Explosives", "Explosives");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Grenades and other explosions knock down trees and break bushes, crates and other breakable things.");
            TreeRadius = Range(category, "TreeRadius", 0.6f, "Tree Radius", "Share of the explosion radius in which trees fall. 0 turns it off.", 0f, 1.5f);
            BreakRadius = Range(category, "BreakRadius", 1f, "Break Radius", "Share of the explosion radius in which bushes and breakable things break.", 0f, 1.5f);
            DamageBuildings = category.CreateEntry("DamageBuildings", true, "Damage Buildings", "Explosions damage placed logs and buildings even when the game's Structure Damage option is off.");
        }
    }

    internal static class Props
    {
        internal static ConfigEntry<bool> TeepeeCollision = null!;
        internal static ConfigEntry<bool> BoneDrops = null!;

        internal static void Create()
        {
            var category = Category("Props", "Props");
            TeepeeCollision = category.CreateEntry("TeepeeCollision", true, "Teepee Collision", "Stick teepees on the beaches get solid collision so you can't walk through them.");
            BoneDrops = category.CreateEntry("BoneDrops", true, "Pick Up Cannibal Bones", "The bone a dead cannibal drops can be picked up as 1 bone.");
        }
    }

    internal static class Nature
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> DangerRadius = null!;
        internal static ConfigEntry<float> MutedVolume = null!;
        internal static ConfigEntry<float> NightBoost = null!;
        internal static ConfigEntry<float> ReturnDelay = null!;
        internal static ConfigEntry<float> GunshotRadius = null!;
        internal static ConfigEntry<float> GunshotQuietSeconds = null!;
        internal static ConfigEntry<bool> FishFlee = null!;
        internal static ConfigEntry<float> FishFleeDistance = null!;
        internal static ConfigEntry<float> FishFleeSpeed = null!;

        internal static void Create()
        {
            var category = Category("Nature", "Nature Sounds");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Birds and animals go quiet when mutants are near or after gunshots, and animals run from gunshots. At night the crickets are a little louder and go quiet when cannibals or mutants are near.");
            DangerRadius = Range(category, "DangerRadius", 40f, "Danger Distance", "How close in metres a mutant or cannibal must be for nature to go quiet.", 5f, 150f);
            MutedVolume = Range(category, "MutedVolume", 0f, "Muted Volume", "Volume of the nature sounds while they are quiet (0 is silent, 1 is normal).", 0f, 1f);
            NightBoost = Range(category, "NightBoost", 1.15f, "Night Cricket Volume", "Volume of the crickets at night when nothing is near (1 is vanilla).", 1f, 2f);
            ReturnDelay = Range(category, "ReturnDelay", 10f, "Return Delay", "Seconds nature stays quiet after the last cannibal or mutant is killed or gone.", 0f, 120f);
            GunshotRadius = Range(category, "GunshotRadius", 80f, "Gunshot Scare Distance", "Animals within this many metres run from your gunshots (not sharks, orcas, cannibals or mutants).", 10f, 300f);
            GunshotQuietSeconds = Range(category, "GunshotQuietSeconds", 25f, "Quiet After Gunshot", "Seconds birds, animals and crickets stay quiet after a gunshot.", 0f, 180f);
            FishFlee = category.CreateEntry("FishFlee", true, "Fish Flee", "Fish swim away from you when you chase them in the water.");
            FishFleeDistance = Range(category, "FishFleeDistance", 6f, "Fish Flee Distance", "How close in metres you must swim to a fish before it darts away.", 1f, 20f);
            FishFleeSpeed = Range(category, "FishFleeSpeed", 4.5f, "Fish Flee Speed", "Speed in metres per second of a fleeing fish.", 1f, 15f);
        }
    }

    internal static class Radios
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> YieldToIndestructibleMods = null!;

        internal static void Create()
        {
            var category = Category("Radios", "Destructible Radios");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "A playing radio goes silent on the first hit and breaks on the second. A radio that is off breaks on the first hit.");
            YieldToIndestructibleMods = category.CreateEntry("YieldToIndestructibleMods", true, "Yield To Indestructible Mods", "When an indestructible radio mod is installed, hits still silence a playing radio but never break it.");
        }
    }

    internal static class Footprints
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> LifetimeMultiplier = null!;
        internal static ConfigEntry<float> VisibleDistance = null!;

        internal static void Create()
        {
            var category = Category("Footprints", "Footprints");
            Enabled = category.CreateEntry("Enabled", true, "Longer Footprints", "Footprints in snow, mud and sand last longer before fading. Applies to footprints that start after loading a save.");
            LifetimeMultiplier = Range(category, "LifetimeMultiplier", 3f, "Footprint Lifetime", "How many times longer footprints last than vanilla.", 1f, 10f);
            VisibleDistance = Range(category, "VisibleDistance", 40f, "Footprint View Distance", "Footprints stay visible up to this many metres away instead of vanishing a few steps behind you.", 5f, 150f);
        }
    }

    internal static class Torches
    {
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Create()
        {
            var category = Category("Torches", "Torches Anywhere");
            Enabled = category.CreateEntry("Enabled", true, "Torches On Any Surface", "Wall torches from the guide book can be placed on the ground, rocks and logs, aligned to the surface, not only on walls.");
        }
    }

    internal static class Trees
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<int> MaxChipBurstsPerFrame = null!;

        internal static void Create()
        {
            var category = Category("Trees", "Tree Break Lag Fix");
            Enabled = category.CreateEntry("Enabled", true, "Tree Break Lag Fix", "Warms up tree chopping effects after loading and spreads chip bursts over frames so the first hit and falling trees do not stutter.");
            MaxChipBurstsPerFrame = category.CreateEntry("MaxChipBurstsPerFrame", 2, "Chip Bursts Per Frame", "How many wood chip bursts may spawn in one frame. Extra bursts are skipped.");
            MaxChipBurstsPerFrame.SetRange(1, 10);
        }
    }

    internal static class Sleds
    {
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Create()
        {
            var category = Category("Sleds", "Corpses In Log Sleds");
            Enabled = category.CreateEntry("Enabled", true, "Corpses In Log Sleds", "Drop a carried body while looking at a log sled to load it into the sled bed (two per sled). Pick it up again to unload it.");
        }
    }

    internal static class BruteClub
    {
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Create()
        {
            var category = Category("BruteClub", "Brute Club");
            Enabled = category.CreateEntry("Enabled", true, "Brute Club", "Dead brute cannibals drop their club as a lootable weapon: 1.3x damage, 2x block strength, 0.9x swing speed compared to a crafted club. Needs a game restart to change.");
        }
    }

    internal static class Smoke
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> SmokeEffects = null!;
        internal static ConfigEntry<float> WindStrength = null!;
        internal static ConfigEntry<bool> Scent = null!;
        internal static ConfigEntry<float> ScentRange = null!;

        internal static void Create()
        {
            var category = Category("Smoke", "Smoke, Wind And Scent");
            Enabled = category.CreateEntry("Enabled", true, "Smoke And Scent", "Campfire smoke drifts with the wind, standing in the smoke makes you cough, and animals downwind smell you from further away.");
            SmokeEffects = category.CreateEntry("SmokeEffects", true, "Cough In Smoke", "Standing in a campfire's downwind smoke makes you cough and darkens the screen edges.");
            WindStrength = Range(category, "WindStrength", 1.5f, "Smoke Drift", "How strongly the wind pushes campfire smoke.", 0f, 5f);
            Scent = category.CreateEntry("Scent", true, "Animals Smell You", "Animals downwind of you notice you from much further away and flee.");
            ScentRange = Range(category, "ScentRange", 45f, "Scent Range", "How far downwind animals can smell you, in metres.", 10f, 120f);
        }
    }

    internal static class Wet
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> DrySeconds = null!;
        internal static ConfigEntry<float> MarkSeconds = null!;

        internal static void Create()
        {
            var category = Category("Wet", "Wet Footprints");
            Enabled = category.CreateEntry("Enabled", true, "Wet Footprints", "After leaving water, or indoors while soaked from rain, you leave wet footprints and drips on wood, rock and bunker floors until you dry. You dry four times faster near a lit fire.");
            DrySeconds = Range(category, "DrySeconds", 120f, "Drying Time", "Seconds until you stop dripping after leaving water.", 20f, 600f);
            MarkSeconds = Range(category, "MarkSeconds", 60f, "Wet Mark Lifetime", "Seconds before a wet footprint or drip dries up.", 10f, 300f);
        }
    }

    internal static class TrophyMenu
    {
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Create()
        {
            var category = Category("TrophyMenu", "Trophy Head Menu");
            Enabled = category.CreateEntry("Enabled", true, "Trophy Head Menu", "Look at an animal head trophy mount and hold X to pick which head to take out from a list, instead of cycling heads in your hand.");
        }
    }

    internal static class Forest
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<string> DataPath = null!;
        internal static ConfigEntry<bool> ShownMissingWarning = null!;

        internal static void Create()
        {
            var category = Category("Forest", "The Forest Items");
            Enabled = category.CreateEntry("Enabled", true, "The Forest Items", "Items ported from The Forest, loaded from your own The Forest install: Upgraded Rock, Upgraded Spear, Incendiary Spear, Head Bomb, Tennis Racket, Rabbit Hide, Quiver, Stick Bag, Rock Bag, Small Rock Bag, Spear Bag, Berry Pouch, Rabbit Fur Boots and Climbing Axe. Needs a game restart to change.");
            DataPath = category.CreateEntry("TheForestDataPath", "", "The Forest Data Path", "Optional path to The Forest's TheForest_Data folder, used when The Forest is not found on Steam or in the mod folder.");
            ShownMissingWarning = category.CreateEntry("HasShownMissingTheForestWarning", false, "Missing The Forest Notice Shown", "Set once the main menu notice about a missing The Forest install was shown.");
        }
    }

    internal static class Glass
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<int> ShardsPerBreak = null!;
        internal static ConfigEntry<float> ShardLifetime = null!;
        internal static ConfigEntry<float> StepDamage = null!;

        internal static void Create()
        {
            var category = Category("Glass", "Glass Shattering");
            Enabled = category.CreateEntry("Enabled", true, "Glass Shattering", "Unlit molotovs and breakable glass leave shards on the ground. Stepping on shards crushes them, cuts you a little and alerts nearby enemies.");
            ShardsPerBreak = category.CreateEntry("ShardsPerBreak", 14, "Shards Per Break", "How many glass shards one break leaves behind.");
            ShardsPerBreak.SetRange(3, 40);
            ShardLifetime = Range(category, "ShardLifetime", 600f, "Shard Lifetime", "Seconds before shards disappear.", 30f, 3600f);
            StepDamage = Range(category, "StepDamage", 1f, "Step Damage", "Health lost each time you crush shards underfoot.", 0f, 10f);
        }
    }

    internal static class Graphics
    {
        internal static ConfigEntry<string> Lod = null!;
        internal static ConfigEntry<string> GlobalIllumination = null!;
        internal static ConfigEntry<float> GiStrength = null!;
        internal static ConfigEntry<string> NightSky = null!;
        internal static ConfigEntry<float> StarBrightness = null!;
        internal static ConfigEntry<float> MeteorInterval = null!;

        internal static void Create()
        {
            var category = Category("Graphics", "Graphics");
            Lod = category.CreateEntry("Lod", "Overhauled", "LOD", "Level of detail distance: Low, Default or Overhauled. Overhauled keeps objects detailed much further away.");
            Lod.SetOptions(Modules.LodModule.Presets);
            GlobalIllumination = category.CreateEntry("GlobalIllumination", "Off", "Global Illumination", "Bounce light from the sun, moon, fires, torches and flashlights: Off, Low, Normal, High or Overhauled. Higher tiers cost more performance.");
            GlobalIllumination.SetOptions(Modules.GlobalIlluminationModule.Presets);
            GiStrength = Range(category, "GiStrength", 1f, "Bounce Light Strength", "Overall brightness of the bounce light.", 0.2f, 3f);
            NightSky = category.CreateEntry("NightSky", "Overhauled", "Night Sky", "Off keeps the vanilla night sky. Overhauled makes stars brighter and adds shooting stars and meteor streaks.");
            NightSky.SetOptions(Modules.NightSkyModule.Presets);
            StarBrightness = Range(category, "StarBrightness", 2.5f, "Star Brightness", "How much brighter the stars are with the Overhauled night sky.", 1f, 6f);
            MeteorInterval = Range(category, "MeteorInterval", 45f, "Seconds Between Meteors", "Average time between shooting stars at night.", 5f, 300f);
        }
    }

    internal static class CrashFix
    {
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Create()
        {
            var category = Category("CrashFix", "Inventory Crash Fix");
            Enabled = category.CreateEntry("Enabled", true, "Enabled", "Built-in copy of BlueprintPrefabFix and InjectedGcFix. It stays off while those mods are installed. Needs a restart.");
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Animation.Mae;
using Sons.Gameplay;
using Sons.StatSystem;
using Il2CppInterop.Runtime;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class WildlifeEcologyModule : IModule
{
    private const float LureScanInterval = 2f;
    private const float CorpseScanInterval = 5f;
    private const float BirdScatterRadius = 15f;
    private const float BirdReturnSeconds = 90f;
    private const float NoticeDistance = 8f;
    private const float EatDistance = 3f;
    private static readonly int[] LureItems = { ItemTools.Identifiers.Meat, ItemTools.Identifiers.Fish };
    private static readonly VailActorTypeId[] BirdTypes = { VailActorTypeId.Seagull, VailActorTypeId.Bluebird };

    private sealed class Lure
    {
        public PickUp Pickup = null!;
        public readonly List<ConsumableStimuli> Stimuli = new();
        public readonly Dictionary<int, float> ArrivedAt = new();
        public readonly HashSet<int> Noticed = new();
        public Drive? Driver;
        public float NextPick;
    }

    private sealed class Drive
    {
        public VailActor Actor = null!;
        public float LastProgress;
        public float Best = float.MaxValue;
        public float ArrivedAt = -1f;
    }

    private sealed class CorpseSite
    {
        public VailActor Actor = null!;
        public float FirstSeen;
        public LandingSpotStimuli? Landing;
        public float QuietUntil;
    }

    private static readonly Dictionary<int, Lure> Lures = new();
    private static readonly Dictionary<int, CorpseSite> CorpseSites = new();
    private const float DriveEatDistance = 1.6f;
    private const float DriveGiveUpSeconds = 60f;
    private const float DriveRetrySeconds = 60f;
    private const float DriveWalkSpeed = 1.2f;
    private static readonly Dictionary<int, float> GaveUpUntil = new();
    private static readonly HashSet<int> Driven = new();
    private static readonly HashSet<VailActorTypeId> DrivenTypes = new();
    private static string? _drivenSource;
    private static MeatStimuli? _meatTemplate;
    private static TrapBaitStimuli? _baitTemplate;
    private static PlantFoodStimuli? _plantTemplate;
    private static LakeFoodStimuli? _lakeTemplate;
    private static readonly Dictionary<int, float> HungrySince = new();
    private const float HungerRefresh = 30f;
    private static float _nextLureScan;
    private static float _nextCorpseScan;
    private static float _instantBirdsUntil;
    private static string _lureAnimalsSource = string.Empty;
    private static readonly HashSet<VailActorTypeId> LureAnimalTypes = new();

    public string Name => "Wildlife Ecology";

    internal static string Describe() => $"{Lures.Count} meat lure(s), {CorpseSites.Count} outdoor body site(s), {CorpseSites.Values.Count(site => site.Landing != null)} with birds landing.";

    internal static void MakeBirdsReady()
    {
        foreach (var site in CorpseSites.Values)
        {
            site.FirstSeen = -100000f;
            site.QuietUntil = 0f;
        }

        _nextCorpseScan = 0f;
        _nextLureScan = 0f;
        _instantBirdsUntil = Time.time + 15f;
    }

    public bool Enabled => Settings.Wildlife.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        foreach (var lure in Lures.Values)
        {
            Release(lure);
        }

        GaveUpUntil.Clear();
        Driven.Clear();
        Lures.Clear();
        CorpseSites.Clear();
        _meatTemplate = null;
        _baitTemplate = null;
        _plantTemplate = null;
        _lakeTemplate = null;
        HungrySince.Clear();
        _nextLureScan = 0f;
        _nextCorpseScan = 0f;
    }

    public void Update()
    {
        if (Settings.Wildlife.MeatLures.Value)
        {
            UpdateLures();
        }

        if (Settings.Wildlife.CorpseBirds.Value && Time.time >= _nextCorpseScan)
        {
            _nextCorpseScan = Time.time + CorpseScanInterval;
            UpdateCorpseBirds();
        }
    }

    private static void UpdateLures()
    {
        var player = LocalPlayer.Transform.position;
        if (Time.time >= _nextLureScan)
        {
            _nextLureScan = Time.time + LureScanInterval;
            foreach (var itemId in LureItems)
            {
                foreach (var pickup in GameTools.PickupsNear(player, Settings.Wildlife.LureScanRadius.Value, itemId))
                {
                    var id = pickup.GetInstanceID();
                    if (!Lures.ContainsKey(id) && pickup.TryCast<GatherablePickup>() == null && pickup.name != WaterGoreAndSharksModule.BaitName)
                    {
                        AddLure(id, pickup);
                    }
                }
            }
        }

        var sprinting = LocalPlayer.FpCharacter != null && LocalPlayer.FpCharacter.IsRunning;
        var tooClose = Settings.Wildlife.PlayerTooCloseDistance.Value;
        var sprintScare = Settings.Wildlife.SprintScareDistance.Value;
        var gone = new List<int>();
        List<VailActor>? animals = null;
        foreach (var (id, lure) in Lures)
        {
            if (lure.Pickup == null)
            {
                gone.Add(id);
                continue;
            }

            var food = lure.Pickup.transform.position;
            var distance = Vector3.Distance(player, food);
            var spooked = distance < tooClose || (sprinting && distance < sprintScare);
            foreach (var stimuli in lure.Stimuli)
            {
                if (stimuli != null && stimuli.IsValid() == spooked)
                {
                    stimuli.SetValid(!spooked);
                }
            }

            if (spooked)
            {
                lure.ArrivedAt.Clear();
                Release(lure);
                continue;
            }

            animals ??= LureCandidates();
            if (WatchDiners(lure, food, animals) || UpdateDriver(lure, food, animals))
            {
                gone.Add(id);
            }
        }

        foreach (var id in gone)
        {
            if (Lures.TryGetValue(id, out var lure))
            {
                Release(lure);
            }

            Lures.Remove(id);
        }
    }

    private static List<VailActor> LureCandidates()
    {
        var source = Settings.Wildlife.LureAnimals.Value;
        if (source != _lureAnimalsSource)
        {
            _lureAnimalsSource = source;
            LureAnimalTypes.Clear();
            foreach (var name in source.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
            {
                if (System.Enum.TryParse<VailActorTypeId>(name, true, out var type))
                {
                    LureAnimalTypes.Add(type);
                }
                else
                {
                    RLog.Warning($"[{ModMain.ModName}] Unknown animal '{name}' in LureAnimals.");
                }
            }
        }

        return GameTools.ActiveActors().FindAll(actor => LureAnimalTypes.Contains(actor.TypeId) && !actor.IsDead());
    }

    private static bool UpdateDriver(Lure lure, Vector3 food, List<VailActor> animals)
    {
        if (lure.Driver == null)
        {
            if (Time.time >= lure.NextPick)
            {
                lure.NextPick = Time.time + 2f;
                StartDriver(lure, food, animals);
            }

            return false;
        }

        var drive = lure.Driver;
        var actor = drive.Actor;
        if (actor == null || actor.IsDead() || actor.IsScared())
        {
            Release(lure);
            return false;
        }

        var position = actor.transform.position;
        var distance = Vector3.Distance(position, food);
        if (distance <= DriveEatDistance)
        {
            SetWalking(actor, 0f);
            if (drive.ArrivedAt < 0f)
            {
                drive.ArrivedAt = Time.time;
                RLog.Msg($"[{ModMain.ModName}] {actor.TypeId} reached '{lure.Pickup.name}' and is eating.");
            }
            else if (Time.time - drive.ArrivedAt >= Settings.Wildlife.EatSeconds.Value)
            {
                RLog.Msg($"[{ModMain.ModName}] {actor.TypeId} ate '{lure.Pickup.name}'.");
                Object.Destroy(lure.Pickup.gameObject);
                return true;
            }

            return false;
        }

        if (Time.time - drive.LastProgress > DriveGiveUpSeconds)
        {
            RLog.Msg($"[{ModMain.ModName}] {actor.TypeId} took too long to reach '{lure.Pickup.name}', giving it back to its own AI.");
            GaveUpUntil[actor.GetInstanceID()] = Time.time + DriveRetrySeconds;
            Release(lure);
            return false;
        }

        var heading = Vector3.ProjectOnPlane(food - position, Vector3.up).normalized;
        var next = position + heading * DriveWalkSpeed * Time.deltaTime;
        if (Physics.Raycast(next + Vector3.up * 3f, Vector3.down, out var ground, 8f, Construction.Utils.Layers.GroundMask, QueryTriggerInteraction.Ignore))
        {
            next.y = ground.point.y;
        }

        actor.SetPositionAndRotation(next, Quaternion.Slerp(actor.transform.rotation, Quaternion.LookRotation(heading), 5f * Time.deltaTime), true);
        SetWalking(actor, 1f);
        return false;
    }

    private static void SetWalking(VailActor actor, float speed)
    {
        var animator = actor._animator;
        if (animator != null)
        {
            actor._speedFloatParam.SetFloat(speed, animator);
        }
    }

    private static void StartDriver(Lure lure, Vector3 food, List<VailActor> animals)
    {
        var source = Settings.Wildlife.WalkingAnimals.Value;
        if (source != _drivenSource)
        {
            _drivenSource = source;
            DrivenTypes.Clear();
            foreach (var name in source.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
            {
                if (System.Enum.TryParse<VailActorTypeId>(name, true, out var type))
                {
                    DrivenTypes.Add(type);
                }
            }
        }

        VailActor? best = null;
        var bestDistance = Settings.Wildlife.LureSmellRadius.Value;
        foreach (var animal in animals)
        {
            var id = animal.GetInstanceID();
            if (!DrivenTypes.Contains(animal.TypeId) || Driven.Contains(id) || animal.IsScared() || (GaveUpUntil.TryGetValue(id, out var until) && Time.time < until))
            {
                continue;
            }

            var distance = Vector3.Distance(animal.transform.position, food);
            if (distance < bestDistance)
            {
                best = animal;
                bestDistance = distance;
            }
        }

        if (best == null)
        {
            return;
        }

        try
        {
            best.EnableController(false);
        }
        catch (System.Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not take over {best.TypeId}'s AI: {exception}");
            GaveUpUntil[best.GetInstanceID()] = float.MaxValue;
            return;
        }

        Driven.Add(best.GetInstanceID());
        lure.Driver = new Drive { Actor = best, LastProgress = Time.time };
        RLog.Msg($"[{ModMain.ModName}] {best.TypeId} smells '{lure.Pickup.name}' {bestDistance:F0} m away and walks over.");
    }

    private static void Release(Lure lure)
    {
        var drive = lure.Driver;
        lure.Driver = null;
        if (drive?.Actor == null)
        {
            return;
        }

        Driven.Remove(drive.Actor.GetInstanceID());
        SetWalking(drive.Actor, 0f);
        try
        {
            drive.Actor.EnableController(true);
        }
        catch (System.Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not give {drive.Actor.TypeId} its AI back: {exception}");
        }
    }

    private static bool WatchDiners(Lure lure, Vector3 food, List<VailActor> animals)
    {
        foreach (var animal in animals)
        {
            if (animal.TypeId == VailActorTypeId.Seagull)
            {
                continue;
            }

            var id = animal.GetInstanceID();
            var distance = Vector3.Distance(animal.transform.position, food);
            if (distance <= Settings.Wildlife.LureSmellRadius.Value)
            {
                var first = !HungrySince.TryGetValue(id, out var since);
                if (first || Time.time - since > HungerRefresh)
                {
                    HungrySince[id] = Time.time;
                    GameTools.MakeHungry(animal, first);
                }
            }

            if (distance <= NoticeDistance && lure.Noticed.Add(id))
            {
                RLog.Msg($"[{ModMain.ModName}] {animal.TypeId} came within {distance:F1} m of '{lure.Pickup.name}'.");
            }

            if (distance > EatDistance || animal.IsScared())
            {
                lure.ArrivedAt.Remove(id);
                continue;
            }

            if (!lure.ArrivedAt.TryGetValue(id, out var arrived))
            {
                lure.ArrivedAt[id] = Time.time;
                RLog.Msg($"[{ModMain.ModName}] {animal.TypeId} reached '{lure.Pickup.name}' ({distance:F1} m).");
                continue;
            }

            if (Time.time - arrived >= Settings.Wildlife.EatSeconds.Value)
            {
                RLog.Msg($"[{ModMain.ModName}] {animal.TypeId} ate '{lure.Pickup.name}'.");
                Object.Destroy(lure.Pickup.gameObject);
                return true;
            }
        }

        return false;
    }

    private static void AddLure(int id, PickUp pickup)
    {
        var lure = new Lure { Pickup = pickup };
        _meatTemplate ??= GameTools.FindLoaded<MeatStimuli>();
        _baitTemplate ??= GameTools.FindLoaded<TrapBaitStimuli>();
        _plantTemplate ??= GameTools.FindLoaded<PlantFoodStimuli>();
        _lakeTemplate ??= GameTools.FindLoaded<LakeFoodStimuli>();
        Attach(lure, _meatTemplate, true);
        Attach(lure, _baitTemplate, false);
        Attach(lure, _plantTemplate, false);
        Attach(lure, _lakeTemplate, false);
        foreach (var stimuli in lure.Stimuli)
        {
            stimuli.SetToClosestNavGraph();
        }

        Lures[id] = lure;
        RLog.Msg($"[{ModMain.ModName}] Dropped '{pickup.name}' smells like meat{(_meatTemplate == null ? "*" : "")}, bait{(_baitTemplate == null ? "*" : "")}, plants{(_plantTemplate == null ? "*" : "")} and lake food{(_lakeTemplate == null ? "*" : "")} (* = built-in settings, no game template loaded).");
    }

    private static void Attach<T>(Lure lure, T? template, bool bloody) where T : ConsumableStimuli
    {
        var target = lure.Pickup.gameObject;
        lure.Stimuli.Add(GameTools.AddStimuli<T>(lure.Pickup.transform, Vector3.zero, food =>
        {
            if (template != null)
            {
                GameTools.CopyConsumable(food, template, target);
                return;
            }

            food._uses = 1;
            food._cooldown = 0f;
            food._consumeTime = Settings.Wildlife.EatSeconds.Value;
            food._isBloody = bloody;
            food._destroyGameObject = target;
        }));
    }

    private static void UpdateCorpseBirds()
    {
        var player = LocalPlayer.Transform.position;
        var actors = GameTools.ActiveActors();
        var cannibals = actors.FindAll(actor => actor.ClassId == VailActorClassId.Cannibal && !actor.IsDead());
        var birds = actors.FindAll(actor => System.Array.IndexOf(BirdTypes, actor.TypeId) >= 0 && !actor.IsDead());
        var seen = new HashSet<int>();
        foreach (var actor in actors)
        {
            if (!actor.IsDead() || actor.ClassId == VailActorClassId.Animal && actor.TypeId != VailActorTypeId.Deer && actor.TypeId != VailActorTypeId.Moose)
            {
                continue;
            }

            var position = actor.transform.position;
            if ((position - player).sqrMagnitude > 250f * 250f || GameTools.HasRoofOverhead(position + Vector3.up) || GameTools.TryWaterDepth(position, out _, out _))
            {
                continue;
            }

            var id = actor.GetInstanceID();
            seen.Add(id);
            if (!CorpseSites.TryGetValue(id, out var site))
            {
                site = new CorpseSite { Actor = actor, FirstSeen = Time.time < _instantBirdsUntil ? -100000f : Time.time };
                CorpseSites[id] = site;
            }

            UpdateCorpseSite(site, position, cannibals, birds);
        }

        var stale = new List<int>();
        foreach (var (id, site) in CorpseSites)
        {
            if (!seen.Contains(id))
            {
                if (site.Landing != null)
                {
                    Object.Destroy(site.Landing.gameObject);
                }

                stale.Add(id);
            }
        }

        foreach (var id in stale)
        {
            CorpseSites.Remove(id);
        }
    }

    private static void UpdateCorpseSite(CorpseSite site, Vector3 position, List<VailActor> cannibals, List<VailActor> birds)
    {
        var patrolRadius = Settings.Wildlife.PatrolScareRadius.Value;
        var patrolNear = cannibals.Exists(cannibal => (cannibal.transform.position - position).sqrMagnitude < patrolRadius * patrolRadius);
        if (patrolNear && site.Landing != null)
        {
            Scatter(site, position, birds);
            return;
        }

        var ready = Time.time - site.FirstSeen >= Settings.Wildlife.CorpseBirdDelay.Value && Time.time >= site.QuietUntil;
        if (ready && site.Landing == null)
        {
            site.Landing = GameTools.AddStimuli<LandingSpotStimuli>(site.Actor.transform, Vector3.up * 0.3f, _ => { });
            RLog.Msg($"[{ModMain.ModName}] Birds are gathering on '{site.Actor.name}'.");
        }
    }

    private static void Scatter(CorpseSite site, Vector3 position, List<VailActor> birds)
    {
        Object.Destroy(site.Landing!.gameObject);
        site.Landing = null;
        site.QuietUntil = Time.time + BirdReturnSeconds;
        var scattered = 0;
        foreach (var bird in birds)
        {
            if ((bird.transform.position - position).sqrMagnitude < BirdScatterRadius * BirdScatterRadius)
            {
                bird.SetIsScared(true);
                scattered++;
            }
        }

        GameTools.PlayEvent(GameTools.ResolveEvent("takeoff", "bird"), position + Vector3.up);
        RLog.Msg($"[{ModMain.ModName}] A patrol scared {scattered} bird(s) off '{site.Actor.name}'.");
    }
}

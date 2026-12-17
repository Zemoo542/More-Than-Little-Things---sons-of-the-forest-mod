using System;
using System.Collections.Generic;
using FMOD.Studio;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Environment;
using TheForest.Utils;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class NatureSoundsModule : IModule
{
    private const float ScanInterval = 0.5f;
    private const float ReportDelay = 2.5f;
    private const int MaxReports = 4;
    private const float FadeOutSeconds = 1.5f;
    private const float FadeInSeconds = 5f;

    private sealed class SoundGroup
    {
        public SoundGroup(string name)
        {
            Name = name;
        }

        public readonly string Name;
        public readonly List<EventDescription> Events = new();
        public readonly List<string> Paths = new();
        public float Volume = 1f;
        public float Applied = 1f;
    }

    private static readonly SoundGroup Ambience = new("ambience");
    private static readonly SoundGroup Crickets = new("crickets");
    private static readonly SoundGroup Calls = new("animal calls");
    private static readonly List<EventInstance> TestCrickets = new();
    private static readonly List<(string Path, EventDescription Description)> AllEvents = new();
    private static bool _wasQuiet;
    private static float _reportAt = -1f;
    private static int _reports;
    private static bool _resolved;
    private static bool _mutantNear;
    private static bool _cannibalNear;
    private static float _mutantUntil;
    private static float _cannibalUntil;
    private static float _silentUntil;
    private static float _nextScan;

    public string Name => "Nature Sounds";

    public bool Enabled => Settings.Nature.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
    }

    public void OnGameStart(string modFolder)
    {
    }

    public void OnSceneChanged(bool inGame)
    {
        _mutantNear = false;
        _cannibalNear = false;
        _silentUntil = 0f;
        _mutantUntil = 0f;
        _cannibalUntil = 0f;
        Ambience.Volume = Crickets.Volume = Calls.Volume = 1f;
        StopTestCrickets();
    }

    public void Update()
    {
        if (!_resolved && !Resolve())
        {
            return;
        }

        if (Time.time >= _nextScan)
        {
            _nextScan = Time.time + ScanInterval;
            ScanForDanger();
        }

        var night = TimeOfDayHolder.IsNight();
        var quiet = Settings.Nature.MutedVolume.Value;
        var silent = Time.time < _silentUntil;
        Fade(Ambience, _mutantNear || silent || (night && _cannibalNear) ? quiet : 1f);
        Fade(Crickets, _mutantNear || _cannibalNear || silent ? quiet : night ? Settings.Nature.NightBoost.Value : 1f);
        Fade(Calls, _mutantNear || silent ? quiet : 1f);
        FollowPlayer();
        Apply(Ambience);
        Apply(Crickets);
        Apply(Calls);

        var quietNow = Ambience.Volume < 0.999f || Crickets.Volume < 0.999f || Calls.Volume < 0.999f;
        if (quietNow && !_wasQuiet && _reports < MaxReports)
        {
            _reportAt = Time.time + ReportDelay;
        }

        _wasQuiet = quietNow;
        if (_reportAt > 0f && Time.time >= _reportAt)
        {
            _reportAt = -1f;
            _reports++;
            ReportPlaying();
        }
    }

    internal static void Silence(float seconds)
    {
        _silentUntil = Mathf.Max(_silentUntil, Time.time + seconds);
    }

    internal static string Describe() =>
        $"Nature sounds: mutant near {_mutantNear}, cannibal near {_cannibalNear}, night {TimeOfDayHolder.IsNight()}, gunshot silence {Mathf.Max(0f, _silentUntil - Time.time):F0}s, ambience {Ambience.Volume:F2}, crickets {Crickets.Volume:F2}, animal calls {Calls.Volume:F2}.";

    internal static string ToggleTestCrickets()
    {
        if (TestCrickets.Count > 0)
        {
            StopTestCrickets();
            return "Stopped the test crickets.";
        }

        if (!_resolved || !FMOD_StudioSystem.TryGetInstance(out var studio))
        {
            return "The nature sounds are not ready yet.";
        }

        foreach (var path in Crickets.Paths)
        {
            var instance = studio.GetEvent(path);
            if (!instance.isValid())
            {
                continue;
            }

            instance.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(LocalPlayer.Transform.position));
            instance.start();
            TestCrickets.Add(instance);
        }

        return $"Playing {TestCrickets.Count} cricket sound(s) around you: {string.Join(", ", Crickets.Paths)}. Run the command again to stop.";
    }

    private static void StopTestCrickets()
    {
        foreach (var instance in TestCrickets)
        {
            instance.stop(STOP_MODE.ALLOWFADEOUT);
            instance.release();
        }

        TestCrickets.Clear();
    }

    private static void FollowPlayer()
    {
        if (TestCrickets.Count == 0 || LocalPlayer.Transform == null)
        {
            return;
        }

        var attributes = FMODUnity.RuntimeUtils.To3DAttributes(LocalPlayer.Transform.position + Vector3.up);
        foreach (var instance in TestCrickets)
        {
            instance.set3DAttributes(attributes);
        }
    }

    private static bool Resolve()
    {
        if (!FMOD_StudioSystem.TryGetInstance(out var studio) || !FMOD_StudioSystem.HasBanksLoaded)
        {
            return false;
        }

        var events = studio.DumpAllEvents();
        if (events == null || events.Count == 0)
        {
            return false;
        }

        _resolved = true;
        for (var i = 0; i < events.Count; i++)
        {
            var path = events[i];
            var everything = studio.GetEventDescription(path, false);
            if (everything.isValid())
            {
                AllEvents.Add((path, everything));
            }

            var group = IsCricket(path) ? Crickets : IsAmbience(path) ? Ambience : IsCall(path) ? Calls : null;
            if (group == null)
            {
                continue;
            }

            var description = studio.GetEventDescription(path, false);
            if (description.isValid())
            {
                group.Events.Add(description);
                group.Paths.Add(path);
            }
        }

        foreach (var group in new[] { Ambience, Crickets, Calls })
        {
            RLog.Msg($"[{ModMain.ModName}] Nature {group.Name} events ({group.Paths.Count}): {string.Join(", ", group.Paths)}");
        }

        return true;
    }

    private static bool IsCricket(string path) =>
        path.Contains("cricket", StringComparison.OrdinalIgnoreCase) || path.Contains("insect", StringComparison.OrdinalIgnoreCase) || path.Contains("forest_night", StringComparison.OrdinalIgnoreCase);

    private static bool IsAmbience(string path) =>
        path.EndsWith("/Ambient/Open_air", StringComparison.OrdinalIgnoreCase) || path.Contains("/Ambient/Biomes/", StringComparison.OrdinalIgnoreCase);

    private static bool IsCall(string path)
    {
        var animal = path.Contains("ambient/fauna/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/Ambient/Animals/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/Ambient/Birds/", StringComparison.OrdinalIgnoreCase);
        if (!animal)
        {
            return false;
        }

        if (path.Contains("call", StringComparison.OrdinalIgnoreCase) || path.Contains("cry", StringComparison.OrdinalIgnoreCase) || path.Contains("squawk", StringComparison.OrdinalIgnoreCase) || path.Contains("vox", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var movement in new[] { "flap", "land", "foot", "hoof", "walk", "trot", "run", "step", "hop", "eat", "dying", "killed", "hit", "fly", "hover", "spray", "takeoff", "scrape", "recline", "scratch", "held", "shark", "bat", "swim", "munch", "jump", "paw", "drag" })
        {
            if (path.Contains(movement, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static void ScanForDanger()
    {
        var player = LocalPlayer.Transform;
        var mutant = false;
        var cannibal = false;
        if (player != null)
        {
            var radius = Settings.Nature.DangerRadius.Value;
            foreach (var actor in GameTools.ActiveActors())
            {
                if (actor.IsDead() || (actor.transform.position - player.position).sqrMagnitude > radius * radius)
                {
                    continue;
                }

                mutant |= actor.ClassId == VailActorClassId.Creepy;
                cannibal |= actor.ClassId == VailActorClassId.Cannibal;
            }
        }

        var hold = Settings.Nature.ReturnDelay.Value;
        if (mutant)
        {
            _mutantUntil = Time.time + hold;
        }

        if (cannibal)
        {
            _cannibalUntil = Time.time + hold;
        }

        mutant = Time.time < _mutantUntil;
        cannibal = Time.time < _cannibalUntil;
        if (mutant != _mutantNear || cannibal != _cannibalNear)
        {
            RLog.Msg($"[{ModMain.ModName}] Nature sounds: mutant near {mutant}, cannibal near {cannibal}, night {TimeOfDayHolder.IsNight()}.");
        }

        _mutantNear = mutant;
        _cannibalNear = cannibal;
    }

    private static void Fade(SoundGroup group, float target)
    {
        var seconds = target < group.Volume ? FadeOutSeconds : FadeInSeconds;
        group.Volume = Mathf.MoveTowards(group.Volume, target, Time.deltaTime / seconds);
    }

    private static void Apply(SoundGroup group)
    {
        if (Mathf.Approximately(group.Volume, 1f) && Mathf.Approximately(group.Applied, 1f))
        {
            return;
        }

        group.Applied = group.Volume;
        foreach (var description in group.Events)
        {
            if (description.getInstanceCount(out var count) != FMOD.RESULT.OK || count == 0 || description.getInstanceList(out var instances) != FMOD.RESULT.OK)
            {
                continue;
            }

            foreach (var instance in instances)
            {
                instance.setVolume(group.Volume);
            }
        }
    }

    private static void ReportPlaying()
    {
        var playing = new List<string>();
        foreach (var (path, description) in AllEvents)
        {
            if (description.getInstanceCount(out var count) != FMOD.RESULT.OK || count == 0 || description.getInstanceList(out var instances) != FMOD.RESULT.OK)
            {
                continue;
            }

            var group = Ambience.Paths.Contains(path) ? "ambience" : Crickets.Paths.Contains(path) ? "crickets" : Calls.Paths.Contains(path) ? "calls" : "-";
            foreach (var instance in instances)
            {
                instance.getVolume(out var volume, out var final);
                playing.Add($"{path} [{group}] volume {volume:F2} final {final:F2}");
            }
        }

        RLog.Msg($"[{ModMain.ModName}] Nature quiet ({Describe()}) - playing now ({playing.Count}): {string.Join(" | ", playing)}");
    }
}

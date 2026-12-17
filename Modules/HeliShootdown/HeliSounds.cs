using System.Collections.Generic;
using System.IO;
using FMOD;
using RedLoader;
using UnityEngine;

namespace MoreThanLittleThings.Modules.HeliShootdown;

internal static class HeliSounds
{
    private const string Hit = "heli_hit";
    private const string Falling = "heli_falling";
    private const string Crash = "heli_crash";
    private const string Debris = "heli_debris";
    private const string Cough = "smoke_cough";
    private const int MetalVariants = 3;

    private static readonly Dictionary<string, Sound> Sounds = new();
    private static FMOD.System _core;
    private static Channel _falling;

    internal static void Load(string folder)
    {
        if (Sounds.Count > 0)
        {
            return;
        }

        if (!FMOD_StudioSystem.TryGetInstance(out var studio))
        {
            RLog.Error($"[{ModMain.ModName}] FMOD is not ready, helicopter sounds are disabled.");
            return;
        }

        _core = studio.CoreSystem;
        Add(folder, Hit, 120f, 600f);
        Add(folder, Falling, 150f, 900f);
        Add(folder, Crash, 150f, 1200f);
        Add(folder, Debris, 100f, 800f);
        for (var i = 1; i <= MetalVariants; i++)
        {
            Add(folder, $"metal_hit_{i}", 2f, 80f);
            Add(folder, $"metal_ricochet_{i}", 2f, 90f);
        }

        Add(folder, Cough, 1f, 25f);
        RLog.Msg($"[{ModMain.ModName}] Loaded {Sounds.Count}/{6 + MetalVariants * 2} sounds.");
    }

    private static void Add(string folder, string name, float minDistance, float maxDistance)
    {
        var result = _core.createSound(Path.Combine(folder, name + ".wav"), MODE.CREATESAMPLE | MODE._3D | MODE._3D_LINEARSQUAREROLLOFF | MODE.LOOP_OFF, out var sound);
        if (result != RESULT.OK)
        {
            RLog.Error($"[{ModMain.ModName}] Could not load {name}.wav (FMOD result: {result}).");
            return;
        }

        sound.set3DMinMaxDistance(minDistance, maxDistance);
        Sounds[name] = sound;
    }

    internal static void Tick()
    {
        var camera = Camera.main;
        if (Sounds.Count == 0 || camera == null)
        {
            return;
        }

        var view = camera.transform;
        var position = ToVector(view.position);
        var velocity = default(VECTOR);
        var forward = ToVector(view.forward);
        var up = ToVector(view.up);
        _core.set3DListenerAttributes(0, ref position, ref velocity, ref forward, ref up);
    }

    internal static void PlayHit(Vector3 point) => Play(Hit, point);

    internal static void PlayCough(Vector3 point) => Play(Cough, point);

    internal static void PlayMetalHit(Vector3 point) => Play($"metal_hit_{Random.Range(1, MetalVariants + 1)}", point);

    internal static void PlayRicochet(Vector3 point) => Play($"metal_ricochet_{Random.Range(1, MetalVariants + 1)}", point);

    internal static void StartFalling(Vector3 point)
    {
        _falling.stop();
        _falling = Play(Falling, point);
        RLog.Msg($"[{ModMain.ModName}] Falling sound started ({(Sounds.ContainsKey(Falling) ? "loaded" : "missing")}).");
    }

    internal static void MoveFalling(Vector3 point)
    {
        var position = ToVector(point);
        var velocity = default(VECTOR);
        _falling.set3DAttributes(ref position, ref velocity);
    }

    internal static void PlayCrash(Vector3 point)
    {
        _falling.stop();
        _falling = default;
        Play(Crash, point);
        Play(Debris, point);
    }

    private static Channel Play(string name, Vector3 point)
    {
        if (!Sounds.TryGetValue(name, out var sound))
        {
            return default;
        }

        _core.playSound(sound, default, true, out var channel);
        var position = ToVector(point);
        var velocity = default(VECTOR);
        channel.set3DAttributes(ref position, ref velocity);
        channel.setPaused(false);
        return channel;
    }

    private static VECTOR ToVector(Vector3 value) => new() { x = value.x, y = value.y, z = value.z };
}

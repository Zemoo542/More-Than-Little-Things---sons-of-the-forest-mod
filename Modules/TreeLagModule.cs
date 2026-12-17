using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay.TreeCutting;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed class TreeLagModule : IModule
{
    private const double SlowMs = 6.0;
    private const int MaxLogs = 40;

    private static readonly string[] TimedMethods =
    {
        nameof(TreeCutManager.OnImpact),
        nameof(TreeCutManager.FellTree),
        nameof(TreeCutManager.BreakAllRemainingWoodChunks),
        nameof(TreeCutManager.BreakAllRemainingBark),
        nameof(TreeCutManager.SpawnFallingTree)
    };

    private static int _chipFrame = -1;
    private static int _chipCount;
    private static int _skippedChips;
    private static int _logs;
    private static float _lastTreeEvent = -100f;
    private static string _lastTreeMethod = "";

    public string Name => "Tree Break Lag Fix";

    public bool Enabled => Settings.Trees.Enabled.Value;

    public void Install(HarmonyLib.Harmony harmony)
    {
        var prefix = new HarmonyMethod(typeof(TreeLagModule), nameof(TimePrefix));
        var postfix = new HarmonyMethod(typeof(TreeLagModule), nameof(TimePostfix));
        foreach (var name in TimedMethods)
        {
            harmony.Patch(AccessTools.Method(typeof(TreeCutManager), name), prefix: prefix, postfix: postfix);
        }

        harmony.Patch(AccessTools.Method(typeof(TreeCutManager), nameof(TreeCutManager.ChipBurst)),
            prefix: new HarmonyMethod(typeof(TreeLagModule), nameof(ChipBurstPrefix)) { priority = Priority.First });
    }

    public void OnGameStart(string modFolder)
    {
        _logs = 0;
        _skippedChips = 0;
    }

    public void Update()
    {
        var frameMs = Time.unscaledDeltaTime * 1000f;
        if (frameMs < 50f || Time.unscaledTime - _lastTreeEvent > 1f || _logs >= MaxLogs)
        {
            return;
        }

        _logs++;
        RLog.Msg($"[{ModMain.ModName}] Frame spike {frameMs:F0} ms right after tree event '{_lastTreeMethod}'.");
    }

    public void OnSceneChanged(bool inGame)
    {
    }

    private static bool ChipBurstPrefix()
    {
        if (!Settings.Trees.Enabled.Value)
        {
            return true;
        }

        if (Time.frameCount != _chipFrame)
        {
            _chipFrame = Time.frameCount;
            _chipCount = 0;
        }

        if (++_chipCount <= Settings.Trees.MaxChipBurstsPerFrame.Value)
        {
            return true;
        }

        _skippedChips++;
        return false;
    }

    private static void TimePrefix(out long __state)
    {
        __state = Stopwatch.GetTimestamp();
    }

    private static void TimePostfix(long __state, MethodBase __originalMethod)
    {
        _lastTreeEvent = Time.unscaledTime;
        _lastTreeMethod = __originalMethod.Name;
        var ms = (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency;
        if (ms < SlowMs || _logs >= MaxLogs)
        {
            return;
        }

        _logs++;
        RLog.Msg($"[{ModMain.ModName}] Tree {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} took {ms:F1} ms.");
    }
}

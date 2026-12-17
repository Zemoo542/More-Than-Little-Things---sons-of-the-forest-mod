using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RedLoader;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal static class PerfMonitor
{
    private const float WindowSeconds = 20f;
    private const double ReportAverageMs = 0.5;
    private const double ReportSpikeMs = 15.0;

    private static readonly Dictionary<string, (double Total, double Worst)> Costs = new();
    private static float _windowStart = -1f;
    private static int _frames;
    private static float _worstFrame;
    private static string _last = "No measurements yet, play for 20 seconds.";

    internal static long Start() => Stopwatch.GetTimestamp();

    internal static void Stop(string module, long started)
    {
        var ms = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
        Costs.TryGetValue(module, out var cost);
        Costs[module] = (cost.Total + ms, cost.Worst > ms ? cost.Worst : ms);
    }

    internal static void EndFrame()
    {
        var now = Time.realtimeSinceStartup;
        if (_windowStart < 0f)
        {
            _windowStart = now;
        }

        _frames++;
        _worstFrame = Mathf.Max(_worstFrame, Time.unscaledDeltaTime);
        if (now - _windowStart < WindowSeconds)
        {
            return;
        }

        var fps = _frames / (now - _windowStart);
        var top = Costs.OrderByDescending(pair => pair.Value.Total).Take(5).ToList();
        var total = Costs.Values.Sum(cost => cost.Total) / _frames;
        _last = $"{fps:F0} fps, worst frame {_worstFrame * 1000f:F0} ms, mod updates {total:F2} ms/frame. Heaviest: "
            + string.Join(", ", top.Select(pair => $"{pair.Key} {pair.Value.Total / _frames:F2} ms (worst {pair.Value.Worst:F1})"));
        if (total >= ReportAverageMs || top.Any(pair => pair.Value.Worst >= ReportSpikeMs))
        {
            RLog.Msg($"[{ModMain.ModName}] Performance: {_last}");
        }

        Costs.Clear();
        _frames = 0;
        _worstFrame = 0f;
        _windowStart = now;
    }
}

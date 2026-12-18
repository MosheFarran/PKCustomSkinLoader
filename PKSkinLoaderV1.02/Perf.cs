using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace PKSkinLoader
{
    /// Optional performance line in the log (setting PerfLog, off by default): once a minute in a park, how much time the skin
    /// loader's own work took per frame, split by part, and how often the game asked for it. For finding lag from the log.
    internal static class Perf
    {
        static readonly Dictionary<string, long> ticks = new Dictionary<string, long>();
        static readonly Dictionary<string, int> calls = new Dictionary<string, int>();
        static int frames;
        static float next = -1f, worst, start;
        static readonly double TickMs = 1000.0 / Stopwatch.Frequency;

        internal static bool On { get { return Config.PerfLog != null && Config.PerfLog.Value; } }

        internal static long Begin() { return On ? Stopwatch.GetTimestamp() : 0L; }

        internal static void End(string key, long t0)
        {
            if (t0 == 0L) return;
            long d = Stopwatch.GetTimestamp() - t0;
            long v; ticks.TryGetValue(key, out v); ticks[key] = v + d;
            int c; calls.TryGetValue(key, out c); calls[key] = c + 1;
        }

        /// Once per frame (from OnUpdate).
        internal static void Frame()
        {
            if (!On) { next = -1f; return; }
            if (next < 0f) { Reset(); return; }
            frames++;
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            if (Time.unscaledTime < next) return;
            float secs = Mathf.Max(0.01f, Time.unscaledTime - start);
            var sb = new System.Text.StringBuilder();
            sb.Append("[Perf] last ").Append(Mathf.RoundToInt(secs)).Append(" s: game ").Append((frames / secs).ToString("0")).Append(" fps, slowest frame ")
              .Append((worst * 1000f).ToString("0")).Append(" ms; skin loader per frame:");
            double total = 0;
            foreach (var kv in ticks)
            {
                double ms = kv.Value * TickMs / Math.Max(1, frames);
                if (kv.Key != "panel" && kv.Key != "mating") total += ms;   // those two are part of "update"
                int c; calls.TryGetValue(kv.Key, out c);
                sb.Append(" ").Append(kv.Key).Append(" ").Append(ms.ToString("0.00")).Append(" ms (").Append((c / secs).ToString("0")).Append("/s)");
                if (kv.Key == "update") sb.Append(" [of which]");
            }
            sb.Append(" = ").Append(total.ToString("0.00")).Append(" ms");
            int known = 0; try { known = SkinApplier.Known.Count; } catch { }
            sb.Append("; animals tracked ").Append(known).Append(", Mono memory ").Append(UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / 1048576L).Append(" MB.");
            SkinModBase.Log.Msg(sb.ToString());
            Reset();
        }

        static void Reset() { ticks.Clear(); calls.Clear(); frames = 0; worst = 0f; start = Time.unscaledTime; next = Time.unscaledTime + 60f; }
    }
}

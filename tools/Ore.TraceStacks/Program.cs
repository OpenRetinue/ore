// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;

// Reads a dotnet-trace capture with Microsoft's TraceEvent library.
//   TraceStacks allocations TRACE.nettrace [--type TEXT]... [--top N] [--depth N]
//     The gc-verbose profile's GCAllocationTick events, raised about once per 100 KB allocated with the type of the object
//     that crossed the mark and its stack: the most sampled types, and the stacks of each type whose name contains TEXT.
//   TraceStacks hitches TRACE.nettrace GODOT.LOG [--top N] [--depth N] [--thread ID]
//     The dotnet-sampled-thread-time samples of the main thread inside each HITCH frame of the log, which ends with
//     at=<Stopwatch ticks at the frame's end>; on Linux Stopwatch and EventPipe both read CLOCK_MONOTONIC. The main thread
//     is the one whose samples most often run a Godot callback unless --thread names it.
if (args.Length < 2 || args[1].StartsWith('-') || args[0] is not ("allocations" or "hitches") || (args[0] == "hitches" && args.Length < 3))
{
    Console.Error.WriteLine("usage: TraceStacks allocations TRACE.nettrace [--type TEXT]... [--top N] [--depth N]");
    Console.Error.WriteLine("       TraceStacks hitches TRACE.nettrace GODOT.LOG [--top N] [--depth N] [--thread ID]");
    return 2;
}
string mode = args[0], trace = args[1];
List<string> types = [];
int top = 15, depth = 12, thread = -1;
for (int i = mode == "hitches" ? 3 : 2; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--type": types.Add(args[++i]); break;
        case "--top": top = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--depth": depth = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--thread": thread = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        default: Console.Error.WriteLine($"TraceStacks: unknown option {args[i]}"); return 2;
    }
}

using TraceLog log = TraceLog.OpenOrConvert(TraceLog.CreateFromEventPipeDataFile(trace));
return mode == "allocations" ? Allocations() : Hitches(args[2]);

List<string> Frames(TraceCallStack? frame, int limit)
{
    List<string> frames = [];
    for (; frame is not null && frames.Count < limit; frame = frame.Caller)
    {
        string method = frame.CodeAddress.FullMethodName;
        frames.Add(string.IsNullOrEmpty(method) ? $"{frame.CodeAddress.ModuleName}!0x{frame.CodeAddress.Address:x}" : method);
    }
    return frames;
}

string Short(string method)
{
    int paren = method.IndexOf('(', StringComparison.Ordinal);
    return paren < 0 ? method : method[..paren];
}

int Allocations()
{
    Dictionary<string, (int Samples, long Bytes)> byType = [];
    Dictionary<(string Type, string Stack), int> byStack = [];
    int total = 0;
    foreach (TraceEvent data in log.Events)
    {
        if (data is not GCAllocationTickTraceData tick)
        {
            continue;
        }
        total++;
        string type = tick.TypeName ?? "(unknown)";
        (int samples, long bytes) = byType.GetValueOrDefault(type);
        byType[type] = (samples + 1, bytes + tick.AllocationAmount64);
        if (types.Count == 0 || !types.Any(text => type.Contains(text, StringComparison.Ordinal)))
        {
            continue;
        }
        (string, string) key = (type, string.Join("\n      ", Frames(tick.CallStack(), depth)));
        byStack[key] = byStack.GetValueOrDefault(key) + 1;
    }
    Console.WriteLine($"{total} allocation samples in {trace}");
    foreach ((string type, (int samples, long _)) in byType.OrderByDescending(entry => entry.Value.Samples).Take(top))
    {
        Console.WriteLine($"{samples,7} {100.0 * samples / Math.Max(total, 1),5:0.0}%  {type}");
    }
    foreach (IGrouping<string, KeyValuePair<(string Type, string Stack), int>> group in byStack.GroupBy(entry => entry.Key.Type))
    {
        int all = group.Sum(entry => entry.Value);
        Console.WriteLine($"\n{group.Key}: {all} samples");
        foreach (KeyValuePair<(string Type, string Stack), int> entry in group.OrderByDescending(entry => entry.Value).Take(top))
        {
            Console.WriteLine($"  {entry.Value,6} {100.0 * entry.Value / all,5:0.0}%\n      {entry.Key.Stack}");
        }
    }
    return 0;
}

int Hitches(string godotLog)
{
    Regex line = new(@"HITCH: frame (?<ms>[0-9.]+) ms;.* at=(?<at>[0-9]+)\s*$", RegexOptions.CultureInvariant);
    List<(double Ms, long Start, long End)> windows = [];
    foreach (string text in File.ReadLines(godotLog))
    {
        Match match = line.Match(text);
        if (match.Success)
        {
            double ms = double.Parse(match.Groups["ms"].Value, CultureInfo.InvariantCulture);
            long end = long.Parse(match.Groups["at"].Value, CultureInfo.InvariantCulture);
            windows.Add((ms, end - (long)(ms * System.Diagnostics.Stopwatch.Frequency / 1000), end));
        }
    }
    if (windows.Count == 0)
    {
        Console.Error.WriteLine($"TraceStacks: no HITCH line with at=TICKS in {godotLog}");
        return 1;
    }

    List<(int Thread, long Time, List<string> Frames)> samples = [];
    foreach (TraceEvent data in log.Events)
    {
        if (data.ProviderName == "Microsoft-DotNETCore-SampleProfiler" && data.EventName.StartsWith("Thread/Sample", StringComparison.Ordinal))
        {
            // The raw clock, which TraceEvent discourages only because QPC values are machine-specific: the HITCH lines carry
            // the same machine's monotonic clock, and the trace's relative times have no common origin with them.
#pragma warning disable CS0618
            samples.Add((data.ThreadID, data.TimeStampQPC, Frames(data.CallStack(), 200)));
#pragma warning restore CS0618
        }
    }
    if (thread < 0)
    {
        thread = samples.Where(sample => sample.Frames.Any(frame => frame.Contains("CSharpInstanceBridge.Call", StringComparison.Ordinal)))
            .GroupBy(sample => sample.Thread).OrderByDescending(group => group.Count()).Select(group => group.Key).FirstOrDefault(-1);
    }
    List<(int Thread, long Time, List<string> Frames)> main = samples.Where(sample => sample.Thread == thread).OrderBy(sample => sample.Time).ToList();
    if (main.Count == 0)
    {
        Console.Error.WriteLine("TraceStacks: no samples of a thread running Godot callbacks; pass --thread");
        return 1;
    }
    long first = main[0].Time, last = main[^1].Time;
    List<(double Ms, long Start, long End)> inside = windows.Where(window => window.End >= first && window.Start <= last).ToList();
    Console.WriteLine($"{windows.Count} hitches in the log, {inside.Count} inside the trace; main thread {thread}, {main.Count} samples");
    if (inside.Count == 0)
    {
        Console.Error.WriteLine($"TraceStacks: no hitch inside the trace's span {first}..{last}; are both on CLOCK_MONOTONIC?");
        return 1;
    }

    Dictionary<string, int> hitchInclusive = [], hitchExclusive = [], steadyInclusive = [];
    int hitchSamples = 0, steadySamples = 0;
    foreach ((int _, long time, List<string> frames) in main)
    {
        bool inHitch = inside.Any(window => time >= window.Start && time <= window.End);
        HashSet<string> seen = [.. frames.Select(Short)];
        if (inHitch)
        {
            hitchSamples++;
            string innermost = frames.Count > 0 ? Short(frames[0]) : "(no frames)";
            hitchExclusive[innermost] = hitchExclusive.GetValueOrDefault(innermost) + 1;
        }
        else
        {
            steadySamples++;
        }
        Dictionary<string, int> into = inHitch ? hitchInclusive : steadyInclusive;
        foreach (string method in seen)
        {
            into[method] = into.GetValueOrDefault(method) + 1;
        }
    }
    Console.WriteLine($"{hitchSamples} samples inside hitches, {steadySamples} outside\n\ninnermost frame inside hitches:");
    foreach ((string method, int count) in hitchExclusive.OrderByDescending(entry => entry.Value).Take(top))
    {
        Console.WriteLine($"  {count,5} {100.0 * count / hitchSamples,5:0.0}%  {method}");
    }
    Console.WriteLine("\nmethods on the stack inside hitches against outside (share of samples):");
    foreach ((string method, int count) in hitchInclusive.OrderByDescending(entry => entry.Value).Take(top * 2))
    {
        double outside = 100.0 * steadyInclusive.GetValueOrDefault(method) / Math.Max(steadySamples, 1);
        Console.WriteLine($"  {100.0 * count / hitchSamples,5:0.0}% vs {outside,5:0.0}%  {method}");
    }
    Console.WriteLine("\nstacks of the longest hitches:");
    foreach ((double ms, long start, long end) in inside.OrderByDescending(window => window.Ms).Take(Math.Min(top, 5)))
    {
        Console.WriteLine($"  {ms:0.0} ms:");
        foreach ((int _, long _, List<string> frames) in main.Where(sample => sample.Time >= start && sample.Time <= end))
        {
            Console.WriteLine($"      {string.Join(" < ", frames.Take(depth).Select(Short))}");
        }
    }
    return 0;
}

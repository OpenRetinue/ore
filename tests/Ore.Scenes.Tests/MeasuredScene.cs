// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Benchmarks.Scenes;
using Ore.Simulation.Profiling;

namespace Ore.Scenes.Tests;

/// <summary>A scene with one seed, played until it is warm, and what each part of its steps allocates from then on.</summary>
/// <remarks>It is made and measured on one thread, for which the bytes are counted.</remarks>
internal sealed class MeasuredScene : IDisposable
{
    private const int WarmUpSteps = 1000;

    private readonly SceneKind _kind;
    private readonly IScene _scene;
    private readonly StepProfiler _profiler;
    private readonly RuntimeTrace _trace;
    private readonly List<StrayAllocation> _strays = new(1024);
    private readonly List<(int Step, long Bytes)> _updates = new(1024);
    private PartReading[] _before;
    private PartReading[] _after;
    private long[] _inStep;
    private long[] _inLargestStep;
    private int _largestStep;

    public MeasuredScene(SceneKind kind, int seed)
    {
        (_kind, Seed) = (kind, seed);
        _scene = kind.Create(kind.People, seed);
        for (int step = 0; step < WarmUpSteps; step++)
        {
            _scene.World.Step();
            FirstErrors ??= _scene.World.DescribeErrors();
            _scene.Replenish();
        }
        _profiler = _scene.World.Profiler;
        // A part can be registered when it first runs, so there is room for more.
        _before = new PartReading[_profiler.Parts + 256];
        _after = new PartReading[_before.Length];
        _trace = new RuntimeTrace(kind.MeasuredSteps);
        (_inStep, _inLargestStep) = (new long[_before.Length], new long[_before.Length]);
        _profiler.Read(_before);
    }

    public int Seed { get; }

    public PartReading[] Parts { get; private set; } = [];

    public long Bytes { get; private set; }

    /// <summary>How often the parts of the steps ran, all together.</summary>
    public long Calls { get; private set; }

    public long CallsInLargestStep { get; private set; }

    public long BytesInLargestStep { get; private set; }

    /// <summary>In which step the most was allocated, and by which parts.</summary>
    public string LargestStep => $"{BytesInLargestStep} in step {_largestStep}: " + string.Join(", ", Parts.Select((part, index) => (Name: $"{part.Group} {part.Name}", Bytes: _inLargestStep[index])).OrderByDescending(static part => part.Bytes).Take(3).Select(static part => $"{part.Name} {part.Bytes}"));

    public IEnumerable<string> CalledRules => Parts.Where(static part => IsOfRule(part) && part.Calls > 0).Select(static part => part.Name);

    public IEnumerable<string> LandedOperations => Parts.Where(static part => part is { Group: PartGroup.Operation, Calls: > 0 }).Select(static part => part.Name);

    public IEnumerable<string> UnusedRules => Parts.Where(IsOfRule).GroupBy(static part => part.Name).Where(static rule => rule.Sum(static part => part.Calls) == 0).Select(static rule => rule.Key);

    public IEnumerable<string> UnusedOperations => Parts.Where(static part => part.Group == PartGroup.Operation && part.Calls == 0).Select(static part => part.Name);

    /// <summary>What was allocated by parts that may not, and what the runtime did in those steps.</summary>
    public IEnumerable<string> Strays =>
    [
        .. _strays.Select(found => $"in step {found.Step}, {Parts[found.Part].Group} {Parts[found.Part].Name}: {found.Bytes} bytes in {found.Calls} calls"),
        .. _strays.Select(static found => found.Step).Distinct().Select(_trace.Describe),
    ];

    /// <summary>The updates of the regions that made and removed nothing, and allocated.</summary>
    public IReadOnlyCollection<string> Updates => [.. _updates.Select(static update => $"after step {update.Step}: {update.Bytes} bytes")];

    /// <summary>What failed in the first step in which a rule did, the warm-up included. It is asserted once all seeds are through, since the steps are measured in a region without collections that has to end.</summary>
    public string? FirstErrors { get; private set; }

    public void Dispose() => _scene.Dispose();

    public void Measure()
    {
        long updateBytes = 0;
        _profiler.Enabled = true;
        for (int step = 0; step < _kind.MeasuredSteps; step++)
        {
            _trace.Begin(step);
            _scene.World.Step();
            _scene.Replenish();
            _trace.End(step);
            FirstErrors ??= _scene.World.DescribeErrors();
            int count = _profiler.Read(_after);
            // What an update of the regions makes lands in the next step. The lists that it keeps grow when more sleep or fight than ever before, which is seldom.
            if (updateBytes > 0 && CreatedIn(_after.AsSpan(0, count)) == CreatedIn(_before.AsSpan(0, count)))
            {
                _updates.Add((step - 1, updateBytes));
            }
            updateBytes = _scene is IRegionScene { Updates: { LastHasRemoved: false } last } ? last.LastBytes : 0;
            long bytesInStep = 0, callsInStep = 0;
            for (int part = 0; part < count; part++)
            {
                long bytes = _after[part].SelfAllocatedBytes - _before[part].SelfAllocatedBytes;
                _inStep[part] = bytes;
                bytesInStep += bytes;
                callsInStep += _after[part].Calls - _before[part].Calls;
                if (bytes > 0 && MustNotAllocate(_after[part]))
                {
                    _strays.Add(new StrayAllocation(step, part, bytes, _after[part].Calls - _before[part].Calls));
                }
            }
            Bytes += bytesInStep;
            Calls += callsInStep;
            CallsInLargestStep = Math.Max(CallsInLargestStep, callsInStep);
            if (bytesInStep > BytesInLargestStep)
            {
                (BytesInLargestStep, _largestStep) = (bytesInStep, step);
                (_inStep, _inLargestStep) = (_inLargestStep, _inStep);
            }
            (_before, _after) = (_after, _before);
        }
        Parts = _after[.._profiler.Read(_after)];
    }

    private static long CreatedIn(ReadOnlySpan<PartReading> parts)
    {
        foreach (PartReading part in parts)
        {
            if (part is { Group: PartGroup.Landing, Name: "Create" })
            {
                return part.Calls;
            }
        }
        return 0;
    }

    private static bool IsOfRule(PartReading part) => part.Group is >= PartGroup.RuleStep and <= PartGroup.RuleLifecycle;

    private static bool MustNotAllocate(PartReading part) =>
        part.Group == PartGroup.Question || part is { Group: PartGroup.Phase, Name: "Begin" or "Rules Decisions" };

    private readonly record struct StrayAllocation(int Step, int Part, long Bytes, long Calls);
}

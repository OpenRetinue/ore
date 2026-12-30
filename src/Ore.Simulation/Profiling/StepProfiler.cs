// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;

namespace Ore.Simulation.Profiling;

/// <summary>Counts the calls of the parts of a step, and measures the time and the allocations of each. It is off at first, and
/// then costs a branch where a part starts. All it uses is allocated when parts are registered, so it adds no garbage to a step.
/// Parts that run on other threads are not measured, since the bytes are those of the thread that steps.</summary>
public sealed class StepProfiler
{
    /// <summary>How many parts can run inside each other.</summary>
    public const int MostNesting = 16;

    private readonly Lock _gate = new();
    private readonly List<string> _names;
    private readonly List<PartGroup> _groups;
    private readonly Dictionary<(PartGroup Group, string Name), int> _parts;
    private readonly Running[] _running = new Running[MostNesting];
    private Record[] _records = [];
    private int _depth;
    private bool _exceeded;
    private bool _enabled;
    private long _steps;

    private static readonly Lazy<double> CostOfMarker = new(Measure);

    // A part that has begun and not ended.
    private struct Running
    {
        public int Part;
        public long StartTicks;
        public long StartBytes;
        public long InnerTicks;
        public long InnerBytes;
    }

    // What was recorded of a part.
    private struct Record
    {
        public long Calls;
        public long Ticks;
        public long SelfTicks;
        public long Bytes;
        public long SelfBytes;
        public long Examined;
        public long Matched;
    }

    /// <param name="id">See <see cref="Id"/>.</param>
    /// <param name="room">About how many parts will be registered. More of them make the array double.</param>
    internal StepProfiler(int id, int room)
    {
        Id = id;
        (_names, _groups, _parts) = (new(room), new(room), new(room));
        Grow(room);
    }

    /// <summary>What one marker takes while recording, which is in the time of every part it is in. For a part that only runs for
    /// about as long, the time says little.</summary>
    public static double MarkerCostNanoseconds => CostOfMarker.Value;

    /// <summary>Which world this is of the worlds of the process, as the tag <c>world</c> of its metrics.</summary>
    internal int Id { get; }

    /// <summary>Whether parts are recorded. It cannot be changed in the middle of a step.</summary>
    /// <exception cref="InvalidOperationException">It is changed while a part is running.</exception>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_depth != 0)
            {
                throw new InvalidOperationException("The profiler cannot be switched while a part is running.");
            }
            if (value)
            {
                StepMetrics.Watch(this);
            }
            _enabled = value;
        }
    }

    /// <summary>How many parts were registered.</summary>
    public int Parts => _names.Count;

    /// <summary>Makes a part that can be recorded, or finds the one with the same group and name. A game does this when it sets up,
    /// and what is first asked in a step, such as the kinds of choices of a brain, when the first of them runs.</summary>
    public ProfilerMarker Register(PartGroup group, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        lock (_gate)
        {
            if (_parts.TryGetValue((group, name), out int known))
            {
                return new ProfilerMarker(this, known);
            }
            int part = _names.Count;
            _parts.Add((group, name), part);
            _names.Add(name);
            _groups.Add(group);
            if (part == _records.Length)
            {
                Grow(2 * part);
            }
            return new ProfilerMarker(this, part);
        }
    }

    private void Grow(int count) => Array.Resize(ref _records, count);

    /// <summary>Takes away what was recorded.</summary>
    /// <exception cref="InvalidOperationException">A part is running.</exception>
    public void Reset()
    {
        if (_depth != 0)
        {
            throw new InvalidOperationException("The profiler cannot be reset while a part is running.");
        }
        Array.Clear(_records);
        _steps = 0;
        _exceeded = false;
    }

    /// <summary>Copies what was recorded, without allocating, for the parts from the first on that fit.</summary>
    /// <param name="into">Where the readings go.</param>
    /// <returns>How many were copied.</returns>
    public int Read(Span<PartReading> into)
    {
        lock (_gate)
        {
            int count = Math.Min(into.Length, _names.Count);
            for (int part = 0; part < count; part++)
            {
                into[part] = ReadingOf(part);
            }
            return count;
        }
    }

    /// <summary>What was recorded, for a screen or a log. It allocates, so it is not for a step.</summary>
    public StepReport Report()
    {
        List<PartReading> parts = new(_names.Count);
        ReadAll(parts);
        return new StepReport(_steps, parts, _exceeded);
    }

    internal void Count(int part, long examined, long matched)
    {
        ref Record record = ref _records[part];
        record.Examined += examined;
        record.Matched += matched;
    }

    internal void CountStep()
    {
        if (_enabled)
        {
            _steps++;
        }
    }

    internal ProfilerScope Begin(int part)
    {
        if (_depth == MostNesting)
        {
            _exceeded = true;
            return default;
        }
        ref Running begun = ref _running[_depth++];
        begun.Part = part;
        begun.InnerTicks = 0;
        begun.InnerBytes = 0;
        begun.StartBytes = GC.GetAllocatedBytesForCurrentThread();
#pragma warning disable RS0030 // Measuring time is what the profiler does, and nothing it reads goes back into the simulation.
        begun.StartTicks = Stopwatch.GetTimestamp();
        return new ProfilerScope(this);
    }

    internal void End()
    {
        long ticks = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        int depth = --_depth;
        ref Running ended = ref _running[depth];
        ticks -= ended.StartTicks;
        bytes -= ended.StartBytes;
        ref Record record = ref _records[ended.Part];
        record.Calls++;
        record.Ticks += ticks;
        record.Bytes += bytes;
        record.SelfTicks += ticks - ended.InnerTicks;
        record.SelfBytes += bytes - ended.InnerBytes;
        if (depth > 0)
        {
            ref Running outer = ref _running[depth - 1];
            outer.InnerTicks += ticks;
            outer.InnerBytes += bytes;
        }
    }

    internal void ReadAll(List<PartReading> into)
    {
        lock (_gate)
        {
            for (int part = 0; part < _names.Count; part++)
            {
                if (_records[part].Calls > 0)
                {
                    into.Add(ReadingOf(part));
                }
            }
        }
    }

    private static double Measure()
    {
        const int Rounds = 50_000;
        StepProfiler probe = new(id: 0, room: 1);
        ProfilerMarker marker = probe.Register(PartGroup.Phase, "probe");
        probe._enabled = true;
        for (int round = 0; round < Rounds; round++)
        {
            using ProfilerScope warm = marker.Begin();
        }
        long start = Stopwatch.GetTimestamp();
        for (int round = 0; round < Rounds; round++)
        {
            using ProfilerScope scope = marker.Begin();
        }
        return Stopwatch.GetElapsedTime(start).TotalNanoseconds / Rounds;
    }

    private PartReading ReadingOf(int part)
    {
        ref readonly Record record = ref _records[part];
        return new(
            _groups[part],
            _names[part],
            record.Calls,
            Stopwatch.GetElapsedTime(0, record.Ticks),
            Stopwatch.GetElapsedTime(0, record.SelfTicks),
            record.Bytes,
            record.SelfBytes,
            record.Examined,
            record.Matched);
    }
#pragma warning restore RS0030
}

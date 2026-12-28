// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Simulation;
using Ore.Simulation.Profiling;

namespace Ore.Godot;

/// <summary>
/// Shows where the world that a <see cref="WorldHost"/> shows spends the time and the bytes of each step, in the Monitors tab of
/// Godot's debugger, from the <see cref="StepProfiler"/> of that world. Add it to the tree where the profile is wanted, and take it
/// out when it is not: the profiler is on, and the monitors exist, only while it is in the tree.
/// </summary>
/// <remarks>
/// <para>
/// The monitors are in the category <c>Ore Step</c> and hold what the last step took: <c>Total</c> and <c>Bytes</c> of the whole
/// step, the time and bytes of each <see cref="PartGroup"/>, and <c>Top 1</c> to <c>Top N</c>, the time of the parts that took the
/// longest on average lately. A part can be a phase, a rule, a query or a kind of choice, and there are many, so the monitors
/// do not name them: <see cref="TopName"/> says which part a rank is. Time is the part's own time, without the parts inside it, so
/// that the times add up. Bytes are those of the thread that steps.
/// </para>
/// <para>
/// The monitors are made when the node enters the tree, since the debugger asks for their names once. Neither a step nor a read of
/// a monitor allocates on the managed side.
/// </para>
/// </remarks>
public sealed partial class StepMonitors : Node
{
    /// <summary>The category of the monitors in the debugger.</summary>
    public const string Category = "Ore Step";

    // How fast the ranking follows what a part takes now, as the share of the newest step.
    private const double SmoothingShare = 0.05;

    private static readonly int Groups = Enum.GetValues<PartGroup>().Length;

    private readonly WorldHost _host;
    private readonly string[] _topNames;
    private readonly double[] _topSeconds;
    private readonly double[] _groupSeconds = new double[Groups];
    private readonly double[] _groupBytes = new double[Groups];
    private readonly List<StringName> _ids = [];
    private double _totalSeconds;
    private double _totalBytes;
    private World? _world;
    private bool _wasOn;
    private PartReading[] _readings = [];
    private TimeSpan[] _lastElapsed = [];
    private long[] _lastBytes = [];
    private double[] _smoothed = [];
    private double[] _stepSeconds = [];
    private bool[] _taken = [];

    /// <param name="host">Which shows the world.</param>
    /// <param name="top">How many of the parts that take the longest get a monitor of their own.</param>
    public StepMonitors(WorldHost host, int top = 8)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentOutOfRangeException.ThrowIfNegative(top);
        _host = host;
        _topNames = new string[top];
        _topSeconds = new double[top];
        Array.Fill(_topNames, "");
    }

    /// <summary>The ids of the monitors, as <see cref="Performance"/> knows them, while the node is in the tree.</summary>
    public IReadOnlyList<StringName> Ids => _ids;

    /// <summary>The id of the monitor of the whole step's time.</summary>
    public static StringName TotalId { get; } = Category + "/Total";

    /// <summary>The id of the monitor of the whole step's bytes.</summary>
    public static StringName BytesId { get; } = Category + "/Bytes";

    /// <summary>The id of the monitor of the time of the parts of a group.</summary>
    public static StringName IdOf(PartGroup group) => Category + "/" + group + " time";

    /// <summary>The id of the monitor of the bytes of the parts of a group.</summary>
    public static StringName BytesIdOf(PartGroup group) => Category + "/" + group + " bytes";

    /// <summary>The id of the monitor of a rank, from 1.</summary>
    public static StringName TopId(int rank) => Category + "/Top " + rank;

    /// <summary>The part that a rank is, as its group and name, or an empty text if there is none yet. Ranks start at 1.</summary>
    public string TopName(int rank) => rank >= 1 && rank <= _topNames.Length ? _topNames[rank - 1] : "";

    public override void _EnterTree()
    {
        if (Performance.HasCustomMonitor(TotalId))
        {
            GD.PushWarning("Another node already shows the monitors of the step, so this one shows none.");
            return;
        }
        Add(TotalId, () => _totalSeconds, Performance.MonitorType.Time);
        Add(BytesId, () => _totalBytes, Performance.MonitorType.Memory);
        for (int group = 0; group < Groups; group++)
        {
            int index = group;
            Add(IdOf((PartGroup)group), () => _groupSeconds[index], Performance.MonitorType.Time);
            Add(BytesIdOf((PartGroup)group), () => _groupBytes[index], Performance.MonitorType.Memory);
        }
        for (int rank = 0; rank < _topSeconds.Length; rank++)
        {
            int index = rank;
            Add(TopId(rank + 1), () => _topSeconds[index], Performance.MonitorType.Time);
        }
        _host.WorldShown += Follow;
        _host.Stepped += Update;
        if (_host.World is { } shown)
        {
            Follow(shown);
        }
    }

    public override void _ExitTree()
    {
        if (_ids.Count == 0)
        {
            return;
        }
        _host.WorldShown -= Follow;
        _host.Stepped -= Update;
        Leave();
        foreach (StringName id in _ids)
        {
            Performance.RemoveCustomMonitor(id);
        }
        _ids.Clear();
    }

    private void Add(StringName id, Func<double> read, Performance.MonitorType type)
    {
        Performance.AddCustomMonitor(id, Callable.From(read), [], type);
        _ids.Add(id);
    }

    // Starts with the world that is shown, from what its profiler has recorded so far.
    private void Follow(World world)
    {
        Leave();
        _world = world;
        _wasOn = world.Profiler.Enabled;
        world.Profiler.Enabled = true;
        Array.Fill(_topNames, "");
        Array.Clear(_topSeconds);
        Array.Clear(_smoothed);
        Fit(world.Profiler.Parts);
        int count = world.Profiler.Read(_readings);
        for (int part = 0; part < count; part++)
        {
            (_lastElapsed[part], _lastBytes[part]) = (_readings[part].SelfElapsed, _readings[part].SelfAllocatedBytes);
        }
    }

    private void Leave()
    {
        if (_world is { } world)
        {
            world.Profiler.Enabled = _wasOn;
            _world = null;
        }
    }

    // Reads what the step that was just taken did, as the part of each reading that is new.
    private void Update(World world)
    {
        if (_world != world)
        {
            Follow(world);
            return;
        }
        Fit(world.Profiler.Parts);
        int count = world.Profiler.Read(_readings);
        (_totalSeconds, _totalBytes) = (0, 0);
        Array.Clear(_groupSeconds);
        Array.Clear(_groupBytes);
        for (int part = 0; part < count; part++)
        {
            PartReading reading = _readings[part];
            double seconds = Math.Max(0, (reading.SelfElapsed - _lastElapsed[part]).TotalSeconds);
            long bytes = Math.Max(0, reading.SelfAllocatedBytes - _lastBytes[part]);
            (_lastElapsed[part], _lastBytes[part]) = (reading.SelfElapsed, reading.SelfAllocatedBytes);
            _smoothed[part] += (seconds - _smoothed[part]) * SmoothingShare;
            _totalSeconds += seconds;
            _totalBytes += bytes;
            _groupSeconds[(int)reading.Group] += seconds;
            _groupBytes[(int)reading.Group] += bytes;
            _stepSeconds[part] = seconds;
            _taken[part] = false;
        }
        for (int rank = 0; rank < _topSeconds.Length; rank++)
        {
            int best = -1;
            for (int part = 0; part < count; part++)
            {
                if (!_taken[part] && _smoothed[part] > 0 && (best < 0 || _smoothed[part] > _smoothed[best]))
                {
                    best = part;
                }
            }
            if (best < 0)
            {
                _topSeconds[rank] = 0;
                continue;
            }
            _taken[best] = true;
            _topSeconds[rank] = _stepSeconds[best];
            _topNames[rank] = _readings[best].Name;
        }
    }

    // Parts are added as they are first needed, so the arrays grow, and only then.
    private void Fit(int parts)
    {
        if (parts <= _readings.Length)
        {
            return;
        }
        Array.Resize(ref _readings, parts);
        Array.Resize(ref _lastElapsed, parts);
        Array.Resize(ref _lastBytes, parts);
        Array.Resize(ref _smoothed, parts);
        Array.Resize(ref _stepSeconds, parts);
        Array.Resize(ref _taken, parts);
    }
}

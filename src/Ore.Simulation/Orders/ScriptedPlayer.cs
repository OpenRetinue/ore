// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Orders;

/// <summary>What a game wants to be otherwise in a <see cref="ScriptedPlayer"/>.</summary>
public sealed record ScriptedPlayerOptions
{
    /// <summary>After how many orders in a row that fail for the same reason a step is stuck. There is half a second between two tries, so a door that opens slowly needs more.</summary>
    public int MostFailuresInARow { get; init; } = 10;

    /// <summary>Gives an order beside that of the step, such as to answer in a talk or to drink, or gives none and returns the default. It is asked every half second, also while the order of the
    /// step is under way and while a talk stops the world. The step goes on once that order is over, with its own if that is still under way, or gives it anew.</summary>
    public Func<World, PlayerOrders, OrderReply>? GiveMeanwhile { get; init; }
}

/// <summary>Plays a game by orders, step by step, such as for a check of a whole quest. It gives the order of a step anew whenever none is under way and the goal is not reached.</summary>
/// <remarks>It goes on in another world, also after a load, once <see cref="PlayerOrders.Begin"/> was called for it.</remarks>
public sealed class ScriptedPlayer : IDisposable
{
    private const float SecondsBetweenOrders = 0.5f;

    private readonly PlayerOrders _orders;
    private readonly ScriptedPlayerOptions _options;
    private readonly IEnumerator<ScriptedStep> _steps;
    private readonly List<ScriptedStepResult> _results = [];
    private readonly List<OrderEntry> _lines = [];
    private SortedDictionary<string, int> _reasons = new(StringComparer.Ordinal);
    private World? _world;
    private long _firstLine;
    private int _calls;

    // Of all steps, since an order beside a step may last into the next one.
    private long _time;

    // The orders that are under way as far as is known, or 0.
    private long _ofStep;
    private long _meanwhile;
    private long _nextOfStepAt;
    private long _nextMeanwhileAt;
    private bool _hasGiven;
    private bool _mayBeInterrupted;
    private string? _lastReason;
    private int _failuresInARow;

    /// <param name="orders">What it gives its orders to.</param>
    /// <param name="steps">The steps. The next one is asked for only when it is due, so an iterator can draw it or look at the <see cref="Results"/>.</param>
    /// <param name="options">What a game wants to be otherwise.</param>
    public ScriptedPlayer(PlayerOrders orders, IEnumerable<ScriptedStep> steps, ScriptedPlayerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(steps);
        _orders = orders;
        _steps = steps.GetEnumerator();
        _options = options ?? new();
    }

    /// <summary>The step that is played, or null before the first and after the last.</summary>
    public ScriptedStep? Step { get; private set; }

    /// <summary>Whether all steps have ended.</summary>
    public bool IsOver { get; private set; }

    /// <summary>A row for each step that has ended.</summary>
    public IReadOnlyList<ScriptedStepResult> Results => _results;

    /// <summary>Goes on. Call it once for each step of the world, after <see cref="WorldEvents.Deliver"/>, and as often while something stops the world.</summary>
    /// <returns>What came of the step that has just ended, or null. The next call begins the next step, so whoever wants to stop after a failure calls it no more.</returns>
    public ScriptedStepResult? Update()
    {
        if (IsOver || (Step is null && !TryBeginNext()))
        {
            return null;
        }
        _calls++;
        _time++;
        if (_orders.World is { } world)
        {
            if (world != _world)
            {
                // What was under way there has no end in the list.
                (_world, _ofStep, _meanwhile, _nextOfStepAt, _nextMeanwhileAt) = (world, 0, 0, _time, _time);
            }
            NoteEnds();
            if (Step!.IsReached is { } isReached ? isReached(world.View) : _hasGiven && _ofStep == 0)
            {
                return End(ScriptedStepEnd.Done);
            }
            if (_failuresInARow >= _options.MostFailuresInARow)
            {
                return End(ScriptedStepEnd.Stuck);
            }
            Give(world, Step);
        }
        return _calls >= Step!.MostCalls ? End(ScriptedStepEnd.Limit) : null;
    }

    /// <summary>Writes the rows, and for each step that failed what was ordered in it.</summary>
    public void WriteTo(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (ScriptedStepResult result in _results)
        {
            writer.WriteLine(result.ToString());
            foreach (OrderEntry line in result.Lines)
            {
                writer.WriteLine($"  {line}");
            }
        }
    }

    /// <summary>Lets go of the steps. The orders stay as they are.</summary>
    public void Dispose() => _steps.Dispose();

    private bool TryBeginNext()
    {
        if (!_steps.MoveNext())
        {
            IsOver = true;
            return false;
        }
        Step = _steps.Current;
        _orders.Note(Step.Name);
        _firstLine = _orders.Newest;
        (_calls, _ofStep, _hasGiven, _mayBeInterrupted, _nextOfStepAt, _lastReason, _failuresInARow) = (0, 0, false, false, 0, null, 0);
        _reasons = new(StringComparer.Ordinal);
        return true;
    }

    private void Give(World world, ScriptedStep step)
    {
        int between = (int)MathF.Ceiling(SecondsBetweenOrders * world.TicksPerSecond);
        if (_meanwhile == 0 && _time >= _nextMeanwhileAt && _options.GiveMeanwhile is { } giveMeanwhile)
        {
            _nextMeanwhileAt = _time + between;
            _meanwhile = giveMeanwhile(world, _orders).Number;
            _mayBeInterrupted |= _meanwhile != 0 && _ofStep != 0;
        }
        // One that is done at once or refused does not keep the step waiting.
        if (_ofStep == 0 && _time >= _nextOfStepAt && (_meanwhile == 0 || !IsUnderWay(_meanwhile, out _)))
        {
            _nextOfStepAt = _time + between;
            _ofStep = step.Order(world, _orders).Number;
            (_hasGiven, _mayBeInterrupted) = (true, false);
        }
    }

    private void NoteEnds()
    {
        if (_meanwhile != 0 && !IsUnderWay(_meanwhile, out string? failure))
        {
            _meanwhile = 0;
            _failuresInARow = failure is null ? 0 : _failuresInARow;
            CountReason(failure);
        }
        if (_ofStep == 0 || IsUnderWay(_ofStep, out failure))
        {
            return;
        }
        _ofStep = 0;
        // The other order has taken its place, so it is given anew and has not failed.
        if (_mayBeInterrupted && failure is nameof(EndReason.Replaced) or nameof(EndReason.Cancelled))
        {
            _hasGiven = false;
            return;
        }
        _failuresInARow = failure is null ? 0 : failure == _lastReason ? _failuresInARow + 1 : 1;
        _lastReason = failure;
        CountReason(failure);
    }

    // An order to several went well if it did for all who took it.
    private bool IsUnderWay(long number, out string? failure)
    {
        failure = null;
        _orders.FindWith(number, _lines);
        bool isTaken = false;
        string? refused = null;
        foreach (OrderEntry line in _lines)
        {
            if (IsUnderWay(line))
            {
                return true;
            }
            string? why = line.WhyKind != default ? line.WhyKind.Value : line.MakeRefusal()?.Reason ?? line.End?.ToString();
            if (line.Answer == OrderAnswer.Refused)
            {
                refused ??= why;
                continue;
            }
            isTaken = true;
            if (line.End is not (null or EndReason.Finished))
            {
                failure ??= why;
            }
        }
        failure ??= isTaken ? null : refused;
        return false;
    }

    private void CountReason(string? reason)
    {
        if (reason is not null)
        {
            _reasons[reason] = _reasons.GetValueOrDefault(reason) + 1;
        }
    }

    private ScriptedStepResult End(ScriptedStepEnd end)
    {
        ScriptedStepResult result = new(Step!.Name, end, _calls, _reasons);
        if (end != ScriptedStepEnd.Done)
        {
            List<OrderEntry> lines = [];
            for (long number = _firstLine; number <= _orders.Newest; number++)
            {
                if (_orders.TryFind(number, out OrderEntry line))
                {
                    lines.Add(line);
                }
            }
            result = result with { Lines = lines, UnderWay = FindUnderWay(_meanwhile) ?? FindUnderWay(_ofStep) };
        }
        _results.Add(result);
        Step = null;
        return result;
    }

    private OrderEntry? FindUnderWay(long number)
    {
        _orders.FindWith(number, _lines);
        int index = _lines.FindIndex(IsUnderWay);
        return index < 0 ? null : _lines[index];
    }

    private static bool IsUnderWay(OrderEntry line) => line.Answer == OrderAnswer.Taken && line.Started != default && line.End is null;
}

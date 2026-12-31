// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>The hour and the day of a world. They follow from the count of steps, so they never drift, stand still in a pause and go slower in slow time. Make it with
/// <see cref="WorldClockRules.AddWorldClock"/>, and call <see cref="Begin"/> for each world.</summary>
public sealed class WorldClock
{
    /// <summary>The last day that <c>day</c> can tell from the next, since a fact is a <see langword="float"/>.</summary>
    internal const int LastDay = 1 << 24;

    private readonly StateKind<ClockState> _state;
    private readonly Dictionary<float, int> _hours = [];
    private ClockFace? _face;

    internal WorldClock(ClockOptions options, StateKind<ClockState> state, FactDefinition day, FactDefinition? dayPart)
    {
        (Options, _state, Day, DayPart) = (options, state, day, dayPart);
        (Pass, Set, Turn, Strike) = (new PassTimeOperation(this), new SetHourOperation(this), new TurnClockOperation(this), new(this));
    }

    /// <summary>How the days go by.</summary>
    public ClockOptions Options { get; }

    /// <summary>The fact <c>day</c>. Only the clock sets it.</summary>
    public FactDefinition Day { get; }

    /// <summary>The fact <c>day_part</c>, or null for a game without parts of the day. Only the clock sets it.</summary>
    public FactDefinition? DayPart { get; }

    /// <summary>Lets time pass at once, also while the clock stands still. A game refuses it with a rule of the world that has <see cref="IRefuse{TRequest}"/>.</summary>
    public Operation<PassTime, ClockTurned> Pass { get; }

    /// <summary>Sets the hour of the present day. No hour strikes.</summary>
    public Operation<SetHour, ClockTurned> Set { get; }

    /// <summary>Starts or stops the clock.</summary>
    public Operation<TurnClock, ClockTurned> Turn { get; }

    internal StrikeOperation Strike { get; }

    internal static bool IsHour(float hour) => hour is >= 0 and < 24;

    /// <summary>Lets the clock tell with <see cref="HourStruck"/> each time that it is an hour. Call it while the game is set up, such as in a step of
    /// <see cref="Setup.GameSetup.AddLastStep"/>, and once for each who waits, since after a jump many are spread over several steps.</summary>
    /// <param name="hour">From 0 to below 24.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is no hour of a day.</exception>
    /// <exception cref="InvalidOperationException">A world has the clock already.</exception>
    public void AddHour(float hour)
    {
        if (!IsHour(hour))
        {
            throw new ArgumentOutOfRangeException(nameof(hour), hour, "An hour is from 0 to below 24.");
        }
        if (_face is not null)
        {
            throw new InvalidOperationException("A world has the clock already.");
        }
        _hours[hour] = _hours.GetValueOrDefault(hour) + 1;
    }

    /// <summary>Lets a world have its clock from the next step on. Call it for a new world and after each load.</summary>
    public void Begin(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        // Here rather than in a step.
        FaceOf(world.View);
        List<EntityId> rules = [];
        world.View.FindRules<KeepClock>(rules);
        if (rules.Count == 0)
        {
            world.Attach(world.Entity, new KeepClock());
        }
    }

    /// <summary>What time it is now.</summary>
    public ClockTime Read(WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return FaceOf(world).Read(StateOf(world).At(world.Tick));
    }

    /// <summary>Whether the clock runs.</summary>
    public bool IsRunning(WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return StateOf(world).Runs;
    }

    /// <summary>How many seconds of the world it is until the next time that it is an hour, if nobody turns the clock. It is a whole day at that hour itself, and null while the clock stands
    /// still.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="hour">From 0 to below 24.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is no hour of a day.</exception>
    public float? GetSecondsUntil(WorldView world, float hour)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!IsHour(hour))
        {
            throw new ArgumentOutOfRangeException(nameof(hour), hour, "An hour is from 0 to below 24.");
        }
        ClockState state = StateOf(world);
        long now = state.At(world.Tick);
        return state.Runs ? (float)((FaceOf(world).FindNext(now, hour) - now) / (double)world.TicksPerSecond) : null;
    }

    // A clock that nobody has turned yet has gone since the first step.
    internal ClockState StateOf(WorldView world)
    {
        if (world.TryGet(world.Entity, _state, out ClockState state))
        {
            return state;
        }
        long start = FaceOf(world).Find(Options.StartsAt);
        return new(Since: 0, start, Options.Runs, Struck: start);
    }

    internal ClockFace FaceOf(WorldView world) => _face is { } face && face.TicksPerSecond == world.TicksPerSecond ? face : _face = MakeFace(world.TicksPerSecond);

    // Once for a game, since all its worlds have steps of one length.
    [IgnoreAllocation]
    private ClockFace MakeFace(int ticksPerSecond) => new(ticksPerSecond, Options, _hours);

    /// <summary>How the facts change with a time.</summary>
    internal (FactSet Day, FactSet Part) FindFacts(WorldView world, long time)
    {
        ClockFace face = FaceOf(world);
        return (
            new(Day, world.Entity, world.GetFact(Day), (time / face.TicksPerDay) + 1),
            DayPart is { } part ? new(part, world.Entity, world.GetFact(part), face.GetPart(time)) : default);
    }

    internal void Describe(EntityId world, OperationScope scope)
    {
        scope.AddTarget(world);
        scope.AllowChange(world, _state);
        scope.AllowFacts(world);
    }

    internal void Apply(EntityId world, in ClockState state, in FactSet day, in FactSet part, OperationChanges changes)
    {
        changes.Set(world, _state, state);
        if (day.HasChanged)
        {
            changes.SetFact(day);
        }
        if (part.HasChanged)
        {
            changes.SetFact(part);
        }
    }

    internal static void Tell(in FactSet day, in FactSet part, OperationEvents events)
    {
        if (day.HasChanged)
        {
            events.Tell(new FactChanged(day.Fact, day.Before, day.After, default));
        }
        if (part.HasChanged)
        {
            events.Tell(new FactChanged(part.Fact, part.Before, part.After, default));
        }
    }
}

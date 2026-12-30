// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>
/// A number from 0 to a maximum that an entity can have, such as mana. The maximum is a <see cref="Value{TQuestion}"/>, so
/// rules contribute to it. When it rises, the amount stays. When it falls because a rule of the entity or of the world was
/// attached or has ended, the amount is cut for good, and <see cref="AmountChanged"/> is told. When it falls for any other
/// reason, only what is read is limited, and the next change starts from there.
/// </summary>
public class Amount
{
    private readonly Func<WorldView, EntityId, double> _maximum;
    private readonly Func<EntityId, bool> _keepsMaximum;

    private protected Amount(StateKind<double> state, Func<WorldView, EntityId, double> maximum, Func<EntityId, bool> keepsMaximum)
    {
        State = state;
        _maximum = maximum;
        _keepsMaximum = keepsMaximum;
    }

    internal StateKind<double> State { get; }

    /// <summary>How it comes back by itself, or null if it does not. It is set before a world uses it.</summary>
    internal Regaining? Regaining { get; set; }

    internal virtual bool CanBeNegative => false;

    internal virtual double LeastMaximum => 0;

    /// <summary>The amount for a new entity. It is cut to the maximum that the entity has with its rules.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not finite, or is negative and cannot be.</exception>
    public StateValue WithValue(double value) =>
        double.IsFinite(value) && (value >= 0 || CanBeNegative)
            ? State.WithValue(value)
            : throw new ArgumentOutOfRangeException(nameof(value), value, $"This is no value for '{State}'.");

    /// <summary>The maximum that a new entity has with its rules.</summary>
    public StateValue WithFull() => State.WithValue(double.PositiveInfinity);

    /// <summary>How much somebody gets back per second, with what rules contribute, such as for a screen that lets the number rise evenly. It is below 0 if
    /// it is taken, and 0 during a pause and for the dead and the away. Whoever is full gets nothing, though this says how much it would be.</summary>
    public double GetRegained(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.GetRegained(who, this);
    }

    /// <summary>The name of its state.</summary>
    public override string ToString() => State.ToString()!;

    internal static Amount Create(StateKind<double> state, Func<WorldView, EntityId, double> maximum, Func<EntityId, bool> keepsMaximum) => new(state, maximum, keepsMaximum);

    /// <summary>Whether <see cref="KeptValues"/> can keep the maximum of somebody, since it notices or is told of all that can change it.</summary>
    internal bool KeepsMaximumOf(EntityId entity) => _keepsMaximum(entity);

    /// <summary>Works out the maximum from the game's value.</summary>
    internal double WorkOutMaximum(WorldView world, EntityId entity) => _maximum(world, entity);

    internal virtual void AllowChange(Participants participants, EntityId entity) => participants.AllowChange(entity, State);

    /// <exception cref="InvalidOperationException">The game's value is not finite.</exception>
    internal double GetMaximum(WorldView world, EntityId entity)
    {
        double maximum = world.WorkOutMaximum(this, entity);
        return double.IsFinite(maximum)
            ? Math.Max(LeastMaximum, maximum)
            : throw new InvalidOperationException($"The maximum of '{State}' of {entity} is {maximum}.");
    }

    internal virtual void TellChange(RuleRunner runner, EntityId entity, double before, double after)
    {
        runner.TellWhoeverTakesPart(entity, new AmountChanged(this, before, after));
        if (before > 0 && after <= 0)
        {
            runner.TellWhoeverTakesPart(entity, new AmountEmptied(this, runner.Landing.Source));
        }
        else if (after > before && runner.MaximumOf(entity, this) is { } maximum && after >= maximum)
        {
            runner.TellWhoeverTakesPart(entity, new AmountFilled(this, runner.Landing.Source));
        }
    }
}

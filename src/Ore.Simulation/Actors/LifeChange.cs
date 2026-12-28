// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>What an operation does to the life of an actor, as <see cref="Life"/> works it out.</summary>
public readonly record struct LifeChange
{
    /// <summary>Whose life it is.</summary>
    public EntityId Actor { get; internal init; }

    /// <summary>The life before. It can be below 0 for whoever is down or dead.</summary>
    public double Before { get; internal init; }

    /// <summary>The life after, at most the full life. It is that of before if only the condition changes, or nothing does.</summary>
    public double After { get; internal init; }

    /// <summary>Whether the actor was up, down or dead.</summary>
    public LifeCondition ConditionBefore { get; internal init; }

    /// <summary>Whether the actor is up, down or dead then.</summary>
    public LifeCondition ConditionAfter { get; internal init; }

    /// <summary>What changes it.</summary>
    public LifeChangeReason Reason { get; internal init; }

    /// <summary>Whether the actor goes down and lives. Whoever is up and dies at once does not fall.</summary>
    public bool Falls => ConditionBefore == LifeCondition.Up && ConditionAfter == LifeCondition.Down;

    /// <summary>Whether the actor gets up from being down.</summary>
    public bool Wakes => ConditionBefore == LifeCondition.Down && ConditionAfter == LifeCondition.Up;

    /// <summary>Whether the actor dies, from up or from down.</summary>
    public bool Dies => ConditionBefore != LifeCondition.Dead && ConditionAfter == LifeCondition.Dead;

    /// <summary>Whether the actor was dead and is no longer.</summary>
    public bool ComesBack => ConditionBefore == LifeCondition.Dead && ConditionAfter != LifeCondition.Dead;
}

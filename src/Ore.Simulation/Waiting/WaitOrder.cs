// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Waiting;

/// <summary>An order to wait where they stand, see <see cref="WaitOrders.Wait"/>.</summary>
/// <param name="For">What for.</param>
public readonly record struct WaitOrder(WaitFor For)
{
    /// <summary>After how many seconds the wait fails, from its turn on, or null for <see cref="WaitOptions.MostSeconds"/>. A wait for a time has its own.</summary>
    public float? MostSeconds { get; init; }

    /// <inheritdoc cref="Orders.WalkOrder.IsAdded"/>
    public bool IsAdded { get; init; }
}

/// <summary>What somebody waits for, from <see cref="Step"/>, <see cref="Status"/>, <see cref="Condition"/> or <see cref="Seconds"/>.</summary>
public readonly record struct WaitFor
{
    /// <summary>The order of somebody else that has to be done, or the default.</summary>
    public EntityId Order { get; private init; }

    /// <summary>Whose state it is about, or the default. With <see cref="Order"/> it is the target of that order.</summary>
    public EntityId Target { get; private init; }

    /// <summary>The state that <see cref="Target"/> has to be in, or null for none. With <see cref="Order"/> it is asked at the moment at which that is done, so the wait fails if the
    /// state was resisted or is over by then. <see cref="Abilities.Abilities.FindStatesOnTarget"/> tells which an ability can bring about.</summary>
    public NamedState? TargetHas { get; init; }

    /// <summary>For how many seconds, or null.</summary>
    public float? Time { get; private init; }

    /// <summary>For an order of somebody else, in their line or under way, such as <see cref="Orders.StepPreview.Order"/>. An ability is done when it has its effect, or has hit its target, and
    /// not when its user has recovered.</summary>
    public static WaitFor Step(EntityId order) => new() { Order = order };

    /// <summary>Until somebody has a status, or any of a kind. If they have it already, the wait is over at once.</summary>
    public static WaitFor Status(EntityId of, Content.DefinitionId statusOrKind) => new() { Target = of, TargetHas = NamedState.Status(statusOrKind) };

    /// <summary>Until somebody is in a condition, one of <see cref="WaitOptions.Conditions"/>.</summary>
    public static WaitFor Condition(EntityId of, string name) => new() { Target = of, TargetHas = NamedState.Condition(name) };

    /// <summary>For a time.</summary>
    public static WaitFor Seconds(float seconds) => new() { Time = seconds };
}

/// <summary>How a game lets somebody wait.</summary>
public sealed record WaitOptions
{
    /// <summary>After how many seconds a wait for a step or a state fails, if its order does not say.</summary>
    public float MostSeconds { get; init; } = 6;

    /// <summary>The conditions that somebody can wait for.</summary>
    public IReadOnlyList<Rules.ConditionKind> Conditions { get; init; } = [];
}

/// <summary>A wait in the line of somebody, for a screen.</summary>
/// <param name="Order">The order that has to be done, or the default. It may have ended.</param>
/// <param name="Of">Whose order that is, or the default.</param>
/// <param name="Target">Whose state it is about, or the target of that order, or the default.</param>
/// <param name="TargetHas">The state that they have to be in, or null.</param>
/// <param name="MostSeconds">How long it lasts at most, or for a time its length.</param>
public readonly record struct PresentWait(EntityId Order, EntityId Of, EntityId Target, NamedState? TargetHas, float MostSeconds)
{
    /// <summary>For how many seconds they have waited, or null if its turn has not come.</summary>
    public double? SecondsSoFar { get; init; }

    /// <summary>Whether the order that they wait for is done already, such as while they are still on the way.</summary>
    public bool IsDone { get; init; }
}

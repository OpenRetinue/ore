// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>For the rule of an order that can wait as a step: says what the step would do, for <see cref="LinePreview"/>. An order without it can wait too, and its preview has
/// <see cref="Unforeseen.NotSaid"/>.</summary>
/// <typeparam name="TParameters">The parameters of the rule.</typeparam>
public interface IPreviewStep<in TParameters>
    where TParameters : RuleParameters
{
    /// <summary>Says what is left of the order, as if its turn came now. It may change nothing. Whether it would be refused is not asked here, since <see cref="Rule{TParameters}.Check"/>
    /// says so.</summary>
    /// <param name="order">The order, whose state tells what is done already if it is under way.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <param name="owner">Whose order it is.</param>
    /// <param name="world">Reads the world, in which the owner stands where the steps before leave them and has what those leave.</param>
    StepOutline Preview(EntityId order, TParameters parameters, EntityId owner, WorldView world);
}

/// <summary>What an order says of itself for a preview. <see cref="LinePreview"/> adds the way, the time and what is left.</summary>
public readonly record struct StepOutline()
{
    /// <summary>What is used, such as the id of an ability, or the default.</summary>
    public DefinitionId What { get; init; }

    /// <summary>Whom or what it is aimed at, or the default.</summary>
    public EntityId Target { get; init; }

    /// <summary>The walk to where it is done, or null if nobody takes a step for it.</summary>
    public Walk? Walk { get; init; }

    /// <summary>How far from its goal the walk may end if no way leads there, see <see cref="MoveTo.NearEnough"/>.</summary>
    internal float NearEnough { get; init; }

    /// <summary>The seconds that it takes once they are there, or null if that cannot be known, such as for a talk.</summary>
    public double? Seconds { get; init; }

    /// <summary>The seconds from its beginning, once they are there, until others can count on it, such as the effect of an ability before its user recovers. Null for <see cref="Seconds"/>.</summary>
    public double? EffectAfter { get; init; }

    /// <summary>The order of somebody else that it waits for, or null. <see cref="LinePreview"/> then finds the seconds.</summary>
    public AwaitedStep? Awaits { get; init; }

    /// <summary>What it costs, without <see cref="StepCost.Left"/>.</summary>
    public IReadOnlyList<StepCost> Costs { get; init; } = [];

    /// <summary>The seconds until it has cooled down from a use before, or 0.</summary>
    public double ReadyIn { get; init; }

    /// <summary>The kind of the refusal until it has cooled down, or the default.</summary>
    public DefinitionId RefusedUntilReady { get; init; }

    /// <summary>The seconds from its beginning until the same can be used again, or 0.</summary>
    public double Cooldown { get; init; }

    /// <summary>Whether it may open a way, such as a lever that opens a gate.</summary>
    public bool MayOpenAWay { get; init; }

    /// <summary>What it knows that nobody can foresee.</summary>
    public Unforeseen Unforeseen { get; init; }
}

/// <summary>An order of somebody else that a step waits for, see <see cref="StepOutline.Awaits"/>.</summary>
/// <param name="Order">The order.</param>
/// <param name="MostSeconds">How long the step still waits at most.</param>
/// <param name="Failed">Why the step fails if that order would be refused.</param>
/// <param name="TooLong">Why it fails if that order takes longer.</param>
public readonly record struct AwaitedStep(EntityId Order, double MostSeconds, Refusal Failed, Refusal TooLong);

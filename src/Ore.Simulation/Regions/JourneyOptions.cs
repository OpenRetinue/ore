// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>An exit that was used or entered and has not begun a journey.</summary>
/// <param name="Who">Who used or entered it.</param>
/// <param name="Thing">The exit.</param>
/// <param name="Arrival">Where it leads.</param>
/// <param name="Why">The refusal, whose kind is for instance <c>regions:closed</c>.</param>
public readonly record struct ExitRefused(EntityId Who, EntityId Thing, DefinitionId Arrival, Refusal Why);

/// <summary>How journeys go, for <see cref="Journeys"/>.</summary>
public sealed record JourneyOptions
{
    /// <summary>Why somebody cannot travel to a place now, such as an enemy near, or null if they can. For an arrival it has <see cref="JourneyPlace.Arrival"/>.</summary>
    public Func<WorldView, EntityId, JourneyPlace, Refusal?> Needs { get; init; } = static (_, _, _) => null;

    /// <summary>Who comes along with whoever starts it, themselves too. Without, it is the members of their group, also those down or dead,
    /// or they alone.</summary>
    public Action<WorldView, EntityId, List<EntityId>>? Travellers { get; init; }

    /// <summary>The stacks of rules that end when somebody leaves, such as <see cref="Orders.ActorOrders.Line"/>, so that no order names
    /// what was left behind. Walks always end.</summary>
    public IReadOnlyList<StackId> Ends { get; init; } = [];

    /// <summary>How far from the place where they arrive the travellers may come to stand, in metres.</summary>
    public float Spread { get; init; } = 4;

    /// <summary>Told when an exit that somebody uses or enters is refused, such as for a closed door or an enemy near, so that the game can say so.</summary>
    public Action<ExitRefused>? Refused { get; init; }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>What is likely to come of one order in the line of somebody, from <see cref="LinePreview"/>.</summary>
/// <param name="Order">The order.</param>
/// <param name="What">What is used, such as the id of an ability, or the default.</param>
/// <param name="Target">Whom or what it is aimed at, or the default.</param>
public readonly record struct StepPreview(EntityId Order, DefinitionId What, EntityId Target)
{
    /// <summary>Whether it has begun. The rest is then about what is left of it.</summary>
    public bool IsUnderWay { get; init; }

    /// <summary>Where they stand when it begins, or null if that cannot be known.</summary>
    public NavigationPlace? From { get; init; }

    /// <summary>Where they stand when it ends, or null if that cannot be known.</summary>
    public NavigationPlace? To { get; init; }

    /// <summary>The way that they walk for it, from <see cref="From"/> with each corner on the ground, or null if they take no step, or if no way was found or it is still searched. The list
    /// never changes, and it stays the same one until something changes for the preview. A step that would be refused has it too.</summary>
    public IReadOnlyList<NavigationPlace>? Path { get; init; }

    /// <summary>In how many seconds it begins, or null if that cannot be known.</summary>
    public double? BeginsIn { get; init; }

    /// <summary>About how many seconds it takes with the walk, or null if that cannot be known.</summary>
    public double? Seconds { get; init; }

    /// <summary>In how many seconds it has its effect, which for an ability is before its user has recovered, or null if that cannot be known. The flight of a shot does not count.</summary>
    public double? EffectIn { get; init; }

    /// <summary>What it costs. One that would be refused costs nothing, and its <see cref="StepCost.Left"/> is what they have.</summary>
    public IReadOnlyList<StepCost> Costs { get; init; } = [];

    /// <summary>Why it would be refused as things stand, or null. With <see cref="Unforeseen.AmountReturns"/>, <see cref="Unforeseen.CoolsDown"/>, <see cref="Unforeseen.WayMayOpen"/> or <see cref="Unforeseen.WaitsForOther"/> it is a doubt
    /// and no refusal for sure.</summary>
    public Refusal? Refusal { get; init; }

    /// <summary>What cannot be known of it.</summary>
    public Unforeseen Unforeseen { get; init; }
}

/// <summary>What a step takes of an amount.</summary>
/// <param name="Amount">Which one.</param>
/// <param name="Of">Whose it is: the one who pays, or their group. It is the default if nobody has it.</param>
/// <param name="Cost">How much it costs.</param>
public readonly record struct StepCost(Amount Amount, EntityId Of, double Cost)
{
    /// <summary>How much is left after the step, if nothing comes back until then.</summary>
    public double Left { get; init; }
}

/// <summary>What a preview of a step cannot know.</summary>
[Flags]
public enum Unforeseen
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The target walks, and counts where it stands now.</summary>
    MovingTarget = 1,

    /// <summary>It is done again and again, and counts once in the costs. When it ends is not known.</summary>
    Repeats = 2,

    /// <summary>The way is still searched, see <see cref="LinePreview.IsComplete"/>.</summary>
    PathPending = 4,

    /// <summary>Where they stand is not known, since this order or one before it does not say where it ends.</summary>
    NotSaid = 8,

    /// <summary>It lacks only an amount that comes back by itself, at a rate above 0 as things stand.</summary>
    AmountReturns = 16,

    /// <summary>It cools down now or from a step before it, and may be ready by then.</summary>
    CoolsDown = 32,

    /// <summary>No way leads there now, and a step before it may open one.</summary>
    WayMayOpen = 64,

    /// <summary>It waits for an order of somebody else, and its time is what the preview of their line says.</summary>
    WaitsForOther = 128,

    /// <summary>It waits for a state of somebody, and nobody knows when that begins.</summary>
    WaitsForState = 256,
}

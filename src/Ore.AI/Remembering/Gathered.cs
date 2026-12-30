// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>What somebody did to another, until those are told whom it concerns, in the same step or the next one.</summary>
/// <param name="To">To whom, who may be gone.</param>
/// <param name="Source">Who did it, who may be gone.</param>
/// <param name="From">Where the one stood to whom it was done.</param>
/// <param name="Range">How near to there somebody has to be to hear of it, in metres, or null for no limit.</param>
/// <param name="Amount">How much of it counts for each who hears.</param>
/// <param name="How">As what they notice it.</param>
/// <param name="Harm">How it was done, or null if it is no harm.</param>
internal readonly record struct Gathered(WeakId To, WeakId Source, Vector3 From, float? Range, double Amount, DefinitionId How, HarmMeans? Harm)
{
    /// <summary>Whether nothing solid may be between the one to whom it was done and whoever hears of it.</summary>
    public bool InSight { get; init; }
}

/// <summary>A <see cref="HarmContext"/> in a form that a save can keep.</summary>
internal readonly record struct HarmMeans(WeakId Means, DefinitionId? Ability, bool IsStrike, bool IsInHand, BlowStart? LeftFrom, bool IsReaction, bool IsPassedOn)
{
    public static HarmMeans Of(in HarmContext harm) =>
        new(new WeakId(harm.Means), harm.Ability == default ? null : harm.Ability, harm.IsStrike, harm.IsInHand, harm.LeftFrom, harm.IsReaction, harm.IsPassedOn);

    public HarmContext ToContext(WorldView world, WeakId target, EntityId source) => new()
    {
        Target = world.TryResolve(target, out EntityId struck) ? struck : default,
        Source = source,
        Means = world.TryResolve(Means, out EntityId means) ? means : default,
        Ability = Ability ?? default,
        IsStrike = IsStrike,
        IsInHand = IsInHand,
        LeftFrom = LeftFrom,
        IsReaction = IsReaction,
        IsPassedOn = IsPassedOn,
    };
}

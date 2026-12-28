// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;

namespace Ore.Simulation.Abilities;

/// <summary>Which blows an ability that reacts to <c>struck</c> or <c>strikes</c> is about. Without it, every blow that lands.</summary>
public sealed record AbilityHits
{
    /// <summary>Whether it is about blows in hand, shots, or both. A shot carries what reacts to <c>strikes</c> only, acts on whom it hits, is done at
    /// once and has no costs, needs or cooldown. That reacts even if the user has died or gone since, with the numbers from when the shot left, and as
    /// far as the shot reaches, whatever the range of the ability. All else reacts from the user, if they still can.</summary>
    public HitReach Reach { get; init; }

    /// <summary>The ends of a blow that it is about, also of one of which nothing lands, or empty for every one that lands.</summary>
    public IReadOnlyList<BlowEnd> Ends { get; init; } = [];

    /// <summary>Whether only a critical blow counts.</summary>
    public bool OnlyCritical { get; init; }

    /// <summary>Whether it is left out when the blow kills.</summary>
    public bool OnlyIfSurvived { get; init; } = true;

    /// <summary>The marks of which the ability of a blow needs one, or empty for all blows, as in <see cref="AvoidanceStep.Marks"/>.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>The marks with which the ability of a blow leaves it out, such as spells for thorns, as in <see cref="AvoidanceStep.ExceptMarks"/>.</summary>
    public IReadOnlyList<DefinitionId> ExceptMarks { get; init; } = [];

    internal bool CountsFor(DefinitionId ability, WorldView world) => world.AbilityFitsMarks(ability, Marks, ExceptMarks);

    /// <summary>Whether it is about a blow of which nothing lands.</summary>
    internal static bool Answers(AbilityHits? hits, in AnswersAvoided blow, WorldView world) =>
        hits is { Ends.Count: > 0 } && hits.FitsMeans(blow.Context) && IsAbout(hits.Ends, blow.End) && hits.CountsFor(blow.Context.Ability, world);

    internal static bool Fit(AbilityHits? hits, in HarmOutcome harm, WorldView world)
    {
        if (hits is not { Ends.Count: > 0 } && !harm.Hits)
        {
            return false;
        }
        if (hits is null)
        {
            return true;
        }
        HarmContext context = harm.Context;
        return context.IsStrike
            && hits.FitsMeans(context)
            && (!hits.OnlyCritical || harm.Result.IsCritical)
            && (!hits.OnlyIfSurvived || !harm.Change.Dies)
            && IsAbout(hits.Ends, harm.Result.End)
            && hits.CountsFor(context.Ability, world);
    }

    private bool FitsMeans(in HarmContext context) => Reach == HitReach.Both || Reach == (context.IsInHand ? HitReach.Melee : HitReach.Ranged);

    private static bool IsAbout(IReadOnlyList<BlowEnd> ends, BlowEnd end)
    {
        for (int index = 0; index < ends.Count; index++)
        {
            if (ends[index] == end)
            {
                return true;
            }
        }
        return ends.Count == 0;
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>One of the two rounds in which the numbers of a blow are worked out: <see cref="AtRelease"/>, then
/// <see cref="AtLanding"/>. Each has questions of its own, so a rule names the round in which it counts. Percentages of one round
/// add up, and those of the two rounds multiply.</summary>
public interface IBlowRound
{
    internal static abstract void Describe(in HarmContext context, QuestionScope scope);
}

/// <summary>What the source and its weapon deal to anyone. A projectile keeps the result.</summary>
public readonly record struct AtRelease : IBlowRound
{
    static void IBlowRound.Describe(in HarmContext context, QuestionScope scope)
    {
        scope.SetSource(context.Source);
        scope.SetMeans(context.Means);
    }
}

/// <summary>What becomes of it for the one who is hit. The target, the place and what carries the blow are asked, and for a blow
/// with a weapon in hand its source too. A bonus against some targets counts here, so for an arrow it is a rule of the arrow.
/// Harm by a rule begins here.</summary>
public readonly record struct AtLanding : IBlowRound
{
    static void IBlowRound.Describe(in HarmContext context, QuestionScope scope)
    {
        scope.AddTarget(context.Target);
        if (context.IsInHand)
        {
            scope.SetSource(context.Source);
        }
        scope.SetMeans(context.Means);
    }
}

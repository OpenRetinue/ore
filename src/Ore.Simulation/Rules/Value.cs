// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>
/// A number to which rules contribute, such as a strength or the chance of a block. It is worked out at each use and not
/// kept, so a contribution may depend on anything in the state. Like a <see cref="Rule"/>, one object serves every use, so it
/// has no fields that change. <see cref="WorldView.Get{TQuestion}(Value{TQuestion}, in TQuestion)"/> works it out.
/// </summary>
/// <typeparam name="TQuestion">What is asked, such as whose strength.</typeparam>
public abstract class Value<TQuestion>
    where TQuestion : struct
{
    // The runtime may let go of the name of a type at a collection and make it again when asked.

    /// <summary>Takes the name of the type for messages.</summary>
    protected Value() => Name = GetType().Name;

    internal string Name { get; }

    /// <summary>Whether <see cref="GetBase"/> now reads nothing but what <see cref="KeptValues"/> follows or is told of for somebody. The code of a game may read anything.</summary>
    internal virtual bool IsSteadyFor(EntityId who, in TQuestion question) => false;

    /// <summary>The attribute that is asked for, or null if something else is.</summary>
    internal virtual DefinitionId? GetAttribute(in TQuestion question) => null;

    /// <summary>States whose rules are asked.</summary>
    protected internal abstract void Describe(in TQuestion question, QuestionScope scope);

    /// <summary>The number without any contribution.</summary>
    protected internal abstract double GetBase(in TQuestion question, WorldView world);

    /// <summary>
    /// Combines the contributions, stage by stage: what is added, then the sum of all shares that scale it, then each factor,
    /// then the highest minimum and the lowest maximum, and then what is set with the highest priority. Of several with the
    /// same priority, the rule attached last wins. A set value ignores the limits that rules contribute, but not
    /// those of what is asked, such as the least and the most of an attribute. A maximum wins over a higher minimum.
    /// </summary>
    /// <param name="start">The number without any contribution.</param>
    /// <param name="contributions">In the order of attachment of their rules.</param>
    /// <param name="world">Reads the state, such as where an item is worn.</param>
    protected internal virtual double Combine(double start, ReadOnlySpan<Contribution> contributions, WorldView world)
    {
        double added = 0;
        double scale = 1;
        double factor = 1;
        double minimum = double.NegativeInfinity;
        double maximum = double.PositiveInfinity;
        Contribution? set = null;
        foreach (Contribution contribution in contributions)
        {
            switch (contribution.Stage)
            {
                case ContributionStage.Add:
                    added += contribution.Amount;
                    break;
                case ContributionStage.Scale:
                    scale += contribution.Amount;
                    break;
                case ContributionStage.Multiply:
                    factor *= contribution.Amount;
                    break;
                case ContributionStage.AtLeast:
                    minimum = Math.Max(minimum, contribution.Amount);
                    break;
                case ContributionStage.AtMost:
                    maximum = Math.Min(maximum, contribution.Amount);
                    break;
                case ContributionStage.Set when set is null || contribution.Priority >= set.Value.Priority:
                    set = contribution;
                    break;
            }
        }
        return set?.Amount ?? Math.Min(Math.Max((start + added) * scale * factor, minimum), maximum);
    }

    /// <summary>Keeps the result within bounds that no contribution can pass.</summary>
    internal virtual double Limit(in TQuestion question, double value, WorldView world) => value;
}

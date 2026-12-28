// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Takes what a rule contributes to a value. It does not show what others contributed, since they count in no
/// particular order.</summary>
public readonly ref struct Contributions
{
    private readonly List<Contribution> _contributions;
    private readonly EntityId _rule;
    private readonly EntityId _owner;

    internal Contributions(List<Contribution> contributions, EntityId rule, EntityId owner)
    {
        _contributions = contributions;
        _rule = rule;
        _owner = owner;
    }

    /// <summary>Adds an amount, before shares and factors. Below 0 it takes away.</summary>
    public void Add(double amount) => Take(ContributionStage.Add, amount);

    /// <summary>Scales it by a share that is added to the shares of others, such as 0.2 for +20%.</summary>
    public void Scale(double share) => Take(ContributionStage.Scale, share);

    /// <summary>Multiplies it, such as by 0.5 for a half.</summary>
    public void Multiply(double factor) => Take(ContributionStage.Multiply, factor);

    /// <summary>Keeps it from falling below a minimum. The highest minimum of all rules counts.</summary>
    public void AtLeast(double minimum) => Take(ContributionStage.AtLeast, minimum);

    /// <summary>Keeps it from rising above a maximum. The lowest maximum of all rules counts, also against a higher minimum.</summary>
    public void AtMost(double maximum) => Take(ContributionStage.AtMost, maximum);

    /// <summary>Sets it, whatever the others contribute, unless one of them sets it with a higher priority.</summary>
    public void Set(double value, int priority) => Take(ContributionStage.Set, value, priority);

    private void Take(ContributionStage stage, double amount, int priority = 0)
    {
        bool mayBeInfinite = stage is ContributionStage.AtLeast or ContributionStage.AtMost or ContributionStage.Set;
        if (double.IsNaN(amount) || (double.IsInfinity(amount) && !mayBeInfinite))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, $"This cannot be contributed as '{stage}'.");
        }
        _contributions.Add(new Contribution(stage, amount, priority, _rule, _owner));
    }
}

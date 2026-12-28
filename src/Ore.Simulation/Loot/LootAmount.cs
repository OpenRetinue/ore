// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Simulation.Loot;

/// <summary>A whole number, drawn between two that are both possible and each as likely.</summary>
/// <param name="Least">The least. A fraction is cut off, and below 0 is 0.</param>
/// <param name="Most">The most, or null for always <paramref name="Least"/>. If it is below that, it counts as that.</param>
public sealed record LootAmount(Formula Least, Formula? Most = null)
{
    /// <summary>The highest amount. A formula that gives more is a mistake, and drawing throws.</summary>
    public const int Highest = 1_000_000;

    internal int Draw(IFormulaScope scope, RandomNumbers random)
    {
        (int least, int most) = GetRange(scope);
        return most > least ? least + random.Next(most - least + 1) : least;
    }

    internal (int Least, int Most) GetRange(IFormulaScope scope)
    {
        int least = Evaluate(Least, scope);
        return (least, Most is null ? least : Math.Max(Evaluate(Most, scope), least));
    }

    private static int Evaluate(Formula formula, IFormulaScope scope)
    {
        float value = formula.Evaluate(scope);
        return value <= Highest ? (int)Math.Max(value, 0)
            : throw new InvalidOperationException($"The amount '{formula}' is {value}, which is not a number up to {Highest}.");
    }
}

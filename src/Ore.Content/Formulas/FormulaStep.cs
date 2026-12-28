// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Formulas;

/// <summary>One step of a formula, in postfix order.</summary>
/// <param name="Operation">What it does.</param>
/// <param name="Number">The value that <see cref="FormulaOperation.Number"/> puts on the stack.</param>
/// <param name="Variable">The variable whose value <see cref="FormulaOperation.Variable"/> puts on the stack,
/// the index of the call for <see cref="FormulaOperation.Call"/>, or the step at which a jump goes on.</param>
internal readonly record struct FormulaStep(FormulaOperation Operation, float Number = 0, int Variable = 0)
{
    /// <summary>Where the value is kept for the other steps that read the same, or 0 if none does.</summary>
    public int Place { get; init; }
}

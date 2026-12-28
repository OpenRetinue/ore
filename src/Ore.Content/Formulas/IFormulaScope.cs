// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Formulas;

/// <summary>The values a formula's variables have while it is evaluated.</summary>
public interface IFormulaScope
{
    /// <param name="variable">The variable, as its index in the <see cref="FormulaVariables"/> the formula was read
    /// with.</param>
    /// <returns>The number, 1 or 0 for a flag, or the place of the name for a choice.</returns>
    float ValueOf(int variable);

    /// <summary>The base value of a variable, as <c>base(name)</c> reads it. Only a scope of variables with
    /// <see cref="FormulaVariable.HasBase"/> needs it.</summary>
    float BaseOf(int variable) => throw new NotSupportedException($"{GetType().Name} has no base values.");

    /// <summary>The value of a function. Only a scope of formulas that have functions needs it.</summary>
    /// <param name="functionIndex">The function, as its index among the functions of the <see cref="FormulaVariables"/>.</param>
    /// <param name="argument">The definition that the formula asks about.</param>
    float ValueOf(int functionIndex, IDefinition argument) =>
        throw new NotSupportedException($"{GetType().Name} has no values for functions.");

    /// <summary>The value of a function of two definitions.</summary>
    /// <param name="functionIndex">The function, as its index among the functions of the <see cref="FormulaVariables"/>.</param>
    /// <param name="first">The first definition that the formula asks about.</param>
    /// <param name="second">The second.</param>
    float ValueOf(int functionIndex, IDefinition first, IDefinition second) =>
        throw new NotSupportedException($"{GetType().Name} has no values for functions of two definitions.");
}

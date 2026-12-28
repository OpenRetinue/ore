// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Formulas;

/// <summary>
/// Reads a formula from a JSON text, or from a number. Give one to the <see cref="ContentReader"/>, with the names its
/// formulas may use.
/// </summary>
public sealed class FormulaJsonConverter(FormulaVariables variables) : FormulaTextJsonConverter<Formula>(variables)
{
    private protected override Formula Parse(string text, FormulaVariables variables) => Formula.Parse(text, variables);

    private protected override bool HasFunctions(Formula value) => value.Functions.Count > 0;
}

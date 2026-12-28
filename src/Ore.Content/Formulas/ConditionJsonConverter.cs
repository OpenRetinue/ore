// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Formulas;

/// <summary>Reads a condition from a JSON text. Give one to the <see cref="ContentReader"/>, with the names its conditions may
/// use.</summary>
public sealed class ConditionJsonConverter(FormulaVariables variables) : FormulaTextJsonConverter<Condition>(variables)
{
    private protected override Condition Parse(string text, FormulaVariables variables) => Condition.Parse(text, variables);

    private protected override bool HasFunctions(Condition value) => value.Functions.Count > 0;
}

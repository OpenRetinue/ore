// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.References;

namespace Ore.Content.Formulas;

/// <summary>A function with the definition it is asked about.</summary>
internal readonly record struct FormulaCall(int Function, IDefinitionReference Argument, IDefinitionReference? Second = null)
{
    public IEnumerable<IDefinitionReference> Arguments => Second is null ? [Argument] : [Argument, Second];

    // Ids written in another case count as others, since a role is told apart by its case.
    public bool AsksTheSameAs(FormulaCall other) =>
        Function == other.Function && Argument.Id.Value == other.Argument.Id.Value && Second?.Id.Value == other.Second?.Id.Value;
}

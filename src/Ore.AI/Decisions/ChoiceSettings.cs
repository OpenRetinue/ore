// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;

namespace Ore.AI.Decisions;

/// <summary>One entry in the list of a <see cref="Brain"/>: what somebody would do, with the numbers for it. Each kind has a
/// <see cref="Choice{TSettings}"/>, which says whether it applies now.</summary>
public abstract record ChoiceSettings
{
    /// <summary>What is wrong with the numbers of the choice, or null. It is a problem of the content that has them.</summary>
    protected internal virtual string? FindFault() => null;

    /// <summary>What is wrong with the names that its formulas read, or null.</summary>
    internal virtual string? FindFormulaFault(FactNames names) => null;
}

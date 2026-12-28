// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Content.Formulas;

/// <summary>A value that a converter of the game reads and that has formulas in it. The <see cref="ContentCatalog"/> gives the functions in them their definitions, which it
/// cannot find by itself in what a converter reads.</summary>
public interface IHoldsFormulas
{
    /// <summary>All formulas in the value.</summary>
    IEnumerable<Formula> Formulas { get; }
}

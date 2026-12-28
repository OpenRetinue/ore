// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Formulas;

/// <summary>A name that formulas may use, and what its value is.</summary>
public sealed record FormulaVariable(string Name, FormulaType Type)
{
    /// <summary>Whether it has a base value too, which <c>base(name)</c> reads.</summary>
    public bool HasBase { get; init; }

    /// <summary>A number with this name.</summary>
    public static implicit operator FormulaVariable(string name) => new(name, FormulaType.Number);
}

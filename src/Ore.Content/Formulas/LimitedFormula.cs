// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Reading;

namespace Ore.Content.Formulas;

/// <summary>A formula and the bounds of its result, for what replaces one of them or all. Content writes it as a number or a formula alone, or as
/// <c>{ "is": 14, "least": 1, "most": "level * 4" }</c> without what stays as it is.</summary>
[ShortForm("is")]
[SharedWhenEqual]
public sealed record LimitedFormula
{
    /// <summary>The formula for the value, or null where the value stays as it is.</summary>
    public Formula? Is { get; init; }

    /// <summary>The formula for the lowest value that the result may have, or null where the lower bound stays as it is.</summary>
    public Formula? Least { get; init; }

    /// <summary>The formula for the highest value that the result may have, or null where the upper bound stays as it is.</summary>
    public Formula? Most { get; init; }

    /// <summary>Whether none of its formulas reads anything.</summary>
    public bool IsConstant => Is is null or { IsConstant: true } && Least is null or { IsConstant: true } && Most is null or { IsConstant: true };

    /// <summary>The formulas that it has.</summary>
    public IEnumerable<Formula> Formulas => new[] { Is, Least, Most }.OfType<Formula>();
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;


namespace Ore.Simulation.Amounts;

/// <summary>A number from 0 to a maximum that somebody can have, such as mana or fury. Whoever has it names it in
/// <see cref="Definitions.EntityDefinition.Amounts"/>.</summary>
public record AmountDefinition : IDefinition
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>The maximum. Like an attribute it is worked out from its owner alone, as in <c>20 + intellect * 2</c>.</summary>
    public required Formula Most { get; init; }

    /// <summary>How much a new entity has, or null for the maximum.</summary>
    public double? Starts { get; init; }

    /// <summary>How much comes back per second, as in <c>1 + spirit * 0.1</c>. Below 0 it is taken, such as for fury that fades.</summary>
    public Formula? Regains { get; init; }

    /// <summary>For how many seconds nothing comes back after some of it was spent, or null for none. It is asked anew at each beat.</summary>
    public Formula? Pause { get; init; }

    /// <summary>The seconds from one beat to the next, at which what has come back since the last is given. It is rounded to the nearest step, and is one step at least.</summary>
    public float Beat { get; init; } = 1;
}

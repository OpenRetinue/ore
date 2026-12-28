// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Simulation.Facts;

/// <summary>A name by which conditions read something that the world knows, such as the hour. Nobody is told when it changes.</summary>
/// <param name="Name">The name in a formula.</param>
/// <param name="Type">What it gives.</param>
/// <param name="Read">Reads it: the number, 1 or 0 for a flag, or the place of the name for a choice. The scope is lent for the call and handed out again after it, so keep nothing of it.</param>
public sealed record GameName(string Name, FormulaType Type, Func<FactScope, float> Read)
{
    /// <summary>Reads its base value, for <c>base(name)</c>, or null if it has none. The scope is valid only during the call.</summary>
    public Func<FactScope, float>? ReadBase { get; init; }

    /// <summary>The roles that it reads, which a formula that uses it has to fill, as if it were named after them. Content that fills only some
    /// roles refuses it like any other name of a missing role.</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>Whether it reads nothing that can change without <see cref="Rules.KeptValues"/> being told.</summary>
    internal bool IsSteady { get; init; }
}

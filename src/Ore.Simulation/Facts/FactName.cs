// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Facts;

/// <summary>A fact as content names it: <c>rats_killed</c>, or <c>speaker.mood</c> for one of an actor.</summary>
/// <param name="Fact">The fact.</param>
/// <param name="Role">Whose it is, or null for a fact of the world.</param>
public sealed record FactName(FactDefinition Fact, string? Role)
{
    /// <summary>The name as a formula writes it, such as <c>speaker.mood</c>.</summary>
    public override string ToString() => Role is null ? Fact.Name : $"{Role}.{Fact.Name}";
}

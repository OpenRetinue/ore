// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Combat;

/// <summary>What a fall does to whoever fell. Content gives it in the file that <see cref="CombatRules.AddFallHarm"/> names.</summary>
public sealed record FallHarm : INamesHarmKind
{
    /// <summary>How much harm it does, as in <c>fall_height &gt; 3 ? (fall_height - 3) * 8 : 0</c>. It reads <c>fall_height</c>, how far the landing is below where the fall
    /// began, in metres, <c>fall_speed</c>, how fast they come down, in metres per second, and whoever fell, by the name alone. 0 or less is no harm.</summary>
    public required Formula Amount { get; init; }

    /// <summary>How much harm it does to be struck by somebody who is thrown from the air, and to strike somebody so (<see cref="Movement.Collided"/>), or null for none. It is read once for each of
    /// the two who live, by the name alone, and the other one is <c>other</c>, as in <c>impact_speed * other.weight / 10</c>. <c>impact_speed</c> is how fast they came together, in metres per
    /// second. 0 or less is no harm.</summary>
    public Formula? Impact { get; init; }

    /// <summary>The kind of harm, which counts for the resistance, or null for none.</summary>
    public DefinitionId? Kind { get; init; }

    /// <summary>Whether a jump of one's own does it too, by how far the landing is below the takeoff.</summary>
    public bool CountsJumps { get; init; }

    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kind is { } kind ? [(".kind", kind)] : [];
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.AI.Fleeing;
using Ore.AI.Targets;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Runs from the nearest enemy in sight, and stays away while they know one. Whoever has nowhere to run and is in danger goes on to the next choice, such as to fight.
/// Content calls it <c>ai:flee</c>.</summary>
/// <param name="Way">How to run.</param>
/// <param name="Speed">In metres per second.</param>
/// <param name="Within">How near the enemy has to be, in metres.</param>
public sealed record Flee(FleeSettings Way, float Speed, float Within) : ChoiceSettings
{
    /// <summary>The share of their life below which they flee. At 1 they always do.</summary>
    public double BelowLife { get; init; } = 1;

    /// <summary>Whether the next choice is asked once the enemy is farther away than <see cref="Within"/>, such as for an archer who only
    /// steps back. Otherwise they stay where they are for as long as they know an enemy.</summary>
    public bool ComesBack { get; init; }

    /// <summary>From whom they run, or null for every enemy. The others count for nothing here. It reads what <see cref="AgainstEnemies.Only"/> reads.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Condition? Only { get; init; }

    /// <inheritdoc/>
    protected internal override string? FindFault() =>
        !(Speed > 0 && float.IsFinite(Speed)) ? "'speed' is above 0, and finite"
        : !(Within > 0) ? "'within' is above 0"
        : !(BelowLife is >= 0 and <= 1) ? "'belowLife' is a share, from 0 to 1"
        : !(Way.Distance > 0 && float.IsFinite(Way.Distance)) ? "'way.distance' is above 0, and finite"
        : !(Way.LeastDistance >= 0 && float.IsFinite(Way.LeastDistance)) ? "'way.leastDistance' is 0 or more, and finite"
        : !(Way.SafeDistance >= 0 && float.IsFinite(Way.SafeDistance)) ? "'way.safeDistance' is 0 or more, and finite"
        : null;

    internal override string? FindFormulaFault(FactNames names) =>
        Only is null ? null : EnemyNames.FindFault("'only'", names.RolesIn(Only), names.NamesRole(Only, CombatRules.Source), hasShare: false);

    /// <summary>Whether the other says the same, with a condition of the same text.</summary>
    public bool Equals(Flee? other) =>
        base.Equals(other) && Way == other.Way && Speed == other.Speed && Within == other.Within && BelowLife == other.BelowLife && ComesBack == other.ComesBack
        && Only?.ToString() == other.Only?.ToString();

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Way, Speed, Within, BelowLife, ComesBack);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.AI.Decisions;

/// <summary>Which orders of a player wait for an ability that takes time, see <see cref="UseAbilities.BetweenOrders"/>. An immediate one interrupts nothing, so it never needs that.</summary>
public sealed record BetweenOrders
{
    /// <summary>When an attack that repeats waits, or null if it does not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AttackGap? Attack { get; init; }

    /// <summary>Whether a walk waits.</summary>
    public bool Walk { get; init; }
}

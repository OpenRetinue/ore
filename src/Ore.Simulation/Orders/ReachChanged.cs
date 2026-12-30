// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Somebody has come into reach of whom they approach, or is out of reach again. It is told to them, and not again when the
/// <see cref="Orders.Approach"/> ends.</summary>
/// <param name="Who">Who approaches.</param>
/// <param name="Approach">The use of the rule, to tell it from one that has begun since.</param>
/// <param name="Target">Whom they approach, or the default for a point.</param>
/// <param name="IsInReach">Whether they are in reach now.</param>
public readonly record struct ReachChanged(EntityId Who, EntityId Approach, EntityId Target, bool IsInReach);

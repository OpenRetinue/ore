// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What an item would give somebody of an amount if it were used now, see <see cref="Abilities.FindGifts(WorldView, EntityId, EntityId, List{ItemGift}, EntityId?)"/>.</summary>
/// <param name="To">Who would get it.</param>
/// <param name="What">The amount.</param>
/// <param name="Arrives">How much would arrive if there were no maximum, with what rules contribute. Below 0 it is taken.</param>
/// <param name="Missing">How much is missing now. For what is given over time, what is still coming is not missing.</param>
/// <param name="Seconds">Over how long it is given, or 0 for at once.</param>
public readonly record struct ItemGift(EntityId To, Amount What, double Arrives, double Missing, float Seconds)
{
    /// <summary>How much of it would be of use now.</summary>
    public double OfUse => Math.Clamp(Arrives, 0, Missing);
}

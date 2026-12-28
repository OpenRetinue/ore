// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An amount of somebody or of a group that items become.</summary>
internal readonly record struct Purse(EntityId Of, Amount Amount)
{
    public Refusal Full => Refusal.With("nothing more of '{Subject}' fits", kind: ItemRefusals.AmountFull, about: Of, subject: Amount);

    /// <summary>How many more fit below the maximum.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="besides">What else comes in the same change, or goes if it is below 0.</param>
    public int GetRoom(WorldView world, double besides = 0) =>
        (int)Math.Clamp(Math.Floor(world.GetMaximum(Of, Amount) - world.Get(Of, Amount) - besides), 0, int.MaxValue);
}

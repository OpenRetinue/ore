// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Items;

/// <summary>The room that a holder has for items, such as <see cref="GridRoom"/> or a limit by weight. One object serves every holder of its
/// kind, so it remembers nothing.</summary>
/// <remarks>It is asked for everybody who gets, loses or rearranges items, and for whoever holds them in turn, since a bag in a backpack
/// weighs on its wearer. So it decides itself whether somebody who has too much already may still give something away.</remarks>
public abstract class ItemRoom
{
    /// <summary>Why the holder has no room for what it would have after a change, or null. It may only read.</summary>
    protected internal abstract Refusal? Find(in RoomChange change, ItemPlacing placing);
}

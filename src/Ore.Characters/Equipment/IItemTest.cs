// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Equipment;

/// <summary>A question asked of one item, such as whether it is a melee weapon.</summary>
public interface IItemTest
{
    /// <summary>Whether the item passes.</summary>
    /// <param name="item">The number that the caller gives the item.</param>
    bool Passes(int item);
}

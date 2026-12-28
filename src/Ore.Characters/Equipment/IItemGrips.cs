// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Equipment;

/// <summary>How each item is held, as numbers that a game chooses: one-handed blade, shield, bow and so on.</summary>
public interface IItemGrips
{
    /// <summary>The grip of the item, 0 or more.</summary>
    /// <param name="item">The number that the caller gives the item.</param>
    int GetGrip(int item);
}

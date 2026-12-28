// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Where a modifier stands in an item's name. The first of each kind names the item.</summary>
public enum ModifierSlot
{
    /// <summary>Before the name of the item.</summary>
    Prefix,

    /// <summary>After the name of the item.</summary>
    Suffix,
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>What has become of an item on the ground in a step, for whoever shows what lies there.</summary>
public enum GroundChangeKind
{
    /// <summary>It is new, such as loot.</summary>
    Created,

    /// <summary>Somebody or something had it and has it no more, such as a chest that spills.</summary>
    LaidDown,

    /// <summary>It lay elsewhere.</summary>
    Moved,

    /// <summary>Somebody has it now, or it went into a pile of theirs.</summary>
    Taken,

    /// <summary>It is gone, and nobody has it.</summary>
    Removed,
}

/// <summary>An item that has come to the ground, lies elsewhere on it or has left it, from the beginning of a step to its end.</summary>
/// <param name="Item">The item. Its states can be read until the next step, also when it is gone.</param>
/// <param name="Kind">What became of it.</param>
/// <param name="Place">Where it lies now, or null.</param>
/// <param name="Facing">How it is turned there, in radians as for a body.</param>
/// <param name="Who">Who had it before it was laid down, or who has taken it. The default otherwise.</param>
public readonly record struct GroundChange(EntityId Item, GroundChangeKind Kind, NavigationPlace? Place, float Facing, EntityId Who);

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Presentation.Maps;

/// <summary>Something to show on a map.</summary>
/// <param name="Key">Tells it from all others, from one call to the next.</param>
/// <param name="Kind">What the game shows it as, such as an enemy. It may change while the key stays.</param>
/// <param name="Who">Who or what it is, or the default for what is not in the world now.</param>
/// <param name="At">Where it is, or where it was last known.</param>
public readonly record struct MapMarker(MapMarkerKey Key, DefinitionId Kind, EntityId Who, Vector3 At)
{
    /// <summary>How it is turned, as in <see cref="Simulation.Movement.Turning"/>, or null for what has no front or is out of sight.</summary>
    public float? Facing { get; init; }

    /// <summary>Whether nobody sees them now, so that <see cref="At"/> is where they were last known.</summary>
    public bool IsRemembered { get; init; }

    /// <summary>What to walk to first for the place of a quest: the place itself, or the way out to its region. Null if no way is known, and for all other markers.</summary>
    public Vector3? WalkTo { get; init; }
}

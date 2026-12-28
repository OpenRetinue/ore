// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Simulation.Commands;

/// <summary>A point from which places are counted, and the facing that goes with it, so that what is written about one can be moved to another.</summary>
/// <param name="At">The point.</param>
/// <param name="Facing">In radians, as for a body.</param>
public sealed record PlaceOrigin(Vector3 At = default, float Facing = 0)
{
    /// <summary>Where something is and how it faces, for an origin there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Somebody with a body, or a volume.</param>
    /// <exception cref="InvalidOperationException">They are nowhere.</exception>
    public static PlaceOrigin Of(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        (Navigation.NavigationPlace place, float facing) = EntityMaker.PlaceAt(world, who);
        return new(place.Position, facing);
    }

    /// <summary>Where <c>[0, 0, 0]</c> comes to lie, and what a facing of 0 becomes, if all moves along with this origin to another one. That is what <see cref="Facts.FactScope.Origin"/> takes.</summary>
    /// <param name="other">Where this origin comes to lie.</param>
    public PlaceOrigin MovedTo(PlaceOrigin other)
    {
        ArgumentNullException.ThrowIfNull(other);
        float turn = other.Facing - Facing;
        return new(other.At - Turn(At, turn), turn);
    }

    /// <summary>Where a point is that is counted from this origin.</summary>
    public Vector3 FindPoint(Vector3 point) => At + FindDirection(point);

    /// <summary>The same for a direction.</summary>
    public Vector3 FindDirection(Vector3 direction) => Turn(direction, Facing);

    private static Vector3 Turn(Vector3 direction, float facing) => Vector3.Transform(direction, Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing));
}

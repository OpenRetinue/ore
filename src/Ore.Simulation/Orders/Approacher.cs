// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Somebody who approaches, for questions about the world.</summary>
/// <param name="World">The world.</param>
/// <param name="Rule">The rule of the approach.</param>
/// <param name="Owner">Who approaches.</param>
/// <param name="Approach">What they approach, and how.</param>
internal readonly record struct Approacher(WorldView World, EntityId Rule, EntityId Owner, Approach Approach)
{
    /// <summary>Where they go. Of a box, such as a door, it is the nearest point.</summary>
    public NavigationPlace Goal =>
        Approach.Point
            ?? (TryGetBox(out TargetShape box)
                ? new(box.GetClosestPoint(World.GetPlace(Owner).Position) with { Y = box.Bottom.Y })
                : World.GetPlaceOnGround(Approach.Target));

    /// <summary>The middle of the places around the target.</summary>
    public Vector3 Middle => Goal.Position;

    public bool TryGetBox(out TargetShape box) => World.TryGetTarget(Approach.Target, out box) && box.IsVolume;
}

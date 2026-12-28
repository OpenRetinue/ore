// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>How a body has changed in the last step, for drawing it on the way from one to the other.</summary>
/// <param name="Body">Who.</param>
/// <param name="Causes">Why it changed.</param>
/// <param name="PlaceBefore">Where it stood before the step, or where it was put in this step.</param>
/// <param name="FacingBefore">How it faced there, as in <see cref="Turning"/>.</param>
/// <param name="Place">Where it stands now. For a body that is gone, where it stood last.</param>
/// <param name="Facing">How it faces now.</param>
/// <param name="Velocity">The way that it made by its own will in this step, in metres per second, such as for the pace of its feet.
/// </param>
public readonly record struct BodyChange(
    EntityId Body,
    BodyChangeCauses Causes,
    NavigationPlace PlaceBefore,
    float FacingBefore,
    NavigationPlace Place,
    float Facing,
    Vector3 Velocity);

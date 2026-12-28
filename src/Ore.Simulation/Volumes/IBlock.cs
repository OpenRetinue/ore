// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Volumes;

/// <summary>A rule of a <see cref="Volume"/> that says what its volume closes now, such as for a door, or of a body that closes the ground or sight where it stands, such as a crate.</summary>
/// <remarks>
/// It is asked in each step before anybody moves and at the end, and after a load. So it works this out from the state and changes nothing. One that
/// sleeps closes nothing, and neither does a volume that is off, away or removed. Something round closes the box around it.
/// <para>A body stops no shots, which strike it itself. It closes the rest only while it stands: not on a walk, in the air or while it is in nobody's way.</para>
/// <para>The ground closes in the navigator of the <see cref="World"/>, and sight in its <see cref="Physics.SolidObstacles"/>. Whatever rides on a platform closes the ground of its deck in place of
/// that of the world, and a body then hides nobody.</para>
/// </remarks>
public interface IBlock
{
    /// <summary>What the owner closes now. It only reads.</summary>
    Blocking GetBlocking(RuleAnswer rule);

    /// <summary>The box in which a body closes the ground and sight, in metres, or null for the one around the body. It only reads. Volumes are not asked.</summary>
    Vector3? GetSize(RuleAnswer rule) => null;
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Physics.Shapes;

/// <summary>The part of a displacement during which a moving sphere touches a shape.</summary>
/// <param name="EnterFraction">Where it begins to touch, from 0 to 1. It is 0 when it touches at the start.</param>
/// <param name="ExitFraction">Where it stops touching, from 0 to 1. It is 1 when it still touches at the end.</param>
public readonly record struct SweepHit(float EnterFraction, float ExitFraction);

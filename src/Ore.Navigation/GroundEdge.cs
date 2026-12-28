// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>
/// A straight part of the border that the centre of a walker may not cross. It lies before a wall by the radius of the
/// walker.
/// </summary>
public readonly record struct GroundEdge(Vector3 Start, Vector3 End);

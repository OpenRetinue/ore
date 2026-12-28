// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>A box that closes the ground in it.</summary>
/// <param name="Center">The centre of the box, in world coordinates.</param>
/// <param name="Size">
/// The full length along each axis of the box. The ground is closed a walker's radius farther, so for somebody who
/// stands take about half the width of the body.
/// </param>
/// <param name="YawRadians">How far the box is turned about the vertical axis, as in
/// <see cref="Quaternion.CreateFromAxisAngle"/>.</param>
public readonly record struct NavigationObstacle(Vector3 Center, Vector3 Size, float YawRadians);

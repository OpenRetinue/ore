// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Navigation;

/// <summary>A point and the piece of ground that it lies on.</summary>
/// <param name="Position">The point, in world coordinates.</param>
/// <param name="Region">
/// The piece of ground, which tells a lift from the landing beside it. Without one, the navigator takes the ground
/// whose height is nearest.
/// </param>
[JsonConverter(typeof(NavigationPlaceJsonConverter))]
public readonly record struct NavigationPlace(Vector3 Position, NavigationRegion? Region = null);

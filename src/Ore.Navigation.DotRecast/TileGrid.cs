// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;

namespace Ore.Navigation.DotRecast;

/// <summary>Where the tiles of ground lie, the same for all pieces that join.</summary>
/// <param name="Origin">The corner of the tile 0, 0, at the lowest height that is built.</param>
/// <param name="Top">The highest height that is built.</param>
internal readonly record struct TileGrid(Vector3 Origin, float Top);

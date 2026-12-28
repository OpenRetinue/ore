// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Inventories;

/// <summary>The size of a grid, or of the cells that an item takes in it.</summary>
public readonly record struct GridSize(int Width, int Height);

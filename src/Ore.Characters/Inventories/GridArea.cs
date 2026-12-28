// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Inventories;

/// <summary>The cells that an item takes in a grid. Columns and rows count from 0.</summary>
public readonly record struct GridArea(int Column, int Row, GridSize Size)
{
    /// <summary>Whether the two areas have a cell in common. Areas that only touch at an edge do not.</summary>
    public bool Overlaps(GridArea other) =>
        Column < other.Column + other.Size.Width && other.Column < Column + Size.Width
        && Row < other.Row + other.Size.Height && other.Row < Row + Size.Height;

    /// <summary>Whether every cell of the area is in a grid of this size. <see cref="GridPlacement.Fits"/> asks for the pages of a grid too.</summary>
    public bool IsInside(GridSize grid) =>
        Column >= 0 && Column <= grid.Width - Size.Width && Row >= 0 && Row <= grid.Height - Size.Height;
}

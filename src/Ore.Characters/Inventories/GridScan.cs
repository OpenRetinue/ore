// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Inventories;

/// <summary>The order in which the cells of a grid are tried.</summary>
public enum GridScan
{
    /// <summary>The first row from its first column, then the next row.</summary>
    RowByRow,

    /// <summary>The first column from its first row, then the next column.</summary>
    ColumnByColumn,
}

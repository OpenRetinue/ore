// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Characters.Inventories;

namespace Ore.Simulation.Items;

/// <summary>The first column and row that an item takes in the grid of its holder, as in <see cref="GridArea"/>.</summary>
[method: JsonConstructor]
public readonly record struct GridCell(int Column, int Row);

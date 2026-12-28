// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>A number of modifiers that a <see cref="ItemRarity"/> gives, and how likely it is against the others.</summary>
[method: JsonConstructor]
public readonly record struct ModifierCount(int Count, double Weight);

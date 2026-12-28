// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Simulation.Trade;

/// <summary>Where an item belongs that was drawn for a store.</summary>
/// <param name="Group">The group.</param>
/// <param name="IsEndless">Whether the store never runs out of it.</param>
internal readonly record struct DrawnFor(DefinitionId Group, bool IsEndless);

/// <summary>How the state of trade is saved.</summary>
[JsonSerializable(typeof(DrawnFor))]
[JsonSerializable(typeof(KeptStockState))]
[JsonSerializable(typeof(TradedPart))]
internal sealed partial class TradeForms : JsonSerializerContext;

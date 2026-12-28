// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What somebody has of a kind of item, such as for a place of an action bar, see <see cref="Abilities.FindSupply"/>.</summary>
/// <param name="Next">The item that is used next, or the default if there is none that can be used.</param>
/// <param name="Count">How many they have, those that are opened among them and empty ones not.</param>
/// <param name="Opened">What is left in the opened one of <paramref name="Next"/>, as <see cref="WorldView.GetLeft"/> counts it.</param>
/// <param name="Capacity">What is in a full one of <paramref name="Next"/>.</param>
public readonly record struct ItemSupply(EntityId Next, int Count, double Opened, double Capacity);

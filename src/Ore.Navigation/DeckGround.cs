// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>Which ground the deck of a <see cref="NavigationStop"/> has by itself, and where it is.</summary>
/// <param name="Shape">Names the ground for <see cref="INavigator.MakeDeck"/>. All stops with the same triangles have the same.</param>
/// <param name="Position">Where the origin of its frame is while the deck is at the stop, in world coordinates.</param>
/// <param name="YawRadians">How the frame is turned there, as in <see cref="NavigationStop"/>.</param>
public readonly record struct DeckGround(ulong Shape, Vector3 Position, float YawRadians);

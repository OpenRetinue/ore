// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>The ground of a deck by itself, for while its platform is on the way.</summary>
/// <param name="Navigator">Answers questions about it in the frame of its <see cref="NavigationStop"/>. The ground ends a walker's radius before the edge, and joins nothing.</param>
/// <param name="Position">Where the origin of that frame is while the deck is at the stop, in world coordinates.</param>
/// <param name="YawRadians">How the frame is turned there, as in <see cref="NavigationStop"/>.</param>
public readonly record struct DeckGround(INavigator Navigator, Vector3 Position, float YawRadians);

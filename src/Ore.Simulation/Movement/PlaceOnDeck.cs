// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Movement;

/// <summary>Where a rider is on a platform that is not turned, from its middle. The place in the world follows from it, since the shift of each step added
/// up would drift far from the origin when the platform turns.</summary>
internal readonly record struct PlaceOnDeck(Vector3 Offset);

/// <summary>The ground of the deck of a platform, as at the stop that was opened last.</summary>
/// <param name="Shape">What names it, as in <see cref="Ore.Navigation.DeckGround"/>.</param>
/// <param name="Frame">Where its frame is from the middle of the platform, as if that was not turned.</param>
internal readonly record struct DeckOfPlatform(ulong Shape, PlatformFrame Frame);

/// <summary>The last step in which a platform moved.</summary>
/// <param name="Before">Where it was before that step.</param>
/// <param name="Tick">The tick of the step.</param>
internal readonly record struct PlatformStep(PlatformFrame Before, long Tick);

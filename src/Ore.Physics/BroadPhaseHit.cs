// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Physics;

/// <summary>An entry whose bounds a query touches.</summary>
/// <param name="Key">The key of the entry.</param>
/// <param name="Bounds">Its bounds when the listing began.</param>
/// <param name="Fraction">How much of the displacement is covered when the bounds are first touched, from 0 to 1.
/// It is 0 in an overlap.</param>
public readonly record struct BroadPhaseHit(ulong Key, BoundingBox Bounds, float Fraction);

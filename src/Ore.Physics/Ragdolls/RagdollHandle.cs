// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Physics.Ragdolls;

/// <summary>A body in a <see cref="IRagdollWorld"/>. It is valid until the body is removed or the world cleared; after that the world
/// refuses it, also where a new body took its place.</summary>
/// <param name="Value">Where the body is in its world.</param>
/// <param name="Generation">Which of the bodies that were in that place it is.</param>
public readonly record struct RagdollHandle(int Value, int Generation);

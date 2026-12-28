// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Triggers;

/// <summary>Says that a talk is over, also one that was broken off. One that ends before its first line is no talk yet. The world is told, since either of the two may just
/// have been removed.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Speaker">Who has begun it.</param>
/// <param name="Listener">Whom they talked to.</param>
public readonly record struct TalkEnded(EntityId World, EntityId Speaker, EntityId Listener);

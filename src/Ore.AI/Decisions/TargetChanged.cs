// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>The brain of somebody has turned to another enemy, or their fight is over. The actor is told.</summary>
/// <remarks>Between two orders against the same enemy, such as while an ability cools down, nothing is told, although <see cref="Brains.FindTarget"/> names
/// nobody then. Orders of a player do not count.</remarks>
/// <param name="Actor">Whose brain it is.</param>
/// <param name="Before">Whom the brain fought before, who may be gone, or the default for nobody.</param>
/// <param name="Now">Whom it fights now, or the default for nobody.</param>
public readonly record struct TargetChanged(EntityId Actor, WeakId Before, EntityId Now);

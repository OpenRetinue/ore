// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Timing;

/// <summary>A <see cref="Cycle"/> or a <see cref="Spawning.Spawner"/> was started or stopped while it was away, which happens once it is back.</summary>
/// <param name="IsOn">Whether it was started. The last word counts.</param>
/// <param name="By">Who has started a spawner, if <see cref="Spawning.StartSpawner"/> has said so.</param>
internal readonly record struct DueTurn(bool IsOn, WeakId? By)
{
    /// <summary>Tells that something was started or stopped that is away.</summary>
    internal readonly record struct Noted(EntityId Thing);

    internal static void Note(OperationChanges changes, StateKind<DueTurn> kind, EntityId thing, in DueTurn? due)
    {
        if (due is { } turn)
        {
            changes.Set(thing, kind, turn);
        }
        else
        {
            changes.Clear(thing, kind);
        }
    }
}

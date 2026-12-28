// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Commands;

namespace Ore.Simulation.Things.Affecting;

/// <summary>What one <see cref="Affects"/> does, ready to be done.</summary>
internal sealed class AffectsPlan
{
    public AffectsPlan(IReadOnlyList<PlannedAction> actions)
    {
        Actions = actions;
        WaitsForItsTurn = new bool[actions.Count];
        bool waits = false;
        for (int index = 0; index < actions.Count; index++)
        {
            // Those after one that waits wait too, or they would come before it.
            waits |= actions[index].ReadsWhatOthersChange(isFirst: index == 0, Affects.Target);
            WaitsForItsTurn[index] = waits;
        }
    }

    public IReadOnlyList<PlannedAction> Actions { get; }

    /// <summary>For each action, whether it is done in a call of its own, since it reads what one before it may have changed.</summary>
    public bool[] WaitsForItsTurn { get; }
}

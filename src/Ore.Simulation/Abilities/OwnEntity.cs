// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>For a rule on an entity that is there only for it, such as the turns of a chain.</summary>
[NoAllocation]
internal static class OwnEntity
{
    /// <summary>Removes the entity with the rule, in whatever way that ends.</summary>
    public static void EndWith(RuleContext rule, in Ended happened)
    {
        if (happened.Reason != EndReason.OwnerRemoved)
        {
            rule.Remove(rule.Owner);
        }
    }
}

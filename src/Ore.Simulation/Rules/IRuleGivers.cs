// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Says whether somebody has what gives them rules, such as a skill.</summary>
internal interface IRuleGivers
{
    /// <summary>Whether there is an attribute of this name.</summary>
    bool IsKnown(DefinitionId name);

    bool IsGiven(WorldView world, EntityId who, DefinitionId giver);

    /// <summary>Whether a rule that contributes to values can change whether an item or a skill counts.</summary>
    bool CanDecide(RuleParameters rule);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Narrative.Quests;

/// <summary>Somebody whom what an outcome does can name, such as <c>party</c> for whoever gets the rewards.</summary>
/// <param name="Name">The role.</param>
/// <param name="Find">Who has it, or the default for nobody, in which case what names it is left out.</param>
public sealed record QuestRole(string Name, Func<WorldView, EntityId> Find);

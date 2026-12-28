// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Narrative.Quests;

/// <summary>Tells the rule of the quests to look at them: at all, or at those for which something has changed since it looked last.</summary>
internal readonly record struct QuestsDue(EntityId World, bool All);

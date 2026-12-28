// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Attacks an enemy with the order of the game, see <see cref="BrainOptions.MakeAttack"/>. Content calls it <c>ai:attack-threat</c>.
/// </summary>
public sealed record AttackThreat : AgainstEnemies;

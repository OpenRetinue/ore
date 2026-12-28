// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Commands;

/// <summary>Does what a command says. It hands the giver one request or one rule to follow, since a talk that waits goes on only by that. If there is nothing to ask for, that is
/// <see cref="RuleContext.Refused"/>.</summary>
/// <param name="rule">The rule that gives the command.</param>
/// <param name="call">What it is given.</param>
/// <param name="giver">Who follows what comes of it.</param>
public delegate void StartCommand(RuleContext rule, CommandCall call, ICommandGiver giver);

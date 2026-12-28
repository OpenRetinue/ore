// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.AI.Tests.Threats;

internal sealed class GivesRule(FactNames names, GameCommands commands) : Rule<Gives>, IReactTo<Attached>, ICommandGiver
{
    private readonly FactNames _names = names;
    private readonly GameCommands _commands = commands;

    public void React(RuleContext rule, in Attached happened)
    {
        Gives gives = Parameters(rule);
        Assert.IsTrue(_commands.TryRead(
            gives.Name, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(gives.Command)!, out PreparedCommand? command, out string? problem), problem);
        command.Start(rule, new FactScope(_names, rule.World, ("source", gives.Source), ("target", gives.Target)), this);
        rule.End();
    }

    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct
    {
    }

    public void FollowRule(RuleContext rule, in Attach attach) => throw new NotSupportedException();
}

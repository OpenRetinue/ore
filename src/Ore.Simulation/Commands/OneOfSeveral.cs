// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Commands;

/// <summary>Follows what a command asks for on behalf of one of several, for whoever gives the command to all of them.</summary>
internal sealed class OneOfSeveral(ICommandGiver giver, string name, bool isLast) : ICommandGiver
{
    private readonly ICommandGiver _giver = giver;
    private readonly string _name = name;
    private readonly bool _isLast = isLast;

    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct => _giver.FollowOne(request, _name, _isLast);

    public void FollowRule(RuleContext rule, in Attach attach) => throw new NotSupportedException("A command for several does not wait for a rule.");

    public Attach MakeLasting(RuleContext rule, in Attach attach) => _giver.MakeLasting(rule, attach);

    public void HearOfLasting(RuleContext rule, EntityId lasting) => _giver.HearOfLasting(rule, lasting);
}

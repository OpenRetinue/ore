// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative;

/// <summary>Does what content says, and only reports what is refused.</summary>
internal sealed class ReportingGiver(Action<RuleContext, Refusal> report) : IActionGiver
{
    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct => request.IfRefused(report);

    public void FollowRule(RuleContext rule, in Attach attach) => rule.Attach(attach, out _).IfRefused(report);

    public void Report(RuleContext rule, Refusal why) => report(rule, why);
}

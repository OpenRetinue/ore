// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>Adds parts to the blows of the owner, or to those struck with it, before anything is contributed to them. It is asked
/// with the questions <see cref="AtRelease"/>.</summary>
public interface IAddHarm
{
    /// <summary>Called once for each blow at its release, before its numbers are contributed to. It changes nothing.</summary>
    /// <param name="rule">The use of the rule, with its owner and the state of the world.</param>
    /// <param name="context">Who takes part. The target is not known yet.</param>
    /// <param name="role">The part that the owner has in the blow.</param>
    /// <param name="additions">Takes the parts.</param>
    void AddHarm(RuleAnswer rule, in HarmContext context, Role role, HarmAdditions additions);
}

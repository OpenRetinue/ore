// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Contributes to a <see cref="Value{TQuestion}"/> that the owner has part in.</summary>
/// <remarks>A maximum cuts its amount for good only when a rule that contributes to it is attached or
/// renewed, ends, sleeps or wakes. If the state of a rule turns a bonus to full life off and on again, the life that was above the maximum
/// comes back from nothing. For a bonus that switches, attach a rule that gives it, and end that.</remarks>
public interface IContribute<TQuestion>
    where TQuestion : struct
{
    /// <summary>Gives what the rule contributes, or nothing. It is asked anew for each answer, unless it is said to be steady by
    /// <see cref="INamesAttributes{TParameters}.IsSteady"/>, and may change nothing.</summary>
    /// <param name="rule">The use that is asked.</param>
    /// <param name="question">What is asked.</param>
    /// <param name="role">What part the owner has in the question.</param>
    /// <param name="contributions">Takes what it contributes.</param>
    void Contribute(RuleAnswer rule, in TQuestion question, Role role, Contributions contributions);
}

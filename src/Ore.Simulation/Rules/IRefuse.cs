// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>May refuse an operation in which the owner takes part. One refusal is enough.</summary>
/// <typeparam name="TRequest">What the operation is asked with.</typeparam>
public interface IRefuse<TRequest>
    where TRequest : struct
{
    /// <summary>The reason, or null to let it happen.</summary>
    Refusal? Refuse(RuleAnswer rule, in TRequest request, Role role);
}

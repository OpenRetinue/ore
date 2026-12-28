// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Items;

/// <summary>Says what is paid for items that move, for a rule of whoever <see cref="MoveItems.PaymentBy"/> names: a store, a toll or a barter. It is asked when somebody wants to
/// know, and again as the items move, so what is paid is never out of date. It can only read: what it uses up for its answer is forgotten.</summary>
public interface IAskPayment
{
    /// <summary>Adds what is paid.</summary>
    /// <param name="rule">The rule, whose owner asks for the payment.</param>
    /// <param name="request">What is to move.</param>
    /// <param name="payments">Where the payments go.</param>
    /// <returns>Why it does not let the items move, or null.</returns>
    Refusal? AskPayment(RuleAnswer rule, in MoveItems request, List<Payment> payments);
}

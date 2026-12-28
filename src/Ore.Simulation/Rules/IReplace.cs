// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>May replace what comes of an operation, before it is applied. If that is another outcome, the rule then hears of
/// it as <see cref="OutcomeReplaced{TOutcome}"/>.</summary>
public interface IReplace<TOutcome>
    where TOutcome : struct
{
    /// <summary>When it is asked among several that may replace the same outcome, in the order of <see cref="ReplaceStage"/>.</summary>
    ReplaceStage Stage { get; }

    /// <summary>The outcome as it is to be, given what the rules before this one made of it.</summary>
    TOutcome Replace(RuleAnswer rule, in TOutcome outcome, Role role);
}

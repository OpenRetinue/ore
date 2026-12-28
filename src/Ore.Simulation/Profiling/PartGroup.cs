// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Profiling;

/// <summary>What kind of part of a step a <see cref="PartReading"/> is about.</summary>
public enum PartGroup
{
    /// <summary>A piece of <see cref="World.Step"/> itself, such as the timers or the movement of bodies.</summary>
    Phase,

    /// <summary>The calls of a rule that run each step.</summary>
    RuleStep,

    /// <summary>The calls of a rule that a timer made.</summary>
    RuleTimer,

    /// <summary>The calls of a rule that an event made, including the calls that did nothing since the rule does not react to it.</summary>
    RuleEvent,

    /// <summary>The calls of a rule that it was attached or ended made.</summary>
    RuleLifecycle,

    /// <summary>The landing of one kind of operation.</summary>
    Operation,

    /// <summary>A question of the ground, such as what is near a place or the way to somewhere.</summary>
    Query,

    /// <summary>A question that a rule asks the rules of those who take part, such as whether to refuse, to replace an outcome or to
    /// add to a value. Its reading also tells how many rules were looked at and how many of them answered.</summary>
    Question,

    /// <summary>One kind of choice of a brain.</summary>
    Brain,

    /// <summary>The landing of one kind of request, such as the end of a rule, apart from the phase that it lands in. That of an operation
    /// holds only what is not in the part of the operation itself.</summary>
    Landing,
}

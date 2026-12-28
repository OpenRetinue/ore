// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

internal enum RuleRequestKind
{
    Create,
    Remove,

    /// <summary>End a use of a rule.</summary>
    End,

    /// <summary>Tell whoever attached a rule that it is done, and let go of it.</summary>
    TellDone,

    /// <summary>Let go of a rule that the one who asks has attached.</summary>
    LetGo,

    /// <summary>End or remove what was to end with a rule that has ended, unless that one let go of it at last.</summary>
    RemoveStarted,

    /// <summary>Carry out an operation.</summary>
    Operation,

    /// <summary>Tell the rules of an owner that they are awake.</summary>
    Wake,

    /// <summary>Tell a rule that goes on from a record that it is awake.</summary>
    TellThatItGoesOn,

    /// <summary>Tell a rule of a timer that fell due while it slept.</summary>
    OverdueTimer,

    /// <summary>End a rule whose time ran out while it slept.</summary>
    RunOut,

    /// <summary>Give a claim back.</summary>
    Release,

    /// <summary>Tell which conditions of an owner that returned are not those with which it left.</summary>
    CompareConditions,

    /// <summary>Tell a body that it has set out on a walk.</summary>
    TellWalkBegan,

    /// <summary>Tell a body that its walk is over.</summary>
    TellWalkEnded,

    /// <summary>Tell a body that it faces what it should.</summary>
    TellFaced,

    /// <summary>Tell a body that its ride on a platform has begun or is over.</summary>
    TellRide,
}

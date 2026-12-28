// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content.Formulas;

namespace Ore.Simulation.Rules;

/// <summary>What content says about one use of a rule, such as the damage of a poison. A record of its own for each rule.
/// What is drawn or decided in play is state of the rule, and not a parameter.</summary>
/// <remarks>They can hold an <see cref="State.EntityId"/>, such as whom to attack. It may be gone, so ask
/// <see cref="WorldView.Exists"/>, and name it in <see cref="Attach.BoundTo"/> if the rule must end with it. State holds a link or a
/// <see cref="State.WeakId"/> in its place.</remarks>
public abstract record RuleParameters
{
    /// <summary>What has to hold for the rule to do anything, in content <c>"while": "not ritual_done"</c>, or null for nothing. While it fails, the rule sleeps with
    /// <see cref="SleepReasons.NeedFails"/>: what it started ends, its timers stand still, and it goes on when the condition holds again.</summary>
    /// <remarks>It reads facts of the world, and the attributes, marks and facts of the owner, or of the wearer for a rule of an item. What the rule itself gives does not
    /// count. Content that reads anything else is refused, since nothing tells when that changes, and code has to mind it itself. Of somebody dead or away it is asked
    /// when they are back.</remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Condition? While { get; init; }
}

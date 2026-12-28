// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>How the claims of one kind behave.</summary>
public sealed record ClaimOptions
{
    /// <summary>Whether an entity has room for one. The higher priority wins, and at equal priority the present holder.</summary>
    public bool IsExclusive { get; init; }

    /// <summary>Whether a claim stays while its rule sleeps because its owner is held, such as the place of an attacker who is stunned
    /// and still stands there. All others are set aside.</summary>
    public bool StaysWhileHeld { get; init; }

    /// <summary>Whether its target is held, so that rules sleep which say so through
    /// <see cref="Rule{TParameters}.SleepsWhileHeld"/>. Such a claim also stays while its own rule sleeps for that reason.</summary>
    public bool HoldsTarget { get; init; }

    /// <summary>What a hold does to the orders that its target has in its lines, and to their actions. Whoever belongs to the hold
    /// goes on in any case: the rule that holds, whatever that is a part of, and everything that those have started. A rule is a
    /// part of the one that attached it if it ends with that one, or if it is an action and that one is its order. Whoever gave the
    /// order that holds does not belong to it. A scene that wants to go on giving orders ends that order first, or lets its own
    /// through with <see cref="MayPass"/>.</summary>
    public OrdersWhileHeld Orders { get; init; }

    /// <summary>Whether a hold ends the steps that wait in the lines of its target, see <see cref="Placing.AsStep"/>, although <see cref="Orders"/> only pauses the order under way, such as a
    /// stun that breaks a plan. Steps that arrive during the hold stay.</summary>
    public bool EndsSteps { get; init; }

    /// <summary>What a hold does with an order that arrives for its target meanwhile. An action that no order has started is taken
    /// only with <see cref="NewOrdersWhileHeld.Taken"/>. An order is new if it arrived after the rule that holds, even if that one
    /// began to hold only later.</summary>
    public NewOrdersWhileHeld NewOrders { get; init; }

    /// <summary>Which orders a hold leaves alone in any case, with everything that they start, or null for none. An action that no
    /// order has started is asked about too. This is asked again whenever something changes for the target.</summary>
    public HoldExemption? MayPass { get; init; }

    /// <summary>As <see cref="MayPass"/>, but asked only about an order that is new, for as long as that lasts. An order is new if it arrived after the rule
    /// that holds, even if that one began to hold only later.</summary>
    public HoldExemption? MayPassIfNew { get; init; }

    /// <summary>Whether <see cref="ClaimReleased"/> is told. A mark that many hold on the same target and that takes no room from anybody goes without, since all who watch the target would hear of each.</summary>
    internal bool TellsRelease { get; init; } = true;
}

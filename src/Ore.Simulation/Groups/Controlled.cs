// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Groups;

/// <summary>Has its owner count for the side of whoever gave it, as <see cref="WorldView.GetSideOf"/> tells, such as in a status for mind control. They stay in their own group,
/// and cannot lead it meanwhile. Content calls it <c>ore:controlled</c>, and <see cref="RuleSchemaBuilder.AddControl"/> adds it.</summary>
/// <remarks>As it begins and as it ends, the orders of a player to its owner end, as <see cref="ActorOrders.Stop"/> ends them. It ends when its source dies, is removed or leaves without <see cref="LeaveWorld.KeepsBonds"/>, and so does the status that has given it. A later one takes the place of an earlier one.</remarks>
public sealed record Controlled : RuleParameters;

internal sealed class ControlledRule(ConditionKind controlled, StackId? line) : Rule<Controlled>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<Renewed>, IReactTo<Ended>,
        IReactToWatched<Died>, IReactToWatched<Left>, IReactToWatched<Removed>
{
    public const string Name = "ore:controlled";

    private static readonly StackId Stack = new(Name);

    private readonly ConditionKind _controlled = controlled;
    private readonly StackId? _line = line;

    // Whoever is away hears whether their controller has left for good.
    protected internal override SleepReasons GetStaysAwakeWhile(Controlled parameters) => SleepReasons.OwnerAway;

    protected internal override StackId? GetStack(Controlled parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Controlled> arriving) => StackAnswer.Replace;

    public void React(RuleContext rule, in Attached happened)
    {
        if (!HasController(rule))
        {
            EndWithStatus(rule);
            return;
        }
        rule.WatchSource();
        EndOrders(rule);
        rule.Claim(_controlled.On(rule.Owner)).IfRefused(static (rule, _) => EndWithStatus(rule));
    }

    public void React(RuleContext rule, in Awoke happened) => GoOn(rule);

    public void React(RuleContext rule, in Renewed happened) => GoOn(rule);

    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason != EndReason.OwnerRemoved && rule.Exists(rule.Owner))
        {
            EndOrders(rule);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened) => EndWith(rule, watched);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Left happened)
    {
        if (!happened.KeepsBonds)
        {
            EndWith(rule, watched);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => EndWith(rule, watched);

    private static void GoOn(RuleContext rule)
    {
        if (HasController(rule))
        {
            rule.WatchSource();
        }
        else
        {
            EndWithStatus(rule);
        }
    }

    // A renewal can have given them another one.
    private static void EndWith(RuleContext rule, EntityId watched)
    {
        if (watched == rule.Source)
        {
            EndWithStatus(rule);
        }
    }

    // Or a brain that the status gives would go on without anybody whose side it takes.
    private static void EndWithStatus(RuleContext rule)
    {
        EntityId by = rule.World.GetAttachedBy(rule.Id);
        rule.End(rule.World.Exists(by) && rule.World.GetParameters(by) is ActiveStatus ? by : rule.Id);
    }

    private static bool HasController(RuleContext rule) =>
        rule.World.Exists(rule.Source) && (!rule.World.IsAway(rule.Source) || rule.World.KeepsBonds(rule.Source)) && !rule.World.IsDead(rule.Source) && rule.World.GetSideOf(rule.Source) != rule.Owner && rule.Source != rule.Owner;

    private void EndOrders(RuleContext rule)
    {
        using RentedList<EntityId> orders = new();
        OrdersOfPlayer.Find(rule.World, rule.Owner, _line, orders.List);
        foreach (EntityId order in orders.List)
        {
            rule.End(order);
        }
    }
}

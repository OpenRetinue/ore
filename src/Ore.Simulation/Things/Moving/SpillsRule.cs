// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Moving;

/// <param name="OpenedBy">Who has used the thing last to bring it to the position at which it spills, until it was sent elsewhere.</param>
internal readonly record struct SpillsState(WeakId OpenedBy);

internal sealed class SpillsRule(TellLootOperation tell) : Rule<Spills, SpillsState>, IReactTo<Used>, IReactTo<MechanismSent>, IReactTo<MechanismMoved>, IReactTo<Died>
{
    private readonly TellLootOperation _tell = tell;

    protected internal override Lifetime? GetLifetime(Spills parameters) => Lifetime.UntilRemoved;

    public void React(RuleContext rule, in Used happened)
    {
        if (happened.Position is { } position && position == Parameters(rule).In)
        {
            SetState(rule, new(new WeakId(happened.User)));
        }
    }

    public void React(RuleContext rule, in MechanismSent happened)
    {
        if (happened.To != Parameters(rule).In)
        {
            SetState(rule, default);
        }
    }

    public void React(RuleContext rule, in MechanismMoved happened)
    {
        if (happened.HasArrived && happened.To == Parameters(rule).In)
        {
            EntityId by = rule.World.TryResolve(State(rule).OpenedBy, out EntityId user) ? user : default;
            SetState(rule, default);
            Spill(rule, by);
        }
    }

    public void React(RuleContext rule, in Died happened) => Spill(rule, happened.Source);

    // Once, when what holds the items dies or opens.
    [IgnoreAllocation]
    private void Spill(RuleContext rule, EntityId by)
    {
        WorldView world = rule.World;
        List<EntityId> held = [];
        world.FindHeld(rule.Owner, held);
        if (held.Count == 0)
        {
            return;
        }
        (NavigationPlace Place, float Facing)[] places = LootScatter.FindFreePlaces(rule, by, held.Count);
        EntityId owner = rule.Owner;
        // Each by itself, so that one that stays or that somebody has just taken does not keep the others.
        for (int index = 0; index < held.Count; index++)
        {
            rule.MoveItems(new MoveItems([new ItemMove(held[index], owner, default) { Place = places[index].Place, Facing = places[index].Facing }])).MayBeRefused();
        }
        rule.Request(_tell, new LootDropped(owner, by, held));
    }
}

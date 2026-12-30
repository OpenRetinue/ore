// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Fleeing;
using Ore.AI.Targets;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Choices;

internal sealed class FleeChoice : Choice<Flee>
{
    // In metres. Nearer than this to somebody else, or to where they go, there is no room.
    private const float Room = 1;

    protected override Chosen Choose(in DecisionContext context, Flee settings)
    {
        WorldView world = context.World;
        EntityId actor = context.Actor;
        if (settings.BelowLife < 1
            && world.Get(actor, context.Options.Life) >= settings.BelowLife * world.GetMaximum(actor, context.Options.Life))
        {
            return DecisionContext.No("they are not hurt enough");
        }
        NavigationPlace place = world.GetPlace(actor);
        using RentedList<KnownOther> known = new();
        context.Options.Awareness.FindKnown(world, actor, known.List);
        float nearest = settings.Within;
        Vector3? danger = null;
        bool knowsEnemy = false;
        EntityId leader = settings.Only is not null && context.TryGetAnchor(out EntityId friend, out _) ? friend : default;
        EntityId common = leader != default ? context.Brains.FindTarget(world, leader) : default;
        foreach (KnownOther other in known.List)
        {
            if (!context.IsEnemy(other.Other))
            {
                continue;
            }
            float distance = Vector3.Distance(place.Position, other.Place.Position);
            if (!EnemyScores.Passes(context, settings.Only, settings.Within, AgainstEnemies.Of(other, distance, common, leader)))
            {
                continue;
            }
            knowsEnemy = true;
            if (other.IsSeen && distance <= nearest)
            {
                nearest = distance;
                danger = other.Place.Position;
            }
        }
        if (danger is not { } from)
        {
            return knowsEnemy && !settings.ComesBack
                ? DecisionContext.Rest("they got away, and stay there")
                : DecisionContext.No("no enemy is near");
        }
        float facing = world.GetFacing(actor);
        // A whole group does not run to the same side.
        bool turnsRightFirst = context.Draw < 0.5;
        FleeAnswer answer = FleeSearch.Find(
            (world, actor, settings.Way.Distance),
            static (ways, target) => ways.world.MoveAlong(ways.actor, target),
            place,
            new(MathF.Sin(facing), 0, MathF.Cos(facing)),
            from,
            turnsRightFirst,
            settings.Way,
            static (ways, goal) => IsFree(ways.world, ways.actor, goal, ways.Distance),
            out NavigationPlace goal);
        return answer switch
        {
            // They keep to their way unless it leads towards the enemy.
            FleeAnswer.Run => DecisionContext.Order(
                MoveTo(goal, settings.Speed),
                isRenewed: context.Present is MoveTo present && Vector3.Distance(present.Walk.Goals[0].Position, from) < nearest),
            FleeAnswer.Stay => DecisionContext.Rest("there is nowhere to run, and the enemy is not near"),
            _ => DecisionContext.No("they are cornered"),
        };
    }

    internal static bool IsFree(WorldView world, EntityId actor, NavigationPlace goal, float distance)
    {
        using RentedList<EntityId> near = new();
        world.FindNear(goal.Position, distance, near.List);
        foreach (EntityId other in near.List)
        {
            if (other == actor || world.IsDead(other))
            {
                continue;
            }
            NavigationPlace place = world.TryGetWalk(other, out CurrentWalk walk) && walk.Goal is { } end ? end : world.GetPlace(other);
            if (Vector3.Distance(place.Position, goal.Position) < Room)
            {
                return false;
            }
        }
        return true;
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static MoveTo MoveTo(NavigationPlace goal, float speed) => new(new Walk(goal, speed));
}

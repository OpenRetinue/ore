// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Formations;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Choices;

internal sealed class KeepNearChoice : Choice<KeepNear>
{
    public override ChoiceEvents WakesOn => ChoiceEvents.LeaderChanged;

    protected override Chosen Choose(in DecisionContext context, KeepNear settings)
    {
        if (!context.TryGetAnchor(out EntityId who, out NavigationPlace place))
        {
            return DecisionContext.No("they belong nowhere");
        }
        if (who != default && !context.World.AreOnSameGround(context.Actor, who))
        {
            return DecisionContext.No("a platform on the way keeps them apart");
        }
        NavigationPlace own = default;
        bool isInFormation = who != default
            && context.World.TryGetGroup(context.Actor, out EntityId group)
            && context.World.GetLeader(group) == who
            && context.World.TryGetFormationPlace(context.Actor, out own);
        place = isInFormation ? own
            : settings.SecondsPerRank is not null && who != default && TryGetEndOfWalk(context.World, who, out NavigationPlace end) ? end
            : context.LeashOnTheWay is { } from && context.OnlyBreaksOff(settings) ? FindWhereToBreakOff(context, from)
            : place;
        float distance = Vector3.Distance(context.World.GetPlace(context.Actor).Position, place.Position);
        float least = isInFormation ? 0.5f : settings.LeastWithin;
        // Whoever is on the way back goes all the way.
        return distance <= (context.LetsGo || context.Present is not null ? least : Math.Max(least, settings.Distance))
            ? DecisionContext.No(context.IsExplaining ? FarFrom(distance) : "they are near where they belong")
            : context.World.TryGetPlatform(context.Actor, out _) && !context.World.CanWalkTo(context.Actor, place, isInFormation ? 0 : settings.Within)
            ? DecisionContext.No("no way leads there while a platform carries them")
            : context.WaitsToSetOut && settings.SecondsPerRank is not null && context.Present is null && !context.LetsGo ? DecisionContext.No("it is not their turn to set out yet")
            : isInFormation ? DecisionContext.Order(KeepPlaceAt(settings), isRenewed: context.Present is not KeepPlace)
            : context.Present is MoveTo present && LeadsThere(context, present, place, settings) ? DecisionContext.Order(present)
            : DecisionContext.Order(MoveTo(place, settings), isRenewed: true);
    }

    // Whoever goes on to the place is no longer led back to where the fight found them.
    private static NavigationPlace FindWhereToBreakOff(in DecisionContext context, NavigationPlace foughtFrom) =>
        context.Present is MoveTo back ? back.Walk.Goals[0]
        : context.Brains.GoesWhereTheyBelong(context.World, context.Actor) ? context.World.GetPlace(context.Actor)
        : foughtFrom;

    private static bool TryGetEndOfWalk(WorldView world, EntityId who, out NavigationPlace end)
    {
        end = default;
        // The walk of whoever is held sleeps.
        return world.TryGetWalk(who, out CurrentWalk walk) && world.IsAwake(walk.Walk) && world.TryGetEndOfPath(walk.Walk, out end);
    }

    // On the deck of a platform the goal goes along.
    private static bool LeadsThere(in DecisionContext context, MoveTo present, NavigationPlace place, KeepNear settings) =>
        present.Walk.Speed == settings.Speed
        && present.Walk.Range == settings.Within
        && present.Walk.Precedence == settings.Precedence
        && Vector3.Distance((context.World.TryGetWalk(context.Actor, out CurrentWalk walk) && walk.Goal is { } goal ? goal : present.Walk.Goals[0]).Position, place.Position) <= settings.Within;

    // Text only while decision notes are on.
    [IgnoreAllocation]
    private static string FarFrom(float distance) => $"they are {distance:0.0} m from where they belong";

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static KeepPlace KeepPlaceAt(KeepNear settings) => new(settings.Speed) { Precedence = settings.Precedence };

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static MoveTo MoveTo(NavigationPlace place, KeepNear settings) =>
        new(new Walk(place, settings.Speed, settings.Within) { Precedence = settings.Precedence });
}

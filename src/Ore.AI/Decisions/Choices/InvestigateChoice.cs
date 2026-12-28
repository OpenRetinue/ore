// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.AI.Decisions.Choices;

internal sealed class InvestigateChoice : Choice<Investigate>
{
    protected override Chosen Choose(in DecisionContext context, Investigate settings) =>
        settings.Status is { Definition: var status } ? GoToGiver(context, status, settings)
        : context.Blow is not { } blow ? DecisionContext.No("nobody unseen has struck them")
        : context.World.Tick < blow.FromTick + (settings.WaitSeconds * (double)context.World.TicksPerSecond) ? DecisionContext.Rest("they wait before they go and look")
        : context.Present is MoveTo present && LeadsThere(present, blow.Place, settings) ? DecisionContext.Order(present)
        : DecisionContext.Order(MoveTo(blow.Place, settings), isRenewed: true);

    private static Chosen GoToGiver(in DecisionContext context, StatusDefinition status, Investigate settings)
    {
        WorldView world = context.World;
        EntityId giver = FindGiver(world, context.Actor, status);
        if (giver == default || !context.Options.Awareness.TryGetKnown(world, context.Actor, giver, out KnownOther known))
        {
            return DecisionContext.No("they know nobody who gave them the status");
        }
        MoveTo? present = context.Present as MoveTo;
        return !context.IsOnLeash(giver, known.Place, known.Threat, isBeginning: present is null) ? DecisionContext.No("it is too far from where they belong")
            : Vector3.Distance(world.GetPlace(context.Actor).Position, known.Place.Position) <= settings.Within ? DecisionContext.Rest("they are there")
            : present is not null && LeadsThere(present, known.Place, settings) ? DecisionContext.Order(present)
            : DecisionContext.Order(MoveTo(known.Place, settings), isRenewed: true);
    }

    private static EntityId FindGiver(WorldView world, EntityId actor, StatusDefinition status)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(actor, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is ActiveStatus active && active.Status.Definition == status && world.GetSource(rule) is var giver && giver != default && world.Exists(giver))
            {
                return giver;
            }
        }
        return default;
    }

    private static bool LeadsThere(MoveTo present, NavigationPlace place, Investigate settings) =>
        present.Walk.Speed == settings.Speed
        && present.Walk.Range == settings.Within
        && Vector3.Distance(present.Walk.Goals[0].Position, place.Position) <= settings.Within;

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static MoveTo MoveTo(NavigationPlace place, Investigate settings) => new(new Walk(place, settings.Speed, settings.Within));
}

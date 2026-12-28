// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

internal sealed class PutBodiesOperation(StateKind<NavigationPlace> place, StateKind<float> facing)
    : Operation<PutBodies, BodiesPut>
{
    private readonly StateKind<NavigationPlace> _place = place;
    private readonly StateKind<float> _facing = facing;

    protected internal override void Describe(in PutBodies request, OperationScope scope)
    {
        for (int index = 0; index < request.Placements.Count; index++)
        {
            BodyPlacement placement = request.Placements[index];
            scope.AddTarget(placement.Body);
            scope.AllowChange(placement.Body, _place);
            scope.AllowChange(placement.Body, _facing);
        }
    }

    // Made only for a mistake in what the game asks for.
    [IgnoreAllocation]
    private static Refusal NotFinite(NavigationPlace place) => Refusal.Mistake("{Subject} is not finite", subject: place);

    protected internal override Refusal? Check(in PutBodies request, WorldView world)
    {
        HashSet<EntityId> bodies = [];
        foreach ((EntityId entity, NavigationPlace place, float? facing) in request.Placements)
        {
            Refusal? problem = !bodies.Add(entity) ? Refusal.Mistake("{About} is to stand in two places", about: entity)
                : !world.TryGetBody(entity, out var body) ? Refusal.Mistake("{About} has no body", about: entity)
                : !BodyBounds.TryGet(body, place, out _) ? NotFinite(place)
                : !float.IsFinite(facing ?? 0) ? Refusal.Mistake("the facing {Number} is not finite", number: facing)
                : null;
            if (problem is not null)
            {
                return problem;
            }
        }
        world.ForgetRoom();
        return request.Within is not { } within ? null
            : within >= 0 && float.IsFinite(within) ? world.FindRoom(request.Placements, within, out _)
            : Refusal.Mistake("nobody can stand within {Number} m", number: within);
    }

    protected internal override BodiesPut Resolve(in PutBodies request, OperationRolls rolls)
    {
        IReadOnlyList<BodyPlacement> placements = request.Placements;
        if (request.Within is { } within && rolls.World.FindRoom(placements, within, out placements) is { } refusal)
        {
            throw new InvalidOperationException(refusal.Reason);
        }
        return new(placements);
    }

    protected internal override bool CanBeReplaced(in BodiesPut outcome) => false;

    protected internal override void Apply(in PutBodies request, in BodiesPut outcome, OperationChanges changes)
    {
        changes.PutBodies(outcome.Placements);
    }

    protected internal override void Tell(in PutBodies request, in BodiesPut outcome, OperationEvents events)
    {
        for (int index = 0; index < outcome.Placements.Count; index++)
        {
            BodyPlacement placement = outcome.Placements[index];
            events.EndMoversOf(placement.Body);
        }
        for (int index = 0; index < outcome.Placements.Count; index++)
        {
            BodyPlacement placement = outcome.Placements[index];
            events.Tell(placement.Body, new BodyPut(placement.Body, placement.Place));
        }
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <param name="World">The world itself.</param>
/// <param name="Name">The name of what is gone.</param>
/// <param name="Chance">How likely it comes again.</param>
internal readonly record struct DrawRespawn(EntityId World, DefinitionId Name, float Chance);

// It is an operation for the random numbers of the world.
internal sealed class DrawRespawnOperation : Operation<DrawRespawn, bool>
{
    protected internal override void Describe(in DrawRespawn request, OperationScope scope) => scope.AddTarget(request.World);

    protected internal override bool Resolve(in DrawRespawn request, OperationRolls rolls) => rolls.Random.Chance(request.Chance);

    protected internal override bool CanBeReplaced(in bool outcome) => false;

    protected internal override void Apply(in DrawRespawn request, in bool outcome, OperationChanges changes) =>
        WorldRegions.NoteDrawn(changes.World, request.Name, outcome);

    protected internal override void Tell(in DrawRespawn request, in bool outcome, OperationEvents events)
    {
    }
}

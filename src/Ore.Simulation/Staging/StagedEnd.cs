// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>A blow ends as a scene has decided it, on the step at which it counts, such as for a game that shows a spark there. The target is told, and the user is the source. It is no blow for
/// the rules of the game, so nothing else is told of it. Nothing is told if the target is dead, away or gone by then.</summary>
/// <param name="User">Who uses the ability, who may be gone.</param>
/// <param name="Target">At whom.</param>
/// <param name="Ability">The ability, or the default for a prop that was thrown.</param>
/// <param name="Outcome">How it ends.</param>
/// <param name="Point">Where, in world coordinates.</param>
public readonly record struct StagedEnd(EntityId User, EntityId Target, DefinitionId Ability, StagedOutcome Outcome, Vector3 Point)
{
    /// <summary>The kind of harm that the ability does most of in play, such as for a cue, or the default if it does none.</summary>
    public DefinitionId Kind { get; init; }

    /// <summary>Whether something came flying, such as a shot or a prop that was thrown. Otherwise it is a blow by hand.</summary>
    public bool IsShot { get; init; }
}

internal sealed class StagedEndOperation : Operation<StagedEnd, StagedEnd>
{
    protected internal override void Describe(in StagedEnd request, OperationScope scope)
    {
        scope.AddTarget(request.Target);
        scope.SetSource(request.User);
    }

    protected internal override StagedEnd Resolve(in StagedEnd request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in StagedEnd outcome) => false;

    protected internal override void Apply(in StagedEnd request, in StagedEnd outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in StagedEnd request, in StagedEnd outcome, OperationEvents events) => events.Tell(outcome);
}

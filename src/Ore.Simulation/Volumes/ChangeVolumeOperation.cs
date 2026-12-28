// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

internal sealed class ChangeVolumeOperation(StateKind<VolumeState> volume, FlagKind off) : Operation<ChangeVolume, VolumeChanged>
{
    private readonly StateKind<VolumeState> _volume = volume;
    private readonly FlagKind _off = off;

    protected internal override void Describe(in ChangeVolume request, OperationScope scope)
    {
        scope.AddTarget(request.Volume);
        scope.AllowChange(request.Volume, _volume);
        scope.AllowChange(request.Volume, _off);
    }

    protected internal override Refusal? Check(in ChangeVolume request, WorldView world) =>
        world.Has(request.Volume, _volume) ? null : Refusal.Mistake("it is not a volume");

    protected internal override VolumeChanged Resolve(in ChangeVolume request, OperationRolls rolls)
    {
        Volume before = rolls.World.GetVolume(request.Volume);
        Volume after = before with { Shape = request.Shape ?? before.Shape, IsOff = request.IsOff ?? before.IsOff };
        return new(request.Volume, before, after);
    }

    protected internal override bool CanBeReplaced(in VolumeChanged outcome) => false;

    protected internal override void Apply(in ChangeVolume request, in VolumeChanged outcome, OperationChanges changes)
    {
        (Volume before, Volume after) = (outcome.Before, outcome.After);
        changes.Set(outcome.Volume, _volume, new(after.Shape, after.Carrier == default ? before.Position : default, after.IsOnGround, after.IsByBody));
        if (after.IsOff)
        {
            changes.Set(outcome.Volume, _off);
            changes.EmptyVolume(outcome.Volume);
        }
        else if (before.IsOff)
        {
            changes.Clear(outcome.Volume, _off);
            changes.NoteTurnedOn(outcome.Volume);
        }
        if (after.Shape != before.Shape)
        {
            changes.NoteReshaped(outcome.Volume);
            changes.UpdateIndex(outcome.Volume);
        }
    }

    protected internal override void Tell(in ChangeVolume request, in VolumeChanged outcome, OperationEvents events) =>
        events.Tell(outcome);
}

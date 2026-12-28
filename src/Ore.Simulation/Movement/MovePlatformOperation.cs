// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Movement;

internal sealed class MovePlatformOperation(StateKind<VolumeState> volume, FlagKind onTheWay) : Operation<MovePlatform, PlatformMoved>
{
    private readonly StateKind<VolumeState> _volume = volume;
    private readonly FlagKind _onTheWay = onTheWay;

    protected internal override void Describe(in MovePlatform request, OperationScope scope)
    {
        scope.AddTarget(request.Platform);
        scope.AllowChange(request.Platform, _volume);
        scope.AllowChange(request.Platform, _onTheWay);
    }

    protected internal override Refusal? Check(in MovePlatform request, WorldView world) =>
        !world.Has(request.Platform, _volume) ? NoPlatform("it is not a volume")
            : world.GetVolume(request.Platform) is var volume && volume.Carrier != default ? NoPlatform("somebody carries it")
            : !float.IsFinite(request.Position.X + request.Position.Y + request.Position.Z + request.Facing) ? NoPlatform("it would be nowhere")
            : volume.Shape.Kind != VolumeShapeKind.Box && request.Facing != 0 ? NoPlatform("something round has no facing")
            : null;

    // Made only for a mistake in what the game asks for.
    [IgnoreAllocation]
    private static Refusal NoPlatform(string reason) => Refusal.Mistake(reason);

    protected internal override PlatformMoved Resolve(in MovePlatform request, OperationRolls rolls)
    {
        Volume before = rolls.World.GetVolume(request.Platform);
        Volume after = before with { Shape = PlatformRunner.Turned(before.Shape, request.Facing), Position = request.Position };
        return new(request.Platform, before, after, HasLeft: !rolls.World.Has(request.Platform, _onTheWay), request.HasArrived);
    }

    protected internal override bool CanBeReplaced(in PlatformMoved outcome) => false;

    protected internal override void Apply(in MovePlatform request, in PlatformMoved outcome, OperationChanges changes) =>
        changes.MovePlatform(outcome);

    protected internal override void Tell(in MovePlatform request, in PlatformMoved outcome, OperationEvents events) => events.Tell(outcome);
}

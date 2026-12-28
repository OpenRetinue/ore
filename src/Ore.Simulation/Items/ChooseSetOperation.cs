// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

internal sealed class ChooseSetOperation(StateKind<int> chosen) : Operation<ChooseSet, SetChosen>
{
    private static readonly Refusal InUseAlready = new("it is in use already") { Kind = new("ore:same-as-present") };

    private static readonly Refusal Switching = new("it is changing its weapons") { Kind = ItemRefusals.SwitchingSet };

    private readonly StateKind<int> _chosen = chosen;

    protected internal override void Describe(in ChooseSet request, OperationScope scope)
    {
        scope.AddTarget(request.Wearer);
        scope.AllowChange(request.Wearer, _chosen);
    }

    protected internal override Refusal? Check(in ChooseSet request, WorldView world) =>
        world.FindLayout(request.Wearer)?.Sets is not { } sets || request.Number < 0 || request.Number >= sets.Sets.Length ? Refusal.Mistake("there is no such set")
            : !world.CanHold(request.Wearer, default) || world.IsItem(request.Wearer) ? Refusal.Mistake("it has no sets")
            : world.IsSwitchingSet(request.Wearer) ? Switching
            : request.Number == world.GetChosenSet(request.Wearer) ? InUseAlready
            : null;

    protected internal override SetChosen Resolve(in ChooseSet request, OperationRolls rolls) =>
        new(request.Wearer, rolls.World.GetChosenSet(request.Wearer), request.Number);

    protected internal override bool CanBeReplaced(in SetChosen outcome) => false;

    protected internal override void Apply(in ChooseSet request, in SetChosen outcome, OperationChanges changes)
    {
        changes.HoldCutsOf(request.Wearer);
        changes.Set(request.Wearer, _chosen, request.Number);
        changes.EndSetSwitch(request.Wearer);
        List<EntityId> worn = [];
        changes.World.FindWorn(request.Wearer, worn);
        foreach (EntityId item in worn)
        {
            changes.UpdateUse(item);
        }
    }

    protected internal override void Tell(in ChooseSet request, in SetChosen outcome, OperationEvents events) => events.Tell(outcome);
}

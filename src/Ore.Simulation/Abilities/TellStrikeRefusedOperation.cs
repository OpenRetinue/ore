// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Abilities;

/// <summary>Tells the target of a blow, and whoever struck, that it was refused.</summary>
internal sealed class TellStrikeRefusedOperation : Operation<StrikeRefused, StrikeRefused>
{
    public const string Name = "abilities:tell-strike-refused";

    // What a blow is refused for without a rule: it came too late, or whoever strikes cannot any more.
    private static readonly DefinitionId[] NotByRules =
        [new("ore:dead"), new("ore:away"), new("ore:not-up"), ItemRefusals.NotInUse, Refusal.Gone.Kind, Refusal.NotTargetable.Kind, Refusal.Dropped.Kind, Refusal.Failed.Kind];

    public static bool IsByRule(Refusal why) => !NotByRules.AsSpan().Contains(why.Kind);

    protected internal override void Describe(in StrikeRefused request, OperationScope scope)
    {
        scope.AddTarget(request.Target);
        scope.SetSource(request.Source);
    }

    protected internal override StrikeRefused Resolve(in StrikeRefused request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in StrikeRefused outcome) => false;

    protected internal override void Apply(in StrikeRefused request, in StrikeRefused outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in StrikeRefused request, in StrikeRefused outcome, OperationEvents events) => events.Tell(outcome);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Somebody has struck with the weapon in these slots, as <see cref="StrikeWeapons.Alternate"/> remembers.</summary>
internal readonly record struct LastHand(EntityId User, ulong Slots);

internal sealed class LastHandOperation(StateKind<ulong> last) : PlainOperation<LastHand>
{
    private readonly StateKind<ulong> _last = last;

    protected internal override void Describe(in LastHand request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AllowChange(request.User, _last);
    }

    protected internal override void Apply(in LastHand request, in LastHand outcome, OperationChanges changes) =>
        changes.Set(request.User, _last, request.Slots);
}

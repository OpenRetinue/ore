// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Ragdolls;

/// <param name="Body">Who is thrown.</param>
/// <param name="Away">Where.</param>
internal readonly record struct ThrowBones(EntityId Body, LimpThrow Away);

/// <summary>Notes the pose that somebody is thrown from, before the throw ends what they do. Whoever dies in this step is thrown by it as <see cref="Limp"/> would, which a death ends and
/// which the dead refuse.</summary>
internal sealed class ThrowBonesOperation : Operation<ThrowBones, ThrowBones>
{
    protected internal override void Describe(in ThrowBones request, OperationScope scope) => scope.AddTarget(request.Body);

    protected internal override ThrowBones Resolve(in ThrowBones request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in ThrowBones outcome) => false;

    protected internal override void Apply(in ThrowBones request, in ThrowBones outcome, OperationChanges changes) => changes.NoteThrow(request.Body, request.Away);

    protected internal override void Tell(in ThrowBones request, in ThrowBones outcome, OperationEvents events)
    {
    }
}

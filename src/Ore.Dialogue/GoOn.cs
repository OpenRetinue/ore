// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>Asks a talk to go on after a pause. <see cref="ConversationView.GoOn"/> and <see cref="ConversationView.Answer"/> make it.</summary>
/// <param name="Talk">The use of the <see cref="Conversation"/>.</param>
/// <param name="Speaker">Its owner.</param>
/// <param name="Pause">The pause that was shown, see <see cref="ConversationView.Pause"/>. If the talk is at another one by now, nothing
/// happens, so that a second click does not skip a line.</param>
/// <param name="Answer">The number of the answer from 0, or null after a line.</param>
public readonly record struct GoOn(EntityId Talk, EntityId Speaker, int Pause, int? Answer = null);

internal sealed class GoOnOperation(Conversations conversations) : Operation<GoOn, GoOn>
{
    private readonly Conversations _conversations = conversations;

    protected override bool IsOftenRefused => true;

    protected override void Describe(in GoOn request, OperationScope scope) => scope.AddTarget(request.Speaker);

    protected override Refusal? Check(in GoOn request, WorldView world) => _conversations.CheckGoOn(request, world);

    protected override GoOn Resolve(in GoOn request, OperationRolls rolls) => request;

    protected override bool CanBeReplaced(in GoOn outcome) => false;

    protected override void Apply(in GoOn request, in GoOn outcome, OperationChanges changes)
    {
    }

    protected override void Tell(in GoOn request, in GoOn outcome, OperationEvents events) => events.Tell(outcome);
}

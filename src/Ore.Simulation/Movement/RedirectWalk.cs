// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Sends a walk to another goal, as a new walk would go, without a new use and without <see cref="WalkEnded"/>.</summary>
/// <param name="Body">Who walks.</param>
/// <param name="Walk">The use of the rule <see cref="Movement.Walk"/>.</param>
/// <param name="Goal">Where to.</param>
/// <param name="Range">How near is near enough, in metres.</param>
/// <param name="Speed">As for <see cref="Movement.Walk"/>, from now on.</param>
internal readonly record struct WalkRedirect(EntityId Body, EntityId Walk, NavigationPlace Goal, float Range, float Speed);

/// <summary>A walk goes to another goal from now on, which it finds a way to as a new walk would. It is told in place of
/// <see cref="WalkEnded"/> and a new walk.</summary>
/// <param name="Body">Who walks.</param>
/// <param name="Walk">The use of the rule <see cref="Movement.Walk"/>.</param>
/// <param name="Goal">Where to.</param>
public readonly record struct WalkRedirected(EntityId Body, EntityId Walk, NavigationPlace Goal);

internal sealed class RedirectWalkOperation(StateKind<WalkState> walk, FlagKind leadsOffDeck)
    : Operation<WalkRedirect, WalkRedirect>
{
    public const string Name = "ore:redirect-walk";

    private static readonly Refusal NoGoal = new("a walk needs a finite goal and range and a speed") { IsMistake = true };

    private readonly StateKind<WalkState> _walk = walk;
    private readonly FlagKind _leadsOffDeck = leadsOffDeck;

    protected internal override void Describe(in WalkRedirect request, OperationScope scope)
    {
        scope.AddTarget(request.Body);
        scope.AddTarget(request.Walk);
        scope.AllowChange(request.Walk, _walk);
        scope.AllowChange(request.Walk, _leadsOffDeck);
    }

    protected internal override Refusal? Check(in WalkRedirect request, WorldView world) =>
        !BodyBounds.IsFinite(request.Goal.Position) || !(request.Range >= 0 && float.IsFinite(request.Range))
            || !(request.Speed > 0 && float.IsFinite(request.Speed)) ? NoGoal
        : world.Exists(request.Walk) && world.GetParameters(request.Walk) is Walk ? null
        : Refusal.Gone;

    protected internal override WalkRedirect Resolve(in WalkRedirect request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in WalkRedirect outcome) => false;

    // The progress stays, or somebody whose target walks on would forget how long they have been stuck.
    protected internal override void Apply(in WalkRedirect request, in WalkRedirect outcome, OperationChanges changes)
    {
        KeptPlace goal = changes.World.KeepGoal(request.Body, request.Goal);
        changes.Set(request.Walk, _walk, changes.World.Get(request.Walk, _walk) with
        {
            Goal = null,
            Result = null,
            IsPartial = false,
            Redirect = new WalkGoal(goal, request.Range, request.Speed),
        });
        if (changes.World.LeadsOffDeck(request.Body, goal, request.Range))
        {
            changes.Set(request.Walk, _leadsOffDeck);
        }
        else
        {
            changes.Clear(request.Walk, _leadsOffDeck);
        }
    }

    protected internal override void Tell(in WalkRedirect request, in WalkRedirect outcome, OperationEvents events) =>
        events.Tell(new WalkRedirected(request.Body, request.Walk, request.Goal));
}

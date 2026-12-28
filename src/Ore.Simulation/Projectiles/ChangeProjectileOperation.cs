// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

internal sealed class ChangeProjectileOperation(StateKind<ProjectileState> projectile, ListKind<StruckBody> struck)
    : Operation<ChangeProjectile, ProjectileChanged>
{
    private readonly StateKind<ProjectileState> _projectile = projectile;
    private readonly ListKind<StruckBody> _struck = struck;

    protected internal override void Describe(in ChangeProjectile request, OperationScope scope)
    {
        scope.AddTarget(request.Projectile);
        scope.AllowChange(request.Projectile, _projectile);
        scope.AllowChange(request.Projectile, _struck);
    }

    protected internal override Refusal? Check(in ChangeProjectile request, WorldView world) =>
        !world.Has(request.Projectile, _projectile) ? Refusal.Mistake("it is not a projectile")
            : request.Velocity is { } velocity && !Projectile.CanFlyWith(velocity)
                ? Refusal.Mistake("it cannot fly with that velocity")
            : request.Circle is not { } circle ? null
            : request.Velocity is not null || !circle.IsPossible ? Refusal.Mistake("it cannot fly on that circle")
            : !world.Exists(circle.Around) ? Refusal.Gone
            : null;

    protected internal override ProjectileChanged Resolve(in ChangeProjectile request, OperationRolls rolls)
    {
        Projectile before = rolls.World.GetProjectile(request.Projectile);
        Projectile after = before with
        {
            Velocity = request.Velocity ?? before.Velocity,
            Seconds = request.Seconds ?? before.Seconds,
            Shooter = request.Shooter ?? before.Shooter,
            Target = request.Target ?? before.Target,
            TurnRate = request.TurnRate ?? before.TurnRate,
            Acceleration = request.Acceleration ?? before.Acceleration,
            Circle = request.Velocity is null ? request.Circle ?? before.Circle : null,
            // It leaves whoever held it from there.
            DeflectedAt = request.Velocity is not null && before.Circle is { IsHeld: true } ? before.Position : before.DeflectedAt,
        };
        return new(request.Projectile, before, after);
    }

    protected internal override bool CanBeReplaced(in ProjectileChanged outcome) => false;

    protected internal override void Apply(in ChangeProjectile request, in ProjectileChanged outcome, OperationChanges changes)
    {
        ProjectileState state = changes.World.Get(outcome.Projectile, _projectile);
        ProjectileState after = changes.World.StateOf(outcome.After);
        changes.Set(outcome.Projectile, _projectile, after with
        {
            // Its time is counted in steps, so it stays the same without rounding unless it was asked for.
            TicksLeft = request.Seconds is null ? state.TicksLeft : after.TicksLeft,
            // Only one that is aimed anew can come to its target again.
            Approach = request is { Target: null, Velocity: null, Circle: null } ? state.Approach : after.Approach,
        });
        if (request.ForgetsStruck)
        {
            changes.Clear(outcome.Projectile, _struck);
        }
        changes.NoteTurned(outcome.Projectile);
    }

    protected internal override void Tell(in ChangeProjectile request, in ProjectileChanged outcome, OperationEvents events)
    {
        events.Tell(outcome);
        if (outcome.After.Target != outcome.Before.Target)
        {
            events.TellAimed(outcome.After.Target, new ProjectileAimed(outcome.Projectile, outcome.After.Shooter));
        }
    }
}

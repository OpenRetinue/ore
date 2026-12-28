// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>Asks the rules of a body whether one of them turns away a projectile that touches it.</summary>
/// <param name="Projectile">The projectile.</param>
/// <param name="Body">Whom it touches.</param>
/// <param name="Normal">The direction away from the surface.</param>
/// <param name="Shooter">Whose it is.</param>
/// <param name="Target">Whom it was aimed at, or the default if they are gone.</param>
internal readonly record struct DeflectProjectile(EntityId Projectile, EntityId Body, Vector3 Normal, EntityId Shooter, EntityId Target);

/// <param name="Told">What happened, or null if nobody turned it.</param>
/// <param name="After">How it flies on.</param>
/// <param name="HasNewTime">Whether it flies for another time than it had left.</param>
internal readonly record struct DeflectionOutcome(ProjectileDeflected? Told, Projectile After = default, bool HasNewTime = false);

internal sealed class DeflectProjectileOperation(StateKind<ProjectileState> projectile, ListKind<StruckBody> struck) : Operation<DeflectProjectile, DeflectionOutcome>
{
    private readonly StateKind<ProjectileState> _projectile = projectile;
    private readonly ListKind<StruckBody> _struck = struck;

    protected internal override void Describe(in DeflectProjectile request, OperationScope scope)
    {
        scope.AddTarget(request.Projectile);
        scope.AddTarget(request.Body);
        if (request.Target != default)
        {
            scope.AddTarget(request.Target);
        }
        scope.SetSource(request.Shooter);
        scope.AllowChange(request.Projectile, _projectile);
        scope.AllowChange(request.Projectile, _struck);
    }

    protected internal override DeflectionOutcome Resolve(in DeflectProjectile request, OperationRolls rolls)
    {
        Projectile before = rolls.World.GetProjectile(request.Projectile);
        ArrivingProjectile arriving = new(request.Projectile, request.Body, request.Normal, before);
        if (rolls.World.AskToDeflect(arriving, rolls.Random, out EntityId rule) is not { } deflection)
        {
            return default;
        }
        Vector3? velocity = deflection is { Result: DeflectionResult.Turns, Velocity: { } aimed } ? deflection.Straying.Turn(aimed, rolls.Random) : deflection.Velocity;
        Projectile after = before with
        {
            Velocity = velocity ?? before.Velocity,
            Seconds = deflection.Seconds ?? before.Seconds,
            Gravity = deflection.Gravity ?? before.Gravity,
            TurnRate = deflection.Gravity is null ? before.TurnRate : null,
            Acceleration = deflection.Gravity is null ? before.Acceleration : null,
            Circle = null,
            Shooter = deflection.Shooter ?? (rolls.World.IsVolume(request.Body) ? default : request.Body),
            Target = deflection.Target,
            Deflections = before.Deflections + 1,
            DeflectedAt = before.Position,
        };
        ProjectileDeflected told = new(
            request.Projectile, request.Body, rule, request.Shooter, deflection.Target, deflection.Result, before.Position, before.Velocity, velocity);
        return new(told, after, deflection.Seconds is not null);
    }

    protected internal override bool CanBeReplaced(in DeflectionOutcome outcome) => false;

    protected internal override void Apply(in DeflectProjectile request, in DeflectionOutcome outcome, OperationChanges changes)
    {
        if (outcome.Told is not { } told)
        {
            return;
        }
        // Its time is counted in steps, so it stays the same without rounding unless it is another.
        ProjectileState state = changes.World.Get(request.Projectile, _projectile);
        ProjectileState after = changes.World.StateOf(outcome.After);
        changes.Set(request.Projectile, _projectile, outcome.HasNewTime ? after : after with { TicksLeft = state.TicksLeft });
        // Or it would strike whoever it leaves from. A volume is asked again if it falls back.
        changes.SetList(request.Projectile, _struck, changes.World.IsVolume(request.Body) ? [] : [new StruckBody(new WeakId(request.Body), changes.World.Tick)]);
        changes.NoteDeflected(told);
    }

    protected internal override void Tell(in DeflectProjectile request, in DeflectionOutcome outcome, OperationEvents events)
    {
        if (outcome.Told is { } told)
        {
            events.Tell(told);
            events.TellAimed(told.Target, new ProjectileAimed(told.Projectile, outcome.After.Shooter));
        }
    }
}

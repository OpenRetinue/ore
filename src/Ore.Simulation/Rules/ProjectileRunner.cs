// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Lets projectiles fly, one after the other, once all bodies have moved. After each hit the rest of the way is looked at anew,
/// since a reaction may have changed everything on it.</summary>
internal sealed class ProjectileRunner(RuleRunner runner, RuleSchema schema) : IBodyMechanism
{
    // In metres. A projectile goes on from a wall this far off it, where rays for the next step do not touch it from behind.
    private const float Clearance = 2e-3f;

    private readonly RuleRunner _runner = runner;
    private readonly RuleSchema _schema = schema;
    private readonly ProjectileTouches _touches = new(runner, schema);
    private readonly ProjectileChangeList _changes = new(runner, schema.Projectile);
    private EntityId _flying;
    private bool _isTurned;
    private ProjectileDeflected? _deflected;
    private EntityId _guard;

    // The last step in which a projectile circled around somebody who holds it, or was made or changed to do so. Without one, nobody looks for them.
    private long _circledAt = -2;

    /// <summary>The uses of <see cref="IDeflectProjectiles"/>. Without any, nobody is asked at a hit.</summary>
    internal StepRules Deflectors { get; } = new();

    public IReadOnlyList<ProjectileChange> ProjectileChanges => _changes.Listed;

    public StateKind<ProjectileState> ProjectileKind => _schema.Projectile;

    public Request<ProjectileChanged> AskToChangeProjectile(in ChangeProjectile request, EntityId asker) =>
        _runner.AskFor(_schema.ChangeProjectile, request, asker);

    public Projectile ProjectileOf(in ProjectileState state) =>
        new(state.Position, state.Velocity, seconds: 1)
        {
            Seconds = state.TicksLeft / (float)_runner.TicksPerSecond,
            Radius = state.Radius,
            Gravity = state.Gravity,
            Mass = state.Mass,
            Shooter = state.Shooter.Target,
            Target = state.Target.Target,
            PassesThrough = state.PassesThrough,
            TurnRate = state.TurnRate,
            Acceleration = state.Acceleration,
            Circle = state.Circle?.ToCircle(),
            Deflections = state.Deflections,
            DeflectedAt = state.DeflectedAt,
            Bounces = state.Bounces,
            HitsAgainAfter = state.HitsAgainAfter,
        };

    public ProjectileState StateOf(in Projectile projectile)
    {
        if (projectile.Circle is { IsHeld: true })
        {
            _circledAt = _runner.Tick;
        }
        return new(
            projectile.Position,
            projectile.Velocity,
            _runner.StepsIn(projectile.Seconds),
            projectile.Radius,
            projectile.Gravity,
            projectile.Mass,
            new(projectile.Shooter),
            new(projectile.Target),
            projectile.PassesThrough,
            projectile.TurnRate,
            projectile.Acceleration,
            projectile.Circle is { } circle ? new CircleState(circle) : null,
            projectile.Deflections,
            projectile.DeflectedAt,
            Bounces: projectile.Bounces,
            HitsAgainAfter: projectile.HitsAgainAfter);
    }

    internal ProjectileState StateOfNew(in Projectile projectile) =>
        _schema.ProjectileOptions is null ? throw new ArgumentException("No projectiles are declared.")
            : projectile.Seconds == 0 ? throw new ArgumentException("A projectile needs a time.")
            : StateOf(projectile);

    /// <summary>Whom a new projectile passes over: all whom the one has struck out of which it comes, and somebody else.</summary>
    internal StateValue StruckOfNew(EntityId? former, EntityId? passedOver)
    {
        List<StruckBody> struck = [];
        // The first entry of somebody counts.
        if (passedOver is { } who)
        {
            struck.Add(new(new WeakId(who), long.MaxValue));
        }
        if (former is { } projectile)
        {
            foreach (ListEntry<StruckBody> entry in _runner.Store.Entries(projectile, _schema.Struck))
            {
                struck.Add(entry.Value);
            }
        }
        return new ListKind<StruckBody>.Values(_schema.Struck, [.. struck]);
    }

    public void FindStruck(EntityId projectile, List<WeakId> found)
    {
        found.Clear();
        foreach (ListEntry<StruckBody> entry in _runner.Store.Entries(projectile, _schema.Struck))
        {
            if (entry.Value.Reason != PassReason.LetIn)
            {
                found.Add(entry.Value.Who);
            }
        }
    }

    public void ListProjectileChanges() => _changes.List();

    public void NoteTurned(EntityId projectile) => _isTurned |= projectile == _flying;

    public void NoteDeflected(in ProjectileDeflected told) => _deflected = told;

    public void NoteIntercepted(in Intercepted told) => _guard = told.Guard;

    /// <summary>Whether it could strike somebody if it met them now.</summary>
    public bool CanStrike(EntityId projectile, EntityId who) => !_touches.PassesOver(projectile, who) && _touches.Meets(projectile, who);

    /// <inheritdoc cref="ProjectileTouches.HasStruck"/>
    public bool HasStruck(EntityId projectile, EntityId body) => _touches.HasStruck(projectile, body);

    public void Advance(StepPhase phase)
    {
        if (phase == StepPhase.Hits)
        {
            FlyProjectiles();
        }
    }

    public void AfterLanding()
    {
    }

    public void NoteRemoved(EntityId entity)
    {
    }

    public void NoteAway(EntityId entity, bool isAway)
    {
        if (!isAway)
        {
            _changes.NotePut(entity);
            return;
        }
        if (!CanAnyCircle)
        {
            return;
        }
        foreach (EntityId projectile in _runner.Store.With(_schema.Projectile))
        {
            if (_runner.Store.Get(projectile, _schema.Projectile).Circle is { IsHeld: true } held && (projectile == entity || held.Around.Target == entity))
            {
                _runner.AskToRemove(projectile, default);
            }
        }
    }

    public void Cut()
    {
    }

    public void Load()
    {
        _circledAt = _runner.Tick;
        foreach (EntityId projectile in _runner.Store.With(_schema.Projectile))
        {
            _changes.NotePut(projectile);
        }
    }

    // What is made between two steps flies in the next.
    private bool CanAnyCircle => _runner.Tick - _circledAt <= 1;

    /// <summary>Finds the projectiles that circle around somebody who holds them, the one that was created first before the others.</summary>
    public void FindCircling(EntityId around, List<EntityId> found)
    {
        found.Clear();
        if (!CanAnyCircle)
        {
            return;
        }
        foreach (EntityId projectile in _runner.Store.With(_schema.Projectile))
        {
            if (_runner.Exists(projectile) && !_runner.IsAway(projectile)
                && _runner.Store.Get(projectile, _schema.Projectile).Circle is { IsHeld: true } circle && circle.Around.Target == around)
            {
                found.Add(projectile);
            }
        }
        RuleRunner.SortBySerial(found);
    }

    public void FindProjectiles(Vector3 point, float radius, List<EntityId> found)
    {
        found.Clear();
        foreach (EntityId projectile in _runner.Store.With(_schema.Projectile))
        {
            if (_runner.Exists(projectile) && !_runner.IsAway(projectile))
            {
                ProjectileState state = _runner.Store.Get(projectile, _schema.Projectile);
                if (Vector3.Distance(state.Position, point) - state.Radius <= radius)
                {
                    found.Add(projectile);
                }
            }
        }
        RuleRunner.SortBySerial(found);
    }

    /// <inheritdoc cref="WorldView.RevisionOfProjectiles"/>
    public long Revision => _runner.Store.CountChanges(_schema.Projectile) + _runner.Store.CountChanges(_schema.Away);

    // Most of a volley flies past, so that is found out before anything else.
    public void FindProjectilesToward(EntityId who, in TargetShape body, List<EntityId> found)
    {
        found.Clear();
        foreach (EntityId projectile in _runner.Store.With(_schema.Projectile))
        {
            ProjectileState state = _runner.Store.Get(projectile, _schema.Projectile);
            if (state.Circle is null && (state.Target.Target == who || PassesOver(state, body)) && _runner.Exists(projectile) && !_runner.IsAway(projectile))
            {
                found.Add(projectile);
            }
        }
        RuleRunner.SortBySerial(found);
    }

    // Seen from above, where also one that falls flies straight.
    private bool PassesOver(in ProjectileState state, in TargetShape body)
    {
        // In metres, for what is lost by rounding.
        const float Spare = 0.01f;
        float seconds = state.TicksLeft / (float)_runner.TicksPerSecond;
        if (state.Acceleration is { } acceleration && state.Velocity.Length() is > 0 and float speed)
        {
            // As long as it would take for the same way with the speed that it has now.
            seconds = acceleration.GetMeters(speed, seconds) / speed;
        }
        Vector2 way = new Vector2(state.Velocity.X, state.Velocity.Z) * seconds;
        Vector2 to = new(body.Middle.X - state.Position.X, body.Middle.Z - state.Position.Z);
        float length = way.LengthSquared();
        Vector2 nearest = length > 0 ? way * Math.Clamp(Vector2.Dot(to, way) / length, 0, 1) : Vector2.Zero;
        return Vector2.Distance(nearest, to) <= body.RadiusFromAbove + state.Radius + Spare;
    }

    private void FlyProjectiles()
    {
        List<EntityId> projectiles = _runner.RentList();
        foreach (EntityId projectile in _runner.Store.With(_schema.Projectile))
        {
            projectiles.Add(projectile);
        }
        RuleRunner.SortBySerial(projectiles);
        if (projectiles.Count > 0)
        {
            _touches.BeginStep();
        }
        foreach (EntityId projectile in projectiles)
        {
            if (_runner.Exists(projectile) && !_runner.IsAway(projectile))
            {
                _flying = projectile;
                Fly(projectile);
            }
        }
        _flying = default;
        _runner.ReturnList(projectiles);
    }

    private void Fly(EntityId projectile)
    {
        ProjectileState state = _runner.Store.Get(projectile, _schema.Projectile);
        if (state.Circle is { IsHeld: true } held)
        {
            _circledAt = _runner.Tick;
            if (!TryGetPlace(held.Around.Target, out _))
            {
                Remove(projectile);
                return;
            }
        }
        ProjectileWay way = FindWay(projectile, state);
        Vector3 start = way.GetPoint(0);
        state = state with { Position = start, TicksLeft = state.TicksLeft - 1 };
        if (_runner.OnGround.Navigator?.IsLoaded(start) == false)
        {
            _changes.NoteFlight(new(projectile, ProjectileChangeCauses.None, start, start, state.Velocity, 0, default, default));
            TellOfFlight(projectile, default, state, new ProjectileExpired(
                projectile, start, state.Velocity, state.Shooter.Target, state.Target.Target)
            {
                IsPastTarget = state.Approach == ProjectileApproach.IsOver,
            });
            Remove(projectile);
            return;
        }
        _isTurned = false;
        _deflected = null;
        bool isStopped = false;
        bool hasPassed = false;
        ProjectilePassed passed = default;
        ProjectileTouch touch = new(default, null, 0, start, default);
        int piece = 1;
        while (!isStopped && piece <= way.Pieces)
        {
            float until = (float)piece / way.Pieces;
            if (!_touches.TryFind(projectile, way, touch.Part, until, touch.Point, state.Radius, out ProjectileTouch next))
            {
                touch = new(default, null, until, way.GetPoint(until), default);
                piece++;
                continue;
            }
            touch = next;
            if (touch.IsSurface)
            {
                Vector3 velocity = way.GetVelocity(touch.Part);
                state = state with
                {
                    Position = touch.Point,
                    // One that falls back onto a dome from close by may still rise there, and falls at the end of the step.
                    Velocity = Vector3.Dot(velocity, touch.Normal) < 0 ? velocity : way.GetVelocity(until),
                    Circle = way.GetCircle(touch.Part) is { } around ? new CircleState(around) : null,
                };
                if (IsDeflected(projectile, touch, state))
                {
                    isStopped = true;
                    break;
                }
                Note(projectile, new StruckBody(new WeakId(touch.Body), _runner.Tick, PassReason.LetIn));
                continue;
            }
            bool passes = touch.Body != default && (touch.Piece is null || state.Circle is { IsHeld: true }) && state.PassesThrough > 0;
            state = state with
            {
                Position = touch.Point,
                Velocity = way.GetVelocity(touch.Part),
                Circle = way.GetCircle(touch.Part) is { } circle ? new CircleState(circle) : null,
                Approach = touch.Body != default && touch.Body == state.Target.Target ? ProjectileApproach.IsOver : state.Approach,
            };
            EntityId touched = touch.Body;
            if (IsIntercepted(projectile, touch, state))
            {
                bool passesOverGuard = _touches.PassesOver(projectile, _guard);
                touch = touch with { Body = _guard };
                isStopped = !NoteSpared(projectile, touched) || _isTurned;
                if (isStopped)
                {
                    break;
                }
                if (passesOverGuard)
                {
                    hasPassed = hasPassed || HasPassed(projectile, start, touch.Part, ref state, out passed);
                    _runner.Store.Set(projectile, _schema.Projectile, state);
                    continue;
                }
            }
            if (IsDeflected(projectile, touch, state))
            {
                if (touched != touch.Body)
                {
                    NoteSpared(projectile, touched);
                }
                isStopped = true;
                break;
            }
            hasPassed = hasPassed || HasPassed(projectile, start, touch.Part, ref state, out passed);
            if (touch.Body == default && state.Bounces is { } bounces)
            {
                Bounce(projectile, touch, state, bounces);
                isStopped = true;
                break;
            }
            state = state with { PassesThrough = state.PassesThrough - (passes ? 1 : 0) };
            _runner.Store.Set(projectile, _schema.Projectile, state);
            if (touch.Body != default)
            {
                NoteStruck(projectile, touch.Body);
            }
            TellOfFlight(projectile, touch.Body, state, new ProjectileHit(
                projectile, touch.Body, touch.Piece, state.Position, touch.Normal, state.Velocity, state.Mass, state.Shooter.Target, state.Target.Target)
            {
                IsPastTarget = state.Approach == ProjectileApproach.IsOver && touched != state.Target.Target,
            });
            isStopped = !passes || _isTurned || !_runner.Exists(projectile) || _runner.IsAway(projectile);
            if (!passes && !_isTurned)
            {
                Remove(projectile);
            }
        }
        if (!isStopped)
        {
            state = state with
            {
                Position = touch.Point,
                Velocity = way.GetVelocity(1),
                Circle = way.GetCircle(1) is { } circle ? new CircleState(circle) : null,
            };
        }
        hasPassed = hasPassed || HasPassed(projectile, start, touch.Part, ref state, out passed);
        if (!isStopped)
        {
            _runner.Store.Set(projectile, _schema.Projectile, state);
        }
        else if (_isTurned && touch.Piece is not null && _runner.Exists(projectile))
        {
            ProjectileState turned = _runner.Store.Get(projectile, _schema.Projectile);
            _runner.Store.Set(projectile, _schema.Projectile, turned with { Position = StepOff(start, turned.Position, touch.Normal) });
        }
        _changes.NoteFlight(new(
            projectile,
            _deflected is not null ? ProjectileChangeCauses.Deflected : isStopped ? ProjectileChangeCauses.Hit : ProjectileChangeCauses.None,
            start,
            state.Position,
            state.Velocity,
            touch.Part,
            touch.Body,
            touch.Normal));
        if (hasPassed)
        {
            TellOfFlight(projectile: default, body: default, state, passed);
        }
        // Beyond the loaded ground nothing is there to meet it.
        if (_runner.Exists(projectile) && _runner.Store.Get(projectile, _schema.Projectile) is var last
            && (last.TicksLeft <= 0 || _runner.OnGround.Navigator?.IsLoaded(last.Position) == false))
        {
            state = last;
            TellOfFlight(projectile, default, state, new ProjectileExpired(
                projectile, state.Position, state.Velocity, state.Shooter.Target, state.Target.Target)
            {
                IsPastTarget = state.Approach == ProjectileApproach.IsOver,
            });
            Remove(projectile);
        }
    }

    /// <summary>Looks whether it has come nearest to its target in this step, and notes in its state how far it has come with them.</summary>
    /// <param name="projectile">The projectile.</param>
    /// <param name="start">Where it was before the step.</param>
    /// <param name="part">The part of the step after which it is where its state says.</param>
    /// <param name="state">Its state.</param>
    /// <param name="passed">Where it has flown past them.</param>
    [NoAllocation]
    private bool HasPassed(EntityId projectile, Vector3 start, float part, ref ProjectileState state, out ProjectilePassed passed)
    {
        passed = default;
        EntityId target = state.Target.Target;
        if (state.Approach == ProjectileApproach.IsOver || state.Circle is not null || !_runner.Exists(target) || _runner.IsAway(target)
            || _runner.ConditionOf(target) == LifeCondition.Dead || !_runner.View.TryGetAim(target, out TargetShape shape))
        {
            return false;
        }
        // Both move, so it is about the way of the one as the other sees it.
        Vector3 moves = _runner.MovedFrom.TryGetValue(target, out Vector3 from) ? _runner.Store.Get(target, _schema.Place).Position - from : Vector3.Zero;
        Vector3 before = start - (shape.Middle - moves);
        Vector3 flown = state.Position - start;
        Vector3 way = flown - (moves * part);
        float ahead = -Vector3.Dot(before, way);
        if (ahead > 0)
        {
            state = state with { Approach = ProjectileApproach.Nears };
        }
        float whole = way.LengthSquared();
        if (state.Approach != ProjectileApproach.Nears || ahead >= whole)
        {
            return false;
        }
        float share = Math.Max(0, ahead / whole);
        Vector3 nearest = before + (way * share);
        state = state with { Approach = ProjectileApproach.IsOver };
        passed = new(projectile, start + (flown * share), Vector3.Distance(nearest, shape.GetClosestOffset(nearest)), state.Shooter.Target, target);
        return true;
    }

    private void Bounce(EntityId projectile, in ProjectileTouch touch, in ProjectileState arrived, ProjectileBounces bounces)
    {
        Vector3 after = ProjectileBounce.Reflect(arrived.Velocity, touch.Normal, bounces.Elasticity, bounces.Friction);
        _runner.Store.Set(projectile, _schema.Projectile, arrived with
        {
            Velocity = after,
            DeflectedAt = arrived.Position,
            Bounces = bounces.Most > 1 ? bounces with { Most = bounces.Most - 1 } : null,
        });
        _isTurned = true;
        TellOfFlight(projectile, default, arrived, new ProjectileBounced(projectile, touch.Piece, arrived.Position, touch.Normal, arrived.Velocity, after));
    }

    // What closes the way is struck like a wall, so nobody steps in for it.
    [NoAllocation]
    private bool IsIntercepted(EntityId projectile, in ProjectileTouch touch, in ProjectileState arrived)
    {
        _guard = default;
        if (_runner.Questions.Interceptors.Uses.Count == 0 || touch.Body == default || touch.Piece is not null)
        {
            return false;
        }
        _runner.Store.Set(projectile, _schema.Projectile, arrived);
        _runner.AskFor(_schema.Intercept, new ArrivingAttack(touch.Body, arrived.Shooter.Target, default, projectile, touch.Point), asker: default).MayBeRefused();
        _runner.LandAll();
        return _guard != default;
    }

    // A volume is asked at its surface, and not once more when it is struck.
    [NoAllocation]
    private bool IsDeflected(EntityId projectile, in ProjectileTouch touch, in ProjectileState arrived)
    {
        if (Deflectors.Uses.Count == 0 || touch.Body == default || touch.Piece is not null || arrived.Deflections >= _schema.ProjectileOptions!.MostDeflections
            || (!touch.IsSurface && _runner.Store.Has(touch.Body, _schema.Volume)))
        {
            return false;
        }
        _runner.Store.Set(projectile, _schema.Projectile, arrived);
        EntityId target = arrived.Target.Target;
        _runner.AskFor(
            _schema.DeflectProjectile,
            new DeflectProjectile(projectile, touch.Body, touch.Normal, arrived.Shooter.Target, _runner.Exists(target) ? target : default),
            asker: default).MayBeRefused();
        _runner.LandAll();
        if (_deflected is { VelocityAfter: null })
        {
            Remove(projectile);
        }
        return _deflected is not null;
    }

    private void Remove(EntityId projectile)
    {
        if (_runner.Exists(projectile))
        {
            _runner.AskToRemove(projectile, default);
            _runner.LandAll();
        }
    }

    private ProjectileWay FindWay(EntityId projectile, in ProjectileState state)
    {
        float seconds = 1f / _runner.TicksPerSecond;
        if (state.Circle?.ToCircle() is { } circle && TryGetPlace(circle.Around, out NavigationPlace place))
        {
            Vector3 from = _runner.MovedFrom.GetValueOrDefault(circle.Around, place.Position);
            return new(circle, from, place.Position - from, seconds);
        }
        float speed = state.Velocity.Length();
        Vector3 forward = default;
        bool follows = state.TurnRate is { } rate && TryFollow(projectile, state, rate * seconds, out forward);
        if (state.Acceleration is { } acceleration)
        {
            forward = follows ? forward : speed > 0 ? state.Velocity / speed : Vector3.Zero;
            return new(state.Position, forward, speed, acceleration, seconds);
        }
        return new(state.Position, follows ? forward * speed : state.Velocity, state.TurnRate is null ? state.Gravity : 0, seconds);
    }

    // Of whoever something can circle around.
    private bool TryGetPlace(EntityId body, out NavigationPlace place)
    {
        place = default;
        return _runner.Exists(body) && !_runner.IsAway(body) && _runner.ConditionOf(body) != LifeCondition.Dead && _runner.Store.TryGet(body, _schema.Place, out place);
    }

    // Finds its new direction. Whoever it cannot strike again yet is not followed, or it would fly around them.
    private bool TryFollow(EntityId projectile, in ProjectileState state, float maxRadians, out Vector3 forward)
    {
        forward = default;
        EntityId target = state.Target.Target;
        if (!_runner.Exists(target) || _runner.IsAway(target) || _runner.ConditionOf(target) == LifeCondition.Dead
            || !_runner.View.TryGetAim(target, out TargetShape shape) || _touches.PassesOver(projectile, target)
            || !_runner.CanTarget(state.Shooter.Target, target))
        {
            return false;
        }
        Vector3 toward = shape.Middle - state.Position;
        float speed = state.Velocity.Length();
        float distance = toward.Length();
        if (distance == 0)
        {
            return false;
        }
        toward /= distance;
        if (speed == 0)
        {
            forward = toward;
            return true;
        }
        forward = state.Velocity / speed;
        float ahead = Vector3.Dot(forward, toward);
        Vector3 aside = toward - (forward * ahead);
        float across = aside.Length();
        if (MathF.Atan2(across, ahead) <= maxRadians)
        {
            forward = toward;
            return true;
        }
        // For a target right behind it every side is as good.
        aside = across > 1e-4f ? aside / across
            : Vector3.Normalize(Vector3.Cross(forward, Math.Abs(forward.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        forward = (forward * MathF.Cos(maxRadians)) + (aside * MathF.Sin(maxRadians));
        return true;
    }

    // Or one that flies on, or that the guard has turned, would strike whom they guard. Returns whether it still flies.
    private bool NoteSpared(EntityId projectile, EntityId body)
    {
        if (!_runner.Exists(projectile) || _runner.IsAway(projectile))
        {
            return false;
        }
        Note(projectile, new StruckBody(new WeakId(body), _runner.Tick, PassReason.Spared));
        return true;
    }

    private void NoteStruck(EntityId projectile, EntityId body) => Note(projectile, new StruckBody(new WeakId(body), _runner.Tick));

    private void Note(EntityId projectile, in StruckBody struck)
    {
        foreach (ListEntry<StruckBody> entry in _runner.Store.Entries(projectile, _schema.Struck))
        {
            if (entry.Value.Who == struck.Who && (entry.Value.Reason == PassReason.LetIn) == (struck.Reason == PassReason.LetIn))
            {
                _runner.Store.Remove(projectile, _schema.Struck, entry.Key);
                break;
            }
        }
        _runner.Store.Add(projectile, _schema.Struck, struck);
    }

    private void TellOfFlight<TEvent>(EntityId projectile, EntityId body, in ProjectileState state, in TEvent happened)
        where TEvent : struct
    {
        _runner.Landing.Begin("ore:fly");
        _runner.Landing.Source = state.Shooter.Target;
        foreach (EntityId other in (ReadOnlySpan<EntityId>)[projectile, body, state.Target.Target])
        {
            if (_runner.Exists(other))
            {
                _runner.Landing.AddTarget(other);
            }
        }
        _runner.Tell(happened);
        _runner.LandAll();
    }

    // Something else may be as near on the other side. The way it came is free, so it looks from there, and stays there without room.
    private Vector3 StepOff(Vector3 start, Vector3 point, Vector3 normal)
    {
        Vector3 came = start - point;
        // A sweep that begins nearer to the surface than this finds that.
        const float LeastHeight = Clearance / 10;
        float share = Math.Max(Clearance / came.Length(), LeastHeight / Vector3.Dot(came, normal));
        Vector3 back = share is > 0 and < 1 ? point + (came * share) : start + (normal * LeastHeight);
        foreach (float distance in (ReadOnlySpan<float>)[Clearance, Clearance / 4])
        {
            Vector3 off = point + (normal * distance);
            if (_runner.Ground?.SweepSphere(back, off - back, 0, SolidFor.Shots, out _) != true)
            {
                return off;
            }
        }
        return back;
    }
}

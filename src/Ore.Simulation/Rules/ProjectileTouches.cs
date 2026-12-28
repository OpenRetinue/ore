// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Profiling;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>Finds what projectiles strike. It reads the state and changes none.</summary>
internal sealed class ProjectileTouches(RuleRunner runner, RuleSchema schema)
{
    // Bodies that moved farther than this in the step are looked at by every projectile, so that one fast body does not widen the search
    // of all of them.
    private const float NearMoveMeters = 1;

    private readonly RuleRunner _runner = runner;
    private readonly RuleSchema _schema = schema;
    private readonly List<EntityId> _fastMovers = [];
    private readonly List<Dome> _domes = [];

    // No body but the fast movers has moved farther than this in the step.
    private float _farthest;

    /// <summary>Notes how the bodies have moved and where the volumes are that turn projectiles away, before the first projectile of a step flies.</summary>
    public void BeginStep()
    {
        _farthest = FindFastMovers();
        _domes.Clear();
        if (_runner.Projectiles.Deflectors.Uses.Count > 0)
        {
            FindDomes();
        }
    }

    /// <summary>Whether it has struck somebody already. Whoever it can strike again by now does not count.</summary>
    public bool HasStruck(EntityId projectile, EntityId body) => PassesOver(projectile, body, out PassReason reason) && reason == PassReason.Struck;

    /// <summary>Whether it goes past somebody it has struck, or was kept from.</summary>
    public bool PassesOver(EntityId projectile, EntityId body) => PassesOver(projectile, body, out _);

    private bool PassesOver(EntityId projectile, EntityId body, out PassReason reason)
    {
        foreach (ListEntry<StruckBody> entry in _runner.Store.Entries(projectile, _schema.Struck))
        {
            if (entry.Value.Who.Target == body && entry.Value.Reason != PassReason.LetIn)
            {
                reason = entry.Value.Reason;
                return _runner.Store.Get(projectile, _schema.Projectile).HitsAgainAfter is not { } seconds
                    || _runner.Tick - entry.Value.Tick < _runner.StepsIn(seconds);
            }
        }
        reason = default;
        return false;
    }

    private bool IsLetIn(EntityId projectile, EntityId dome)
    {
        foreach (ListEntry<StruckBody> entry in _runner.Store.Entries(projectile, _schema.Struck))
        {
            if (entry.Value.Reason == PassReason.LetIn && entry.Value.Who.Target == dome)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds what a projectile strikes first on the rest of its way in this step.</summary>
    /// <param name="projectile">The projectile.</param>
    /// <param name="way">Its way in the whole step.</param>
    /// <param name="after">The part of the step that has passed for it.</param>
    /// <param name="until">The part up to which it is looked at, where the way has to be straight.</param>
    /// <param name="here">Where it is now.</param>
    /// <param name="radius">Its radius.</param>
    /// <param name="touch">What it strikes.</param>
    public bool TryFind(
        EntityId projectile,
        in ProjectileWay way,
        float after,
        float until,
        Vector3 here,
        float radius,
        out ProjectileTouch touch)
    {
        float left = until - after;
        Vector3 rest = way.GetPoint(until) - here;
        touch = default;
        bool isFound = false;
        if (!way.IsCircle && rest != Vector3.Zero && _runner.Ground is { } ground && ground.SweepSphere(here, rest, 0, SolidFor.Shots, out SolidHit solid))
        {
            EntityId closing = ClosedWays.VolumeOf(solid.Piece);
            bool isStruck = closing != default && _runner.Volumes.IsTarget(closing) && !PassesOver(projectile, closing) && Meets(projectile, closing);
            touch = new(isStruck ? closing : default, solid.Piece, after + (solid.Fraction * left), here + (rest * solid.Fraction), solid.Normal);
            isFound = true;
        }
        Vector3 reach = new(radius + _farthest + _runner.OnGround.BeyondOthers);
        List<EntityId> near = _runner.RentList();
        foreach (BroadPhaseHit hit in _runner.OnGround.Bodies.SweepBox(new(here - reach, here + reach), rest, (1u << GroundRunner.BodyLayer) | (1u << GroundRunner.VolumeLayer), BroadPhaseOrder.ByKey).Timed(_runner.OnGround.Queries.TryFindTouch))
        {
            near.Add(new(hit.Key));
        }
        // One that stands apart can be where its owner is not, and the other way round.
        Vector3 reachOfOwn = new(radius + _farthest);
        BoundingBox around = new(here - reachOfOwn, here + reachOfOwn);
        bool hasMore = _runner.OnGround.AddApart(around, rest, near) | _runner.OnGround.AddLarge(around, rest, near);
        AddFastMovers(near, hasMore);
        foreach (EntityId body in near)
        {
            if (_runner.OnGround.HasHitboxesApart && _runner.View.TryGetAim(body, out TargetShape apart) && apart.IsApart)
            {
                isFound |= TryTouch(projectile, way, after, left, here, rest, radius, body, apart, apart.Core, isFound, ref touch);
                continue;
            }
            _runner.View.TryGetTarget(body, out TargetShape target);
            if (target.IsVolume && !_runner.OnGround.StopsShots(body) && _runner.Store.Get(projectile, _schema.Projectile).Target.Target != body)
            {
                continue;
            }
            if (_runner.OnGround.TryGetHitbox(body, target.Bottom, out TargetShape hitbox))
            {
                target = target.Within(hitbox);
                isFound |= TryTouch(projectile, way, after, left, here, rest, radius, body, hitbox, target, isFound, ref touch);
            }
            // Where a wall holds it back from what stands out, it can still strike the rest farther on.
            isFound |= TryTouch(projectile, way, after, left, here, rest, radius, body, target, target, isFound, ref touch);
        }
        _runner.ReturnList(near);
        if (_domes.Count > 0)
        {
            Vector3 there = here + rest;
            BoundingBox flight = new(Vector3.Min(here, there) - new Vector3(radius), Vector3.Max(here, there) + new Vector3(radius));
            foreach (ref readonly Dome dome in CollectionsMarshal.AsSpan(_domes))
            {
                if (Vector3.LessThanOrEqualAll(dome.Around.Min, flight.Max) && Vector3.LessThanOrEqualAll(flight.Min, dome.Around.Max))
                {
                    isFound |= TryTouchSurface(projectile, dome, after, left, here, rest, radius, isFound, ref touch);
                }
            }
        }
        return isFound;
    }

    // Looks whether it comes to the surface of a dome from outside before it meets anything else.
    private bool TryTouchSurface(
        EntityId projectile, in Dome dome, float after, float left, Vector3 here, Vector3 rest, float radius, bool isFound, ref ProjectileTouch touch)
    {
        // As it is now, since a shot before this one may have changed it.
        if (!_runner.Exists(dome.Volume) || !_runner.Volumes.TryGetWorking(dome.Volume, out Volume state, out Vector3 moved))
        {
            return false;
        }
        Vector3 center = state.Position - (moved * (1 - after));
        // Where the dome alone moves, it comes over the projectile, which has crossed nothing.
        if (!state.Shape.TryTouchSurface(center, here, rest - (moved * left), radius, out float fraction, out Vector3 normal) || Vector3.Dot(rest, normal) >= 0)
        {
            return false;
        }
        float part = after + (fraction * left);
        // At the same distance it comes before a body and the ground, and the older dome before the other.
        if ((isFound && (touch.IsSurface ? part >= touch.Part : part > touch.Part)) || IsLetIn(projectile, dome.Volume))
        {
            return false;
        }
        touch = new(dome.Volume, null, part, here + (rest * fraction), normal, IsSurface: true);
        return true;
    }

    // Lists the volumes that turn projectiles away, the oldest first.
    private void FindDomes()
    {
        // In metres, for what is lost by rounding.
        Vector3 spare = new(0.01f);
        EntityId last = default;
        foreach ((EntityId owner, _) in _runner.Projectiles.Deflectors.Uses)
        {
            if (owner != last && _runner.Store.Has(owner, _schema.Volume) && _runner.Volumes.TryGetWorking(owner, out Volume state, out Vector3 moved))
            {
                BoundingBox after = state.Shape.GetBounds(state.Position);
                BoundingBox around = new(Vector3.Min(after.Min, after.Min - moved) - spare, Vector3.Max(after.Max, after.Max - moved) + spare);
                _domes.Add(new(owner, around));
            }
            last = owner;
        }
    }

    /// <summary>Looks whether it strikes somebody before what it has found so far.</summary>
    /// <param name="projectile">The projectile.</param>
    /// <param name="way">Its way in the whole step.</param>
    /// <param name="after">The part of the step that has passed for it.</param>
    /// <param name="left">The part that is looked at.</param>
    /// <param name="here">Where it is now.</param>
    /// <param name="rest">How far it flies in that part.</param>
    /// <param name="radius">Its radius.</param>
    /// <param name="who">Whom it may strike.</param>
    /// <param name="shape">The space in which it reaches them.</param>
    /// <param name="core">The part of it that is in their body or volume, and so never in a wall, or the core of a hitbox that stands apart. The way to it has to be clear.</param>
    /// <param name="isFound">Whether it has found something.</param>
    /// <param name="touch">What it has found, or this one if it comes first.</param>
    private bool TryTouch(
        EntityId projectile,
        in ProjectileWay way,
        float after,
        float left,
        Vector3 here,
        Vector3 rest,
        float radius,
        EntityId who,
        in TargetShape shape,
        in TargetShape core,
        bool isFound,
        ref ProjectileTouch touch)
    {
        // The body moves in the same time, so its own way is taken off.
        Vector3 moves = _runner.MovedFrom.TryGetValue(who, out Vector3 from) ? _runner.Store.Get(who, _schema.Place).Position - from : Vector3.Zero;
        Vector3 center = shape.Middle - (moves * (1 - after));
        moves *= left;
        if (!shape.Sweep(center, here, rest - moves, radius, out SweepHit sweep, out Vector3 normal))
        {
            return false;
        }
        float part = after + (sweep.EnterFraction * left);
        // At the same distance a body comes before the ground.
        if ((isFound && (touch.Body == default ? part > touch.Part : part >= touch.Part))
            || PassesOver(projectile, who) || !Meets(projectile, who))
        {
            return false;
        }
        Vector3 middle = here + (rest * sweep.EnterFraction);
        Vector3 apart = middle - center - (moves * sweep.EnterFraction) + (shape.Middle - core.Middle);
        if ((radius > 0 || shape != core) && !way.IsCircle && !_runner.OnGround.IsClear(middle, middle - apart + core.GetClosestOffset(apart), except: who, SolidFor.Shots))
        {
            return false;
        }
        if (way.GetCircle(part) is { IsHeld: true } circle && _runner.View.TryGetTarget(circle.Around, out TargetShape holder)
            && !_runner.OnGround.IsClear(holder.Middle, core.GetClosestPoint(holder.Middle), except: who, SolidFor.Shots))
        {
            return false;
        }
        touch = new(who, _runner.OnGround.IsSolidForShots(who) ? ClosedWays.KeyOf(who) : null, part, middle, normal);
        return true;
    }

    // Lists the bodies that moved farther than NearMoveMeters, and returns how far the others moved at most.
    private float FindFastMovers()
    {
        _fastMovers.Clear();
        float farthest = 0;
        foreach ((EntityId body, Vector3 from) in _runner.MovedFrom)
        {
            float moved = Vector3.Distance(from, _runner.Store.Get(body, _schema.Place).Position);
            if (moved <= NearMoveMeters)
            {
                farthest = Math.Max(farthest, moved);
            }
            else if (_runner.Store.Has(body, _schema.Body) && !_runner.IsAway(body))
            {
                _fastMovers.Add(body);
            }
        }
        return farthest;
    }

    // In the order of the keys, as the bodies near a projectile are, and each once.
    private void AddFastMovers(List<EntityId> near, bool hasMore)
    {
        if (_fastMovers.Count == 0 && !hasMore)
        {
            return;
        }
        foreach (EntityId body in _fastMovers)
        {
            // A shot before this one may have removed them or sent them away.
            if (_runner.Exists(body) && !_runner.IsAway(body))
            {
                near.Add(body);
            }
        }
        near.Sort(static (one, other) => one.Value.CompareTo(other.Value));
        int kept = 0;
        for (int index = 0; index < near.Count; index++)
        {
            if (kept == 0 || near[index] != near[kept - 1])
            {
                near[kept++] = near[index];
            }
        }
        near.RemoveRange(kept, near.Count - kept);
    }

    /// <summary>Whether its shooter may target somebody, and the game lets it meet them.</summary>
    public bool Meets(EntityId projectile, EntityId body)
    {
        if (!_runner.CanTarget(_runner.Store.Get(projectile, _schema.Projectile).Shooter.Target, body))
        {
            return false;
        }
        if (_schema.ProjectileOptions?.Meets is not { } meets)
        {
            return _runner.ConditionOf(body) != LifeCondition.Dead && _runner.Store.Get(projectile, _schema.Projectile).Shooter.Target != body;
        }
        try
        {
            return meets(_runner.View, projectile, body);
        }
        catch (Exception error)
        {
            _runner.ReportFailure("ore:projectile", default, error);
            if (_runner.ThrowsOnError)
            {
                ExceptionDispatchInfo.Throw(error);
            }
            return false;
        }
    }

    /// <param name="Volume">A volume that turns projectiles away.</param>
    /// <param name="Around">A box around it on its whole way in the step, before the first projectile flies.</param>
    private readonly record struct Dome(EntityId Volume, BoundingBox Around);
}

/// <summary>What a projectile strikes on its way in a step.</summary>
/// <param name="Body">Who is struck, or the default for the ground.</param>
/// <param name="Piece">The piece of ground.</param>
/// <param name="Part">After which part of the step.</param>
/// <param name="Point">Where the projectile is then.</param>
/// <param name="Normal">The direction away from the surface.</param>
/// <param name="IsSurface">Whether it only comes to the surface of the volume that <paramref name="Body"/> is, which may turn it away.</param>
internal readonly record struct ProjectileTouch(EntityId Body, ulong? Piece, float Part, Vector3 Point, Vector3 Normal, bool IsSurface = false);

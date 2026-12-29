// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets a body that is thrown from the air strike the first one in its way.</content>
internal sealed partial class RuleRunner
{
    // In metres. Whoever is nearer than this to the takeoff stands around the thrown body and is not in its way.
    private const float MostGapAtTakeoff = 0.1f;

    private readonly List<EntityId> _nearThrow = [];
    private readonly List<Collided> _collisions = [];

    /// <summary>How long somebody is in the air whose hips are thrown up so far and come down on the ground.</summary>
    internal float GetSecondsOfThrow(EntityId body, float height)
    {
        float hips = Store.TryGet(body, _schema.Body, out CylinderShape shape) ? HipsHeight * shape.Height : 0;
        return SecondsToFall(height) + SecondsToFall(height + hips);
    }

    /// <summary>A throw up from the ground that comes down at the end of the way or before a wall, or null for whoever has no place. It harms nobody.</summary>
    internal Jump? FindThrowUp(EntityId body, float direction, float meters, float seconds, float height)
    {
        if (!Store.TryGet(body, _schema.Place, out NavigationPlace place))
        {
            return null;
        }
        Vector3 way = new Vector3(MathF.Sin(direction), 0, MathF.Cos(direction)) * meters;
        NavigationPlace landing = OnGround.Navigator is null ? new(place.Position + way)
            : OnGround.TryFindAgentType(body, out int agentType) ? MoveAlong(agentType, place, way) : place;
        return new Jump(landing, seconds, height) { Facing = Store.Get(body, _schema.Facing), IsFall = true, IsHarmless = true };
    }

    // All stand at their new places by now. Both can move, so it is about the way of the one as the other sees it.
    private void StrikeFirstInTheWay(in FlightMove move, Jump jump)
    {
        CylinderShape shape = Store.Get(move.Body, _schema.Body);
        Vector3 toMiddle = Vector3.UnitY * (shape.Height / 2);
        Vector3 end = Store.Get(move.Body, _schema.Place).Position;
        Vector3 start = MovedFrom.GetValueOrDefault(move.Body, end);
        Vector3 takeoff = WhereNow(Store.Get(move.Use, _schema.Movement!.Jump).Takeoff, move.Body).Position;
        EntityId source = SourceOf(move.Use);
        float farthest = GetFarthestMove();
        float reach = (Vector3.Distance(start, end) / 2) + shape.Radius + (shape.Height / 2) + OnGround.MostBeyondBody + farthest;
        OnGround.FindNear(((start + end) / 2) + toMiddle, reach, having: null, _nearThrow);
        Vector3 reachOfApart = new(shape.Radius + (shape.Height / 2) + farthest);
        OnGround.AddApart(new(start + toMiddle - reachOfApart, start + toMiddle + reachOfApart), end - start, _nearThrow);
        (EntityId struck, float first, float speed) = (default, float.PositiveInfinity, 0);
        foreach (EntityId other in _nearThrow)
        {
            if (other == move.Body || IsAway(other) || ConditionOf(other) != LifeCondition.Up || !CanTarget(source, other)
                || OnGround.BlockingOnTheGround(other) == BodyBlocking.NotInTheWay
                || !(View.TryGetHitbox(other, out TargetShape target) || View.TryGetTarget(other, out target)))
            {
                continue;
            }
            Vector3 moves = MovedFrom.TryGetValue(other, out Vector3 from) ? Store.Get(other, _schema.Place).Position - from : Vector3.Zero;
            Vector3 way = end - start - moves;
            if (!target.SweepBody(target.Middle - moves, start + toMiddle, way, shape, gap: 0, out SweepHit hit)
                || hit.EnterFraction <= 0
                || hit.EnterFraction >= first
                || target.SweepBody(target.Middle, takeoff + toMiddle, Vector3.Zero, shape, MostGapAtTakeoff, out _))
            {
                continue;
            }
            (struck, first, speed) = (other, hit.EnterFraction, way.Length() * TicksPerSecond);
        }
        if (struck != default)
        {
            StopAt(move, jump, Vector3.Lerp(start, end, first));
            _collisions.Add(new Collided(move.Body, struck, move.Use, source, speed));
        }
    }

    // The throw ends there, and the body falls to the ground below, or where the throw would have ended if there is none.
    private void StopAt(in FlightMove move, Jump jump, Vector3 point)
    {
        NavigationPlace landing = WhereNow(move.Landing, move.Body);
        if (OnGround.Navigator is not { } navigator)
        {
            landing = new(point with { Y = landing.Position.Y });
        }
        else if (OnGround.TryFindAgentType(move.Body, out int agentType)
            && navigator.TryFindGroundBelow(agentType, Platforms.AboveDeckOf(move.Body, point), _schema.Movement!.MostMetersToFall, out NavigationPlace below))
        {
            landing = below;
        }
        OnGround.SetPlace(move.Body, new(point), move.Facing);
        Store.Set(move.Use, _schema.Movement!.Jump, Store.Get(move.Use, _schema.Movement.Jump) with { IsPut = true });
        _landings.Remove((move.Body, move.Use));
        EntityId source = SourceOf(move.Use);
        float seconds = SecondsToFall(MathF.Max(LeastHeightToFall, point.Y - landing.Position.Y));
        _overEdges.Add((move.Use, new Attach(move.Body, MakeFall(landing, seconds, move.Facing, jump.Priority))
        {
            Source = Exists(source) ? source : default(EntityId),
            Ability = AbilityOf(move.Use),
        }));
    }

    private void TellCollisions()
    {
        foreach (Collided collided in _collisions)
        {
            if (Exists(collided.Body) && Exists(collided.Jump) && Exists(collided.Other))
            {
                Landing.Begin(JumpRule.Name);
                Landing.AddTarget(collided.Body);
                Landing.AddTarget(collided.Other);
                TellWhoeverTakesPart(collided.Body, collided);
            }
        }
    }
}

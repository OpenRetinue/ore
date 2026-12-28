// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Moves those who are steered, together with the walkers.</content>
internal sealed partial class GroundRunner
{
    private static readonly Refusal NoLanding = new("nobody can stand at the landing") { Kind = new("ore:no-place") };

    // In metres. Whoever was stopped at a border stands on it, but for rounding.
    private const float AtBorder = 0.05f;

    // Whoever comes forward by less than this share of the wanted speed stands still. Between two who keep their place, or where
    // a wall bends, it would go to and fro for ever.
    private const float LeastShareToGo = 0.02f;

    // In one step along the borders of the ground, since a wall can be bent.
    private const int MostSlides = 3;

    private readonly StepRules _steers = new();

    // Works out where somebody who is steered wants to go in this step, from the places before it.
    private void AdvanceSteered(EntityId steer, EntityId body)
    {
        try
        {
            var parameters = (Steer)_runner.Store.Get(steer, _schema.Rule).Parameters;
            if (CheckThatItCanBeMoved(parameters, body) is not null)
            {
                return;
            }
            SteerState renewed = _runner.Store.Get(steer, _schema.Movement!.Steer);
            (float direction, float given) = renewed.IsRenewed
                ? (renewed.Direction, renewed.Speed)
                : (parameters.Direction, parameters.Speed);
            float speed = GetMoveSpeed(steer, given, body);
            Vector3 wanted = new Vector3(MathF.Sin(direction), 0, MathF.Cos(direction)) * speed;
            int self = NeighborOf(body);
            int firstNeighbor = Neighbors.Count;
            if (!parameters.IgnoresOthers)
            {
                FindNeighbors(self, AvoidedWithin + InTheWay[self].Agent.Radius);
                if (_schema.Movement!.HasAvoidanceLayers)
                {
                    LeaveOutUnavoided(self, firstNeighbor);
                }
            }
            SetWantedVelocity(self, wanted);
            _walkers.Add(new Walker
            {
                Use = steer,
                Body = body,
                Place = _runner.Store.Get(body, _schema.Place),
                AgentType = Navigator is null
                    ? -1
                    : AgentTypes[_schema.Movement!.FindAgentType(_runner.View, body, _runner.Store.Get(body, _schema.Body))],
                Speed = speed,
                Wanted = wanted,
                IsSteered = true,
                ForcesItsWay = false,
                IgnoresOthers = parameters.IgnoresOthers,
                FirstNeighbor = firstNeighbor,
                NeighborCount = Neighbors.Count - firstNeighbor,
            });
        }
        catch (Exception error)
        {
            _runner.ReportFailure(SteerRule.Name, steer, error);
            if (_runner.ThrowsOnError)
            {
                throw;
            }
            _finishedWalks.Add((steer, WalkResult.Cancelled));
        }
    }

    internal Refusal? CheckThatItCanBeMoved(RuleParameters parameters, EntityId body)
    {
        if (parameters is not (Steer or Fling or Push or Lift or Jump))
        {
            return null;
        }
        int agentType = -1;
        string? problem = !_runner.Store.Has(body, _schema.Place) || !_runner.Store.TryGet(body, _schema.Body, out CylinderShape shape)
                ? "it stands nowhere"
            : Navigator is not null && (agentType = _schema.Movement!.FindAgentType(_runner.View, body, shape)) < 0 ? "no kind of walker is as large"
            : null;
        return problem is not null ? new Refusal(problem) { IsMistake = true }
            : parameters is Jump jump && Navigator?.CanStand(AgentTypes[agentType], jump.To, 0) == false
                ? NoLanding
            : null;
    }

    private static Vector3 FindSteeredWay(
        in AvoidanceAgent agent, ReadOnlySpan<AvoidanceAgent> others, Vector3 push, float speed, float seconds)
    {
        float most = Math.Max(speed, Math.Min(push.Length(), Avoidance.GetMostPushSpeed(agent, others)));
        return Avoidance.KeepOut(agent, others, Limit(agent.WantedVelocity + push, most), most, seconds);
    }

    // Whoever was put a little beside the ground may go backward to get onto it.
    private bool StandsStill(in Walker walker, Vector3 way, float seconds) =>
        Vector3.Dot(way with { Y = 0 }, walker.Wanted) < LeastShareToGo * walker.Wanted.LengthSquared() * seconds
        && (Navigator is null || Navigator.CanStand(walker.AgentType, walker.Place, 0));

    // Goes as far as the ground allows, and then along its borders with what is left of the way.
    private NavigationPlace Slide(int agentType, NavigationPlace place, Vector3 way)
    {
        Vector3 target = place.Position + way;
        if (Navigator is null)
        {
            return place with { Position = target };
        }
        place = Navigator.MoveAlong(agentType, place, target);
        Vector3 left = (target - place.Position) with { Y = 0 };
        for (int slide = 0; slide < MostSlides && left.Length() >= LeastPush; slide++)
        {
            Span<GroundEdge> edges = _edges.AsSpan(0, Navigator.FindEdges(agentType, place, AtBorder, _edges));
            NavigationPlace best = place;
            float farthest = LeastPush;
            float lost = 0;
            foreach (GroundEdge edge in edges)
            {
                Vector3 along = (edge.End - edge.Start) with { Y = 0 };
                if (along.LengthSquared() == 0)
                {
                    continue;
                }
                Vector3 part = along * (Vector3.Dot(left, along) / along.LengthSquared());
                NavigationPlace next = Navigator.MoveAlong(agentType, place, place.Position + part);
                float length = LengthAlongGround(next.Position - place.Position);
                if (length > farthest)
                {
                    farthest = length;
                    best = next;
                    lost = part.Length() - length;
                }
            }
            // Only what another border has cut off is left. What this one took away is lost, or it would go along a wall too fast.
            left = Vector3.Normalize(left) * Math.Max(0, lost);
            place = best;
        }
        return place;
    }
}

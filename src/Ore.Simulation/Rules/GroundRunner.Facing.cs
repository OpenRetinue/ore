// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Turns the bodies to what they are to face.</content>
internal sealed partial class GroundRunner
{
    // In metres along the ground. Somebody nearer than that is where the walker stands, and any small step would turn it round.
    private const float OnTheSpot = 0.1f;

    private readonly StepRules _faces = new();

    // The bodies that walk on after this step, and those that are turned although they walk.
    private readonly HashSet<EntityId> _walking = [];
    internal HashSet<EntityId> TurnedWalkers { get; } = [];

    private readonly List<EntityId> _finishedFaces = [];
    private readonly List<EntityId> _finishing = [];
    private readonly List<(EntityId Body, EntityId Face)> _faced = [];

    private void FindTurnedWalkers()
    {
        TurnedWalkers.Clear();
        foreach ((EntityId body, EntityId face) in _faces.Uses)
        {
            if (_runner.IsAwake(face) && FaceOf(face).TurnsWalkers)
            {
                TurnedWalkers.Add(body);
            }
        }
    }

    // All stand at their new places by now.
    private void TurnBodies()
    {
        _finishedFaces.Clear();
        _faced.Clear();
        if (_faces.Uses.Count == 0)
        {
            return;
        }
        _walking.Clear();
        foreach (EntityId walker in WalkingBodies.Keys)
        {
            _walking.Add(walker);
        }
        foreach ((EntityId owner, EntityId flight) in _runner.Flights.Uses)
        {
            if (_runner.IsAwake(flight))
            {
                _walking.Add(owner);
            }
        }
        foreach ((EntityId walk, _) in _finishedWalks)
        {
            _walking.Remove(_runner.OwnerOf(walk));
        }
        foreach ((EntityId body, EntityId face) in _faces.Uses)
        {
            Face what = FaceOf(face);
            if (!_runner.IsAwake(face) || (_walking.Contains(body) && !what.TurnsWalkers))
            {
                continue;
            }
            try
            {
                TurnBody(body, face, what);
            }
            catch (Exception error)
            {
                _runner.ReportFailure(FaceRule.Name, face, error);
                if (_runner.ThrowsOnError)
                {
                    throw;
                }
                _finishedFaces.Add(face);
            }
        }
    }

    private void TurnBody(EntityId body, EntityId face, Face what)
    {
        Vector3 position = _runner.Store.Get(body, _schema.Place).Position;
        if (!TryFindWayTo(what, position, out Vector3 direction, out bool isGone))
        {
            if (isGone)
            {
                _finishedFaces.Add(face);
            }
            return;
        }
        float before = _runner.Store.Get(body, _schema.Facing);
        float most = _schema.Movement!.GetTurnRate(_runner.View, body) / _runner.TicksPerSecond;
        float facing = Turning.Toward(before, direction, most, out bool isFacing);
        if (facing != before)
        {
            _runner.Store.Set(body, _schema.Facing, facing);
        }
        if (isFacing && !_runner.Store.Get(face, _schema.Movement.Face).HasFaced)
        {
            _runner.Store.Set(face, _schema.Movement.Face, new FaceState(HasFaced: true));
            _faced.Add((body, face));
        }
    }

    // Where a walker looks, or no direction for as it did.
    private Vector3 DirectionToFace(in Walker walker)
    {
        if (walker.Faces is not { } faces || !TryFindWayTo(faces, walker.Place.Position, out Vector3 direction, out _))
        {
            return walker.Wanted;
        }
        return faces.Facing is null && LengthAlongGround(direction) < OnTheSpot ? Vector3.Zero : direction;
    }

    // The direction in which a body at a position is to look, or false if whom it faces is not there now.
    private bool TryFindWayTo(Face what, Vector3 position, out Vector3 direction, out bool isGone)
    {
        (direction, isGone) = (default, false);
        if (what.Body is { } remembered)
        {
            if (!_runner.View.TryResolve(remembered, out EntityId other))
            {
                isGone = true;
                return false;
            }
            if (_runner.IsAway(other) || !_runner.Store.TryGet(other, _schema.Place, out NavigationPlace place))
            {
                return false;
            }
            direction = (HasHitboxesApart && TryGetHitboxApart(other, place.Position, out TargetShape apart) ? apart.Middle : place.Position) - position;
        }
        else
        {
            direction = what.Facing is { } angle
                ? new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle))
                : what.Place!.Value.Position - position;
        }
        direction = what.IsBackward ? -direction : direction;
        return true;
    }

    /// <summary>Finds the angle from the facing of a body to where it goes, from minus to plus half a turn, if it walks or is steered and something turns it to elsewhere.</summary>
    [NoAllocation]
    public bool TryGetWayAngle(EntityId body, out float radians)
    {
        radians = 0;
        Vector3 way = _runner.GetVelocity(body);
        if ((way.X == 0 && way.Z == 0) || _schema.Movement is null || !IsTurnedFromItsWay(body))
        {
            return false;
        }
        radians = Turning.Normalize(MathF.Atan2(way.X, way.Z) - _runner.Store.Get(body, _schema.Facing));
        return true;
    }

    private bool IsTurnedFromItsWay(EntityId body)
    {
        List<(EntityId Owner, EntityId Use)> faces = _faces.Uses;
        for (int index = _faces.FindFirst(body); index < faces.Count && faces[index].Owner == body; index++)
        {
            if (_runner.IsAwake(faces[index].Use) && FaceOf(faces[index].Use).TurnsWalkers)
            {
                return true;
            }
        }
        List<(EntityId Owner, EntityId Use)> walks = _walks.Uses;
        for (int index = _walks.FindFirst(body); index < walks.Count && walks[index].Owner == body; index++)
        {
            if (_runner.IsAwake(walks[index].Use) && ((Walk)_runner.Store.Get(walks[index].Use, _schema.Rule).Parameters).Faces is not null)
            {
                return true;
            }
        }
        return false;
    }

    internal Refusal? CheckThatItCanFace(RuleParameters parameters, EntityId body) =>
        parameters is Face && !_runner.Store.Has(body, _schema.Place) ? new Refusal("it stands nowhere") { IsMistake = true } : null;

    private Face FaceOf(EntityId use) => (Face)_runner.Store.Get(use, _schema.Rule).Parameters;

    internal void LandFaced(in RuleRequest request)
    {
        _runner.Landing.Begin(FaceRule.Name);
        _runner.Landing.AddTarget(request.Entity);
        _runner.TellWhoeverTakesPart(request.Entity, new Faced(request.Entity, request.Asker));
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Profiling;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>Finds who has crossed the edge of a volume in a step, and sorts these crossings into the order in which they land.</summary>
internal sealed class VolumeCrossings(RuleRunner runner, RuleSchema schema, VolumeRunner volumes)
{
    private const uint VolumeLayers = (1u << GroundRunner.VolumeLayer) | (1u << GroundRunner.LifelessVolumeLayer);

    // In metres. Whether a point is in a shape is only as exact as its numbers.
    private const float BesideWay = 0.01f;

    private readonly RuleRunner _runner = runner;
    private readonly RuleSchema _schema = schema;
    private readonly VolumeRunner _volumes = volumes;

    private readonly List<Crossing> _crossings = [];

    // Bodies that came to stand somewhere else after the bodies moved in this step, so nothing that moved has passed them.
    private readonly HashSet<EntityId> _arrived = [];

    // How the volumes have moved that did so since the bodies were last compared with them.
    private readonly Dictionary<EntityId, PlatformRunner.Shift> _movedVolumes = [];

    // The volumes that came or were turned on after the bodies moved in this step.
    private readonly HashSet<EntityId> _arrivedVolumes = [];

    // The volumes and the sleepers that are where they were not when the others were last compared.
    private readonly HashSet<EntityId> _newVolumes = [];
    private readonly HashSet<EntityId> _newSleepers = [];
    private readonly HashSet<EntityId> _compared = [];

    // Whether there has been a volume in this world in which whoever touches it is inside. Without one, only where somebody stands is looked at.
    private bool _countsBodies;

    /// <summary>Whether crossings were found that have not all landed.</summary>
    public bool HasAny => _crossings.Count > 0;

    public void NoteNewVolume(EntityId volume)
    {
        _newVolumes.Add(volume);
        _countsBodies = _countsBodies || (_runner.Store.TryGet(volume, _schema.Volume, out VolumeState state) && state.IsByBody);
    }

    public void NoteNewSleeper(EntityId who) => _newSleepers.Add(who);

    public void NoteArrivedVolume(EntityId volume) => _arrivedVolumes.Add(volume);

    public void NoteArrived(EntityId body) => _arrived.Add(body);

    public void NoteMoved(EntityId volume, Vector3 from, Vector3 to, float turn) =>
        _movedVolumes[volume] = _movedVolumes.TryGetValue(volume, out PlatformRunner.Shift moved)
            ? new(moved.From, to, moved.Turn + turn)
            : new(from, to, turn);

    public void Clear() => _crossings.Clear();

    /// <summary>Compares everybody with every volume near them, and gives the crossings in order until <see cref="Clear"/>.</summary>
    // Which of them may have changed costs more to know than to look.
    public List<Crossing> Find()
    {
        // Whoever are fewer look for the others.
        if (_runner.Store.With(_schema.Volume).Count < _runner.Store.With(_schema.Place).Count)
        {
            FindCrossingsOf(_schema.Volume);
        }
        else
        {
            // They move with their carriers, so they are in no index.
            FindCrossingsOf(_schema.CarriedBy);
            FindCrossingsOfMoved();
            FindCrossingsOfThoseInside();
            FindCrossingsOfBodies();
        }
        FindCrossingsOfSleepers();
        _runner.MovedFrom.Clear();
        _movedVolumes.Clear();
        _arrived.Clear();
        _arrivedVolumes.Clear();
        _runner.BodiesHaveMoved = false;
        _crossings.Sort(Crossing.Compare);
        return _crossings;
    }

    /// <summary>How a volume has moved in this step.</summary>
    public PlatformRunner.Shift GetShift(EntityId volume, in Volume state) =>
        _arrivedVolumes.Contains(volume) ? default
            : _movedVolumes.TryGetValue(volume, out PlatformRunner.Shift shift) ? shift
            : _runner.MovedFrom.TryGetValue(state.Carrier, out Vector3 from) ? new(from, state.Position, Turn: 0) : default;

    private void FindCrossingsOf(StateKind volumes)
    {
        float farthest = -1;
        foreach (EntityId volume in _runner.Store.With(volumes))
        {
            if (_volumes.TryGetWorking(volume, out Volume state))
            {
                farthest = farthest < 0 ? _runner.GetFarthestMove() : farthest;
                FindCrossings(volume, state, farthest);
            }
        }
    }

    private void FindCrossingsOfMoved()
    {
        float farthest = -1;
        foreach ((EntityId volume, _) in _movedVolumes)
        {
            if (_runner.Exists(volume) && _volumes.TryGetWorking(volume, out Volume state))
            {
                farthest = farthest < 0 ? _runner.GetFarthestMove() : farthest;
                FindCrossings(volume, state, farthest);
            }
        }
    }

    // The volume may have become smaller, so that they are not found near it.
    private void FindCrossingsOfThoseInside()
    {
        foreach ((EntityId volume, HashSet<EntityId> inside) in _volumes.Inside)
        {
            if (_volumes.TryGetWorking(volume, out Volume state) && state.Carrier == default && !_movedVolumes.ContainsKey(volume))
            {
                foreach (EntityId who in inside)
                {
                    FindCrossings(who, volume, state, moved: default, isNew: _arrivedVolumes.Contains(volume));
                }
            }
        }
    }

    private void FindCrossingsOfBodies()
    {
        BroadPhase index = _runner.OnGround.Bodies;
        foreach (EntityId who in _runner.Store.With(_schema.Place))
        {
            if (!_runner.Exists(who) || _runner.IsAway(who))
            {
                continue;
            }
            Vector3 end = _runner.Store.Get(who, _schema.Place).Position;
            Vector3 start = _runner.MovedFrom.GetValueOrDefault(who, end);
            foreach (BroadPhaseHit near in index.SweepBox(BoundsOf(who, start, end), Vector3.Zero, VolumeLayers, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
            {
                EntityId volume = new(near.Key);
                if (!_volumes.IsInside(who, volume) && !_movedVolumes.ContainsKey(volume) && _volumes.TryGetWorking(volume, out Volume state))
                {
                    FindCrossings(who, volume, state, moved: default, isNew: _arrivedVolumes.Contains(volume));
                }
            }
        }
    }

    /// <summary>What a body reaches where it stands, as far as volumes count it.</summary>
    public BoundingBox BoundsOf(EntityId who)
    {
        Vector3 at = _runner.Store.Get(who, _schema.Place).Position;
        return BoundsOf(who, at, at);
    }

    private BoundingBox BoundsOf(EntityId who, Vector3 start, Vector3 end)
    {
        (Vector3 least, Vector3 most) = (Vector3.Min(start, end) - new Vector3(BesideWay), Vector3.Max(start, end) + new Vector3(BesideWay));
        if (_countsBodies)
        {
            CylinderShape body = _runner.Store.Get(who, _schema.Body);
            least -= new Vector3(body.Radius, 0, body.Radius);
            most += new Vector3(body.Radius, body.Height, body.Radius);
        }
        return new(least, most);
    }

    // A sleeper stays where they are until they are put elsewhere, so they are compared only once with each volume that comes to be there. One that somebody carries passes them by.
    private void FindCrossingsOfSleepers()
    {
        BroadPhase index = _runner.OnGround.Bodies;
        foreach (EntityId volume in _newVolumes)
        {
            if (_runner.Store.Has(volume, _schema.Volume) && _volumes.TryGetWorking(volume, out Volume state) && state.Carrier == default)
            {
                foreach (BroadPhaseHit near in index.SweepBox(state.Shape.GetBounds(state.Position), Vector3.Zero, 1u << GroundRunner.SleeperLayer, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
                {
                    FindCrossings(new(near.Key), volume, state, moved: default, isNew: true);
                }
            }
        }
        _newVolumes.Clear();
        foreach (EntityId who in _newSleepers)
        {
            if (_runner.Store.Has(who, _schema.StaysInVolumes) && _runner.Store.TryGet(who, _schema.Place, out NavigationPlace place))
            {
                foreach (BroadPhaseHit near in index.SweepBox(BoundsOf(who, place.Position, place.Position), Vector3.Zero, VolumeLayers, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
                {
                    EntityId volume = new(near.Key);
                    if (_volumes.TryGetWorking(volume, out Volume state))
                    {
                        FindCrossings(who, volume, state, moved: default, isNew: true);
                    }
                }
            }
        }
        _newSleepers.Clear();
    }

    private void FindCrossings(EntityId volume, in Volume state, float farthest)
    {
        _compared.Clear();
        // Nothing has passed one that was not there yet.
        bool isNew = _arrivedVolumes.Contains(volume);
        PlatformRunner.Shift moved = GetShift(volume, state);
        farthest += Vector3.Distance(moved.From, moved.To) + (Math.Abs(moved.Turn) * state.Shape.Size.Length());
        // The index has the bodies where they are now.
        BoundingBox bounds = state.Shape.GetBounds(state.Position);
        BoundingBox reach = new(bounds.Min - new Vector3(farthest), bounds.Max + new Vector3(farthest));
        foreach (BroadPhaseHit near in _runner.OnGround.Bodies.SweepBox(reach, Vector3.Zero, 1u << GroundRunner.BodyLayer, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
        {
            EntityId who = new(near.Key);
            _compared.Add(who);
            FindCrossings(who, volume, state, moved, isNew);
        }
        if (_volumes.TryGetInside(volume, out HashSet<EntityId>? inside))
        {
            // The volume may have become smaller.
            foreach (EntityId who in inside)
            {
                if (!_compared.Contains(who))
                {
                    FindCrossings(who, volume, state, moved, isNew);
                }
            }
        }
    }

    private void FindCrossings(EntityId who, EntityId volume, in Volume state, in PlatformRunner.Shift moved, bool isNew)
    {
        Vector3 end = _runner.Store.Get(who, _schema.Place).Position;
        Vector3 start = isNew ? end : _runner.MovedFrom.GetValueOrDefault(who, end);
        float length = Vector3.Distance(start, end);
        // Its way as seen from the volume.
        start = who == state.Carrier ? end : _arrived.Contains(who) ? start : moved.Apply(start);
        bool wasInside = _volumes.IsInside(who, volume);
        CylinderShape body = state.IsByBody ? _runner.Store.Get(who, _schema.Body) : default;
        bool isInside = state.Holds(body, end);
        SweepHit hit = default;
        bool touches = start != end && state.Sweep(body, start, end - start, out hit);
        if (!wasInside && !isInside && !touches)
        {
            return;
        }
        if (!_volumes.IsCounted(who, volume))
        {
            if (wasInside)
            {
                _crossings.Add(new(who, volume, 0, 0, LeftVolumeReason.NotCounted));
            }
            return;
        }
        bool passes = hit.ExitFraction > hit.EnterFraction;
        if (!wasInside && (isInside || passes))
        {
            float part = touches ? hit.EnterFraction : start != end ? 1 : 0;
            _crossings.Add(new(who, volume, part * length, part, null));
        }
        if (!isInside && (wasInside || passes))
        {
            float part = touches ? hit.ExitFraction : 0;
            _crossings.Add(new(who, volume, part * length, part, LeftVolumeReason.Outside));
        }
    }

    /// <param name="Who">The body.</param>
    /// <param name="Volume">The volume.</param>
    /// <param name="Distance">How far along its way, in metres. For somebody who stands it is 0, and a volume passes them.</param>
    /// <param name="Part">After which part of the step.</param>
    /// <param name="Reason">Why it leaves, or null if it enters.</param>
    internal readonly record struct Crossing(EntityId Who, EntityId Volume, float Distance, float Part, LeftVolumeReason? Reason)
    {
        public static readonly Comparison<Crossing> Compare = (left, right) =>
        {
            int order = left.Distance.CompareTo(right.Distance);
            order = order != 0 ? order : left.Who.Serial.CompareTo(right.Who.Serial);
            order = order != 0 ? order : left.Part.CompareTo(right.Part);
            order = order != 0 ? order : (left.Reason is null).CompareTo(right.Reason is null);
            return order != 0 ? order : left.Volume.Serial.CompareTo(right.Volume.Serial);
        };
    }
}

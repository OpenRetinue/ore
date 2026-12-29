// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <content>Brings whoever loses the ground of a stop to the ground beside it, such as when a lift leaves or a bridge breaks, and whoever arrives at the edge of a deck onto
/// its ground.</content>
internal sealed partial class GroundRunner
{
    // The ground of a stop reaches beyond its volume, to where walkers can stand on the landing.
    private const float MetersBesideStop = 1;
    // From the edge of the volume, with room for those who stand there.
    private const float MetersToLanding = 3;
    // Whoever stands on the edge itself can be beside the volume by a rounding.
    private const float MetersOfEdge = 0.01f;
    // In metres per second, as somebody steps aside.
    private const float SpeedOntoGround = 2;

    private readonly GroundWithDecks? _decks;
    private readonly Dictionary<ulong, (EntityId Owner, BoundingBox Bounds)> _stopsOpened = [];
    private readonly List<BoundingBox> _stopsArrivedAt = [];
    private readonly List<(EntityId Entity, float Within)> _toSetDown = [];
    private readonly List<(EntityId Entity, float Within)> _nearClosing = [];
    // Of those near a stop that closes, whoever closes the ground below itself.
    private readonly List<EntityId> _closersNearStops = [];
    // After a load the stops are only found again.
    private bool _knowsStops;

    private void NoteOpened(ulong key, EntityId owner)
    {
        if (_runner.Store.Has(owner, _schema.Volume))
        {
            Volume volume = _runner.Volumes.VolumeOf(owner);
            BoundingBox stop = volume.Shape.GetBounds(volume.Position);
            if (!_stopsOpened.ContainsKey(key))
            {
                _decks?.NoteStop(key, owner);
                if (_knowsStops)
                {
                    _stopsArrivedAt.Add(stop);
                }
            }
            _stopsOpened[key] = (owner, stop);
        }
    }

    /// <summary>Makes the ground of the decks that can be made now, between steps, after a load or once ground was added.</summary>
    internal void MakeDecks()
    {
        foreach ((ulong key, (EntityId owner, _)) in _stopsOpened)
        {
            if (_runner.Store.Has(owner, _schema.Volume))
            {
                _decks?.NoteStop(key, owner);
            }
        }
        _decks?.MakeDecks();
    }

    internal void ForgetDeck(EntityId platform) => _decks?.Forget(platform);

    // Asked while the ground is still open, so that whoever stands beside it without ground for another reason is left alone.
    private void FindOnClosingGround()
    {
        _knowsStops = true;
        _nearClosing.Clear();
        _closersNearStops.Clear();
        foreach ((ulong key, (_, BoundingBox stop)) in _stopsOpened)
        {
            if (_toOpen.Contains(key))
            {
                continue;
            }
            _stopsOpened.Remove(key);
            if (Navigator is null)
            {
                continue;
            }
            float within = HalfAcross(stop) + MetersToLanding;
            Vector3 beside = new(MetersBesideStop);
            foreach (BroadPhaseHit hit in Bodies.SweepBox(
                new(stop.Min - beside, stop.Max + beside), Vector3.Zero, (1u << BodyLayer) | (1u << ItemLayer), BroadPhaseOrder.None))
            {
                EntityId entity = new(hit.Key);
                _nearClosing.Add((entity, within));
                if (_toClose.ContainsKey(entity))
                {
                    _closersNearStops.Add(entity);
                }
            }
        }
        SetGroundOfClosers(closed: false);
        try
        {
            foreach ((EntityId entity, float within) in _nearClosing)
            {
                try
                {
                    if (!_runner.Platforms.Rides(entity) && HasGround(entity))
                    {
                        _toSetDown.Add((entity, within));
                    }
                }
                catch (Exception error)
                {
                    ReportFailedMove(error);
                }
            }
        }
        finally
        {
            SetGroundOfClosers(closed: true);
        }
    }

    // Two that stand close together close the ground below each other too, so all of them are opened for the question who has ground.
    private void SetGroundOfClosers(bool closed)
    {
        foreach (EntityId closer in _closersNearStops)
        {
            _closed.SetOwnGround(closer, closed);
        }
    }

    // Walkers keep away from an open side of a deck, and that can be the side where somebody came aboard at the other stop.
    private void FindBesideOpenedGround()
    {
        foreach (BoundingBox stop in _stopsArrivedAt)
        {
            if (Navigator is null)
            {
                continue;
            }
            foreach (BroadPhaseHit hit in Bodies.SweepBox(stop, Vector3.Zero, 1u << BodyLayer, BroadPhaseOrder.None))
            {
                EntityId entity = new(hit.Key);
                Vector3 at = _runner.Store.Get(entity, _schema.Place).Position;
                // Whoever closes the ground is no walker, and may stand at the edge.
                if (!_toClose.ContainsKey(entity) && Vector3.Distance(Vector3.Clamp(at, stop.Min, stop.Max), at) <= MetersOfEdge && !_runner.Platforms.Rides(entity))
                {
                    _toSetDown.Add((entity, HalfAcross(stop)));
                }
            }
        }
        _stopsArrivedAt.Clear();
    }

    private static float HalfAcross(in BoundingBox stop) => new Vector2(stop.Max.X - stop.Min.X, stop.Max.Z - stop.Min.Z).Length() / 2;

    private void SetDownOnOpenGround()
    {
        FindBesideOpenedGround();
        KeepThoseWithoutGround();
        // Whoever is near two stops is in it twice.
        _toSetDown.Sort(static (left, right) => (left.Entity.Serial, left.Within).CompareTo((right.Entity.Serial, right.Within)));
        EntityId last = default;
        foreach ((EntityId entity, float within) in _toSetDown)
        {
            try
            {
                if (entity != last && TrySetDownOnOpenGround(entity, within))
                {
                    last = entity;
                }
            }
            catch (Exception error)
            {
                ReportFailedMove(error);
            }
        }
        _toSetDown.Clear();
    }

    private void KeepThoseWithoutGround()
    {
        SetGroundOfClosers(closed: false);
        try
        {
            int kept = 0;
            for (int index = 0; index < _toSetDown.Count; index++)
            {
                try
                {
                    if (!HasGround(_toSetDown[index].Entity))
                    {
                        _toSetDown[kept++] = _toSetDown[index];
                    }
                }
                catch (Exception error)
                {
                    ReportFailedMove(error);
                }
            }
            _toSetDown.RemoveRange(kept, _toSetDown.Count - kept);
        }
        finally
        {
            SetGroundOfClosers(closed: true);
        }
    }

    private bool TrySetDownOnOpenGround(EntityId entity, float within)
    {
        if (_runner.Store.TryGet(entity, _schema.Ground, out NavigationPlace lies))
        {
            if (!TryFindOpenGround(AgentTypeOfItems, null, lies, within, out NavigationPlace open))
            {
                return false;
            }
            _runner.Store.Set(entity, _schema.Ground, open);
            _runner.UpdateItemIndex(entity);
            return true;
        }
        NavigationPlace stands = _runner.Store.Get(entity, _schema.Place);
        // A flight is not cut short, and may lead back to the ground.
        if (_runner.TryFindFlight(entity, out _) || IsBesideGround(entity, stands))
        {
            _runner.Store.Set(entity, _schema.BesideGround);
            return true;
        }
        if (!TryFindRoom(entity, stands, within, out NavigationPlace room))
        {
            return false;
        }
        SetDown(entity, room, facing: null);
        _runner.Falls.Carry(entity, new(stands.Position, room.Position, 0));
        return true;
    }

    // Whoever closes the ground is no walker. On closed ground a wall can be between, and beyond the edge of a deck there is none.
    private bool IsBesideGround(EntityId body, in NavigationPlace stands) =>
        !_toClose.ContainsKey(body)
        && TryFindAgentType(body, out int agentType)
        && Navigator!.TryFindNearestGround(agentType, stands, MetersBesideStop, out NavigationPlace nearest)
        && (!Navigator.TryLocate(agentType, stands, out _) || LengthAlongGround(Navigator.MoveAlong(agentType, stands, nearest.Position).Position - nearest.Position) < LeastPush);

    // Whatever else moves those who have lost their ground, for some steps they go to the nearest of it.
    private void StepOntoGround()
    {
        if (_runner.Store.With(_schema.BesideGround).Count == 0)
        {
            return;
        }
        List<EntityId> beside = _runner.RentList();
        foreach (EntityId body in _runner.Store.With(_schema.BesideGround))
        {
            beside.Add(body);
        }
        foreach (EntityId body in beside)
        {
            try
            {
                if (!_runner.IsAway(body))
                {
                    StepOntoGround(body);
                }
            }
            catch (Exception error)
            {
                ReportFailedMove(error);
            }
        }
        _runner.ReturnList(beside);
    }

    private void StepOntoGround(EntityId body)
    {
        if (_runner.TryFindFlight(body, out _))
        {
            return;
        }
        NavigationPlace stands = _runner.Store.Get(body, _schema.Place);
        NavigationPlace to = stands;
        if (Navigator is not null && !_runner.Platforms.Rides(body) && TryFindAgentType(body, out int agentType)
            && !(WalkingBodies.ContainsKey(body) && Navigator.CanStand(agentType, stands, 0))
            && Navigator.TryFindNearestGround(agentType, stands, MetersBesideStop, out NavigationPlace nearest))
        {
            to = TryFindRoom(body, nearest, MetersBesideStop, out NavigationPlace free) ? free : nearest;
        }
        Vector3 way = to.Position - stands.Position;
        if (LengthAlongGround(way) < LeastMissed)
        {
            _runner.Store.Clear(body, _schema.BesideGround);
            LetBeParted(body);
            return;
        }
        float share = Math.Min(1, SpeedOntoGround / (_runner.TicksPerSecond * LengthAlongGround(way)));
        NavigationPlace next = share == 1 ? to : new(stands.Position + (way * share));
        _moves.Add(new(body, next, _runner.Store.Get(body, _schema.Facing), way * share * _runner.TicksPerSecond, Vector3.Zero, IsPushed: true));
        _runner.Falls.Carry(body, new(stands.Position, next.Position, 0));
    }

    private int AgentTypeOfItems => _schema.Movement?.FindSmallestAgentType(0, 0) is >= 0 and int smallest ? AgentTypes[smallest] : -1;

    private bool HasGround(EntityId entity)
    {
        int agentType;
        if (_runner.Store.TryGet(entity, _schema.Place, out NavigationPlace place))
        {
            return TryFindAgentType(entity, out agentType) && Navigator!.CanStand(agentType, place, 0);
        }
        agentType = AgentTypeOfItems;
        return agentType >= 0 && _runner.Store.TryGet(entity, _schema.Ground, out place) && Navigator!.CanStand(agentType, place, 0);
    }
}

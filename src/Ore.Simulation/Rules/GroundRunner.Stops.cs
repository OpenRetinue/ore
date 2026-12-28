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

    private readonly GroundWithDecks? _decks;
    private readonly Dictionary<ulong, (EntityId Owner, BoundingBox Bounds)> _stopsOpened = [];
    private readonly List<BoundingBox> _stopsArrivedAt = [];
    private readonly List<(EntityId Entity, float Within)> _toSetDown = [];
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
                try
                {
                    if (!_runner.Platforms.Rides(entity) && !_runner.TryFindFlight(entity, out _) && HasGround(entity))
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
                if (Vector3.Distance(Vector3.Clamp(at, stop.Min, stop.Max), at) <= MetersOfEdge && !_runner.Platforms.Rides(entity) && !_runner.TryFindFlight(entity, out _))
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
        // Whoever is near two stops is in it twice.
        _toSetDown.Sort(static (left, right) => (left.Entity.Serial, left.Within).CompareTo((right.Entity.Serial, right.Within)));
        foreach ((EntityId entity, float within) in _toSetDown)
        {
            try
            {
                SetDownOnOpenGround(entity, within);
            }
            catch (Exception error)
            {
                ReportFailedMove(error);
            }
        }
        _toSetDown.Clear();
    }

    private void SetDownOnOpenGround(EntityId entity, float within)
    {
        if (HasGround(entity))
        {
            return;
        }
        if (_runner.Store.TryGet(entity, _schema.Ground, out NavigationPlace lies))
        {
            if (TryFindOpenGround(AgentTypeOfItems, null, lies, within, out NavigationPlace open))
            {
                _runner.Store.Set(entity, _schema.Ground, open);
                _runner.UpdateItemIndex(entity);
            }
            return;
        }
        NavigationPlace stands = _runner.Store.Get(entity, _schema.Place);
        if (TryFindRoom(entity, stands, within, out NavigationPlace room))
        {
            SetDown(entity, room, facing: null);
            _runner.Falls.Carry(entity, new(stands.Position, room.Position, 0));
        }
    }

    private int AgentTypeOfItems => _schema.Movement?.FindSmallestAgentType(0, 0) is >= 0 and int smallest ? AgentTypes[smallest] : -1;

    private bool HasGround(EntityId entity)
    {
        // Whoever closes the ground stands on it.
        if (_toClose.ContainsKey(entity))
        {
            return true;
        }
        int agentType;
        if (_runner.Store.TryGet(entity, _schema.Place, out NavigationPlace place))
        {
            return TryFindAgentType(entity, out agentType) && Navigator!.CanStand(agentType, place, 0);
        }
        agentType = AgentTypeOfItems;
        return agentType >= 0 && _runner.Store.TryGet(entity, _schema.Ground, out place) && Navigator!.CanStand(agentType, place, 0);
    }
}

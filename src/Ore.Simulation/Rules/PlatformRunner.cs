// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>Moves platforms and all that rides on them. The links are there only during a ride.</summary>
internal sealed class PlatformRunner(RuleRunner runner, RuleSchema schema)
{
    private const uint RiderLayers = (1u << GroundRunner.BodyLayer) | (1u << GroundRunner.SleeperLayer)
        | (1u << GroundRunner.VolumeLayer) | (1u << GroundRunner.LifelessVolumeLayer) | (1u << GroundRunner.ItemLayer) | (1u << GroundRunner.SleepingThingLayer);

    // Ground of a navigator can lie as much above what somebody stands on.
    private const float MostMetersAbove = 0.1f;

    private readonly RuleRunner _runner = runner;
    private readonly RuleSchema _schema = schema;

    // Those that are asked to be told, by the slot of the request.
    private readonly List<RideNews> _news = [];
    private readonly List<(EntityId Platform, Volume Deck)> _near = [];
    private int _untold;

    /// <summary>Whether a platform has left or arrived since what blocks was last compared, so that the ground of its stop and of its deck is still that of before.</summary>
    public bool HasLeftOrArrived { get; set; }

    /// <summary>Whether there is a platform at all, also one at rest.</summary>
    public bool IsAny => _runner.Store.With(_schema.Platform).Count > 0;

    private bool IsAnyOnTheWay => _runner.Store.With(_schema.OnTheWay).Count > 0;

    public bool Rides(EntityId entity) => TryGetPlatform(entity, out _);

    public bool TryGetPlatform(EntityId rider, out EntityId platform)
    {
        platform = default;
        return IsAnyOnTheWay && _runner.Store.TryGetTarget(rider, _schema.RidesOn, out platform);
    }

    /// <summary>A place where a body is or comes to, marked as one on the deck if a platform carries the body, and otherwise as one of the world.</summary>
    public NavigationPlace OnDeckOf(EntityId body, in NavigationPlace place) =>
        TryGetPlatform(body, out EntityId platform) ? place with { Region = KeptPlace.RegionOf(platform) } : KeptPlace.OffDecks(place);

    /// <summary>A place marked with the ground where it lies if nothing tells that, such as for a click. A search around it then stays on that ground.</summary>
    public NavigationPlace OnGroundAt(in NavigationPlace place) =>
        place.Region is null && IsAnyOnTheWay ? place with { Region = KeptPlace.RegionOf(FindPlatformAt(place.Position)) } : place;

    /// <summary>A point in the air near a body, marked as one on the deck that carries the body if that is below the point, however high the point is.</summary>
    public NavigationPlace AboveDeckOf(EntityId body, Vector3 point) =>
        TryGetPlatform(body, out EntityId platform) && IsOver(point, platform) ? new(point, KeptPlace.RegionOf(platform)) : new(point);

    /// <summary>Finds the highest ground that is not above a point where a body is in the air, on the deck that carries the body, or else in the world and on all decks on their way. Ground
    /// just above the point counts only if there is none below.</summary>
    public bool TryFindGroundBelow(EntityId body, int agentType, Vector3 point, out NavigationPlace ground)
    {
        NavigationPlace start = AboveDeckOf(body, point);
        bool isFound = TryFindGroundFrom(InWorld(start), agentType, out ground);
        if (start.Region is not null || !IsAnyOnTheWay)
        {
            return isFound;
        }
        foreach (EntityId platform in _runner.Store.With(_schema.OnTheWay))
        {
            if (IsOver(point, platform)
                && TryFindGroundFrom(new(point, KeptPlace.RegionOf(platform)), agentType, out NavigationPlace deck)
                && (!isFound || (!IsAbove(deck, point) && (IsAbove(ground, point) || deck.Position.Y > ground.Position.Y))))
            {
                (isFound, ground) = (true, deck);
            }
        }
        return isFound;
    }

    // A navigator also takes ground about a step above the point, so it is asked again from lower until that is out of its reach.
    private bool TryFindGroundFrom(NavigationPlace start, int agentType, out NavigationPlace ground)
    {
        INavigator navigator = _runner.OnGround.Navigator!;
        Vector3 point = start.Position;
        float depth = _schema.Movement!.MostMetersToFall;
        bool isFound = navigator.TryFindGroundBelow(agentType, start, depth, out ground);
        NavigationPlace lower = ground;
        while (isFound && IsAbove(lower, point))
        {
            Vector3 next = start.Position with { Y = (2 * start.Position.Y) - lower.Position.Y };
            depth -= start.Position.Y - next.Y;
            start = start with { Position = next };
            if (depth < 0 || !navigator.TryFindGroundBelow(agentType, start, depth, out lower))
            {
                return true;
            }
        }
        ground = lower;
        return isFound;
    }

    public static bool IsAbove(in NavigationPlace ground, Vector3 point) => ground.Position.Y > point.Y + MostMetersAbove;

    /// <summary>The platform on the way on whose deck a point is, or the default.</summary>
    public EntityId FindPlatformAt(Vector3 point)
    {
        EntityId found = default;
        foreach (EntityId platform in _runner.Store.With(_schema.OnTheWay))
        {
            found = IsAt(point, platform) ? platform : found;
        }
        return found;
    }

    // However high the point is.
    private bool IsOver(Vector3 point, EntityId platform) => IsAt(point with { Y = _runner.Volumes.VolumeOf(platform).Position.Y }, platform);

    private bool IsAt(Vector3 point, EntityId platform) => _runner.Volumes.VolumeOf(platform) is var deck && deck.Shape.Contains(deck.Position, point);

    /// <summary>Keeps a place on the platform where it lies, also one at rest, or else in the world.</summary>
    public KeptPlace Keep(in NavigationPlace place)
    {
        if (!IsAny)
        {
            return new(place);
        }
        FindNear(place.Position, 0);
        return KeepNear(place);
    }

    /// <summary>Keeps a goal of a walker. For a rider the position alone counts, since the goal can be from before the ride.</summary>
    public KeptPlace KeepGoal(EntityId walker, in NavigationPlace goal) => Keep(Rides(walker) ? goal with { Region = null } : goal);

    /// <summary>Keeps all goals of a walker as <see cref="KeepGoal"/> does each, and tells whether one of them is on a platform. It looks at each platform only once.</summary>
    public bool TryKeepGoals(EntityId walker, IReadOnlyList<NavigationPlace> goals, List<KeptPlace> kept)
    {
        Vector3 first = goals[0].Position;
        float farthest = 0;
        for (int index = 1; index < goals.Count; index++)
        {
            farthest = Math.Max(farthest, Vector3.Distance(first, goals[index].Position));
        }
        FindNear(first, farthest);
        bool rides = Rides(walker);
        bool isAnyOnPlatform = false;
        for (int index = 0; index < goals.Count; index++)
        {
            KeptPlace goal = KeepNear(rides ? goals[index] with { Region = null } : goals[index]);
            isAnyOnPlatform |= goal.Platform != default;
            kept.Add(goal);
        }
        return isAnyOnPlatform;
    }

    private void FindNear(Vector3 middle, float radius)
    {
        _near.Clear();
        foreach (EntityId platform in _runner.Store.With(_schema.Platform))
        {
            Volume deck = _runner.Volumes.VolumeOf(platform);
            if (_runner.Exists(platform) && Vector3.Distance(deck.Position, middle) <= radius + (deck.Shape.Size.Length() / 2) + ShapeSweep.Tolerance)
            {
                _near.Add((platform, deck));
            }
        }
    }

    // A place that is known not to be on a deck on the way can still be on one at rest, whose ground is part of the world.
    private KeptPlace KeepNear(in NavigationPlace place)
    {
        if (KeptPlace.PlatformOf(place.Region) is var marked && marked != default && IsOnTheWay(marked))
        {
            return new(marked, FrameOf(marked).ToDeck(place.Position));
        }
        KeptPlace kept = new(place);
        foreach ((EntityId platform, Volume deck) in _near)
        {
            if (deck.Shape.Contains(deck.Position, place.Position) && (place.Region is null || !IsOnTheWay(platform)))
            {
                kept = new(platform, PlatformFrame.Of(deck).ToDeck(place.Position));
            }
        }
        return kept;
    }

    /// <summary>What marks the places on a platform while it is on the way, so that questions about them are about the deck.</summary>
    public NavigationRegion? RegionOf(EntityId platform) => IsOnTheWay(platform) ? KeptPlace.RegionOf(platform) : null;

    /// <summary>A place that is one of the world if nothing else is known of it, marked so while a platform could come to be there.</summary>
    public NavigationPlace InWorld(in NavigationPlace place) => place.Region is null && IsAnyOnTheWay ? place with { Region = KeptPlace.RegionOf(default) } : place;

    /// <summary>Whether no ride keeps two apart.</summary>
    public bool AreOnSameGround(EntityId one, EntityId other)
    {
        TryGetPlatform(one, out EntityId below);
        TryGetPlatform(other, out EntityId belowOther);
        return below == belowOther && (below == default || _runner.OnGround.HasGroundOnDeck(below));
    }

    public bool IsOnTheWay(EntityId platform) => _runner.Store.Has(platform, _schema.OnTheWay);

    /// <summary>Where a platform is now.</summary>
    public PlatformFrame FrameOf(EntityId platform) => PlatformFrame.Of(_runner.Volumes.VolumeOf(platform));

    /// <summary>The frame of the ground where a place is, whether that is a deck or the world.</summary>
    public PlatformFrame FrameOf(in NavigationPlace place) => KeptPlace.PlatformOf(place.Region) is var platform && platform != default ? FrameOf(platform) : default;

    /// <summary>How fast the deck moves below a rider, in metres per second.</summary>
    public Vector3 GetVelocityBelow(EntityId rider)
    {
        if (!TryGetPlatform(rider, out EntityId platform))
        {
            return _runner.Store.TryGet(rider, _schema.VelocityAtArrival, out Vector3 velocity) ? velocity : Vector3.Zero;
        }
        return GetVelocityOn(platform, rider);
    }

    /// <summary>Forgets how fast platforms were that arrived in the last step.</summary>
    [NoAllocation]
    public void BeginStep()
    {
        if (_runner.Store.With(_schema.VelocityAtArrival).Count == 0)
        {
            return;
        }
        List<EntityId> arrived = _runner.RentList();
        foreach (EntityId rider in _runner.Store.With(_schema.VelocityAtArrival))
        {
            arrived.Add(rider);
        }
        foreach (EntityId rider in arrived)
        {
            _runner.Store.Clear(rider, _schema.VelocityAtArrival);
        }
        _runner.ReturnList(arrived);
    }

    // Where it last carried them, since they can be elsewhere by now.
    private Vector3 GetVelocityOn(EntityId platform, EntityId rider, long leastStepsInTheAir = 0)
    {
        // One that was not moved in the last step stands still, and it has not yet moved while others ask early in this one.
        if (_runner.IsLeftByDeck(rider, leastStepsInTheAir) || !_runner.Store.TryGet(rider, _schema.Place, out NavigationPlace place)
            || !_runner.Store.TryGet(platform, _schema.PlatformStep, out PlatformStep last) || last.Tick < _runner.Tick - 1)
        {
            return Vector3.Zero;
        }
        PlatformFrame now = FrameOf(platform);
        Vector3 offset = _runner.Store.TryGet(rider, _schema.PlaceOnDeck, out PlaceOnDeck kept) ? kept.Offset : now.ToDeck(place.Position);
        return (now.ToWorld(offset) - last.Before.ToWorld(offset)) * _runner.TicksPerSecond;
    }

    public void FindRiders(EntityId platform, List<EntityId> found)
    {
        found.Clear();
        List<EntityId> riders = _runner.ListSources(platform, _schema.RidesOn);
        found.AddRange(riders);
        _runner.ReturnList(riders);
    }

    [NoAllocation]
    public void Move(in PlatformMoved moved)
    {
        HasLeftOrArrived |= moved.HasLeft || moved.HasArrived;
        if (moved.HasLeft)
        {
            _runner.Store.Set(moved.Platform, _schema.OnTheWay);
            _runner.Store.Set(moved.Platform, _schema.Platform);
            BoardAll(moved.Platform);
        }
        Shift shift = new(moved.Before.Position, moved.After.Position, moved.After.Shape.Facing - moved.Before.Shape.Facing);
        var before = PlatformFrame.Of(moved.Before);
        var after = PlatformFrame.Of(moved.After);
        // It can move twice in the step in which it leaves.
        if (!_runner.Store.TryGet(moved.Platform, _schema.PlatformStep, out PlatformStep last) || last.Tick != _runner.Tick)
        {
            _runner.Store.Set(moved.Platform, _schema.PlatformStep, new(before, _runner.Tick));
        }
        List<EntityId> riders = _runner.ListSources(moved.Platform, _schema.RidesOn);
        _runner.Volumes.MoveVolume(moved.Platform, moved.After.Position, shift.Turn);
        _runner.OnGround.MoveSolidGroundOf(moved.Platform);
        foreach (EntityId rider in riders)
        {
            Carry(rider, before, after, shift);
            if (shift.Turn != 0)
            {
                _runner.TurnPlacesAround(rider, moved.Platform, shift.Turn);
            }
        }
        if (moved.HasArrived)
        {
            _runner.Store.Clear(moved.Platform, _schema.OnTheWay);
            _runner.Volumes.NoteAtRest(moved.Platform);
            foreach (EntityId rider in riders)
            {
                ChangeGround(rider, default, hasArrived: true);
                if (_runner.Store.Has(rider, _schema.Volume))
                {
                    _runner.Volumes.NoteAtRest(rider);
                    continue;
                }
                if (!_runner.Store.Has(rider, _schema.Place))
                {
                    continue;
                }
                // Nothing compares a sleeper that has moved.
                if (_runner.IsAway(rider))
                {
                    _runner.Volumes.NotePutForVolumes(rider);
                }
                _runner.OnGround.LetBeParted(rider);
            }
            _runner.Store.Clear(moved.Platform, _schema.PlatformStep);
        }
        _runner.ReturnList(riders);
    }

    private void Carry(EntityId rider, in PlatformFrame before, in PlatformFrame after, in Shift shift)
    {
        if (_runner.Store.TryGet(rider, _schema.Volume, out VolumeState volume))
        {
            _runner.Volumes.MoveVolume(rider, Follow(rider, volume.Position, before, after, shift), shift.Turn);
            return;
        }
        if (_runner.Store.TryGet(rider, _schema.Ground, out NavigationPlace lies))
        {
            _runner.Store.Set(rider, _schema.Ground, new(Follow(rider, lies.Position, before, after, shift)));
            _runner.Store.Set(rider, _schema.Facing, Turning.Normalize(_runner.View.GetFacing(rider) + shift.Turn));
            _runner.UpdateItemIndex(rider);
            return;
        }
        if (!_runner.Store.TryGet(rider, _schema.Place, out NavigationPlace place) || _runner.IsLeftByDeck(rider))
        {
            return;
        }
        _runner.OnGround.SetPlace(rider, new(Follow(rider, place.Position, before, after, shift)), Turning.Normalize(_runner.Store.Get(rider, _schema.Facing) + shift.Turn));
        _runner.AddCause(rider, BodyChangeCauses.Riding);
        _runner.Falls.Carry(rider, shift);
    }

    // Whoever has moved since the last step stands at another place on the deck now. Without a turn the shift is exact, and nothing is kept.
    private Vector3 Follow(EntityId rider, Vector3 at, in PlatformFrame before, in PlatformFrame after, in Shift shift)
    {
        if (shift.Turn == 0 && !_runner.Store.Has(rider, _schema.PlaceOnDeck))
        {
            return shift.Apply(at);
        }
        if (!_runner.Store.TryGet(rider, _schema.PlaceOnDeck, out PlaceOnDeck kept) || before.ToWorld(kept.Offset) != at)
        {
            kept = new(before.ToDeck(at));
            _runner.Store.Set(rider, _schema.PlaceOnDeck, kept);
        }
        return after.ToWorld(kept.Offset);
    }

    private void BoardAll(EntityId platform)
    {
        Volume deck = _runner.Volumes.VolumeOf(platform);
        List<EntityId> near = _runner.RentList();
        foreach (BroadPhaseHit hit in _runner.OnGround.Bodies.SweepBox(deck.Shape.GetBounds(deck.Position), Vector3.Zero, RiderLayers, BroadPhaseOrder.None))
        {
            near.Add(new(hit.Key));
        }
        RuleRunner.SortBySerial(near);
        foreach (EntityId entity in near)
        {
            if (entity != platform && IsOn(entity, platform))
            {
                Settle(entity, platform);
            }
        }
        // They can be higher than the volume reaches.
        foreach ((EntityId body, _) in _runner.Flights.Uses)
        {
            if (_runner.TryGetPlatformBelowFlight(body, out EntityId below) && below == platform)
            {
                ChangeGround(body, platform);
            }
        }
        _runner.ReturnList(near);
    }

    /// <summary>Compares the platform on which something rides with where it is now. Whatever comes onto a platform or leaves it does so here, but for the end of a ride. Whoever is in the air
    /// belongs to the ground on which they come down, whatever they pass.</summary>
    /// <param name="entity">A body, an item or a volume.</param>
    /// <param name="onto">The platform on the way onto which it has come. Without one it rides on while it is still on its own.</param>
    public void Settle(EntityId entity, EntityId onto = default)
    {
        if (!IsAnyOnTheWay)
        {
            return;
        }
        if (_runner.TryGetPlatformBelowFlight(entity, out EntityId below))
        {
            ChangeGround(entity, below != default && IsOnTheWay(below) ? below : default);
        }
        else if (onto != default || (TryGetPlatform(entity, out EntityId present) && !IsOn(entity, present)))
        {
            ChangeGround(entity, onto);
        }
    }

    /// <summary>Settles something that was not there before or was put elsewhere.</summary>
    public void NotePut(EntityId entity)
    {
        MarkPlace(entity);
        _runner.Store.Clear(entity, _schema.VelocityAtArrival);
        if (IsAnyOnTheWay && !_runner.Volumes.IsLoading)
        {
            ChangeGround(entity, FindPlatformAt(entity));
        }
    }

    private EntityId FindPlatformAt(EntityId entity)
    {
        EntityId found = default;
        foreach (EntityId platform in _runner.Store.With(_schema.OnTheWay))
        {
            found = platform != entity && IsOn(entity, platform) ? platform : found;
        }
        return found;
    }

    /// <summary>Ends the ride of something that is away and does not only sleep where it is.</summary>
    public void NoteAway(EntityId entity) => ChangeGround(entity, default);

    /// <summary>Ends the ride of something that is removed, and of all that ride on it.</summary>
    public void NoteRemoved(EntityId entity)
    {
        ChangeGround(entity, default);
        _runner.OnGround.ForgetDeck(entity);
        if (!_runner.Store.Has(entity, _schema.OnTheWay))
        {
            return;
        }
        List<EntityId> riders = _runner.ListSources(entity, _schema.RidesOn);
        foreach (EntityId rider in riders)
        {
            ChangeGround(rider, default);
        }
        _runner.ReturnList(riders);
        _runner.Store.Clear(entity, _schema.OnTheWay);
    }

    // From a platform or the world to another platform or the world, with all that depends on it: the mark of the place, the goals and who is told.
    private void ChangeGround(EntityId entity, EntityId to, bool hasArrived = false)
    {
        _runner.Store.TryGetTarget(entity, _schema.RidesOn, out EntityId from);
        if (from == to)
        {
            return;
        }
        if (from != default)
        {
            PlatformFrame deck = FrameOf(from);
            // Whoever jumps off was still carried until their first step in the air.
            Vector3 velocity = GetVelocityOn(from, entity, leastStepsInTheAir: 2);
            if (hasArrived && velocity != Vector3.Zero)
            {
                _runner.Store.Set(entity, _schema.VelocityAtArrival, velocity);
            }
            _runner.OnGround.ForgetPath(entity);
            AskToTell(entity, new(from, deck, IsOver: true, hasArrived, velocity));
            _runner.Store.Clear(entity, _schema.RidesOn);
            _runner.Store.Clear(entity, _schema.PlaceOnDeck);
            _runner.Store.Clear(entity, _schema.BoxOnDeck);
        }
        if (to != default)
        {
            _runner.Store.Link(entity, _schema.RidesOn, to);
        }
        MarkPlace(entity);
        if (to != default)
        {
            _runner.OnGround.TakeGoalsAlong(entity);
            AskToTell(entity, new(to, FrameOf(to), IsOver: false, HasArrived: false, Vector3.Zero));
        }
    }

    // Only bodies ask for ground on the way, so an item that somebody has dropped on the deck lies at a place of the world.
    private void MarkPlace(EntityId entity)
    {
        if (_runner.Store.TryGet(entity, _schema.Place, out NavigationPlace place) && OnDeckOf(entity, place) is var stands && stands.Region != place.Region)
        {
            _runner.Store.Set(entity, _schema.Place, stands);
        }
        else if (_runner.Store.TryGet(entity, _schema.Ground, out NavigationPlace lies) && KeptPlace.OffDecks(lies) is var unmarked && unmarked != lies)
        {
            _runner.Store.Set(entity, _schema.Ground, unmarked);
        }
    }

    public void LandRide(in RuleRequest request)
    {
        RideNews news = _news[request.Slot];
        if (--_untold == 0)
        {
            _news.Clear();
        }
        EntityId body = request.Entity;
        if (!_runner.Exists(body))
        {
            return;
        }
        _runner.Landing.Begin("ore:ride");
        _runner.Landing.AddTarget(body);
        if (news.IsOver)
        {
            _runner.TellWhoeverTakesPart(body, new RideEnded(body, news.Platform, news.Frame, news.HasArrived, news.Velocity));
        }
        else
        {
            _runner.TellWhoeverTakesPart(body, new RideBegan(body, news.Platform, news.Frame));
        }
    }

    // Items and volumes ride without a word.
    private void AskToTell(EntityId rider, in RideNews news)
    {
        if (_runner.Store.Has(rider, _schema.Place))
        {
            _news.Add(news);
            _untold++;
            _runner.Ask(new RuleRequest(RuleRequestKind.TellRide, rider, default) { Slot = _news.Count - 1 });
        }
    }

    private bool IsOn(EntityId entity, EntityId platform)
    {
        if (_runner.Store.TryGet(entity, _schema.Place, out NavigationPlace place) || _runner.Store.TryGet(entity, _schema.Ground, out place))
        {
            return IsAt(place.Position, platform);
        }
        if (_runner.Store.TryGetTarget(entity, _schema.CarriedBy, out _) || !_runner.Store.TryGet(entity, _schema.Volume, out VolumeState volume))
        {
            return false;
        }
        Volume deck = _runner.Volumes.VolumeOf(platform);
        // Not a room that only has its middle there.
        BoundingBox onDeck = Turned(volume.Shape, volume.Shape.Facing - deck.Shape.Facing).GetBounds(Vector3.Zero);
        return deck.Shape.Contains(deck.Position, volume.Position)
            && onDeck.Max.X * 2 <= deck.Shape.Size.X + ShapeSweep.Tolerance
            && onDeck.Max.Z * 2 <= deck.Shape.Size.Z + ShapeSweep.Tolerance;
    }

    internal static VolumeShape Turned(in VolumeShape shape, float facing) =>
        shape.Kind == VolumeShapeKind.Box ? VolumeShape.Box(shape.Size, Turning.Normalize(facing)) : shape;

    private readonly record struct RideNews(EntityId Platform, PlatformFrame Frame, bool IsOver, bool HasArrived, Vector3 Velocity);

    /// <param name="From">A point before.</param>
    /// <param name="To">Where that point is after.</param>
    /// <param name="Turn">By how much all has turned around it, as <see cref="WorldView.GetFacing"/>.</param>
    internal readonly record struct Shift(Vector3 From, Vector3 To, float Turn)
    {
        public Vector3 Apply(Vector3 point) => Turn == 0
            ? point + (To - From)
            : To + Vector3.Transform(point - From, Quaternion.CreateFromAxisAngle(Vector3.UnitY, Turn));
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Formations;

internal sealed class FormationRule(StateKind<float> facing) : Rule<Formation, FormationState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<MemberJoined>, IReactTo<MemberLeft>,
    IReactTo<LeaderChanged>, IReactTo<FormationFaced>, IReactToWatched<WalkBegan>, IReactToWatched<BodyPut>, IReactToWatched<RideBegan>, IReactToWatched<RideEnded>, IReactToTimer<FormationTimer>
{
    private static readonly Refusal InFormation = new("they are in this formation already") { Kind = new("ore:same-as-present") };

    public const string Name = "ore:formation";

    private const float LookSeconds = 0.25f;
    private const float LeastMoved = 0.25f;
    internal const float LeastStretch = 0.1f;
    private const float LeastSpacing = 0.5f;

    // In metres and points, so it reaches back 20 m.
    private const float TrailSpacing = 0.5f;
    private const int TrailLength = 40;

    // Parties up to this size lay their places without allocating.
    private const int StackedMost = 32;

    // Whoever comes farther in a quarter of a second has not walked.
    private const float LongestMove = 8;

    private readonly StateKind<float> _facing = facing;

    protected internal override StackId? GetStack(Formation parameters) => new(Name);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Formation> arriving) =>
        arriving.Parameters.Equals(present.Parameters)
            ? StackAnswer.KeepPresent(InFormation)
            : StackAnswer.Replace;

    protected internal override Refusal? Check(Formation parameters, EntityId owner, WorldView world) =>
        world.IsGroup(owner) ? null : Refusal.Mistake("only a group has a formation");

    public void React(RuleContext rule, in Attached happened)
    {
        rule.StartTimer(FormationTimer.Look, LookSeconds, repeat: true);
        Look(rule);
    }

    // It slept while the whole group was away, and they can have come back elsewhere.
    public void React(RuleContext rule, in Awoke happened) => Look(rule);

    public void React(RuleContext rule, in MemberJoined happened) => Look(rule);

    public void React(RuleContext rule, in MemberLeft happened) => Look(rule);

    public void React(RuleContext rule, in LeaderChanged happened) => Look(rule);

    public void React(RuleContext rule, in FormationFaced happened)
    {
        FormationState state = State(rule);
        SetState(rule, state with { TurnOfAsked = -FrameOf(rule.World, state.Deck.Target).Facing });
        Look(rule);
    }

    // Nobody is sent back to where the leader was. Their walk from there ends only after this, so the next look lays the places anew.
    public void ReactToWatched(RuleContext rule, EntityId watched, in BodyPut happened)
    {
        FormationState state = State(rule);
        if (state.Leader.Target == watched && IsPutFar(state, FrameOf(rule.World, state.Deck.Target).ToDeck(happened.Place.Position)))
        {
            SetState(rule, state with { Followers = [] });
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in WalkBegan happened)
    {
        if (State(rule).Leader.Target == watched)
        {
            Look(rule);
        }
        else
        {
            rule.StopWatching(watched);
        }
    }

    // While the leader walks on on the deck, nothing changes for those aboard. Otherwise nobody has moved, so whoever is on no walk stays where they stand.
    public void ReactToWatched(RuleContext rule, EntityId watched, in RideBegan happened)
    {
        if (State(rule).Leader.Target != watched)
        {
            rule.StopWatching(watched);
            return;
        }
        WorldView world = rule.World;
        EntityId deck = happened.Platform;
        FormationState state = OnGround(world, State(rule), deck, happened.Frame);
        if (state.Followers is not { } followers || !world.IsVolume(deck))
        {
            return;
        }
        VolumeShape shape = PlatformRunner.Turned(world.GetVolume(deck).Shape, 0);
        bool walksOn = state.IsWalking && KeepPlaceRule.WalksOn(world, watched) && shape.Contains(Vector3.Zero, state.Middle);
        Follower[] aboard = Allocate.Array<Follower>(followers.Count);
        for (int index = 0; index < aboard.Length; index++)
        {
            Follower follower = followers[index];
            EntityId who = follower.Who.Target;
            bool keepsPlace = (walksOn || KeepPlaceRule.WalksOn(world, who)) && world.AreOnSameGround(who, watched) && IsStillLaid(world, follower, deck);
            aboard[index] = !keepsPlace && world.TryKeepPlaceOf(who, out KeptPlace stands) ? follower with { Place = stands } : follower;
        }
        // The way of the leader since they came onto the deck.
        int first = state.Trail!.Count;
        while (first > 0 && shape.Contains(Vector3.Zero, state.Trail[first - 1]))
        {
            first--;
        }
        Vector3[] trail = Allocate.Array<Vector3>(state.Trail.Count - first);
        for (int index = 0; index < trail.Length; index++)
        {
            trail[index] = state.Trail[first + index];
        }
        SetState(rule, state with
        {
            Middle = walksOn ? state.Middle : world.Keep(world.GetPlaceOnGround(watched), deck).Place.Position,
            IsWalking = walksOn,
            Followers = aboard,
            Trail = trail,
        });
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in RideEnded happened)
    {
        FormationState state = State(rule);
        if (state.Leader.Target != watched)
        {
            rule.StopWatching(watched);
        }
        else if (state.Deck.Target == happened.Platform)
        {
            SetState(rule, state with { Followers = WithThoseElsewhere(rule.World, state.Followers!, watched, happened.Platform) });
        }
    }

    public void ReactToTimer(RuleContext rule, FormationTimer timer, int times) => Look(rule);

    // The ground of a deck ends farther from its edge than at a stop.
    private static bool IsStillLaid(WorldView world, in Follower follower, EntityId deck) =>
        follower.Place.Platform == deck && world.TryGetKeptPlace(follower.Place, out NavigationPlace place) && world.CanWalkTo(follower.Who.Target, place, 0);

    // The same formation on the ground where the leader is now, such as a deck onto which they have walked, or none if the platform where it was is gone.
    private static FormationState OnGround(WorldView world, in FormationState state, EntityId deck, PlatformFrame frame)
    {
        EntityId before = state.Deck.Target;
        if (before == deck || state.Followers is null)
        {
            return state;
        }
        if (before != default && !world.IsVolume(before))
        {
            return default;
        }
        PlatformFrame from = FrameOf(world, before);
        Follower[] followers = Allocate.Array<Follower>(state.Followers.Count);
        for (int index = 0; index < followers.Length; index++)
        {
            Follower follower = state.Followers[index];
            Vector3 place = frame.ToDeck(from.ToWorld(follower.Place.Place.Position));
            followers[index] = follower.Place.Platform != before ? follower : follower with { Place = deck == default ? new(new NavigationPlace(place)) : new(deck, place) };
        }
        Vector3[] trail = Allocate.Array<Vector3>(state.Trail!.Count);
        for (int index = 0; index < trail.Length; index++)
        {
            trail[index] = frame.ToDeck(from.ToWorld(state.Trail[index]));
        }
        return state with
        {
            Deck = new(deck),
            Middle = frame.ToDeck(from.ToWorld(state.Middle)),
            Facing = state.Facing + from.Facing - frame.Facing,
            TurnOfAsked = state.TurnOfAsked + from.Facing - frame.Facing,
            Followers = followers,
            Trail = trail,
        };
    }

    private static bool IsPutFar(in FormationState state, Vector3 leader) => state.Trail is [.., Vector3 last] && Vector3.Distance(last, leader) > LongestMove;

    private static PlatformFrame FrameOf(WorldView world, EntityId deck) => deck != default && world.IsVolume(deck) ? PlatformFrame.Of(world.GetVolume(deck)) : default;

    // Whoever has come onto the deck of the leader or has left it stays where they are until places are laid anew. Once it has arrived, so does whoever did not ride.
    private static IReadOnlyList<Follower> WithThoseElsewhere(WorldView world, IReadOnlyList<Follower> followers, EntityId leader, EntityId deck)
    {
        Follower[]? changed = null;
        for (int index = 0; index < followers.Count; index++)
        {
            Follower follower = followers[index];
            EntityId who = follower.Who.Target;
            bool isWithLeader = world.AreOnSameGround(who, leader);
            bool keepsPlace = follower.Place.Platform == deck ? isWithLeader : !isWithLeader && !world.TryGetPlatform(who, out _);
            if (keepsPlace || !world.TryKeepPlaceOf(who, out KeptPlace stands) || stands == follower.Place)
            {
                continue;
            }
            if (changed is null)
            {
                changed = Allocate.Array<Follower>(followers.Count);
                for (int other = 0; other < changed.Length; other++)
                {
                    changed[other] = followers[other];
                }
            }
            changed[index] = follower with { Place = stands };
        }
        return changed ?? followers;
    }

    // Without corners too near to the end, which a path can have for the height of the ground.
    private static Vector3 BeginOfLastStretch(List<NavigationPlace> path, Vector3 leaderAt)
    {
        for (int corner = path.Count - 2; corner >= 0; corner--)
        {
            if (GroundRunner.LengthAlongGround(path[^1].Position - path[corner].Position) > LeastStretch)
            {
                return path[corner].Position;
            }
        }
        return leaderAt;
    }

    private void Look(RuleContext rule)
    {
        FormationState state = State(rule);
        WorldView world = rule.World;
        EntityId leader = world.GetLeader(rule.Owner);
        if (leader == default || world.IsAway(leader) || !world.TryKeepPlaceOf(leader, out KeptPlace stands))
        {
            SetState(rule, default);
            return;
        }
        EntityId deck = stands.Platform;
        bool rides = world.IsOnTheWay(deck);
        // Nobody forms up on a deck without ground. One that has just left is told of soon.
        if (rides && (!world.AreOnSameGround(leader, leader) || (state.Leader.Target == leader && state.Deck.Target != deck)))
        {
            return;
        }
        PlatformFrame frame = FrameOf(world, deck);
        state = OnGround(world, state, deck, frame);
        NavigationPlace middle = world.GetPlaceOnGround(leader);
        Vector3 leaderAt = middle.Position;
        bool isNew = state.Leader.Target != leader || state.Followers is null;
        bool isPutFar = !isNew && IsPutFar(state, frame.ToDeck(leaderAt));
        if (isNew)
        {
            rule.Watch(leader);
        }
        IReadOnlyList<Vector3> trail = Record(isNew ? null : state.Trail, frame.ToDeck(leaderAt));
        using RentedList<NavigationPlace> path = new();
        bool hasWalk = world.TryGetWalk(leader, out CurrentWalk walk);
        if (hasWalk)
        {
            world.GetPathAhead(walk.Walk, path.List);
        }
        bool isWalking = path.List.Count > 0;
        // A walk looks for its way anew as a ride begins and ends, and may lead where it did before.
        if (!isNew && !isPutFar && state.IsWalking && !isWalking && hasWalk && walk.WaitsFor == WalkWait.Nothing && world.IsAwake(walk.Walk))
        {
            SetState(rule, state with { Trail = trail });
            return;
        }
        middle = isWalking ? path.List[^1] : middle;

        using RentedList<EntityId> followers = new();
        FindFollowers(world, rule.Owner, leader, followers.List);
        // While the leader walks, the way counts.
        float turnOfAsked = state.Followers is null ? -frame.Facing : state.TurnOfAsked;
        float? faces = !isWalking && world.TryGet(rule.Owner, _facing, out float asked) ? asked + turnOfAsked + frame.Facing : null;
        float laidFacing = state.Facing + frame.Facing;
        Vector3 laidAround = frame.ToWorld(state.Middle);
        bool isTurned = faces is { } direction && MathF.Abs(MathF.IEEERemainder(direction - laidFacing, MathF.Tau)) > Parameters(rule).StartAngle;
        bool isLaidAnew = isNew
            || isPutFar
            || isTurned
            || GroundRunner.LengthAlongGround(middle.Position - laidAround) > (isWalking ? LeastMoved : Parameters(rule).StartDistance);
        bool isShared = !isLaidAnew && AreFollowers(state.Followers!, followers.List);
        if (isShared && isWalking == state.IsWalking)
        {
            SetState(rule, state with { Trail = trail, Followers = rides ? WithThoseElsewhere(world, state.Followers!, leader, deck) : state.Followers });
            return;
        }
        float facing = isNew ? world.GetFacing(leader) : laidFacing;
        if (isLaidAnew)
        {
            Vector3 from = isWalking ? BeginOfLastStretch(path.List, leaderAt) : isNew ? leaderAt : laidAround;
            Vector3 stretch = middle.Position - from;
            facing = faces is { } towards ? towards : GroundRunner.LengthAlongGround(stretch) > LeastStretch ? MathF.Atan2(stretch.X, stretch.Z) : facing;
        }
        else
        {
            middle = middle with { Position = laidAround };
        }
        IReadOnlyList<FormationPlace> places = Parameters(rule).Places;
        int count = followers.List.Count;
        Span<int> numbers = count <= StackedMost ? stackalloc int[StackedMost] : Allocate.Array<int>(count);
        numbers = numbers[..count];
        if (isShared)
        {
            for (int index = 0; index < count; index++)
            {
                numbers[index] = state.Followers![index].Number;
            }
        }
        else
        {
            Span<Vector3> members = count <= StackedMost ? stackalloc Vector3[StackedMost] : Allocate.Array<Vector3>(count);
            int sharing = 0;
            foreach (EntityId who in followers.List)
            {
                if (IsLaidFor(world, who, leader, rides))
                {
                    members[sharing++] = world.GetPlace(who).Position;
                }
            }
            Span<Vector3> laying = places.Count <= StackedMost ? stackalloc Vector3[StackedMost] : Allocate.Array<Vector3>(places.Count);
            laying = laying[..places.Count];
            for (int index = 0; index < laying.Length; index++)
            {
                laying[index] = places[index].GetPosition(middle.Position, facing);
            }
            PlaceSharing.Share(members[..sharing], laying, numbers[..sharing]);
            for (int index = count - 1; sharing < count && index >= 0; index--)
            {
                numbers[index] = IsLaidFor(world, followers.List[index], leader, rides) ? numbers[--sharing] : places.Count;
            }
        }
        int without = places.Count;
        float closest = float.PositiveInfinity;
        float farthest = 0;
        for (int index = 0; index < places.Count; index++)
        {
            closest = Math.Min(closest, places[index].Distance);
            farthest = Math.Max(farthest, places[index].Distance);
        }
        float spacing = Math.Max(LeastSpacing, closest);
        Follower[] laid = Allocate.Array<Follower>(count);
        Vector3[]? trailPoints = null;
        Vector3[]? pathPoints = null;
        bool isTrailTooShort = false;
        for (int index = 0; index < laid.Length; index++)
        {
            EntityId who = followers.List[index];
            int number = numbers[index];
            if (!IsLaidFor(world, who, leader, rides))
            {
                laid[index] = new Follower(new WeakId(who), number, new(world.GetPlaceOnGround(who)));
                continue;
            }
            NavigationPlace place = middle;
            bool canStand = false;
            if (number < places.Count)
            {
                place = middle with { Position = places[number].GetPosition(middle.Position, facing) };
                canStand = world.TryStandNear(who, middle, ref place);
                if (!canStand && !isWalking)
                {
                    place = middle with { Position = places[number].GetPosition(middle.Position, facing) };
                    canStand = world.CanGetTo(who, ref place);
                }
            }
            // Each farther back than the one before, or all would go to the same point.
            if (!canStand)
            {
                trailPoints ??= trail as Vector3[] ?? [.. trail];
                pathPoints ??= PointsOf(path.List, frame);
                float behind = spacing * ((number < places.Count ? number : without++) + 1);
                place = middle with { Position = frame.ToWorld(LeaderTrail.PointBehind(trailPoints, frame.ToDeck(leaderAt), pathPoints, behind, out float missing)) };
                // The leader may have come aboard over the edge of the deck, where it has no ground on the way.
                if (missing > 0 || (rides && !world.CanGetTo(who, ref place)))
                {
                    isTrailTooShort = true;
                    laid[index] = new Follower(default, number, default);
                    continue;
                }
            }
            laid[index] = new Follower(new WeakId(who), number, new(place));
        }
        // Such as after the leader was put somewhere. The trail would send them all to its one end, where the leader stands.
        if (isTrailTooShort)
        {
            FormationPlaces.LayBeside(world, middle, facing, Math.Max(spacing, farthest), followers.List, laid);
        }
        for (int index = 0; deck != default && index < laid.Length; index++)
        {
            EntityId who = followers.List[index];
            laid[index] = laid[index] with
            {
                Place = !IsLaidFor(world, who, leader, rides) && world.TryKeepPlaceOf(who, out KeptPlace own) ? own : world.Keep(laid[index].Place.Place, deck),
            };
        }
        SetState(rule, new FormationState(new WeakId(leader), frame.ToDeck(middle.Position), facing - frame.Facing, isWalking, laid, trail)
        {
            Deck = new(deck),
            TurnOfAsked = turnOfAsked,
        });
    }

    private static bool IsLaidFor(WorldView world, EntityId follower, EntityId leader, bool leaderRides) => !leaderRides || world.AreOnSameGround(follower, leader);

    private static void FindFollowers(WorldView world, EntityId group, EntityId leader, List<EntityId> followers)
    {
        world.FindMembers(group, followers);
        int kept = 0;
        for (int index = 0; index < followers.Count; index++)
        {
            EntityId who = followers[index];
            if (who != leader && !world.IsAway(who) && world.TryGetPlace(who, out _))
            {
                followers[kept++] = who;
            }
        }
        followers.RemoveRange(kept, followers.Count - kept);
    }

    private static bool AreFollowers(IReadOnlyList<Follower> laid, List<EntityId> followers)
    {
        if (laid.Count != followers.Count)
        {
            return false;
        }
        for (int index = 0; index < followers.Count; index++)
        {
            if (laid[index].Who.Target != followers[index])
            {
                return false;
            }
        }
        return true;
    }

    private static Vector3[] PointsOf(List<NavigationPlace> corners, in PlatformFrame frame)
    {
        Vector3[] points = Allocate.Array<Vector3>(corners.Count);
        for (int index = 0; index < points.Length; index++)
        {
            points[index] = frame.ToDeck(corners[index].Position);
        }
        return points;
    }

    // The trail that was kept, if the leader has not added a point.
    private static IReadOnlyList<Vector3> Record(IReadOnlyList<Vector3>? kept, Vector3 leader)
    {
        Span<Vector3> points = stackalloc Vector3[TrailLength];
        int before = kept?.Count ?? 0;
        for (int index = 0; index < before; index++)
        {
            points[index] = kept![index];
        }
        int count = LeaderTrail.Record(points, before, leader, TrailSpacing, LongestMove);
        if (kept is not null && count == before)
        {
            int index = 0;
            while (index < count && points[index] == kept[index])
            {
                index++;
            }
            if (index == count)
            {
                return kept;
            }
        }
        return points[..count].ToArray();
    }
}

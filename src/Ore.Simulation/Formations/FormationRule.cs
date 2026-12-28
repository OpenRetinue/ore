// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Formations;

internal sealed class FormationRule(StateKind<float> facing) : Rule<Formation, FormationState>, IReactTo<Attached>, IReactTo<MemberJoined>, IReactTo<MemberLeft>,
    IReactTo<LeaderChanged>, IReactTo<FormationFaced>, IReactToWatched<WalkBegan>, IReactToWatched<RideBegan>, IReactToWatched<RideEnded>, IReactToTimer<FormationTimer>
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

    public void React(RuleContext rule, in MemberJoined happened) => Look(rule);

    public void React(RuleContext rule, in MemberLeft happened) => Look(rule);

    public void React(RuleContext rule, in LeaderChanged happened) => Look(rule);

    public void React(RuleContext rule, in FormationFaced happened) => Look(rule);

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

    // All stay where they stand, and those aboard go along.
    public void ReactToWatched(RuleContext rule, EntityId watched, in RideBegan happened)
    {
        if (State(rule).Leader.Target != watched)
        {
            rule.StopWatching(watched);
            return;
        }
        WorldView world = rule.World;
        FormationState state = Ashore(world, State(rule));
        EntityId deck = happened.Platform;
        if (state.Followers is not { } followers || !world.IsVolume(deck))
        {
            return;
        }
        Follower[] standing = Allocate.Array<Follower>(followers.Count);
        for (int index = 0; index < standing.Length; index++)
        {
            Follower follower = followers[index];
            EntityId who = follower.Who.Target;
            standing[index] = !world.TryGetPlaceOnGround(who, out NavigationPlace place) ? follower
                : follower with { Place = world.TryGetPlatform(who, out EntityId on) && on == deck ? world.Keep(place, deck) : new(place) };
        }
        SetState(rule, state with
        {
            Deck = new(deck),
            Middle = world.Keep(world.GetPlaceOnGround(watched), deck).Place.Position,
            Facing = state.Facing - happened.Frame.Facing,
            IsWalking = false,
            Followers = standing,
            Trail = TrailOnDeck(world, state.Trail, happened),
        });
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in RideEnded happened)
    {
        if (State(rule).Leader.Target != watched)
        {
            rule.StopWatching(watched);
        }
        else if (State(rule).Deck.Target == happened.Platform)
        {
            SetState(rule, Ashore(rule.World, State(rule)));
        }
    }

    public void ReactToTimer(RuleContext rule, FormationTimer timer, int times) => Look(rule);

    // The formation in the world again after a ride, or none if the platform is gone.
    private static FormationState Ashore(WorldView world, in FormationState state)
    {
        EntityId deck = state.Deck.Target;
        if (deck == default)
        {
            return state;
        }
        if (!world.IsVolume(deck))
        {
            return default;
        }
        var frame = PlatformFrame.Of(world.GetVolume(deck));
        Follower[] followers = Allocate.Array<Follower>(state.Followers!.Count);
        for (int index = 0; index < followers.Length; index++)
        {
            Follower follower = state.Followers[index];
            // Whoever did not ride from the beginning may stand elsewhere by now.
            followers[index] = (follower.Place.Platform == deck && world.TryGetKeptPlace(follower.Place, out NavigationPlace place))
                || world.TryGetPlaceOnGround(follower.Who.Target, out place) ? follower with { Place = new(place) } : follower;
        }
        Vector3[] trail = Allocate.Array<Vector3>(state.Trail!.Count);
        for (int index = 0; index < trail.Length; index++)
        {
            trail[index] = frame.ToWorld(state.Trail[index]);
        }
        return state with { Deck = default, Middle = frame.ToWorld(state.Middle), Facing = state.Facing + frame.Facing, Followers = followers, Trail = trail };
    }

    // The way of the leader since they came onto the deck.
    private static Vector3[] TrailOnDeck(WorldView world, IReadOnlyList<Vector3>? trail, in RideBegan ride)
    {
        Span<Vector3> points = stackalloc Vector3[TrailLength];
        int first = trail?.Count ?? 0;
        int next = TrailLength;
        while (first > 0 && ride.TryKeep(world, new(trail![first - 1]), out KeptPlace kept))
        {
            points[--next] = kept.Place.Position;
            first--;
        }
        Vector3[] onDeck = Allocate.Array<Vector3>(TrailLength - next);
        points[next..].CopyTo(onDeck);
        return onDeck;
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
        if (leader == default || world.IsAway(leader) || !world.TryGetPlace(leader, out _))
        {
            SetState(rule, default);
            return;
        }
        // Nobody forms up on the way.
        if (world.TryGetPlatform(leader, out _))
        {
            return;
        }
        state = Ashore(world, state);
        NavigationPlace middle = world.GetPlaceOnGround(leader);
        Vector3 leaderAt = middle.Position;
        bool isNew = state.Leader.Target != leader || state.Followers is null;
        if (isNew)
        {
            rule.Watch(leader);
        }
        IReadOnlyList<Vector3> trail = Record(isNew ? null : state.Trail, leaderAt);
        using RentedList<NavigationPlace> path = new();
        if (world.TryGetWalk(leader, out CurrentWalk walk))
        {
            world.GetPathAhead(walk.Walk, path.List);
        }
        bool isWalking = path.List.Count > 0;
        middle = isWalking ? path.List[^1] : middle;

        using RentedList<EntityId> followers = new();
        FindFollowers(world, rule.Owner, leader, followers.List);
        // While the leader walks, the way counts.
        float? faces = !isWalking && world.TryGet(rule.Owner, _facing, out float asked) ? asked : null;
        bool isTurned = faces is { } direction && MathF.Abs(MathF.IEEERemainder(direction - state.Facing, MathF.Tau)) > Parameters(rule).StartAngle;
        bool isLaidAnew = isNew
            || isTurned
            || GroundRunner.LengthAlongGround(middle.Position - state.Middle) > (isWalking ? LeastMoved : Parameters(rule).StartDistance);
        bool isShared = !isLaidAnew && AreFollowers(state.Followers!, followers.List);
        if (isShared && isWalking == state.IsWalking)
        {
            SetState(rule, state with { Trail = trail });
            return;
        }
        float facing = isNew ? world.GetFacing(leader) : state.Facing;
        if (isLaidAnew)
        {
            Vector3 from = isWalking ? BeginOfLastStretch(path.List, leaderAt) : isNew ? leaderAt : state.Middle;
            Vector3 stretch = middle.Position - from;
            facing = faces is { } towards ? towards : GroundRunner.LengthAlongGround(stretch) > LeastStretch ? MathF.Atan2(stretch.X, stretch.Z) : facing;
        }
        else
        {
            middle = middle with { Position = state.Middle };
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
            members = members[..count];
            for (int index = 0; index < count; index++)
            {
                members[index] = world.GetPlace(followers.List[index]).Position;
            }
            Span<Vector3> laying = places.Count <= StackedMost ? stackalloc Vector3[StackedMost] : Allocate.Array<Vector3>(places.Count);
            laying = laying[..places.Count];
            for (int index = 0; index < laying.Length; index++)
            {
                laying[index] = places[index].GetPosition(middle.Position, facing);
            }
            PlaceSharing.Share(members, laying, numbers);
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
                pathPoints ??= PointsOf(path.List);
                place = new NavigationPlace(LeaderTrail.PointBehind(
                    trailPoints,
                    leaderAt,
                    pathPoints,
                    spacing * ((number < places.Count ? number : without++) + 1),
                    out float missing));
                if (missing > 0)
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
        SetState(rule, new FormationState(new WeakId(leader), middle.Position, facing, isWalking, laid, trail));
    }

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

    private static Vector3[] PointsOf(List<NavigationPlace> corners)
    {
        Vector3[] points = Allocate.Array<Vector3>(corners.Count);
        for (int index = 0; index < points.Length; index++)
        {
            points[index] = corners[index].Position;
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

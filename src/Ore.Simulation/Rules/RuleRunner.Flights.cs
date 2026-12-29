// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Moves the bodies that are thrown, jump or are held in the air.</content>
internal sealed partial class RuleRunner
{
    // Among keepers who go on arriving it could last for ever.
    private const float MostSecondsToLeadOut = 1;

    private const float MostMetersToAnotherLanding = 2;

    // In metres between two centres.
    private const float LeastToPush = 0.01f;

    // As a share of the height of a body, which is how far ahead of its feet it comes down.
    private const float HipsHeight = 0.55f;

    // How much farther a body goes for each metre per second, measured with a person of 1.8 metres up to 10 metres per second.
    private const float SecondsOfSlide = 0.58f;

    private const float LeastSpeedToFallOver = 1;

    // Whoever comes forward by less than this share of the way, and lacks this many metres of it, is stopped at a border. Far from the origin, rounding alone takes a good part of
    // the last steps of a throw, which are shorter than a millimetre.
    private const float MostShareAtBorder = 0.9f;
    private const float LeastLackAtBorder = 0.001f;

    // In metres. Ground that is no deeper is no fall.
    private const float LeastToFall = 0.5f;

    // How far beyond an edge a body looks for the ground at least, in metres. The looks on its way are as close as this, but no more than so many.
    private const float LeastReachOverEdge = 1;
    private const float MetersBetweenLooks = 0.25f;
    private const int MostLooks = 16;

    // In metres. Whoever is held no higher stands on the ground as the hold ends.
    private const float LeastHeightToFall = 0.01f;

    // As a share of the way of a step. Whoever is held in the air and comes less far is stopped by something.
    private const float LeastShareToGoOn = 0.1f;

    // As a share of the radius of a body, since whoever stands at a wall touches it.
    private const float RadiusBelowCeiling = 0.5f;

    internal StepRules Flights { get; } = new();
    private readonly List<FlightMove> _flightMoves = [];
    internal List<EntityId> FinishedFlights { get; } = [];

    // Those who come over an edge in this step, and those who touch the ground.
    private readonly List<(EntityId Fling, Attach Fall)> _overEdges = [];
    private readonly List<(EntityId Body, EntityId Jump)> _landings = [];

    internal int LandingCount => _landings.Count;

    internal void AdvanceFlights()
    {
        _flightMoves.Clear();
        _overEdges.Clear();
        _landings.Clear();
        _collisions.Clear();
        FinishedFlights.Clear();
        foreach ((EntityId body, EntityId flight) in Flights.Uses)
        {
            if (!IsAwake(flight))
            {
                continue;
            }
            // The bones have taken its speed, see TryGetSpeedForBones.
            if (Falls.IsThrownByBones(body))
            {
                LetStayWherePut(body);
                Platforms.Settle(body, Platforms.FindPlatformAt(Store.Get(body, _schema.Place).Position));
                FinishedFlights.Add(flight);
                continue;
            }
            if (Falls.IsAboutToBeThrownByBones(body))
            {
                continue;
            }
            try
            {
                _flightMoves.Add(FindFlightMove(flight, body));
            }
            catch (Exception error)
            {
                ReportFailedFlight(flight, error);
            }
        }
    }

    private FlightMove FindFlightMove(EntityId use, EntityId body)
    {
        NavigationPlace place = Store.Get(body, _schema.Place);
        float facing = Store.Get(body, _schema.Facing);
        Flight flight = FlightOf(use);
        if (Store.Get(use, _schema.Rule).Parameters is Aloft aloft)
        {
            return MoveAloft(use, body, aloft, flight, place, facing);
        }
        int agentType = -1;
        if (OnGround.Navigator is not null)
        {
            int type = _schema.Movement!.FindAgentType(View, body, Store.Get(body, _schema.Body));
            if (type < 0)
            {
                return new(use, body, place, facing, flight, KeepGround(place));
            }
            agentType = OnGround.AgentTypes[type];
        }
        if (!flight.IsInTheAir)
        {
            return new(use, body, MoveAlong(agentType, place, FindWayOut(body, agentType, place)), facing, flight, default);
        }
        if (Store.Get(use, _schema.Rule).Parameters is Jump jump)
        {
            (NavigationPlace next, NavigationPlace landing, KeptPlace kept) = MoveThroughTheAir(use, body, jump, flight, agentType, place);
            Vector3 toLanding = landing.Position - place.Position;
            return new(use, body, next, TurnInTheAir(body, facing, jump.Facing, toLanding), flight, kept);
        }
        var fling = (Fling)Store.Get(use, _schema.Rule).Parameters;
        // The difference of two points, so that the whole way is the same at every rate.
        double share = ShareOfWay(fling, flight.ShareAfter(1)) - ShareOfWay(fling, flight.ShareAfter(0));
        Vector3 way = new Vector3(MathF.Sin(fling.Direction), 0, MathF.Cos(fling.Direction)) * (float)(fling.Distance * share);
        NavigationPlace reached = MoveAlong(agentType, place, way);
        float turned = TurnInTheAir(body, facing, fling.Facing, Vector3.Zero);
        if (fling.FallsOverEdges && FindFall(body, agentType, fling, place, reached, way, turned) is { } fall)
        {
            EntityId source = SourceOf(use);
            _overEdges.Add((use, new Attach(body, fall) { Source = Exists(source) ? source : default(EntityId), Ability = AbilityOf(use) }));
        }
        return new(use, body, reached, turned, flight, default);
    }

    // The fall of a body that is stopped at an edge, or null at a wall and where no ground is below. It leaves the edge with the speed of the fling and comes down where that
    // leads, or at the ground that is nearest to there. The body stops a radius before the edge, and the ground below begins a radius after the foot of it.
    private Jump? FindFall(EntityId body, int agentType, Fling fling, NavigationPlace place, NavigationPlace reached, Vector3 way, float facing)
    {
        float wanted = way.Length();
        Vector3 heading = new(MathF.Sin(fling.Direction), 0, MathF.Cos(fling.Direction));
        float come = Vector3.Dot(reached.Position - place.Position, heading);
        if (OnGround.Navigator is null || OnGround.RidesWithoutGround(body) || come > wanted * MostShareAtBorder || wanted - come < LeastLackAtBorder)
        {
            return null;
        }
        float speed = wanted * TicksPerSecond;
        float reach = MathF.Max(speed * SecondsToFall(_schema.Movement!.MostMetersToFall), (2 * Store.Get(body, _schema.Body).Radius) + LeastReachOverEdge);
        return FindGroundAhead(body, agentType, reached.Position, heading, reach, speed, LeastToFall) is { } landing
            ? MakeFall(landing, SecondsToFall(reached.Position.Y - landing.Position.Y), fling.Facing ?? facing, fling.Priority)
            : null;
    }

    // The ground on which a body comes down that goes on from a point in the air with a speed, or the last ground on the way there, or null if there is none. A wall ends the way,
    // and so does ground that is less than so many metres below.
    private NavigationPlace? FindGroundAhead(EntityId body, int agentType, Vector3 start, Vector3 heading, float reach, float speed, float leastToFall)
    {
        Vector3 toMiddle = Vector3.UnitY * (Store.Get(body, _schema.Body).Height / 2);
        int looks = (int)Math.Clamp(MathF.Ceiling(reach / MetersBetweenLooks), 1, MostLooks);
        Vector3 from = start + toMiddle;
        NavigationPlace? landing = null;
        for (int look = 1; look <= looks; look++)
        {
            float ahead = reach * look / looks;
            Vector3 over = start + (heading * ahead);
            if (!OnGround.IsClear(from, over + toMiddle, except: default, SolidFor.Shots))
            {
                break;
            }
            from = over + toMiddle;
            if (!OnGround.Navigator!.TryFindGroundBelow(agentType, Platforms.AboveDeckOf(body, over), _schema.Movement!.MostMetersToFall, out NavigationPlace ground)
                || !OnGround.IsClear(from, ground.Position + toMiddle, except: default, SolidFor.Shots))
            {
                continue;
            }
            float height = start.Y - ground.Position.Y;
            if (height < leastToFall)
            {
                break;
            }
            landing = ground;
            if (speed * SecondsToFall(height) <= ahead)
            {
                break;
            }
        }
        return landing;
    }

    private static float SecondsToFall(float height, float speed = 0) =>
        (MathF.Sqrt((speed * speed) + (2 * Gravity.MetersPerSecondSquared * height)) - speed) / Gravity.MetersPerSecondSquared;

    // With this arc over the straight line the body is under gravity alone, whatever its speed at the beginning.
    private static Jump MakeFall(in NavigationPlace landing, float seconds, float facing, int priority) =>
        new(landing, seconds, Gravity.MetersPerSecondSquared * seconds * seconds / 8) { Facing = facing, Priority = priority, IsFall = true };

    private FlightMove MoveAloft(EntityId use, EntityId body, Aloft aloft, in Flight flight, in NavigationPlace place, float facing)
    {
        AloftState state = Store.Get(use, _schema.Movement!.Aloft);
        KeptPlace kept = state.Ground is { } below ? KeepOn(below, body) : KeepGround(place);
        NavigationPlace ground = WhereNow(kept, body);
        (float rise, bool isStopped) = state.IsStopped ? (0, true) : FindRise(body, aloft, flight, place, ground);
        Vector3 risen = place.Position + (Vector3.UnitY * rise);
        if (!Store.TryGet(body, _schema.Movement.CarriedTo, out NavigationPlace to))
        {
            return new(use, body, new(risen), facing, flight, kept, isStopped);
        }
        (NavigationPlace next, bool hasArrived) = Carry(use, body, aloft, ground, to, risen);
        return new(use, body, new(risen + next.Position - ground.Position), facing, flight, next == ground ? kept : KeepGround(next), isStopped, hasArrived);
    }

    // The next step of somebody who is held in the air, along the ground below them. They have arrived too where they come no further.
    private (NavigationPlace Ground, bool HasArrived) Carry(EntityId use, EntityId body, Aloft aloft, in NavigationPlace ground, in NavigationPlace to, Vector3 place)
    {
        Vector3 goal = to.Position;
        EntityId holder = SourceOf(use);
        if (aloft.MoveRange is { } range && holder != body && Exists(holder) && !IsAway(holder) && Store.Has(holder, _schema.Place))
        {
            Vector3 around = View.GetPlaceOnGround(holder).Position;
            Vector3 toHolder = (ground.Position - around) with { Y = 0 };
            Vector3 toGoal = (goal - around) with { Y = 0 };
            if (toGoal.Length() > range)
            {
                goal = toHolder.Length() > range ? ground.Position : around + (toGoal * (range / toGoal.Length()));
            }
        }
        Vector3 way = (goal - ground.Position) with { Y = 0 };
        float left = way.Length();
        float step = aloft.MoveSpeed / TicksPerSecond;
        if (left == 0)
        {
            return (ground, true);
        }
        OnGround.TryFindAgentType(body, out int agentType);
        NavigationPlace next = MoveAlong(agentType, ground, left > step ? way * (step / left) : way);
        Vector3 moved = next.Position - ground.Position;
        return GroundRunner.LengthAlongGround(moved) < MathF.Min(left, step) * LeastShareToGoOn || SweepsTop(body, place, moved, out _) ? (ground, true) : (next, left <= step);
    }

    // Whether the top of a body comes to something solid. Half of its width counts, since whoever stands at a wall touches it.
    private bool SweepsTop(EntityId body, Vector3 place, Vector3 way, out SolidHit hit)
    {
        hit = default;
        CylinderShape shape = Store.Get(body, _schema.Body);
        float radius = shape.Radius * RadiusBelowCeiling;
        return Ground is { } solid && solid.SweepSphere(place + (Vector3.UnitY * MathF.Max(radius, shape.Height - radius)), way, radius, SolidFor.Shots, out hit);
    }

    // It comes nearer to its height from wherever it is, and slower towards the end. Something solid above stops it for good.
    private (float Rise, bool IsStopped) FindRise(EntityId body, Aloft aloft, in Flight flight, in NavigationPlace place, in NavigationPlace ground)
    {
        double left = StepsIn(aloft.RiseSeconds) - flight.Steps;
        if (left <= 0)
        {
            return (0, false);
        }
        float rise = (float)((aloft.Height - (place.Position.Y - ground.Position.Y)) * (1 - ((left - 1) * (left - 1) / (left * left))));
        return rise > 0 && SweepsTop(body, place.Position, Vector3.UnitY * rise, out SolidHit hit) ? (rise * hit.Fraction, true) : (rise, false);
    }

    /// <summary>The fall of somebody who is held in the air, or null for everybody else.</summary>
    /// <param name="body">Who falls.</param>
    /// <param name="speed">The speed downwards with which it begins.</param>
    internal Jump? FindFallFromTheAir(EntityId body, float speed)
    {
        if (!TryFindAloft(body, out EntityId use))
        {
            return null;
        }
        NavigationPlace ground = FindGroundBelow(use, body);
        float height = Store.Get(body, _schema.Place).Position.Y - ground.Position.Y;
        return height > LeastHeightToFall ? MakeFall(ground, SecondsToFall(height, speed), Store.Get(body, _schema.Facing), Aloft.PriorityOfEnd) : null;
    }

    /// <summary>The fall of somebody who is held in the air and thrown from there, or null for everybody else. It is as long as the throw, or as a fall from there if that is longer, and
    /// comes down at the end of the way or before a wall.</summary>
    internal Jump? FindThrowFromTheAir(EntityId body, Vector3 heading, float meters, float seconds, float? facing)
    {
        if (!TryFindAloft(body, out EntityId use))
        {
            return null;
        }
        NavigationPlace ground = FindGroundBelow(use, body);
        NavigationPlace landing = OnGround.Navigator is null ? new(ground.Position + (heading * meters))
            : OnGround.TryFindAgentType(body, out int agentType)
                ? FindGroundAhead(body, agentType, Store.Get(body, _schema.Place).Position, heading, meters, float.PositiveInfinity, float.NegativeInfinity) ?? ground
            : ground;
        float height = MathF.Max(0, Store.Get(body, _schema.Place).Position.Y - landing.Position.Y);
        return MakeFall(landing, MathF.Max(seconds, SecondsToFall(height)), facing ?? Store.Get(body, _schema.Facing), Aloft.PriorityOfEnd) with { StrikesBodies = true };
    }

    /// <summary>Whom somebody has lifted last, of those who are held in the air now.</summary>
    internal bool TryFindLiftedBy(EntityId holder, out EntityId body)
    {
        (body, EntityId last) = (default, default);
        foreach ((EntityId owner, EntityId use) in Flights.Uses)
        {
            if (Exists(use) && IsAloft(use) && SourceOf(use) == holder && use.Serial >= last.Serial)
            {
                (body, last) = (owner, use);
            }
        }
        return body != default;
    }

    internal Aloft? FindAloft(EntityId body) => TryFindAloft(body, out EntityId use) ? (Aloft)Store.Get(use, _schema.Rule).Parameters : null;

    internal bool TryFindAloft(EntityId body, out EntityId use) => TryFindFlight(body, out use) && IsAloft(use);

    private bool IsAloft(EntityId use) => Store.Get(use, _schema.Rule).Declaration.Rule is AloftRule;

    // Where somebody comes down who is let go in the air. The ground can have changed below them meanwhile, and a platform can have come in above it.
    private NavigationPlace FindGroundBelow(EntityId use, EntityId body)
    {
        NavigationPlace place = Store.Get(body, _schema.Place);
        NavigationPlace ground = FindLandingOf(use) ?? place;
        if (OnGround.Navigator is not { } navigator || !OnGround.TryFindAgentType(body, out int agentType))
        {
            return ground;
        }
        bool isStillGround = navigator.CanStand(agentType, ground, 0);
        NavigationPlace below = default;
        bool isFound = Platforms.IsAny ? Platforms.TryFindGroundBelow(body, agentType, place.Position, out below)
            : !isStillGround && navigator.TryFindGroundBelow(agentType, new(place.Position), _schema.Movement!.MostMetersToFall, out below);
        return isStillGround ? (isFound && below.Position.Y > ground.Position.Y && !PlatformRunner.IsAbove(below, place.Position) ? below : ground)
            : isFound ? below : FindRoomAtLanding(use, body, ground);
    }

    // Ground that a navigator has found, or on which somebody stands, so it is on no deck that only passes there.
    private KeptPlace KeepGround(in NavigationPlace ground) => Platforms.Keep(Platforms.InWorld(ground));

    // Nobody hangs in the air once nothing holds them there: they fall, or stand on the ground at once if they cannot. It asks as soon as the claim is free.
    private void LetGoInTheAir(EntityId use)
    {
        EntityId body = OwnerOf(use);
        if (!IsAloft(use) || !Exists(body))
        {
            return;
        }
        Store.Clear(body, _schema.Movement!.CarriedTo);
        if (Store.Get(use, _schema.Movement.Aloft) is not { Ground: { } kept, IsPut: false })
        {
            return;
        }
        if (TryFindFlight(body, out EntityId next) && (IsAloft(next) || IsJump(next)))
        {
            if (IsAloft(next))
            {
                Store.Set(next, _schema.Movement!.Aloft, Store.Get(next, _schema.Movement!.Aloft) with { Ground = kept });
            }
            return;
        }
        NavigationPlace place = Store.Get(body, _schema.Place);
        NavigationPlace ground = IsAway(body) ? WhereNow(kept, body) : FindGroundBelow(use, body);
        float height = place.Position.Y - ground.Position.Y;
        if (height > LeastHeightToFall && !IsAway(body))
        {
            EntityId source = SourceOf(use);
            Attach fall = new(body, MakeFall(ground, SecondsToFall(height), Store.Get(body, _schema.Facing), Jump.DefaultPriority))
            {
                Source = Exists(source) ? source : default(EntityId),
                Ability = AbilityOf(use),
            };
            // With its claims, since something stronger may move the body by now.
            Refusal? refusal = CheckAttach(Complete(fall, default), out StackPlan? plan);
            ReleasePlan(plan);
            if (refusal is null)
            {
                AskToAttach(fall, default, out _);
                // Before whatever their end has asked for, such as what the dead drop, which looks for the ground below them.
                RuleRequest asked = _asked[^1];
                _asked.RemoveAt(_asked.Count - 1);
                _asked.Insert(0, asked);
                return;
            }
        }
        OnGround.SetDown(body, ground, facing: null);
    }

    /// <summary>Tells of those who touch the ground in this step, and has those fall who came over an edge. They ask before their fling ends, so that nothing else begins to move
    /// them in between.</summary>
    internal void TellLandings()
    {
        foreach ((EntityId body, EntityId jump) in _landings)
        {
            if (!Exists(body) || !Exists(jump))
            {
                continue;
            }
            JumpState state = Store.Get(jump, _schema.Movement!.Jump);
            var parameters = (Jump)Store.Get(jump, _schema.Rule).Parameters;
            float down = WhereNow(state.Takeoff, body).Position.Y - WhereNow(state.Landing, body).Position.Y;
            float speed = MathF.Max(0, (down + (4 * parameters.Height)) / parameters.Seconds);
            Landing.Begin(JumpRule.Name);
            Landing.AddTarget(body);
            TellWhoeverTakesPart(body, new Landed(body, jump, SourceOf(jump), MathF.Max(0, down), speed, parameters.IsFall));
        }
        TellCollisions();
        foreach ((_, Attach fall) in _overEdges)
        {
            AskToAttach(fall, default, out _);
        }
    }

    private NavigationPlace MoveAlong(int agentType, NavigationPlace place, Vector3 way) =>
        OnGround.Navigator?.MoveAlong(agentType, place, place.Position + way) ?? place with { Position = place.Position + way };

    private float TurnInTheAir(EntityId body, float facing, float? toFace, Vector3 otherwise)
    {
        if (OnGround.TurnedWalkers.Contains(body))
        {
            return facing;
        }
        Vector3 direction = toFace is { } angle ? new(MathF.Sin(angle), 0, MathF.Cos(angle)) : otherwise;
        return Turning.Toward(facing, direction, _schema.Movement!.GetTurnRate(View, body) / TicksPerSecond, out _);
    }

    // The arc lies over a straight line to the landing, which can be another one in each step.
    private (NavigationPlace Next, NavigationPlace Landing, KeptPlace Kept) MoveThroughTheAir(
        EntityId use, EntityId body, Jump jump, Flight flight, int agentType, NavigationPlace place)
    {
        JumpState state = Store.Get(use, _schema.Movement!.Jump);
        KeptPlace kept = KeepOn(state.Landing, body);
        NavigationPlace wanted = WhereNow(kept, body);
        NavigationPlace landing = FindLanding(body, agentType, jump, wanted, WhereNow(state.Takeoff, body));
        kept = landing == wanted ? kept : KeepGround(landing);
        long stepsLeft = flight.StepsInTheAir - flight.Steps;
        if (stepsLeft == 1)
        {
            return (landing, landing, kept);
        }
        Vector3 below = place.Position - HeightAfter(0);
        return (new(below + ((landing.Position - below) / stepsLeft) + HeightAfter(1)), landing, kept);

        Vector3 HeightAfter(int steps)
        {
            double share = flight.ShareAfter(steps);
            return Vector3.UnitY * (float)(4 * jump.Height * share * (1 - share));
        }
    }

    private NavigationPlace WhereNow(in KeptPlace kept, EntityId body) => View.TryGetKeptPlace(kept, out NavigationPlace place) ? place : FindGroundOnceGone(body);

    // Of a platform that is gone nothing is left, and then it is the ground below the body, or where the body is if there is none.
    private NavigationPlace FindGroundOnceGone(EntityId body) =>
        Store.Get(body, _schema.Place) is var stands && OnGround.Navigator is not null && OnGround.TryFindAgentType(body, out int agentType)
            && Platforms.TryFindGroundBelow(body, agentType, stands.Position, out NavigationPlace below) ? below : stands;

    // The same place, or the ground that takes its place once its platform is gone. In the step of the removal the state of the platform is still there.
    private KeptPlace KeepOn(in KeptPlace kept, EntityId body) =>
        (kept.Platform == default || Exists(kept.Platform)) && View.TryGetKeptPlace(kept, out _) ? kept : KeepGround(FindGroundOnceGone(body));

    // Kept as the jump is attached, since a platform can go on before its first step. The ground of a deck can have risen or sunk since somebody asked for it.
    internal void KeepWay(EntityId use, EntityId body, Jump jump)
    {
        NavigationPlace goal = Platforms.OnGroundAt(jump.To);
        bool isOnDeck = KeptPlace.PlatformOf(goal.Region) != default;
        KeptPlace landing = Platforms.Keep(isOnDeck && OnGround.TryLocate(body, goal, out NavigationPlace ground) ? ground : goal);
        Store.Set(use, _schema.Movement!.Jump, new JumpState(Steps: 0, Takeoff: KeepGround(Store.Get(body, _schema.Place)), landing, IsPut: false));
    }

    private NavigationPlace FindLanding(EntityId body, int agentType, Jump jump, NavigationPlace landing, NavigationPlace takeoff)
    {
        if (OnGround.Navigator is null || OnGround.Navigator.CanStand(agentType, landing, 0))
        {
            return landing;
        }
        NavigationPlace wanted = KeptPlace.PlatformOf(landing.Region) != default ? landing : jump.To;
        if (OnGround.TryFindRoom(body, wanted, MostMetersToAnotherLanding, out NavigationPlace free))
        {
            return free;
        }
        OnGround.Occupied.Clear();
        return OnGround.SearchRoom(Store.Get(body, _schema.Body), agentType, wanted, MostMetersToAnotherLanding)
            ?? (OnGround.Navigator.CanStand(agentType, takeoff, 0) ? takeoff : wanted);
    }

    private Vector3 FindWayOut(EntityId body, int agentType, NavigationPlace place)
    {
        int self = OnGround.NeighborOf(body);
        CollectStandingAround(self);
        if (OnGround.Navigator is null
            || WayOut.Find(OnGround.Navigator, agentType, place, OnGround.InTheWay[self].Agent, CollectionsMarshal.AsSpan(OnGround.Others)) is not { } way)
        {
            return Vector3.Zero;
        }
        return GroundRunner.Limit(way, Avoidance.GetMostPushSpeed(default, []) / TicksPerSecond);
    }

    internal void ApplyFlightMoves()
    {
        BodyMovement? movement = _schema.Movement;
        bool isAnyThrown = false;
        foreach (FlightMove move in _flightMoves)
        {
            bool isJump = IsJump(move.Use);
            bool isAloft = IsAloft(move.Use);
            NavigationPlace before = Store.Get(move.Body, _schema.Place);
            if (move.Place != before)
            {
                AddCause(move.Body, !move.Before.IsInTheAir ? BodyChangeCauses.Pushed
                    : isJump || isAloft ? BodyChangeCauses.InTheAir
                    : BodyChangeCauses.Thrown);
            }
            OnGround.SetPlace(move.Body, move.Place, move.Facing);
            long steps = move.Before.Steps + 1;
            if (isJump)
            {
                JumpState state = Store.Get(move.Use, movement!.Jump);
                Store.Set(move.Use, movement.Jump, state with
                {
                    Steps = steps,
                    Landing = move.Before.IsInTheAir ? move.Landing : state.Landing,
                });
                bool hasLanded = steps == move.Before.StepsInTheAir;
                Platforms.Settle(move.Body, hasLanded ? Platforms.FindPlatformAt(move.Place.Position) : default);
                if (hasLanded && !state.IsPut)
                {
                    _landings.Add((move.Body, move.Use));
                }
                isAnyThrown |= IsStriking(move, out _);
            }
            else if (isAloft)
            {
                Store.Set(move.Use, movement!.Aloft, new AloftState(steps, move.Landing, move.IsStopped, IsPut: false));
                Platforms.Settle(move.Body);
                if (move.HasArrived)
                {
                    Store.Clear(move.Body, movement.CarriedTo);
                }
            }
            else
            {
                Store.Set(move.Use, movement!.Fling, new FlingState(steps));
            }
        }
        if (!isAnyThrown)
        {
            return;
        }
        foreach (FlightMove move in _flightMoves)
        {
            if (IsStriking(move, out Jump? jump))
            {
                StrikeFirstInTheWay(move, jump);
            }
        }
    }

    private bool IsStriking(in FlightMove move, [NotNullWhen(true)] out Jump? jump)
    {
        jump = Store.Get(move.Use, _schema.Rule).Parameters as Jump;
        return jump is { StrikesBodies: true } && move.Before.IsInTheAir && !Store.Get(move.Use, _schema.Movement!.Jump).IsPut;
    }

    // All stand at their new places by now, and those who have landed are in the way again.
    internal void FinishFlights()
    {
        if (_flightMoves.Count == 0)
        {
            return;
        }
        OnGround.Neighbors.Clear();
        OnGround.InTheWay.Clear();
        OnGround.InTheWayIndices.Clear();
        foreach (FlightMove move in _flightMoves)
        {
            try
            {
                if (GoesOverAnEdge(move.Use))
                {
                    FinishedFlights.Add(move.Use);
                }
                else if (HasFinished(move))
                {
                    FinishedFlights.Add(move.Use);
                    Store.Set(move.Body, _schema.PushSeconds, GroundRunner.PushSeconds);
                }
            }
            catch (Exception error)
            {
                ReportFailedFlight(move.Use, error);
            }
        }
    }

    private bool GoesOverAnEdge(EntityId flight)
    {
        foreach ((EntityId fling, _) in _overEdges)
        {
            if (fling == flight)
            {
                return true;
            }
        }
        return false;
    }

    private bool HasFinished(in FlightMove move)
    {
        long stepsOnTheGround = move.Before.Steps + 1 - move.Before.StepsInTheAir;
        if (stepsOnTheGround < 0)
        {
            return false;
        }
        int self = OnGround.NeighborOf(move.Body);
        bool hasToLeave = CollectStandingAround(self)
            && OnGround.Navigator is not null
            && !OnGround.RidesWithoutGround(move.Body)
            && ConditionOf(move.Body) == LifeCondition.Up
            && !Falls.IsRagdoll(move.Body)
            && OnGround.InTheWay[self].Blocking != BodyBlocking.NotInTheWay;
        return !hasToLeave || stepsOnTheGround >= MostSecondsToLeadOut * TicksPerSecond;
    }

    private void ReportFailedFlight(EntityId flight, Exception error)
    {
        ReportFailure(Store.Get(flight, _schema.Rule).Declaration.Name, flight, error);
        if (ThrowsOnError)
        {
            ExceptionDispatchInfo.Throw(error);
        }
        FinishedFlights.Add(flight);
    }

    // Leaves those who stand near a body in the list of others, as if all kept their place, so that it is not led from one into
    // another. Answers whether it has to be led out: those who may be moved are pushed, unless both are at the same point,
    // where a push has no direction. Of two who are led out, the older one stays, or both would go the same way.
    private bool CollectStandingAround(int self)
    {
        GroundRunner.Neighbor body = OnGround.InTheWay[self];
        int first = OnGround.Neighbors.Count;
        OnGround.FindNeighbors(self, GroundRunner.AvoidedWithin + body.Agent.Radius);
        OnGround.Others.Clear();
        bool hasToLeave = false;
        foreach (int near in CollectionsMarshal.AsSpan(OnGround.Neighbors)[first..])
        {
            GroundRunner.Neighbor other = OnGround.InTheWay[near];
            if (!OnGround.WalkingBodies.ContainsKey(other.Body)
                && GroundRunner.IsOnSameFloor(body, other)
                && !(other.Body.Serial > body.Body.Serial && TryFindFlight(other.Body, out _)))
            {
                AvoidanceAgent agent = other.Agent;
                hasToLeave |= WayOut.IsNeeded(body.Agent, new ReadOnlySpan<AvoidanceAgent>(in agent))
                    || GroundRunner.LengthAlongGround(agent.Position - body.Agent.Position) < LeastToPush;
                OnGround.Others.Add(agent with { KeepsPlace = true });
            }
        }
        OnGround.Neighbors.RemoveRange(first, OnGround.Neighbors.Count - first);
        return hasToLeave;
    }

    // One that has ended, such as because another has taken over, is listed until the end of the step.
    internal bool TryFindFlight(EntityId body, out EntityId flight)
    {
        List<(EntityId Owner, EntityId Use)> uses = Flights.Uses;
        for (int index = Flights.FindFirst(body); index < uses.Count && uses[index].Owner == body; index++)
        {
            flight = uses[index].Use;
            if (Exists(flight))
            {
                return true;
            }
        }
        flight = default;
        return false;
    }

    /// <summary>Whether the deck below somebody goes on without them, since they jump or fall.</summary>
    internal bool IsLeftByDeck(EntityId body, long leastSteps = 0) =>
        TryFindFlight(body, out EntityId flight) && IsJump(flight) && FlightOf(flight) is { IsInTheAir: true, Steps: var steps } && steps >= leastSteps && !_schema.Movement!.CarriesJumpers;

    internal bool IsInTheAir(EntityId body) => TryFindFlight(body, out EntityId flight) && FlightOf(flight).IsInTheAir;

    public bool TryGetJump(EntityId body, out CurrentJump jump)
    {
        jump = default;
        if (_schema.Movement is not { } movement)
        {
            return false;
        }
        ThrowIfAskedToChange(body, movement.Moves.Target);
        if (!TryFindFlight(body, out EntityId use) || !IsJump(use) || FindLandingOf(use) is not { } landing)
        {
            return false;
        }
        Flight flight = FlightOf(use);
        jump = new CurrentJump(use, landing, (float)flight.ShareAfter(0), (float)flight.StepsInTheAir / TicksPerSecond)
        {
            IsFall = ((Jump)Store.Get(use, _schema.Rule).Parameters).IsFall,
        };
        return true;
    }

    [NoAllocation]
    public bool TryGetJumpProgress(EntityId body, out JumpProgress progress)
    {
        progress = default;
        if (TryGetJump(body, out CurrentJump jump))
        {
            progress = new(JumpStage.InTheAir, jump.Share * jump.Seconds, jump.Seconds);
            return !jump.IsFall;
        }
        foreach (EntityId use in OwnerRules.Of(body) ?? _none)
        {
            if (!Exists(use) || !IsAwakeAsIf(use) || Store.Get(use, _schema.Rule).Parameters is not JumpTo order)
            {
                continue;
            }
            if (GetSecondsOfTimer(use, NameOfTimer(use, JumpToTimer.TakesOff)) is { } woundUp)
            {
                progress = new(JumpStage.WindUp, (float)woundUp, order.WindUpSeconds);
                return true;
            }
            if (GetSecondsOfTimer(use, NameOfTimer(use, JumpToTimer.Recovers)) is { } recovered)
            {
                progress = new(JumpStage.Recovery, (float)recovered, order.RecoverySeconds);
                return true;
            }
        }
        return false;
    }

    public float? GetShareOfFlight(EntityId body)
    {
        if (_schema.Movement is not { } movement)
        {
            return null;
        }
        ThrowIfAskedToChange(body, movement.Moves.Target);
        return TryFindFlight(body, out EntityId use) && !IsAloft(use) && FlightOf(use) is { IsInTheAir: true } flight ? (float)flight.ShareAfter(0) : null;
    }

    /// <summary>The ground below somebody who jumps or is held in the air.</summary>
    internal bool TryGetGroundBelow(EntityId body, out NavigationPlace ground)
    {
        ground = default;
        if (_schema.Movement is not { } movement)
        {
            return false;
        }
        ThrowIfAskedToChange(body, movement.Moves.Target);
        if (!TryFindFlight(body, out EntityId use) || FindLandingOf(use) is not { } landing)
        {
            return false;
        }
        ground = landing;
        return true;
    }

    // Where a jump comes down, or what is below somebody held in the air, or null for a jump that has landed and for a fling.
    internal NavigationPlace? FindLandingOf(EntityId flight) => Store.Get(flight, _schema.Rule).Parameters switch
    {
        Aloft => Store.Get(flight, _schema.Movement!.Aloft).Ground is { } ground ? WhereNow(ground, OwnerOf(flight)) : null,
        Jump when FlightOf(flight).IsInTheAir => WhereNow(Store.Get(flight, _schema.Movement!.Jump).Landing, OwnerOf(flight)),
        _ => null,
    };

    /// <summary>The platform on which somebody in the air comes down, also one at rest, or the default for the world. It is false for everybody else, and until their flight has looked for the
    /// ground.</summary>
    internal bool TryGetPlatformBelowFlight(EntityId body, out EntityId platform)
    {
        KeptPlace? below = !TryFindFlight(body, out EntityId use) ? null
            : IsAloft(use) ? (Store.Get(use, _schema.Movement!.Aloft) is { IsPut: false } held ? held.Ground : null)
            : IsJump(use) && FlightOf(use).IsInTheAir && Store.Get(use, _schema.Movement!.Jump) is { IsPut: false } jump ? jump.Landing : null;
        platform = below?.Platform ?? default;
        return below is not null;
    }

    // Nobody hangs in the air, above what may be no ground. Whoever is caught there by a lift is held from then on, above what is below them.
    private void PutJumperDown(EntityId use)
    {
        // Whoever falls can be in the air before the first step.
        if (Store.Get(use, _schema.Rule).Parameters is Jump jump
            && FlightOf(use).IsInTheAir
            && Store.Get(use, _schema.Movement!.Jump) is { IsPut: false, Steps: var steps }
            && (steps > 0 || jump.IsFall)
            && FindLandingOf(use) is { } landing
            && Exists(OwnerOf(use)))
        {
            EntityId body = OwnerOf(use);
            if (TryFindAloft(body, out EntityId holds))
            {
                NavigationPlace below = default;
                NavigationPlace place = Store.Get(body, _schema.Place);
                bool isFound = GroundRunner.LengthAlongGround(landing.Position - place.Position) > LeastToPush
                    && OnGround.TryFindAgentType(body, out int agentType)
                    && OnGround.Navigator?.TryFindGroundBelow(agentType, Platforms.AboveDeckOf(body, place.Position), _schema.Movement!.MostMetersToFall, out below) == true;
                Store.Set(holds, _schema.Movement!.Aloft, Store.Get(holds, _schema.Movement!.Aloft) with { Ground = KeepGround(isFound ? below : landing) });
                return;
            }
            OnGround.SetDown(body, FindRoomAtLanding(use, body, landing), facing: null);
        }
    }

    private NavigationPlace FindRoomAtLanding(EntityId jump, EntityId body, NavigationPlace landing)
    {
        try
        {
            return OnGround.TryFindRoom(body, landing, MostMetersToAnotherLanding, out NavigationPlace found) ? found : landing;
        }
        catch (Exception error)
        {
            ReportFailure(Store.Get(jump, _schema.Rule).Declaration.Name, jump, error);
            if (ThrowsOnError)
            {
                throw;
            }
            return landing;
        }
    }

    internal void LetStayWherePut(EntityId body)
    {
        if (!TryFindFlight(body, out EntityId use))
        {
            return;
        }
        if (IsJump(use))
        {
            StateKind<JumpState> kind = _schema.Movement!.Jump;
            Store.Set(use, kind, Store.Get(use, kind) with { IsPut = true });
        }
        else if (IsAloft(use))
        {
            StateKind<AloftState> kind = _schema.Movement!.Aloft;
            Store.Set(use, kind, Store.Get(use, kind) with { IsPut = true });
            Store.Clear(body, _schema.Movement.CarriedTo);
        }
    }

    private static Refusal? CheckThatItMayEnd(in Attach attach) =>
        attach.Parameters is Jump && attach.Lasts != Lasts.ByItself
            ? new Refusal("a jump goes on to its landing whatever becomes of the rule that asks, so it has to last by itself")
            {
                IsMistake = true,
            }
            : null;

    internal Vector3 GetVelocity(EntityId body) => Store.TryGet(body, _schema.Velocity, out Vector3 velocity) ? velocity : Vector3.Zero;

    /// <summary>The speed with which the bones of a body go on from its flight, so that they come to rest about where it would have ended. A flight can be faster
    /// than anything that only falls and slides, so its own speed is the most that they get.</summary>
    /// <param name="body">The body.</param>
    /// <param name="velocity">Its speed, in metres per second.</param>
    /// <param name="hasJustBegun">Whether the flight began in this step, such as one from the blow that killed.</param>
    internal bool TryGetSpeedForBones(EntityId body, out Vector3 velocity, out bool hasJustBegun)
    {
        (velocity, hasJustBegun) = (default, false);
        if (!TryFindFlight(body, out EntityId use) || FlightOf(use) is not { IsInTheAir: true } flight)
        {
            return false;
        }
        // It moves the body before the bones start if the blow landed at the beginning of the step.
        hasJustBegun = flight.Steps <= 1;
        if (IsAloft(use))
        {
            return true;
        }
        float height = Store.TryGet(body, _schema.Body, out CylinderShape shape) ? shape.Height : 0;
        if (Store.Get(use, _schema.Rule).Parameters is Fling fling)
        {
            double left = 1 - ShareOfWay(fling, flight.ShareAfter(0));
            double own = (ShareOfWay(fling, flight.ShareAfter(1)) - (1 - left)) * fling.Distance * TicksPerSecond;
            float speed = MathF.Min((float)own, GetSpeedToFallOver((float)(fling.Distance * left), height, 0));
            velocity = new Vector3(MathF.Sin(fling.Direction), 0, MathF.Cos(fling.Direction)) * speed;
            return true;
        }
        var jump = (Jump)Store.Get(use, _schema.Rule).Parameters;
        float share = (float)flight.ShareAfter(0);
        float toTop = jump.Height * (1 - (2 * share)) * (1 - (2 * share));
        float above = jump.Height - toTop;
        float secondsLeft = (1 - share) * flight.StepsInTheAir / TicksPerSecond;
        float rise = MathF.Min(MathF.Sqrt(2 * Gravity.MetersPerSecondSquared * toTop), 4 * jump.Height * MathF.Abs(1 - (2 * share)) * TicksPerSecond / flight.StepsInTheAir);
        rise = share < 0.5f ? rise : -rise;
        if (jump.IsFall)
        {
            // Along the line to the landing it goes down as well.
            NavigationPlace place = Store.Get(body, _schema.Place);
            float landing = FindLandingOf(use)!.Value.Position.Y;
            float down = WhereNow(Store.Get(use, _schema.Movement!.Jump).Takeoff, body).Position.Y - landing;
            rise = ((4 * jump.Height * (1 - (2 * share))) - down) * TicksPerSecond / flight.StepsInTheAir;
            above = MathF.Max(0, place.Position.Y - landing);
        }
        float secondsToFall = (rise + MathF.Sqrt((rise * rise) + (2 * Gravity.MetersPerSecondSquared * above))) / Gravity.MetersPerSecondSquared;
        Vector3 way = FindLandingOf(use)!.Value.Position - Store.Get(body, _schema.Place).Position;
        way.Y = 0;
        float meters = way.Length();
        if (meters > 0)
        {
            velocity = way / meters * MathF.Min(meters / secondsLeft, GetSpeedToFallOver(meters, height, secondsToFall));
        }
        velocity.Y = rise;
        return true;
    }

    // Whoever is thrown off their feet comes down ahead of them, and slides on with the speed that is left.
    private static float GetSpeedToFallOver(float meters, float height, float secondsInTheAir) =>
        MathF.Max(LeastSpeedToFallOver, (meters - (HipsHeight * height)) / (secondsInTheAir + SecondsOfSlide));

    private bool IsJump(EntityId use) => Store.Get(use, _schema.Rule).Declaration.Rule is JumpRule;

    private Flight FlightOf(EntityId use) => Store.Get(use, _schema.Rule).Parameters switch
    {
        Jump jump => new(Store.Get(use, _schema.Movement!.Jump).Steps, StepsIn(jump.Seconds)),
        Fling fling => new(Store.Get(use, _schema.Movement!.Fling).Steps, StepsIn(fling.Seconds)),
        Aloft => new(Store.Get(use, _schema.Movement!.Aloft).Steps, long.MaxValue),
        _ => throw new ArgumentException($"{use} is no flight.", nameof(use)),
    };

    internal long StepsIn(float seconds) => Math.Max(1, (long)Math.Round((double)seconds * TicksPerSecond));

    private static double ShareOfWay(Fling fling, double shareOfTime) =>
        fling.IsEven ? shareOfTime : 1 - ((1 - shareOfTime) * (1 - shareOfTime));

    private readonly record struct Flight(long Steps, long StepsInTheAir)
    {
        public bool IsInTheAir => Steps < StepsInTheAir;

        public double ShareAfter(int moreSteps) => (double)(Steps + moreSteps) / StepsInTheAir;
    }

    private readonly record struct FlightMove(
        EntityId Use, EntityId Body, NavigationPlace Place, float Facing, Flight Before, KeptPlace Landing, bool IsStopped = false, bool HasArrived = false);
}

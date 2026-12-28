// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

/// <content>Orders that walk: an attack from a place around its target, and a hand that steers.</content>
public sealed partial class WalkTests
{
    private const float AttackDistance = 1.8f;

    private static readonly StackId Orders = new("orders") { IsLine = true };

    private readonly ClaimKind<PlaceAround> _places;
    private readonly ClaimKind<int> _strength;

    // By the number of the body.
    private readonly Dictionary<int, int> _swings = [];

    [TestMethod]
    public void WhoeverComesFromTheSameSideStandsBesideTheOthers()
    {
        EntityId target = CreateAt(0);
        PlaceAround wanted = PlaceAround.Toward(Vector3.Zero, new(-6, 0, 0), AttackDistance, radius: 0.5f);
        List<PlaceAround> free = [];
        ClaimerParameters opposite = new(_places.Name);
        _world.StepPaused();
        PlacesAround.FindFree(_world.View, _places, target, wanted, free);
        Assert.HasCount(11, free);

        EntityId[] orders = [.. Enumerable.Range(0, 4).Select(index => Attack(CreateAt(-6 - index), target))];
        _world.StepPaused();
        float width = 2 * MathF.Asin(0.5f / AttackDistance);
        Assert.AreSequenceEqual(
            [0, 1, 1, 2], orders.Select(order => (int)MathF.Round(Math.Abs(PlaceOf(order, target)!.Value.Direction - wanted.Direction) / width, 3)));

        PlacesAround.FindFree(_world.View, _places, target, wanted, free, orders[0]);
        Assert.AreEqual(wanted, free[0]);

        Assert.IsNull(_world.Check(new Attach(target, opposite)));
        _world.Attach(target, opposite);
        _world.StepPaused();
        Assert.AreEqual("no place", _world.Check(new Attach(target, opposite))?.Reason.Split(": ")[^1]);
    }

    [TestMethod]
    public void ElevenAttackFromPlacesOfTheirOwnAndTheTwelfthWaitsForOne()
    {
        EntityId target = CreateAt(0);
        EntityId[] attackers = CreateCircle(12);
        Dictionary<EntityId, EntityId> orders = attackers.ToDictionary(body => body, body => Attack(body, target, strength: 0));
        Run(250, isLoaded: true);

        EntityId waiting = attackers.Single(body => !_swings.ContainsKey(_bodies.IndexOf(body)));
        EntityId[] striking = [.. attackers.Where(body => body != waiting)];
        AssertThatNobodyOverlaps(striking);
        Vector3[] before = [.. striking.Select(PositionOf)];
        EntityId stunned = striking[2];
        EntityId stun = _world.Attach(stunned, new ClaimerParameters(_stunned.Name));
        Run(20, isLoaded: true);
        _world.End(stun);
        _swings.Clear();
        Run(30, isLoaded: true);
        Assert.AreSequenceEqual(before, striking.Select(PositionOf));
        Assert.HasCount(11, _swings);
        Assert.IsFalse(_swings.ContainsKey(_bodies.IndexOf(waiting)));

        _world.Request(_life.Kill, new Kill(striking[5]));
        Run(1);
        Assert.IsNotNull(PlaceOf(orders[waiting], target));
        for (int step = 0; step < 200 && !_swings.ContainsKey(_bodies.IndexOf(waiting)); step++)
        {
            Run(1, isLoaded: true);
        }
        Assert.IsTrue(_swings.ContainsKey(_bodies.IndexOf(waiting)));
    }

    [TestMethod]
    public void OnlyAsManyAttackAsTheTargetAllowsAndTheSameOrderAgainChangesNothing()
    {
        EntityId target = CreateAt(0);
        EntityId[] attackers = CreateCircle(12);
        for (int second = 0; second < 25; second++)
        {
            foreach (EntityId body in attackers)
            {
                Attack(body, target, strength: 1);
            }
            Run(10, isLoaded: true);
        }
        Assert.HasCount(8, _swings);
        Assert.HasCount(8, _world.View.GetClaims(target, _strength).ToArray());
        _swings.Clear();
        int paths = _ground.Searches;
        foreach (EntityId body in attackers)
        {
            Attack(body, target, strength: 1);
        }
        Run(50, isLoaded: true);
        Assert.IsTrue(_swings.Values.All(count => count == 10), "A swing began anew.");
        Assert.AreEqual(paths, _ground.Searches);
    }

    [TestMethod]
    public void AttackersFollowTheirTargetAndKeepTheirPlaces()
    {
        EntityId target = CreateAt(0);
        EntityId[] attackers = CreateAttackers(4);
        EntityId[] orders = [.. attackers.Select(body => Attack(body, target))];
        Run(100, isLoaded: true);
        PlaceAround?[] before = [.. orders.Select(order => PlaceOf(order, target))];
        Assert.DoesNotContain(default(PlaceAround?), before);
        int paths = _ground.Searches;

        _world.Attach(target, new Walk(At(10), speed: 1.5f));
        Run(150, isLoaded: true);

        Assert.AreSequenceEqual(before, orders.Select(order => PlaceOf(order, target)));
        for (int index = 0; index < attackers.Length; index++)
        {
            Assert.AreEqual(
                0, Vector3.Distance(before[index]!.Value.GetPosition(PositionOf(target)), PositionOf(attackers[index])), 0.1f);
        }
        Assert.IsLessThan(4 * 10, _ground.Searches - paths);

        _world.Remove(target);
        Run(1);
        Assert.IsFalse(orders.Any(_world.Exists));
    }

    [TestMethod]
    public void AttackersLookForAPlaceThatTheyCanReach()
    {
        _ground.IsOpen = static position => position.X < 0.5f && position.Z < 0.5f;
        EntityId target = CreateAt(0);
        EntityId[] attackers = CreateAttackers(6);
        foreach (EntityId body in attackers)
        {
            Attack(body, target);
        }
        Run(250, isLoaded: true);

        EntityId[] striking = [.. attackers.Where(body => _swings.ContainsKey(_bodies.IndexOf(body)))];
        Assert.IsGreaterThanOrEqualTo(3, striking.Length);
        Assert.IsTrue(striking.All(body => _ground.IsOpen(PositionOf(body))));
        AssertThatNobodyOverlaps(striking);
    }

    [TestMethod]
    public void AttackersInACornerAskForRoomAndPassOverThePlaceOfABystander()
    {
        _ground.IsOpen = static position => position.X < 0.5f && position.Z < 0.5f;
        EntityId target = CreateAt(0);
        EntityId bystander = CreateAt(-AttackDistance);
        EntityId[] attackers = CreateAttackers(4);
        foreach (EntityId body in attackers)
        {
            Attack(body, target, asksForRoom: true);
        }
        Run(250, isLoaded: true);

        EntityId[] striking = [.. attackers.Where(body => _swings.ContainsKey(_bodies.IndexOf(body)))];
        // Between the bystander and the wall there is room for two.
        Assert.HasCount(2, striking);
        Assert.IsTrue(striking.All(body => _ground.IsOpen(PositionOf(body))));
        AssertThatNobodyOverlaps(striking);
        Assert.IsTrue(striking.All(body => Vector3.Distance(PositionOf(body), PositionOf(bystander)) > 0.84f));
        Assert.DoesNotContain(told => told.Contains("NoPath", StringComparison.Ordinal) || told.Contains("GaveUp", StringComparison.Ordinal), _told);
    }

    // The same order gets its newest goal several times a second, and each of its walks goes on from the one before.
    [TestMethod]
    public void SteeredBodyWalksOnWithoutABreak()
    {
        EntityId body = CreateAt(0);
        EntityId order = _world.Attach(body, new SteerParameters(1));
        for (int step = 1; step <= 40; step++)
        {
            Run(1, isLoaded: true);
            Assert.AreEqual(step / 10f, PositionOf(body).X, 1e-3f);
            if (step % 2 == 0)
            {
                _world.Attach(body, new SteerParameters(1 + (step / 10f)));
            }
        }
        Assert.IsTrue(_world.Exists(order));
        Assert.IsTrue(_told.TrueForAll(told => told.StartsWith("0 Replaced by the new one", StringComparison.Ordinal)));
        Run(20, isLoaded: true);
        Assert.StartsWith("0 Arrived: 5,", _told[^1]);
    }

    // In rows that all come from the same side.
    private EntityId[] CreateAttackers(int count) =>
        [.. Enumerable.Range(0, count).Select(index => CreateAt(new NavigationPlace(new(-6 - (index / 4 * 1.5f), 0, (index % 4 * 1.5f) - 2)), radius: 0.45f))];

    // All around, since it takes long to get past those who attack already.
    private EntityId[] CreateCircle(int count) =>
        [.. Enumerable.Range(0, count).Select(index =>
            CreateAt(new NavigationPlace(new PlaceAround(MathF.Tau * index / count, 5, 0).GetPosition(Vector3.Zero)), radius: 0.45f))];

    private EntityId Attack(EntityId body, EntityId target, int strength = 1, bool asksForRoom = false) =>
        _world.Attach(new Attach(body, new AttackParameters(target, strength, asksForRoom)) { BoundTo = [target] });

    private Vector3 PositionOf(EntityId body) => _world.View.GetPlace(body).Position;

    private PlaceAround? PlaceOf(EntityId order, EntityId target)
    {
        ReadOnlySpan<HeldClaim> holders = _world.View.GetClaims(target, _places);
        for (int index = 0; index < holders.Length; index++)
        {
            if (holders[index].Rule == order)
            {
                return _world.View.GetClaimValues(target, _places)[index];
            }
        }
        return null;
    }

    private void AssertThatNobodyOverlaps(EntityId[] bodies)
    {
        for (int one = 0; one < bodies.Length; one++)
        {
            for (int other = 0; other < one; other++)
            {
                Assert.IsGreaterThan(0.98f, Vector3.Distance(PositionOf(bodies[one]), PositionOf(bodies[other])));
            }
        }
    }

    private enum AttackTimer
    {
        Look,
    }

    private sealed record AttackParameters(EntityId Target, int Strength, bool AsksForRoom) : RuleParameters;

    private readonly record struct AttackState(PlaceAround? Place, int Tried, WeakId Swing);

    private sealed record SwingParameters : RuleParameters;

    private sealed record SteerParameters(float Goal) : RuleParameters;

    private readonly record struct SteerState(float Goal);

    [JsonSerializable(typeof(AttackState))]
    [JsonSerializable(typeof(int))]
    [JsonSerializable(typeof(PlaceAround))]
    [JsonSerializable(typeof(SteerState))]
    private sealed partial class AttackForms : JsonSerializerContext;

    private sealed class RoomForEight : ClaimFit<int>
    {
        protected internal override Refusal? Check(EntityId target, ReadOnlySpan<int> present, in int wanted, WorldView world)
        {
            int sum = wanted;
            foreach (int other in present)
            {
                sum += other;
            }
            return sum > 8 ? new Refusal("too many attack") : null;
        }
    }

    private sealed class Attacker(WalkTests test) : Rule<AttackParameters, AttackState>, IReactTo<Attached>, IReactTo<Awoke>,
        IReactTo<WalkEnded>, IReactTo<StartedRuleEnded>, IReactToWatched<ClaimReleased>, IReactToTimer<AttackTimer>
    {
        private readonly WalkTests _test = test;

        protected internal override StackId? GetStack(AttackParameters parameters) => Orders;

        protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<AttackParameters> arriving) =>
            present.Parameters == arriving.Parameters ? StackAnswer.Renew(float.PositiveInfinity) : StackAnswer.KeepBoth;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.StartTimer(AttackTimer.Look, 0.5f, repeat: true);
            Choose(rule);
        }

        public void React(RuleContext rule, in Awoke happened) => GoOn(rule);

        public void React(RuleContext rule, in WalkEnded happened)
        {
            switch (happened.Result)
            {
                case WalkResult.Arrived:
                    GoOn(rule);
                    break;
                case WalkResult.NoPath or WalkResult.GaveUp or WalkResult.StoppedNearGoal:
                    SetState(rule, State(rule) with { Tried = State(rule).Tried + 1 });
                    Choose(rule);
                    break;
            }
        }

        public void React(RuleContext rule, in StartedRuleEnded happened)
        {
            if (happened.Rule == State(rule).Swing.Target && happened.Reason == EndReason.Finished)
            {
                GoOn(rule);
            }
        }

        public void ReactToWatched(RuleContext rule, EntityId watched, in ClaimReleased happened)
        {
            rule.StopWatching(watched);
            Choose(rule);
        }

        // Something may have kept it from a place that nobody reports, or the target has begun to walk.
        public void ReactToTimer(RuleContext rule, AttackTimer timer, int times)
        {
            if (State(rule).Place is not { } place)
            {
                Choose(rule);
            }
            else if (!rule.World.TryGetWalk(rule.Owner, out CurrentWalk walk)
                || (walk.Goal is { } goal && Vector3.Distance(place.GetPosition(MiddleOf(rule)), goal.Position) > 0.1f))
            {
                GoOn(rule);
            }
        }

        // Where the target is, or will be once it has arrived.
        private Vector3 MiddleOf(RuleContext rule) =>
            rule.World.TryGetWalk(Parameters(rule).Target, out CurrentWalk walk) && walk.Goal is { } goal
                ? goal.Position
                : _test.PositionOf(Parameters(rule).Target);

        private void Choose(RuleContext rule)
        {
            (EntityId target, int strength, bool asksForRoom) = Parameters(rule);
            if (!rule.Exists(target))
            {
                return;
            }
            PlaceAround wanted = PlaceAround.Toward(MiddleOf(rule), _test.PositionOf(rule.Owner), AttackDistance, radius: 0.5f);
            List<PlaceAround> free = [];
            PlacesAround.FindFree(rule.World, _test._places, target, wanted, free, rule.Id);
            if (asksForRoom)
            {
                Vector3 middle = MiddleOf(rule);
                WorldView world = rule.World;
                EntityId owner = rule.Owner;
                free.RemoveAll(place => !world.TryFindRoom(owner, new(place.GetPosition(middle)), 0, out _));
            }
            if (State(rule).Tried >= free.Count)
            {
                Wait(rule);
                return;
            }
            PlaceAround place = free[State(rule).Tried];
            rule.Claim(_test._places.On(target, place), _test._strength.On(target, strength))
                .Then((rule, _) =>
                {
                    SetState(rule, State(rule) with { Place = place });
                    GoOn(rule);
                })
                .IfRefused((rule, refusal) =>
                {
                    if (refusal.Claim?.Kind == _test._places)
                    {
                        Choose(rule);
                    }
                    else
                    {
                        Wait(rule);
                    }
                });
        }

        private void Wait(RuleContext rule)
        {
            EntityId target = Parameters(rule).Target;
            SetState(rule, default);
            rule.Release(_test._places, target);
            rule.Release(_test._strength, target);
            rule.Watch(target);
        }

        private void GoOn(RuleContext rule)
        {
            AttackState state = State(rule);
            EntityId target = Parameters(rule).Target;
            if (state.Place is not { } place || rule.Exists(state.Swing.Target) || !rule.Exists(target))
            {
                return;
            }
            Vector3 goal = place.GetPosition(MiddleOf(rule));
            if (Vector3.Distance(goal, _test.PositionOf(rule.Owner)) > 0.1f)
            {
                rule.Attach(rule.Owner, new Walk(new NavigationPlace(goal), speed: 2), Lasts.WhileAwake);
                return;
            }
            if (Vector3.Distance(_test.PositionOf(target), _test.PositionOf(rule.Owner)) > AttackDistance + 0.2f)
            {
                return;
            }
            SetState(rule, state with { Tried = 0, Swing = new WeakId(rule.Attach(rule.Owner, new SwingParameters(), Lasts.ByItself)) });
        }
    }

    private sealed class Swing(WalkTests test) : Rule<SwingParameters>, IAction, IReactTo<Ended>
    {
        private readonly WalkTests _test = test;

        protected internal override float GetDuration(SwingParameters parameters) => 0.5f;

        protected internal override StackId? GetStack(SwingParameters parameters) => new StackId("acts") { IsLine = true };

        public void React(RuleContext rule, in Ended happened)
        {
            if (happened.Reason == EndReason.Finished)
            {
                int body = _test._bodies.IndexOf(rule.Owner);
                _test._swings[body] = _test._swings.GetValueOrDefault(body) + 1;
            }
        }
    }

    private sealed class Steering : Rule<SteerParameters, SteerState>, IReactTo<Attached>, IReactTo<Renewed>
    {
        protected internal override StackId? GetStack(SteerParameters parameters) => Orders;

        protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<SteerParameters> arriving) =>
            StackAnswer.Renew(float.PositiveInfinity) with { State = new SteerState(arriving.Parameters.Goal) };

        public void React(RuleContext rule, in Attached happened)
        {
            SetState(rule, new SteerState(Parameters(rule).Goal));
            Go(rule);
        }

        public void React(RuleContext rule, in Renewed happened) => Go(rule);

        private static void Go(RuleContext rule) => rule.Attach(rule.Owner, new Walk(At(State(rule).Goal), speed: 1), Lasts.WhileAwake);
    }
}

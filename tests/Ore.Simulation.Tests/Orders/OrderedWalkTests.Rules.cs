// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Orders;

public sealed partial class OrderedWalkTests
{
    // Gives one order and hears how it went.
    private sealed record Giver(MoveTo? Walk, AttackOrder? Attack) : RuleParameters;

    private sealed record Stun : RuleParameters;

    private sealed record SwingAt : RuleParameters;

    private sealed record AttackOrder(EntityId Target) : RuleParameters
    {
        // To shoot from, or null to strike from a place beside them.
        public float? Range { get; init; }

        // How far a longer weapon reaches from a place beside them.
        public float Reach { get; init; } = OrderedWalkTests.Reach;

        // Null for that of the approach.
        public float? SettleSeconds { get; init; }
    }

    private readonly record struct AttackOrderState(WeakId Approach, WeakId Swing, bool IsInReach);

    [JsonSerializable(typeof(AttackOrderState))]
    private sealed partial class OrderedForms : JsonSerializerContext;

    private sealed class GiverRule(List<string> told) : Rule<Giver>, IReactTo<Attached>, IReactTo<StartedRuleEnded>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Attached happened)
        {
            Giver giver = Parameters(rule);
            rule.Attach(rule.Owner, (RuleParameters?)giver.Walk ?? giver.Attack!, Lasts.ByItself);
        }

        public void React(RuleContext rule, in StartedRuleEnded happened) =>
            _told.Add(happened.Why is { } why ? $"{happened.Reason}: {why.Reason}" : $"{happened.Reason}");
    }

    /// <summary>Ends an approach before it has begun, so that this one hears from its claim when it has ended.</summary>
    private sealed record Fickle(EntityId Target) : RuleParameters;

    private sealed class FickleRule : Rule<Fickle>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened) =>
            rule.Attach(new Attach(rule.Owner, new Approach(Parameters(rule).Target, Reach, 3)), out _)
                .Then(static (rule, outcome) => rule.End(outcome.Use));
    }

    /// <summary>Lets two attack its owner in the same call.</summary>
    private sealed record Leader(EntityId One, EntityId Other) : RuleParameters;

    private sealed class LeaderRule : Rule<Leader>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened)
        {
            rule.Attach(Parameters(rule).One, new AttackOrder(rule.Owner), Lasts.ByItself);
            rule.Attach(Parameters(rule).Other, new AttackOrder(rule.Owner), Lasts.ByItself);
        }
    }

    private sealed class StunRule(ConditionKind stunned) : Rule<Stun>
    {
        private readonly ConditionKind _stunned = stunned;

        protected internal override IEnumerable<Claim> GetClaims(Stun parameters, EntityId owner) => [_stunned.On(owner)];
    }

    private sealed record MakeWay : RuleParameters;

    private sealed class MakeWayRule(ClaimKind<BodyBlocking> blocking) : Rule<MakeWay>
    {
        private readonly ClaimKind<BodyBlocking> _blocking = blocking;

        protected internal override IEnumerable<Claim> GetClaims(MakeWay parameters, EntityId owner) => [_blocking.On(owner, BodyBlocking.MayBeMoved)];
    }

    private sealed class AttackRule : Rule<AttackOrder, AttackOrderState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<ReachChanged>,
        IReactTo<StartedRuleEnded>
    {
        protected internal override Lifetime? GetLifetime(AttackOrder parameters) => Lifetime.UntilDown;

        protected internal override StackId? GetStack(AttackOrder parameters) => Line;

        protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<AttackOrder> arriving) =>
            present.Parameters == arriving.Parameters ? StackAnswer.KeepPresent(new Refusal("already attacking")) : StackAnswer.KeepBoth;

        public void React(RuleContext rule, in Attached happened) => Begin(rule);

        public void React(RuleContext rule, in Awoke happened)
        {
            if (rule.Exists(State(rule).Approach.Target))
            {
                Strike(rule);
            }
            else
            {
                Begin(rule);
            }
        }

        public void React(RuleContext rule, in ReachChanged happened)
        {
            SetState(rule, State(rule) with { IsInReach = happened.IsInReach });
            Strike(rule);
        }

        public void React(RuleContext rule, in StartedRuleEnded happened)
        {
            if (happened.Rule == State(rule).Swing.Target)
            {
                Strike(rule);
            }
            else if (happened.Why is { } why)
            {
                rule.Fail(why);
            }
        }

        private static void Begin(RuleContext rule)
        {
            AttackOrder order = Parameters(rule);
            Approach approach = new(order.Target, order.Range ?? order.Reach, 3) { TakesPlace = order.Range is null, NeedsSight = order.Range is not null };
            approach = approach with { SettleSeconds = order.SettleSeconds ?? approach.SettleSeconds };
            SetState(rule, new AttackOrderState(new WeakId(rule.Attach(rule.Owner, approach, Lasts.WhileAwake)), default, false));
        }

        private static void Strike(RuleContext rule)
        {
            AttackOrderState state = State(rule);
            if (state.IsInReach && !rule.Exists(state.Swing.Target))
            {
                SetState(rule, state with { Swing = new WeakId(rule.Attach(rule.Owner, new SwingAt(), Lasts.WhileAwake)) });
            }
        }
    }

    private sealed class SwingRule(OrderedWalkTests test) : Rule<SwingAt>, IAction, IReactTo<Ended>
    {
        private readonly OrderedWalkTests _test = test;

        protected internal override float GetDuration(SwingAt parameters) => 0.5f;

        protected internal override StackId? GetStack(SwingAt parameters) => new StackId("acts") { IsLine = true };

        public void React(RuleContext rule, in Ended happened)
        {
            if (happened.Reason == EndReason.Finished)
            {
                _test._swings[rule.Owner] = _test._swings.GetValueOrDefault(rule.Owner) + 1;
            }
        }
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    // Walls that are higher than everybody.
    private sealed class Wall : ISolidGround
    {
        public (float X, float Z, float ToX, float ToZ)[] Boxes { get; set; } = [];

        public bool IsClear(Vector3 start, Vector3 target)
        {
            foreach ((float x, float z, float toX, float toZ) in Boxes)
            {
                float from = 0;
                float to = 1;
                Clip(start.X, target.X - start.X, x, toX, ref from, ref to);
                Clip(start.Z, target.Z - start.Z, z, toZ, ref from, ref to);
                if (from <= to)
                {
                    return false;
                }
            }
            return true;
        }

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit) => throw new NotSupportedException();

        private static void Clip(float start, float way, float low, float high, ref float from, ref float to)
        {
            if (way == 0)
            {
                to = start >= low && start <= high ? to : -1;
                return;
            }
            float one = (low - start) / way;
            float other = (high - start) / way;
            from = Math.Max(from, Math.Min(one, other));
            to = Math.Min(to, Math.Max(one, other));
        }
    }

    private sealed class CountingNavigator(INavigator inner) : INavigator
    {
        private readonly INavigator _inner = inner;

        public int Searches { get; private set; }

        // Whether it adds a corner 5 cm before the end of a path, as the height of the ground can ask for.
        public bool AddsLastCorner { get; set; }

        public long NodesOfASearch { get; set; }

        public long VisitedNodes => Searches * NodesOfASearch;

        public long Revision => _inner.Revision;

        public long Additions => _inner.Additions;

        public int AddAgentType(NavigationAgentType agentType) => _inner.AddAgentType(agentType);

        public bool TryLocate(int agentType, NavigationPlace place, out NavigationPlace ground) =>
            _inner.TryLocate(agentType, place, out ground);

        public bool CanStand(int agentType, NavigationPlace place, float radius) => _inner.CanStand(agentType, place, radius);

        public bool IsOpen(int agentType, NavigationPlace place, float radius) => _inner.IsOpen(agentType, place, radius);

        public bool CanReach(int agentType, NavigationPlace start, NavigationPlace goal, float range) =>
            _inner.CanReach(agentType, start, goal, range);

        public bool TryFindNearestReachable(int agentType, NavigationPlace start, NavigationPlace wanted, float within, out NavigationPlace found) =>
            _inner.TryFindNearestReachable(agentType, start, wanted, within, out found);

        public PathResult FindPath(in PathRequest request, List<NavigationPlace> corners)
        {
            Searches++;
            return _inner.FindPath(request, corners);
        }

        public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners) => _inner.IsClear(agentType, corners);

        public void AddHeights(int agentType, List<NavigationPlace> corners) =>
            AddLastCorner(agentType, corners);

        private void AddLastCorner(int agentType, List<NavigationPlace> corners)
        {
            _inner.AddHeights(agentType, corners);
            if (AddsLastCorner)
            {
                Vector3 last = Vector3.Normalize(corners[^1].Position - corners[^2].Position);
                corners.Insert(corners.Count - 1, new(corners[^1].Position - (0.05f * last)));
            }
        }

        public NavigationPlace MoveAlong(int agentType, NavigationPlace start, Vector3 target) =>
            _inner.MoveAlong(agentType, start, target);

        public int FindEdges(int agentType, NavigationPlace place, float radius, Span<GroundEdge> edges) =>
            _inner.FindEdges(agentType, place, radius, edges);

        public bool SetObstacle(ulong key, in NavigationObstacle obstacle) => _inner.SetObstacle(key, obstacle);

        public bool RemoveObstacle(ulong key) => _inner.RemoveObstacle(key);

        public void SetClosed(ulong key, bool closed) => _inner.SetClosed(key, closed);
    }
}

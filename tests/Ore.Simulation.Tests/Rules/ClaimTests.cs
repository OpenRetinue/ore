// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class ClaimTests
{
    private enum EffectTimer
    {
        Pulse,
    }

    private sealed record Effect(string Name, float For = float.PositiveInfinity) : RuleParameters
    {
        public bool Stuns { get; init; }

        public bool Counts { get; init; }

        public bool SleepsWhileHeld { get; init; }

        public bool ResistsStuns { get; init; }

        public double MaximumLife { get; init; }

        [JsonIgnore]
        public EntityId? ResistsStunsOf { get; init; }

        [JsonIgnore]
        public Func<EntityId, Claim[]>? Claims { get; init; }

        [JsonIgnore]
        public Action<RuleContext>? Attached { get; init; }

        [JsonIgnore]
        public Action<RuleContext>? Awoke { get; init; }

        [JsonIgnore]
        public Action<RuleContext>? SawRelease { get; init; }
    }

    private sealed class EffectRule(List<string> told, Func<ConditionKind> stunned) : Rule<Effect>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<ClaimLost>,
        IReactTo<ConditionBegan>, IReactTo<ConditionEnded>, IReactTo<ClaimChanged>, IReactToWatched<ClaimReleased>,
        IReactToTimer<EffectTimer>, IRefuse<Claiming>, IContribute<FullLife>
    {
        private readonly List<string> _told = told;
        private readonly Func<ConditionKind> _stunned = stunned;

        protected internal override float GetDuration(Effect parameters) => parameters.For;

        protected internal override bool DurationCountsWhileAsleep(Effect parameters) => parameters.Counts;

        protected internal override bool SleepsWhileHeld(Effect parameters) => parameters.SleepsWhileHeld;

        protected internal override IEnumerable<Claim> GetClaims(Effect parameters, EntityId owner) =>
            parameters.Stuns ? [_stunned().On(owner)] : parameters.Claims?.Invoke(owner) ?? [];

        public void React(RuleContext rule, in Attached happened)
        {
            Tell(rule, "attached");
            Parameters(rule).Attached?.Invoke(rule);
        }

        public void ReactToTimer(RuleContext rule, EffectTimer timer, int times) => Tell(rule, $"pulse x{times}");

        public void React(RuleContext rule, in Ended happened) => Tell(rule, "ended");

        public void React(RuleContext rule, in FellAsleep happened) => Tell(rule, $"asleep {happened.Reasons}");

        public void React(RuleContext rule, in Awoke happened)
        {
            Tell(rule, "awake");
            Parameters(rule).Awoke?.Invoke(rule);
        }

        public void React(RuleContext rule, in ClaimLost happened) =>
            Tell(rule, $"lost {happened.Kind} {happened.Reason}{(happened.NewHolder == default ? "" : " to another")}");

        public void React(RuleContext rule, in ConditionBegan happened) => Tell(rule, $"{happened.Kind} began");

        public void React(RuleContext rule, in ConditionEnded happened) => Tell(rule, $"{happened.Kind} ended");

        public void React(RuleContext rule, in ClaimChanged happened) => Tell(rule, $"{happened.Kind} changed");

        public void ReactToWatched(RuleContext rule, EntityId watched, in ClaimReleased happened) =>
            Parameters(rule).SawRelease?.Invoke(rule);

        public Refusal? Refuse(RuleAnswer rule, in Claiming request, Role role) =>
            (Parameters(rule).ResistsStuns || Parameters(rule).ResistsStunsOf == request.Source)
                && role.IsTarget
                && request.Claim.Kind == _stunned()
                ? new Refusal("it is immune")
                : null;

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions contributions)
        {
            if (Parameters(rule).MaximumLife != 0)
            {
                contributions.Add(Parameters(rule).MaximumLife);
            }
        }

        private void Tell(RuleContext rule, string what) => _told.Add($"{Parameters(rule).Name} {what}");
    }

    private sealed class LifeValue : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    // Room for widths of 10 together.
    private sealed class Room : ClaimFit<double>
    {
        protected internal override Refusal? Check(
            EntityId target, ReadOnlySpan<double> present, in double wanted, WorldView world)
        {
            double sum = wanted;
            foreach (double width in present)
            {
                sum += width;
            }
            return sum > 10 ? new Refusal("no room") : null;
        }
    }

    private readonly List<string> _told = [];
    private readonly List<Refusal> _refusals = [];
    private readonly ConditionKind _stunned;
    private readonly ConditionKind _body;
    private readonly ConditionKind _pose;
    private readonly ClaimKind<double> _place;
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly LinkKind _heldBy;
    private readonly EntityId _actor;
    private readonly EntityId _other;
    private readonly EntityId _target;
    private World _world;

    public ClaimTests()
    {
        RuleSchemaBuilder rules = new();
        ConditionKind stunned = null!;
        rules.AddRule("effect", 1, new EffectRule(_told, () => stunned));
        _stunned = stunned = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        _body = rules.AddClaim("body", new ClaimOptions { IsExclusive = true });
        _pose = rules.AddClaim("pose", new ClaimOptions { IsExclusive = true, StaysWhileHeld = true });
        _place = rules.AddClaim("place", 1, RuleForms.Default.Double, new ClaimOptions { StaysWhileHeld = true }, new Room());
        _life = rules.AddLife(new LifeValue());
        _heldBy = rules.States.AddLink("held-by", TargetRemoval.RemoveSource);
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _actor = CreateActor();
        _other = CreateActor();
        _target = CreateActor();
        Pause();
    }

    private EntityId CreateActor() => _world.Create(new NewEntity { States = [_life.WithFull()] });

    private void Pause()
    {
        _world.StepPaused();
        Assert.IsEmpty(_world.Errors);
    }

    private void Step(int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            _world.Step();
        }
    }

    private EntityId Attach(Effect effect, EntityId? owner = null)
    {
        EntityId use = _world.Attach(owner ?? _actor, effect);
        Pause();
        return use;
    }

    private void End(EntityId use)
    {
        _world.End(use);
        Pause();
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    private Action<RuleContext> Claims(params Claim[] claims) =>
        rule => rule.Claim(claims).IfRefused((_, refusal) => _refusals.Add(refusal));

    [TestMethod]
    public void AKindWhoseValueIsTooLargeToKeepInAClaimIsRefused()
    {
        JsonSerializerOptions options = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        JsonTypeInfo<Matrix3x2> big = (JsonTypeInfo<Matrix3x2>)options.GetTypeInfo(typeof(Matrix3x2));

        Assert.ThrowsExactly<ArgumentException>(() => new RuleSchemaBuilder().AddClaim("big", 1, big));
    }

    [TestMethod]
    public void ClaimsAreEqualWhenTheirValuesAre() =>
        Assert.AreEqual((true, false), (_place.On(_target, 8) == _place.On(_target, 8), _place.On(_target, 8) == _place.On(_target, 4)));

    [TestMethod]
    public void ConditionLastsFromTheFirstClaimToTheLast()
    {
        EntityId first = Attach(new Effect("first") { Stuns = true });
        EntityId second = Attach(new Effect("second") { Stuns = true });
        AssertTold("first attached", "first stunned began", "second attached");
        End(first);
        Assert.IsTrue(_world.View.Has(_actor, _stunned));
        AssertTold("first ended");

        // Replaced in one step.
        _world.Attach(_actor, new Effect("third") { Stuns = true });
        End(second);
        AssertTold("third attached", "second ended");
        Attach(new Effect("ear"));
        _told.Clear();
        _world.End(_world.View.GetClaims(_actor, _stunned)[0].Rule);
        Pause();
        AssertTold("third ended", "ear stunned ended");
    }

    [TestMethod]
    public void SeveralAreClaimedAllOrNone()
    {
        Attach(new Effect("first") { Claims = _ => [_place.On(_target, 8)] });
        Attach(new Effect("second") { Attached = Claims(_body.On(_target), _place.On(_target, 4)) });
        Assert.AreSame(_place, _refusals.Single().Claim!.Value.Kind);
        Assert.IsFalse(_world.View.Has(_target, _body));

        Assert.IsFalse(_world.Exists(Attach(new Effect("third") { Claims = _ => [_body.On(_target), _place.On(_target, 4)] })));
        Assert.IsFalse(_world.View.Has(_target, _body));
        Attach(new Effect("fourth") { Attached = Claims(_body.On(_target), _place.On(_target, 2)) });
        Assert.IsTrue(_world.View.Has(_target, _body));
        Assert.AreSequenceEqual([8.0, 2.0], _world.View.GetClaimValues(_target, _place).ToArray());
    }

    [TestMethod]
    public void HigherPriorityTakesAnExclusiveClaimOver()
    {
        Attach(new Effect("walk") { Claims = owner => [_body.On(owner)] });
        Attach(new Effect("second walk") { Attached = Claims(_body.On(_actor)) });
        Assert.HasCount(1, _refusals);
        _told.Clear();
        EntityId fling = Attach(new Effect("fling") { Claims = owner => [_body.On(owner, priority: 1)] });
        AssertTold("fling attached", "walk lost body Taken to another");
        Assert.AreEqual(fling, _world.View.GetClaims(_actor, _body)[0].Rule);
    }

    [TestMethod]
    public void ImmunityRefusesDeclaredClaimsAndLaterOnes()
    {
        Attach(new Effect("immune") { ResistsStuns = true });
        Assert.IsFalse(_world.Exists(Attach(new Effect("stun") { Stuns = true })));
        Attach(new Effect("later") { Attached = Claims(_stunned.On(_actor)) });
        Assert.Contains("it is immune", _refusals.Single().Reason);
        Assert.IsFalse(_world.View.Has(_actor, _stunned));
    }

    [TestMethod]
    public void ImmunityKnowsWhoClaims()
    {
        Attach(new Effect("immune") { ResistsStunsOf = _other });
        _world.Attach(new Attach(_actor, new Effect("theirs") { Stuns = true }) { Source = _other });
        Pause();
        Assert.IsFalse(_world.View.Has(_actor, _stunned));
        _world.Attach(new Attach(_actor, new Effect("another's") { Stuns = true }) { Source = _target });
        Pause();
        Assert.IsTrue(_world.View.Has(_actor, _stunned));
    }

    [TestMethod]
    public void HolderChangesAValueInItsPlaceIfItFits()
    {
        Attach(new Effect("first") { Claims = _ => [_place.On(_target, 4)], Awoke = Claims(_place.On(_target, 7)) });
        Attach(new Effect("second") { Claims = _ => [_place.On(_target, 4)] }, _other);
        Attach(new Effect("ear"), _target);
        _told.Clear();
        foreach (double expected in new[] { 4.0, 7.0 })
        {
            _world.Leave(_actor);
            _world.Return(_actor);
            Pause();
            Assert.AreEqual(expected, _world.View.GetClaimValues(_target, _place)[0]);
            _world.Remove(_other);
            Pause();
        }
        Assert.HasCount(1, _refusals);
        Assert.HasCount(1, _told.FindAll(line => line == "ear place changed"));
    }

    [TestMethod]
    public void RuleThatWaitsGetsWhatWasReleasedInItsSleep()
    {
        EntityId first = Attach(new Effect("first") { Claims = _ => [_place.On(_target, 8)] }, _other);
        Effect waiting = new("waiting")
        {
            Attached = rule =>
            {
                rule.Watch(_target);
                Claims(_place.On(_target, 8))(rule);
            },
            SawRelease = Claims(_place.On(_target, 8)),
            Awoke = Claims(_place.On(_target, 8)),
        };
        EntityId use = Attach(waiting);
        _world.Leave(_actor);
        End(first);
        Assert.IsFalse(_world.View.Has(_target, _place));
        _world.Return(_actor);
        Pause();
        Assert.AreEqual(use, _world.View.GetClaims(_target, _place)[0].Rule);

        EntityId next = Attach(waiting, _other);
        End(use);
        Assert.AreEqual(next, _world.View.GetClaims(_target, _place)[0].Rule);
    }

    [TestMethod]
    public void ClaimWhoseRoomWasTakenInSleepIsLost()
    {
        Attach(new Effect("first") { Claims = _ => [_place.On(_target, 8)] });
        _world.Leave(_actor);
        Pause();
        EntityId second = Attach(new Effect("second") { Claims = _ => [_place.On(_target, 8)] }, _other);
        _told.Clear();
        _world.Return(_actor);
        Pause();
        AssertTold("first awake", "first lost place NoLongerFits");
        Assert.AreEqual(second, _world.View.GetClaims(_target, _place)[0].Rule);
    }

    [TestMethod]
    public void ClaimIsSetAsideAlsoIfTheTimeIsOverInTheSameStep()
    {
        Attach(new Effect("stun", 0.5f) { Counts = true, Claims = _ => [_stunned.On(_target)] });
        Step(4);
        Assert.IsTrue(_world.View.Has(_target, _stunned));
        _world.Leave(_actor);
        Step(1);
        Assert.IsFalse(_world.View.Has(_target, _stunned));
    }

    [TestMethod]
    public void WakingTakesNothingOverWhateverItsPriority()
    {
        Attach(new Effect("first") { Claims = _ => [_body.On(_target, priority: 1)] });
        _world.Leave(_actor);
        Pause();
        EntityId second = Attach(new Effect("second") { Claims = _ => [_body.On(_target)] }, _other);
        _told.Clear();
        _world.Return(_actor);
        Pause();
        AssertTold("first awake", "first lost body NoLongerFits");
        Assert.AreEqual(second, _world.View.GetClaims(_target, _body)[0].Rule);
    }

    [TestMethod]
    public void ConditionsAreComparedAfterTheLateBeats()
    {
        Attach(new Effect("stun") { Stuns = true, Awoke = rule => rule.Release(_stunned, _actor) });
        Attach(new Effect("poison") { Attached = rule => rule.StartTimer(EffectTimer.Pulse, 0.2f, repeat: true, countsWhileAsleep: true) });
        _world.Leave(_actor);
        Step(5);
        _told.Clear();
        _world.Return(_actor);
        Pause();
        AssertTold("stun awake", "poison awake", "poison pulse x2", "stun stunned ended", "poison stunned ended");
    }

    [TestMethod]
    public void LossThatWasMadeGoodInSleepIsNotTold()
    {
        Attach(new Effect("first")
        {
            SleepsWhileHeld = true,
            Claims = _ => [_pose.On(_target)],
            Attached = rule =>
            {
                rule.Attach(new Attach(_actor, new Effect("stun", 0.1f) { Stuns = true }), out _);
                rule.Attach(new Attach(_other, new Effect("second") { Claims = _ => [_pose.On(_target, priority: 1)] }), out _);
                Claims(_pose.On(_target, priority: 2))(rule);
            },
        });
        Assert.IsFalse(_world.View.IsAwake(_world.View.GetClaims(_target, _pose)[0].Rule));
        _told.Clear();
        Step(1);
        AssertTold("stun ended", "first awake");
    }

    [TestMethod]
    public void ClaimEndsWithItsTarget()
    {
        Attach(new Effect("first") { Claims = _ => [_place.On(_target, 8)] });
        _told.Clear();
        _world.Remove(_target);
        Pause();
        AssertTold("first lost place TargetGone");
    }

    [TestMethod]
    public void RuleHearsOnWakingThatItsTargetWentMeanwhile()
    {
        Attach(new Effect("attack") { SleepsWhileHeld = true, Claims = _ => [_place.On(_target, 8)] });
        EntityId stun = Attach(new Effect("stun") { Stuns = true });
        _world.Remove(_target);
        Pause();
        // What was removed leaves the storage.
        Step(1);
        _told.Clear();
        End(stun);
        Step(1);
        AssertTold("stun ended", "attack awake", "attack lost place TargetGone");
    }

    [TestMethod]
    [DataRow(9, new[] { "poison awake", "poison pulse x4", "poison pulse x1", "poison ended" })]
    [DataRow(15, new[] { "poison pulse x5", "poison ended" })]
    public void BeatsThatCountOnAreToldBeforeTheEndAlsoWhileHeld(int releasedIn, string[] expected)
    {
        Attach(new Effect("poison", For: 1)
        {
            Counts = true,
            SleepsWhileHeld = true,
            Attached = rule =>
            {
                rule.StartTimer(EffectTimer.Pulse, 0.2f, repeat: true, countsWhileAsleep: true);
            },
        });
        EntityId stun = Attach(new Effect("stun") { Stuns = true }, _actor);
        Step(releasedIn - 1);
        _world.End(stun);
        Step(2);
        Assert.AreSequenceEqual(expected, _told.Where(told => told.StartsWith("poison", StringComparison.Ordinal)).TakeLast(expected.Length));
        Assert.HasCount(expected.Count(told => told.Contains("pulse", StringComparison.Ordinal)), _told.Where(told => told.Contains("pulse", StringComparison.Ordinal)));
    }

    // Claim changes wait until all who wake were told so, and the holder falls asleep before that.
    [TestMethod]
    [DataRow(false, "holder lost body TargetGone")]
    [DataRow(true, "holder lost body Taken to another")]
    public void LossIsToldOnWakingIfTheHolderSleepsBeforeItHears(bool isTaken, string expected)
    {
        Attach(new Effect("holder") { Claims = _ => [_body.On(_target)] }, _other);
        Attach(new Effect("first")
        {
            Awoke = rule =>
            {
                if (isTaken)
                {
                    rule.Claim(_body.On(_target, priority: 1));
                }
                else
                {
                    rule.Remove(_target);
                }
                rule.Leave(_other);
            },
        });
        _world.Create(new NewEntity { States = [_heldBy.WithTarget(_actor)], Rules = [new Effect("second")] });
        Pause();
        _world.Leave(_actor);
        Pause();
        _told.Clear();
        _world.Return(_actor);
        Pause();
        AssertTold("first awake", "holder asleep OwnerAway", "second awake");
        _world.Return(_other);
        Step(2);
        AssertTold("holder awake", expected);
    }

    [TestMethod]
    public void OnlyTheDifferenceIsToldOnReturn()
    {
        Attach(new Effect("ear"));
        EntityId pausing = Attach(new Effect("pausing", For: 2) { Stuns = true });
        _told.Clear();
        _world.Leave(_actor);
        Step(40);
        Assert.IsFalse(_world.View.Has(_actor, _stunned));
        AssertTold("ear asleep OwnerAway", "pausing asleep OwnerAway");
        _world.Return(_actor);
        Pause();
        AssertTold("ear awake", "pausing awake");
        Assert.IsTrue(_world.View.Has(_actor, _stunned));
        End(pausing);

        Attach(new Effect("counting", For: 2) { Stuns = true, Counts = true });
        _world.Leave(_actor);
        Step(40);
        _told.Clear();
        _world.Return(_actor);
        Pause();
        AssertTold("ear awake", "counting ended", "ear stunned ended");
    }

    [TestMethod]
    public void RuleThatSleepsWhileItsOwnerIsHeldKeepsOnlyWhatStays()
    {
        Attach(new Effect("ring") { SleepsWhileHeld = true, MaximumLife = 20, Claims = _ => [_place.On(_target, 8), _body.On(_target)] });
        _world.Request(_life.Heal, new Heal(_actor, 20));
        Pause();
        _told.Clear();
        EntityId stun = Attach(new Effect("stun") { Stuns = true }, _actor);
        AssertTold("stun attached", "ring stunned began", "stun stunned began", "ring asleep OwnerHeld");
        Assert.AreEqual(100, _world.View.Get(_actor, _life));
        Assert.IsTrue(_world.View.Has(_target, _place));
        Assert.IsFalse(_world.View.Has(_target, _body));
        End(stun);
        AssertTold("stun ended", "ring awake");
        Assert.IsTrue(_world.View.Has(_target, _body));
    }

    [TestMethod]
    public void RuleThatAlsoSleepsForAnotherReasonDoesNotCountForWhoeverIsRevived()
    {
        EntityId corpse = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Rules = [new Effect("ring") { SleepsWhileHeld = true, MaximumLife = 20 }],
        });
        Pause();
        Attach(new Effect("hold") { Claims = _ => [_stunned.On(corpse)] }, _other);
        _world.Request(_life.Kill, new Kill(corpse));
        _world.Request(_life.Revive, new Revive(corpse, 500));
        Pause();
        Assert.AreEqual(100, _world.View.Get(corpse, _life));
    }

    [TestMethod]
    public void DurationThatCountsOnEndsARuleWhileItsOwnerIsHeld()
    {
        EntityId counting = Attach(new Effect("counting", For: 1) { SleepsWhileHeld = true, Counts = true });
        EntityId pausing = Attach(new Effect("pausing", For: 1) { SleepsWhileHeld = true });
        Attach(new Effect("stun") { Stuns = true });
        Step(10);
        Assert.IsFalse(_world.Exists(counting));
        Assert.IsTrue(_world.Exists(pausing));
    }

    [TestMethod]
    public void ClaimsAreTheSameAfterALoad()
    {
        Attach(new Effect("ear"));
        EntityId first = Attach(new Effect("first") { Stuns = true });
        EntityId second = Attach(new Effect("second") { Stuns = true });
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream saved = new();
        using (Utf8JsonWriter writer = new(saved))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, saved.ToArray());
        Assert.AreEqual(first, _world.View.GetClaims(_actor, _stunned)[0].Rule);
        End(first);
        _told.Clear();
        End(second);
        AssertTold("second ended", "ear stunned ended");
    }
}

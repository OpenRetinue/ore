// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

/// <summary>What the game around a world asks for and hears.</summary>
[TestClass]
public sealed partial class HostTests
{
    private enum ScriptTimer
    {
        Late,
    }

    private sealed record Script(string Name) : RuleParameters
    {
        // Once its owner is healed, it heals them again by as much.
        public bool Echoes { get; init; }

        public Script? Gives { get; init; }

        public bool GivesFragile { get; init; }

        public bool Fails { get; init; }

        public bool Stuns { get; init; }

        public double? Strength { get; init; }
    }

    private sealed class ScriptRule(List<string> told) : Rule<Script>, IReactTo<Attached>, IReactTo<Ended>, IReactTo<LifeChanged>,
        IReactTo<StartedRuleEnded>, IReactToTimer<ScriptTimer>
    {
        private readonly List<string> _told = told;

        public required Func<Life> Life { get; init; }

        public required ConditionKind Stun { get; init; }

        protected internal override IEnumerable<Claim> GetClaims(Script parameters, EntityId owner) => parameters.Stuns ? [Stun.On(owner)] : [];

        protected internal override StackId? GetStack(Script parameters) => parameters.Strength is null ? null : new StackId("stack");

        protected internal override double? GetStrength(Script parameters) => parameters.Strength;

        protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Script> arriving) => StackAnswer.KeepBoth;

        public void React(RuleContext rule, in Attached happened)
        {
            Tell(rule, "attached");
            rule.StartTimer(ScriptTimer.Late, 0);
            if (Parameters(rule).Gives is { } next)
            {
                rule.Attach(rule.Owner, next, Lasts.ByItself);
            }
            if (Parameters(rule).GivesFragile)
            {
                rule.Attach(rule.Owner, new Fragile(), Lasts.ByItself);
            }
            if (Parameters(rule).Fails)
            {
                throw new InvalidOperationException("on purpose");
            }
        }

        public void React(RuleContext rule, in Ended happened) => Tell(rule, $"{happened.Reason} {happened.Why?.Reason}");

        public void React(RuleContext rule, in StartedRuleEnded happened) => Tell(rule, $"heard {happened.Reason} {happened.Why?.Reason}");

        public void React(RuleContext rule, in LifeChanged happened)
        {
            Tell(rule, $"life {happened.After}");
            if (Parameters(rule).Echoes)
            {
                rule.Request(Life().Heal, new Heal(rule.Owner, 1));
            }
        }

        public void ReactToTimer(RuleContext rule, ScriptTimer timer, int times) => Tell(rule, "late");

        private void Tell(RuleContext rule, string what) => _told.Add($"{Parameters(rule).Name} {what}".TrimEnd());
    }

    private sealed record Fragile : RuleParameters;

    private sealed class FragileRule(List<string> told) : Rule<Fragile>, IReactTo<Attached>, IReactTo<Ended>
    {
        private readonly List<string> _told = told;

        protected internal override bool EndsWhenItThrows => true;

        public void React(RuleContext rule, in Attached happened) => throw new InvalidOperationException("on purpose");

        public void React(RuleContext rule, in Ended happened)
        {
            _told.Add($"fragile {happened.Reason} {happened.Why?.Kind}");
            throw new InvalidOperationException("on purpose too");
        }
    }

    private readonly record struct SetMood(EntityId Of);

    private sealed class SetMoodOperation(StateKind<Grown> mood) : Operation<SetMood, SetMood>
    {
        private readonly StateKind<Grown> _mood = mood;

        protected internal override void Describe(in SetMood request, OperationScope scope)
        {
            scope.AddTarget(request.Of);
            scope.AllowChange(request.Of, _mood);
        }

        protected internal override SetMood Resolve(in SetMood request, OperationRolls rolls) => request;

        protected internal override void Apply(in SetMood request, in SetMood outcome, OperationChanges changes) =>
            changes.Set(request.Of, _mood, new Grown(1));

        protected internal override void Tell(in SetMood request, in SetMood outcome, OperationEvents events) => events.Tell(outcome);
    }

    private sealed record Bonus(double By) : RuleParameters
    {
        public double? Strength { get; init; }
    }

    private readonly record struct Grown(double By);

    [JsonSerializable(typeof(Grown))]
    private sealed partial class HostForms : JsonSerializerContext;

    // Contributes what it has grown to, which is more after each step.
    private sealed class BonusRule : Rule<Bonus, Grown>, IContribute<FullLife>, IRunEachStep
    {
        public StepPhase Phase => StepPhase.Decisions;

        protected internal override StackId? GetStack(Bonus parameters) => parameters.Strength is null ? null : new StackId("stack");

        protected internal override double? GetStrength(Bonus parameters) => parameters.Strength;

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions contributions) =>
            contributions.Add(State(rule).By);

        public void Run(RuleContext rule)
        {
            if (Parameters(rule).By > 0)
            {
                SetState(rule, new Grown(State(rule).By + Parameters(rule).By));
            }
        }
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private readonly List<string> _heard = [];
    private readonly Life _life;
    private readonly SetMoodOperation _setMood;
    private readonly World _world;

    public HostTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        _setMood = new SetMoodOperation(rules.States.AddState("mood", 1, HostForms.Default.Grown));
        rules.AddOperation("set mood", _setMood);
        ConditionKind stun = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        rules.AddRule("bonus", 1, new BonusRule(), HostForms.Default.Grown);
        rules.AddRule("fragile", 1, new FragileRule(_told));
        rules.AddRule("script", 1, new ScriptRule(_told) { Life = () => _life!, Stun = stun });
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
    }

    private EntityId Create(double life, params RuleParameters[] scripts) =>
        _world.Create(new NewEntity { States = [_life.WithValue(life)], Rules = scripts });

    [TestMethod]
    public void RequestLandsAtOnceAfterWhatWaitsAndTakesNoStep()
    {
        _world.Create(new NewEntity { Rules = [new Script("broken") { Fails = true }] });
        _world.Step();
        (long tick, long revision) = (_world.Tick, _world.Revision);
        EntityId actor = Create(97, new Script("echo") { Echoes = true });
        EntityId gone = _world.Attach(actor, new Script("gone"));
        _world.Land();
        _world.End(gone);
        _told.Clear();

        Assert.IsTrue(_world.TryRequest(_life.Heal, new Heal(actor, 1), out HealOutcome outcome, out Refusal? refusal));

        Assert.IsNull(refusal);
        Assert.AreEqual(1, outcome.Amount);
        Assert.AreSequenceEqual(["gone Cancelled", "echo life 98", "echo life 99", "echo life 100"], _told);
        Assert.AreEqual(tick, _world.Tick);
        Assert.IsGreaterThan(revision, _world.Revision);
        Assert.HasCount(1, _world.Errors);
        Assert.IsInstanceOfType<Script>(_world.View.GetParameters(gone), "What ended can be read until the next step.");
    }

    [TestMethod]
    public void ARuleThatEndsWhenItThrowsTellsWhoeverAttachedItOnce()
    {
        Create(50, new Script("asker") { GivesFragile = true });
        _world.Land();
        Assert.AreSequenceEqual(["asker attached", "fragile Failed ore:failed", "asker heard Failed on purpose"], _told);
        Assert.HasCount(2, _world.Errors);
    }

    [TestMethod]
    public void RequestThatDoesNotLandTellsWhy()
    {
        EntityId actor = Create(50, new Script("echo") { Echoes = true });
        _world.Land();
        Assert.IsFalse(_world.TryRequest(_life.Heal, new Heal(_world.Create(new NewEntity()), 1), out _, out Refusal? refusal));
        Assert.IsNotNull(refusal);

        _world.MostRequestsPerStep = 3;
        _world.Request(_life.Heal, new Heal(actor, 1));
        Assert.IsFalse(_world.TryRequest(_life.Heal, new Heal(actor, 1), out _, out refusal));
        Assert.AreEqual(Refusal.Dropped, refusal);
        Assert.HasCount(1, _world.Errors);

        // Each call has its own limit.
        _world.MostRequestsPerStep = 1000;
        Assert.IsTrue(_world.TryRequest(_life.Heal, new Heal(actor, 1), out _, out _));
    }

    [TestMethod]
    public void GameEndsARuleForAReason()
    {
        EntityId actor = Create(100);
        EntityId giver = _world.Attach(actor, new Script("giver") { Gives = new Script("order") });
        _world.Land();
        List<EntityId> rules = [];
        _world.View.FindRules(actor, rules);
        _told.Clear();
        _world.End(rules.Single(rule => rule != giver), EndReason.Failed, new Refusal("no way there"));
        _world.End(giver, EndReason.Finished);
        _world.Land();
        Assert.AreSequenceEqual(["order Failed no way there", "giver heard Failed no way there", "giver Finished"], _told);

        Assert.ThrowsExactly<ArgumentException>(() => _world.End(giver, EndReason.Failed));
        Assert.ThrowsExactly<ArgumentException>(() => _world.End(giver, EndReason.Finished, new Refusal("no way there")));
        Assert.ThrowsExactly<ArgumentException>(() => _world.End(giver, EndReason.OwnerDied));
    }

    private void Hear<TEvent>(string what)
        where TEvent : struct => _world.Events.Listen<TEvent>(happened =>
            _heard.Add($"{happened.Tick} {what} {happened.Target.Serial} {happened.Rule.Serial}"));

    private void AssertHeard(params string[] expected)
    {
        _world.Events.Deliver();
        Assert.AreSequenceEqual(expected, _heard);
        _heard.Clear();
    }

    [TestMethod]
    public void GameHearsWhatHappenedOnceAndInOrder()
    {
        EntityId actor = Create(50, new Script("listens"));
        _world.Land();
        Hear<LifeChanged>("life");
        Hear<Healed>("healed");
        Hear<Attached>("attached");
        Hear<Ended>("ended");
        EntityId rule = _world.Attach(actor, new Script("new"));
        _world.Request(_life.Heal, new Heal(actor, 1) { Source = actor });
        _world.End(rule);
        _world.Step();
        Assert.IsEmpty(_heard);
        string at = $"{actor.Serial} {rule.Serial}";
        AssertHeard($"1 attached {at}", $"1 healed {actor.Serial} 0", $"1 life {actor.Serial} 0", $"1 ended {at}");
        AssertHeard();
    }

    [TestMethod]
    public void GameHearsOfRulesThatHearNothingThemselves()
    {
        Hear<Attached>("attached");
        Hear<Ended>("ended");
        Hear<StartedRuleEnded>("started ended");
        EntityId actor = Create(50);
        EntityId strong = _world.Attach(actor, new Script("strong") { Strength = 2 });
        _world.Land();
        EntityId weak = _world.Attach(actor, new Script("weak") { Strength = 1 });
        _world.Land();
        _heard.Clear();
        _world.End(weak);
        _world.Land();
        Assert.IsFalse(_told.Any(told => told.StartsWith("weak", StringComparison.Ordinal)));
        _world.Events.Deliver();
        Assert.AreSequenceEqual(
            [$"0 attached {actor.Serial} {weak.Serial}", $"0 ended {actor.Serial} {weak.Serial}"], _heard.TakeLast(2));
        _heard.Clear();

        EntityId giver = _world.Attach(actor, new Script("giver") { Gives = new Script("gift") });
        _world.Land();
        List<EntityId> rules = [];
        _world.View.FindRules(actor, rules);
        EntityId gift = rules[^1];
        AssertHeard($"0 attached {actor.Serial} {giver.Serial}", $"0 attached {actor.Serial} {gift.Serial}");
        _world.End(giver);
        _world.Step();
        _world.Step();
        _world.End(gift);
        _world.Land();
        AssertHeard(
            $"1 ended {actor.Serial} {giver.Serial}", $"2 ended {actor.Serial} {gift.Serial}", $"2 started ended {actor.Serial} 0");

        EntityId sleeper = _world.Attach(actor, new Script("sleeper") { Strength = 1, Gives = new Script("gift") });
        _world.End(strong);
        _world.Land();
        _world.View.FindRules(actor, rules);
        gift = rules[^1];
        strong = _world.Attach(actor, new Script("strong") { Strength = 2 });
        _world.Land();
        _world.Events.Deliver();
        _heard.Clear();
        _world.End(gift);
        _world.Land();
        AssertHeard($"2 ended {actor.Serial} {gift.Serial}", $"2 started ended {actor.Serial} {sleeper.Serial}");
        _world.End(strong);
        _world.Land();
        Assert.Contains("sleeper heard Cancelled", _told);
        AssertHeard($"2 ended {actor.Serial} {strong.Serial}");
    }

    [TestMethod]
    public void GameHearsWhenARuleThatBeganAsleepWakes()
    {
        Hear<Attached>("attached");
        Hear<FellAsleep>("asleep");
        Hear<Awoke>("awoke");
        EntityId actor = Create(50);
        _world.Leave(actor);
        _world.Land();
        EntityId rule = _world.Attach(actor, new Script("aura"));
        _world.Land();
        AssertHeard($"0 attached {actor.Serial} {rule.Serial}", $"0 asleep {actor.Serial} {rule.Serial}");
        _world.Return(actor);
        _world.Land();
        AssertHeard($"0 awoke {actor.Serial} {rule.Serial}");
        Assert.AreEqual("aura attached", _told.Single());

        EntityId pair = Create(50, new Script("weak") { Strength = 1 }, new Script("strong") { Strength = 2 });
        _world.Land();
        List<EntityId> rules = [];
        _world.View.FindRules(pair, rules);
        AssertHeard(
            $"0 attached {pair.Serial} {rules[0].Serial}", $"0 attached {pair.Serial} {rules[1].Serial}",
            $"0 asleep {pair.Serial} {rules[0].Serial}");
        _world.End(rules[1]);
        _world.Land();
        AssertHeard($"0 awoke {pair.Serial} {rules[0].Serial}");
    }

    [TestMethod]
    public void WhatAHandlerCausesComesAfterWhatWaits()
    {
        (EntityId first, EntityId second) = (Create(50), Create(60));
        _world.Land();
        _world.Events.Listen<Healed>(happened =>
        {
            _heard.Add($"healed {happened.Event.Outcome.Heal.Amount}");
            if (happened.Event.Outcome.Heal.Amount == 1)
            {
                Assert.IsTrue(_world.TryRequest(_life.Heal, new Heal(happened.Target, 2), out _, out _));
                _world.Events.Deliver();
                _heard.Add("asked");
            }
        });
        _world.Request(_life.Heal, new Heal(first, 1));
        _world.Request(_life.Heal, new Heal(second, 3));
        _world.Step();
        AssertHeard("healed 1", "asked", "healed 3", "healed 2");
    }

    [TestMethod]
    public void NothingIsLostWhenAHandlerThrowsOrAnswersForEver()
    {
        EntityId actor = Create(50);
        _world.Land();
        bool throws = true;
        bool answers = false;
        _world.Events.Listen<Healed>(_ =>
        {
            _heard.Add("first");
            if (throws)
            {
                throws = false;
                throw new InvalidOperationException("on purpose");
            }
        });
        _world.Events.Listen<Healed>(_ =>
        {
            _heard.Add("second");
            if (answers)
            {
                _world.TryRequest(_life.Heal, new Heal(actor, 0.1), out HealOutcome _, out Refusal? _);
            }
        });
        _world.Request(_life.Heal, new Heal(actor, 1));
        _world.Step();
        Assert.ThrowsExactly<InvalidOperationException>(_world.Events.Deliver);
        AssertHeard("first", "second");

        answers = true;
        _world.LongestChain = 4;
        _world.Request(_life.Heal, new Heal(actor, 1));
        _world.Step();
        AssertHeard([.. Enumerable.Repeat<string[]>(["first", "second"], 4).SelectMany(heard => heard)]);
        Assert.HasCount(1, _world.Errors);
        answers = false;
        AssertHeard("first", "second");
    }

    [TestMethod]
    public void HandlerIsCalledOnlyForWhatIsToldWhileItListens()
    {
        EntityId actor = Create(50);
        _world.Land();
        List<IDisposable> listening = [];
        Listen("once", () => listening[0].Dispose());
        Listen("stops the next", () => listening[2].Dispose());
        Listen("stopped", () => { });
        Listen("last", () => { });
        _world.Request(_life.Heal, new Heal(actor, 1));
        _world.Land();
        Listen("late", () => { });
        AssertHeard("once", "stops the next", "last");
        listening[0].Dispose();
        _world.Request(_life.Heal, new Heal(actor, 1));
        _world.Land();
        AssertHeard("stops the next", "last", "late");

        void Listen(string name, Action then) => listening.Add(_world.Events.Listen<Healed>(_ =>
        {
            _heard.Add(name);
            then();
        }));
    }

    [TestMethod]
    public void RevisionOfAnEntityRisesWhenItsValuesMayChange()
    {
        EntityId actor = Create(50, new Script("talks") { Echoes = true });
        EntityId other = Create(50);
        _world.Step();
        long last = _world.View.GetRevision(actor);
        long ofOther = _world.View.GetRevision(other);

        _world.Request(_life.Heal, new Heal(actor, 10));
        AssertRises(false, "It has more life.");
        EntityId growing = _world.Attach(actor, new Bonus(1));
        AssertRises(true, "A rule that contributes was attached.");
        AssertRises(true, "Its state changed.");
        EntityId still = _world.Attach(actor, new Bonus(0));
        _world.End(growing);
        AssertRises(true, "One ended and another was attached.");
        AssertRises(false, "Nothing changed.");
        EntityId stun = _world.Attach(actor, new Script("stun") { Stuns = true });
        AssertRises(true, "It is stunned.");
        _world.End(stun);
        AssertRises(true, "It is no longer stunned.");
        _world.Attach(actor, new Bonus(0) { Strength = 1 });
        AssertRises(true, "Another was attached.");
        EntityId stronger = _world.Attach(actor, new Script("strong") { Strength = 2 });
        AssertRises(true, "A rule that contributes sleeps beside a stronger one.");
        _world.End(stronger);
        AssertRises(true, "It is awake again.");
        _world.Request(_setMood, new SetMood(actor));
        AssertRises(true, "Its mood changed.");
        _world.Leave(actor);
        AssertRises(true, "It left.");
        Assert.AreEqual(ofOther, _world.View.GetRevision(other));
        Assert.IsTrue(_world.Exists(still));

        void AssertRises(bool expected, string why)
        {
            _world.Step();
            long now = _world.View.GetRevision(actor);
            Assert.AreEqual(expected, now > last, why);
            last = now;
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void HearingAllocatesNothing()
    {
        EntityId actor = Create(50);
        int heard = 0;
        _world.Events.Listen<LifeChanged>(_ => heard++);
        long before = 0;
        for (int step = 0; step < 400; step++)
        {
            before = step == 200 ? GC.GetAllocatedBytesForCurrentThread() : before;
            _world.Request(_life.SetLife, new SetLife(actor, 60 + (step % 2)));
            _world.Step();
            _world.Events.Deliver();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(400, heard);
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class SleepTests
{
    private enum EffectTimer
    {
        Pulse,
    }

    private sealed record Effect(string Name, float For = float.PositiveInfinity) : RuleParameters
    {
        public float Every { get; init; }

        public bool Counts { get; init; }

        public double Harm { get; init; }

        public double MaximumLife { get; init; }

        public double? LeastLife { get; init; }

        public Lifetime? Lives { get; init; }

        public SleepReasons StaysAwakeWhile { get; init; }

        [JsonIgnore]
        public Action<RuleContext>? Attached { get; init; }

        [JsonIgnore]
        public Action<RuleContext>? FellAsleep { get; init; }

        [JsonIgnore]
        public Action<RuleContext>? Died { get; init; }
    }

    private sealed class EffectRule(List<string> told, Func<Life> life) : Rule<Effect>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<Left>, IReactTo<Returned>,
        IReactTo<Died>, IReactTo<LifeChanged>, IReactToTimer<EffectTimer>, IContribute<FullLife>, IReplace<HarmOutcome>
    {
        private readonly List<string> _told = told;
        private readonly Func<Life> _life = life;

        public ReplaceStage Stage => ReplaceStage.Floor;

        protected internal override float GetDuration(Effect parameters) => parameters.For;

        protected internal override Lifetime? GetLifetime(Effect parameters) => parameters.Lives;

        protected internal override SleepReasons GetStaysAwakeWhile(Effect parameters) => parameters.StaysAwakeWhile;

        protected internal override bool DurationCountsWhileAsleep(Effect parameters) => parameters.Counts;

        public void React(RuleContext rule, in Attached happened)
        {
            Effect effect = Parameters(rule);
            if (effect.Every > 0)
            {
                rule.StartTimer(EffectTimer.Pulse, effect.Every, repeat: true, countsWhileAsleep: effect.Counts);
            }
            effect.Attached?.Invoke(rule);
            Tell(rule, "attached");
        }

        public void React(RuleContext rule, in Ended happened) => Tell(rule, $"ended {happened.Reason}");

        public void React(RuleContext rule, in FellAsleep happened)
        {
            Tell(rule, $"asleep {happened.Reasons}");
            Parameters(rule).FellAsleep?.Invoke(rule);
        }

        public void React(RuleContext rule, in Awoke happened) => Tell(rule, $"awake {happened.Reasons}");

        public void React(RuleContext rule, in Left happened) => Tell(rule, "left");

        public void React(RuleContext rule, in Returned happened) => Tell(rule, "returned");

        public void React(RuleContext rule, in Died happened)
        {
            Tell(rule, "died");
            Parameters(rule).Died?.Invoke(rule);
        }

        public void React(RuleContext rule, in LifeChanged happened) => Tell(rule, $"life {happened.Before} to {happened.After}");

        public void ReactToTimer(RuleContext rule, EffectTimer timer, int times)
        {
            Tell(rule, $"pulse x{times}");
            if (Parameters(rule).Harm > 0)
            {
                rule.Request(_life().Harm, new Harm(rule.Owner, Parameters(rule).Harm * times));
            }
        }

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions contributions)
        {
            if (Parameters(rule).MaximumLife != 0)
            {
                contributions.Add(Parameters(rule).MaximumLife);
            }
        }

        public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role) =>
            Parameters(rule).LeastLife is { } least ? outcome.KeepLife(least) : outcome;

        private void Tell(RuleContext rule, string what) => _told.Add($"{rule.Tick} {Parameters(rule).Name} {what}");
    }

    private sealed class LifeValue : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private readonly LinkKind _heldBy;
    private readonly Move _move;
    private readonly Life _life;
    private readonly World _world;
    private readonly EntityId _actor;
    private LifeSettings _settings;

    public SleepTests()
    {
        RuleSchemaBuilder rules = new();
        Life life = null!;
        rules.AddRule("effect", 1, new EffectRule(_told, () => life));
        _heldBy = rules.States.AddLink("held-by", TargetRemoval.RemoveSource);
        _move = new Move(_heldBy);
        rules.AddOperation("move", _move);
        _life = life = rules.AddLife(new LifeValue(), settings: (_, _) => _settings);
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        _actor = _world.Create(new NewEntity { States = [_life.WithFull()] });
        _world.StepPaused();
    }

    private readonly record struct MoveItem(EntityId Item, EntityId To);

    private readonly record struct Moved;

    private sealed class Move(LinkKind heldBy) : Operation<MoveItem, Moved>
    {
        private readonly LinkKind _heldBy = heldBy;

        protected internal override void Describe(in MoveItem request, OperationScope scope)
        {
            scope.AddTarget(request.Item);
            scope.AllowChange(request.Item, _heldBy);
        }

        protected internal override Refusal? Check(in MoveItem request, WorldView world) => null;

        protected internal override Moved Resolve(in MoveItem request, OperationRolls rolls) => default;

        protected internal override void Apply(in MoveItem request, in Moved outcome, OperationChanges changes) =>
            changes.Link(request.Item, _heldBy, request.To);

        protected internal override void Tell(in MoveItem request, in Moved outcome, OperationEvents events) => events.Tell(outcome);
    }

    private EntityId Attach(Effect effect)
    {
        EntityId use = _world.Attach(_actor, effect);
        _world.StepPaused();
        return use;
    }

    private void Leave()
    {
        _world.Leave(_actor);
        Pause();
    }

    private void Return()
    {
        _world.Return(_actor);
        Pause();
    }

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
            Assert.IsEmpty(_world.Errors);
        }
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    [TestMethod]
    public void TimeLeftStandsStillWhileTheOwnerIsAway()
    {
        EntityId two = Attach(new Effect("two", For: 2));
        Attach(new Effect("four", For: 4));
        Step(10);
        _told.Clear();
        Leave();
        AssertTold("10 two left", "10 four left", "10 two asleep OwnerAway", "10 four asleep OwnerAway");

        Step(35);
        Assert.AreEqual(1.0f, _world.View.GetTimeLeft(two), 0.11f);
        AssertTold();
        Return();
        AssertTold("45 two awake OwnerAway", "45 four awake OwnerAway");
        Step(40);
        AssertTold("55 two ended Finished", "75 four ended Finished");
    }

    // The owner leaves in the step of the first beat and returns in the step in which the time ends.
    [TestMethod]
    [DataRow(false, new[] { "10 poison ended Finished" })]
    [DataRow(true, new[] { "10 poison pulse x5", "10 poison ended Finished" })]
    public void OnlyTimersThatCountOnAreToldInTheEnd(bool countsOn, string[] expected)
    {
        Attach(new Effect("poison", For: 1)
        {
            Counts = true,
            Attached = rule => rule.StartTimer(EffectTimer.Pulse, 0.2f, repeat: true, countsWhileAsleep: countsOn),
        });
        Step(1);
        _world.Leave(_actor);
        Step(8);
        _told.Clear();
        _world.Return(_actor);
        Step(1);
        AssertTold(expected);
    }

    [TestMethod]
    public void TimeThatCountsOnRunsOutWithoutTheRuleWaking()
    {
        Attach(new Effect("stun", For: 2) { Counts = true, MaximumLife = 20 });
        Step(10);
        Leave();
        Step(35);
        _told.Clear();
        Return();
        AssertTold("45 stun ended Finished");
    }

    // It strikes as often as it would have, and no longer than it lasts.
    [TestMethod]
    public void PoisonThatCountsOnStrikesOnceForAllThatFellDue()
    {
        Attach(new Effect("poison", For: 10) { Counts = true, Every = 1, Harm = 5 });
        Attach(new Effect("other") { Every = 1 });
        Step(30);
        Leave();
        Step(1000);
        _told.Clear();

        Return();
        AssertTold(
            "1030 other awake OwnerAway",
            "1030 poison pulse x7",
            "1030 other life 85 to 50",
            "1030 poison ended Finished");
        Step(10);
        AssertTold("1040 other pulse x1");
    }

    [TestMethod]
    public void WhoeverProtectsIsAwakeBeforeWhatFellDueStrikes()
    {
        Attach(new Effect("poison", For: 100) { Counts = true, Every = 1, Harm = 5 });
        Attach(new Effect("cannot die") { LeastLife = 1 });
        Step(10);
        Leave();
        Step(500);
        Return();
        Assert.AreEqual(LifeCondition.Up, _life.GetCondition(_world.View, _actor));
        Assert.AreEqual(1, _world.View.Get(_actor, _life));
    }

    [TestMethod]
    public void WhoeverDiesOnReturningWakesNoFurther()
    {
        Attach(new Effect("poison", For: 50) { Counts = true, Every = 1, Harm = 5, Lives = Lifetime.UntilRemoved });
        Attach(new Effect("later", For: 49) { Counts = true, Every = 1, Lives = Lifetime.UntilRemoved });
        Attach(new Effect("nature") { Lives = Lifetime.UntilRemoved, Every = 1, Counts = true });
        Attach(new Effect("bonus"));
        Step(10);
        Leave();
        Step(1000);
        _told.Clear();

        Return();
        AssertTold(
            "1010 nature awake OwnerAway",
            "1010 bonus awake OwnerAway",
            "1010 poison pulse x49",
            "1010 nature life 95 to 0",
            "1010 bonus life 95 to 0",
            "1010 nature died",
            "1010 bonus died",
            "1010 nature asleep OwnerDead",
            "1010 bonus ended OwnerDied");

        _world.Request(_life.Revive, new Revive(_actor, 10));
        Pause();
        AssertTold(
            "1010 nature awake OwnerDead",
            "1010 later pulse x48",
            "1010 nature pulse x100",
            "1010 poison ended Finished",
            "1010 later ended Finished");
    }

    [TestMethod]
    [DataRow(null, "ended OwnerDied", "ended OwnerDied")]
    [DataRow(Lifetime.UntilDown, "ended OwnerWentDown", "")]
    [DataRow(Lifetime.UntilAway, "ended OwnerDied", "ended OwnerDied")]
    [DataRow(Lifetime.UntilRemoved, "asleep OwnerDead", "ended OwnerRemoved")]
    public void LifetimeSaysWhatEndsARule(Lifetime? lives, string first, string second)
    {
        _settings = new LifeSettings { CanGoDown = true, DeathLine = 1 };
        Attach(new Effect("rule") { Lives = lives });
        _world.Request(_life.Harm, new Harm(_actor, 100));
        Pause();
        bool wentDown = lives == Lifetime.UntilDown;
        Assert.AreEqual(wentDown, _told.Contains($"0 rule {first}"));
        _world.Request(_life.Kill, new Kill(_actor));
        Pause();
        Assert.Contains($"0 rule {first}", _told);
        _world.Remove(_actor);
        Pause();
        Assert.IsTrue(wentDown || _told[^1] == $"0 rule {second}");
    }

    [TestMethod]
    public void RuleThatIsOnlyForTheActiveWorldEndsWhenItsOwnerLeaves()
    {
        Attach(new Effect("here") { Lives = Lifetime.UntilAway });
        Attach(new Effect("arrow") { StaysAwakeWhile = SleepReasons.OwnerAway, Every = 0.1f });
        Pause();
        _told.Clear();
        Leave();
        Step(1);
        Return();
        AssertTold("0 here left", "0 arrow left", "0 here ended OwnerLeft", "1 arrow pulse x1", "1 arrow returned");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CurseEndsInTheOperationThatKillsItsCaster(bool isAway)
    {
        EntityId caster = _world.Create(new NewEntity { States = [_life.WithFull()] });
        _world.Attach(new Attach(_actor, new Effect("curse")) { BoundTo = [caster] });
        EntityId revenge = default;
        _world.Attach(caster, new Effect("caster")
        {
            Died = rule => revenge = rule.Attach(_actor, new Effect("revenge"), Lasts.ByItself),
        });
        Pause();
        if (isAway)
        {
            Leave();
        }
        _told.Clear();

        _world.Request(_life.Kill, new Kill(caster));
        Pause();
        string[] expected = ["0 caster life 100 to 0", "0 caster died", "0 caster ended OwnerDied", "0 curse ended BondEnded"];
        AssertTold(isAway ? expected : [.. expected, "0 revenge attached"]);
        Assert.IsTrue(_world.Exists(revenge));

        _world.Attach(new Attach(_actor, new Effect("late")) { BoundTo = [caster] });
        Pause();
        AssertTold();
    }

    [TestMethod]
    public void NothingIsCutUntilTheOwnerReturns()
    {
        Attach(new Effect("bonus") { MaximumLife = 20 });
        Pause();
        _world.Request(_life.SetLife, new SetLife(_actor, 120));
        Pause();
        Leave();
        _world.Attach(_actor, new Effect("curse") { MaximumLife = -10 });
        EntityId everywhere = _world.Attach(_world.Entity, new Effect("everywhere") { MaximumLife = 1 });
        Pause();
        _world.End(everywhere);
        Pause();
        _told.Clear();

        Return();
        AssertTold("0 bonus awake OwnerAway", "0 curse attached", "0 bonus life 120 to 110", "0 curse life 120 to 110");
        Leave();
        _told.Clear();
        Return();
        AssertTold("0 bonus awake OwnerAway", "0 curse awake OwnerAway");
        Assert.AreEqual(110, _world.View.Get(_actor, _life));
    }

    // Whoever is brought back with full life has the life that its own rules allow once they are awake.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RulesThatWillWakeCountForTheLifeOfWhoeverIsRevived(bool isAway)
    {
        Attach(new Effect("nature") { Lives = Lifetime.UntilRemoved, MaximumLife = 20 });
        Attach(new Effect("over", For: 5) { Lives = Lifetime.UntilRemoved, Counts = true, MaximumLife = 30 });
        Attach(new Effect("witness") { Lives = Lifetime.UntilRemoved, StaysAwakeWhile = SleepReasons.OwnerDead | SleepReasons.OwnerAway });
        _world.Request(_life.Kill, new Kill(_actor));
        Pause();
        if (isAway)
        {
            Leave();
        }
        Step(100);
        _told.Clear();

        _world.Request(_life.Revive, new Revive(_actor, 500));
        Pause();
        Assert.AreEqual(120, _world.View.Get(_actor, _life));
        Assert.Contains("100 witness life 0 to 120", _told);
        if (isAway)
        {
            Return();
        }
        Assert.ContainsSingle(_told.Where(what => what.Contains(" life ", StringComparison.Ordinal)));
        Assert.AreEqual(120, _world.View.Get(_actor, _life));
    }

    [TestMethod]
    public void WhoeverIsAwayCannotBeReachedAndCanBeKilled()
    {
        Leave();
        _world.Request(_life.Harm, new Harm(_actor, 5));
        _world.Request(_life.Heal, new Heal(_actor, 5));
        _world.Request(_life.Strike, new Strike(_actor, _world.Entity, default));
        Pause();
        Assert.AreEqual(100, _world.View.Get(_actor, _life));
        Assert.AreEqual("it is away", _world.Check(_life.Strike, new Strike(_actor, _world.Entity, default))?.Reason);

        _world.Request(_life.Kill, new Kill(_actor));
        Pause();
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(_world.View, _actor));
        Assert.AreEqual("it is dead", _world.Check(_life.Heal, new Heal(_actor, 5))?.Reason);
    }

    [TestMethod]
    [DataRow(Lasts.ByItself, true, true)]
    [DataRow(Lasts.WithRule, true, false)]
    [DataRow(Lasts.WhileAwake, false, false)]
    public void WhatARuleStartedStaysAsItWasTold(Lasts lasts, bool afterLeaving, bool afterDeath)
    {
        EntityId other = _world.Create(new NewEntity());
        EntityId given = default;
        Attach(new Effect("aura") { Lives = Lifetime.UntilRemoved, Attached = rule => given = rule.Attach(other, new Effect("given"), lasts) });
        Pause();
        Assert.IsTrue(_world.Exists(given));
        Leave();
        Assert.AreEqual(afterLeaving, _world.Exists(given));
        _world.Request(_life.Kill, new Kill(_actor));
        Pause();
        Assert.AreEqual(afterDeath, _world.Exists(given));
    }

    // The rule would wait for ever for what it starts then.
    [TestMethod]
    [DataRow(false, false, true)]
    [DataRow(false, true, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    public void WhoeverIsToldThatItSleepsCannotStartATimerThatStandsStill(bool onDeath, bool countsOn, bool isError)
    {
        void Start(RuleContext rule) => rule.StartTimer(EffectTimer.Pulse, 1, countsWhileAsleep: countsOn);
        Attach(onDeath
            ? new Effect("rule") { Lives = Lifetime.UntilRemoved, Died = Start }
            : new Effect("rule") { Lives = Lifetime.UntilRemoved, FellAsleep = Start });
        _world.StepPaused();
        _world.Request(_life.Kill, new Kill(_actor));
        _world.StepPaused();
        Assert.HasCount(isError ? 1 : 0, _world.Errors);
        Step(20);
        _told.Clear();
        _world.Request(_life.Revive, new Revive(_actor, 100));
        Pause();
        AssertTold(isError ? ["20 rule awake OwnerDead"] : ["20 rule awake OwnerDead", "20 rule pulse x1"]);
    }

    [TestMethod]
    public void ItemsLeaveAndReturnWithWhoeverHoldsThem()
    {
        EntityId item = _world.Create(new NewEntity { States = [_heldBy.WithTarget(_actor)], Rules = [new Effect("item")] });
        EntityId loose = _world.Create(new NewEntity { Rules = [new Effect("loose")] });
        Pause();
        _told.Clear();
        Leave();
        _world.Request(_move, new MoveItem(loose, _actor));
        _world.Create(new NewEntity { States = [_heldBy.WithTarget(_actor)], Rules = [new Effect("new")] });
        _world.Return(item);
        Pause();
        AssertTold("0 item asleep OwnerAway", "0 loose asleep OwnerAway");
        Return();
        AssertTold("0 item awake OwnerAway", "0 loose awake OwnerAway", "0 new attached");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RuleAttachedWhileItsOwnerIsAwayBeginsOnReturn(bool countsOn)
    {
        Leave();
        Attach(new Effect("new", For: 2) { Counts = countsOn });
        EntityId never = Attach(new Effect("never"));
        Step(100);
        _world.End(never);
        Step(1);
        AssertTold();
        Return();
        Step(20);
        AssertTold("101 new attached", "121 new ended Finished");
    }

    [TestMethod]
    public void NobodyDeadGetsWhatLivesUntilDeath()
    {
        _world.Request(_life.Kill, new Kill(_actor));
        Attach(new Effect("poison"));
        Attach(new Effect("nature") { Lives = Lifetime.UntilRemoved });
        Attach(new Effect("corpse") { Lives = Lifetime.UntilRemoved, StaysAwakeWhile = SleepReasons.OwnerDead });
        Pause();
        AssertTold("0 corpse attached");
        _world.Request(_life.Revive, new Revive(_actor, 100));
        Pause();
        AssertTold("0 corpse life 0 to 100", "0 nature attached");
    }

    [TestMethod]
    public void RuleThatEndsWithAnotherOfTheSameOwnerIsToldNothingAfterItsEnd()
    {
        EntityId first = Attach(new Effect("first"));
        _world.Attach(new Attach(_actor, new Effect("bound")) { BoundTo = [first] });
        _world.Attach(new Attach(_actor, new Effect("nature") { Lives = Lifetime.UntilRemoved }) { BoundTo = [first] });
        Pause();
        _told.Clear();
        _world.Request(_life.Kill, new Kill(_actor));
        Pause();
        AssertTold(
            "0 first life 100 to 0",
            "0 bound life 100 to 0",
            "0 nature life 100 to 0",
            "0 first died",
            "0 bound died",
            "0 nature died",
            "0 first ended OwnerDied",
            "0 bound ended BondEnded",
            "0 nature ended BondEnded");
    }

    [TestMethod]
    public void RuleOfACorpseWakesWhenTheCorpseReturns()
    {
        Attach(new Effect("corpse", For: 10)
        {
            Lives = Lifetime.UntilRemoved,
            StaysAwakeWhile = SleepReasons.OwnerDead,
            Every = 1,
            Counts = true,
        });
        Leave();
        _world.Request(_life.Kill, new Kill(_actor));
        Step(20);
        _told.Clear();
        Return();
        AssertTold("20 corpse awake OwnerAway", "20 corpse pulse x2");
        Step(10);
        AssertTold("30 corpse pulse x1");
    }

    [TestMethod]
    public void RuleWakesWhenItsLastReasonToSleepIsGone()
    {
        Attach(new Effect("nature") { Lives = Lifetime.UntilRemoved });
        Leave();
        _world.Request(_life.Kill, new Kill(_actor));
        Pause();
        _told.Clear();
        Return();
        AssertTold();
        _world.Request(_life.Revive, new Revive(_actor, 100));
        Pause();
        AssertTold("0 nature awake OwnerDead");
    }
}

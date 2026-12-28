// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class QuestionTests
{
    private readonly record struct Blow(EntityId From, EntityId To, double Amount);

    private readonly record struct Hurt(double Incoming, double Absorbed, double Left);

    private readonly record struct Strength(EntityId Of);

    // Amounts with which a blow asks for the strength twice, or fails at the end.
    private const double Twice = 200;
    private const double Fails = 300;

    // Takes gold away, with the strength of the source added.
    private sealed class Strike(StateKind<int> gold, StrengthValue strength) : Operation<Blow, Hurt>
    {
        private readonly StateKind<int> _gold = gold;
        private readonly StrengthValue _strength = strength;

        protected internal override void Describe(in Blow request, OperationScope scope)
        {
            scope.AddTarget(request.To);
            scope.SetSource(request.From);
            scope.AllowChange(request.To, _gold);
        }

        protected internal override Hurt Resolve(in Blow request, OperationRolls rolls)
        {
            double strength = rolls.World.Get(_strength, new Strength(request.From));
            if (request.Amount == Twice)
            {
                strength += rolls.World.Get(_strength, new Strength(request.From));
            }
            return new Hurt(request.Amount + strength, 0, 0);
        }

        protected internal override Hurt Conclude(in Blow request, in Hurt outcome, WorldView world) =>
            request.Amount == Fails
                ? throw new FormatException()
                : outcome with { Left = world.Get(request.To, _gold) - outcome.Incoming };

        protected internal override void Apply(in Blow request, in Hurt outcome, OperationChanges changes) =>
            changes.Set(request.To, _gold, (int)outcome.Left);

        protected internal override void Tell(in Blow request, in Hurt outcome, OperationEvents events) => events.Tell(outcome);
    }

    private sealed class StrengthValue : Value<Strength>
    {
        protected internal override void Describe(in Strength question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in Strength question, WorldView world) => 10;
    }

    private delegate void Contributes(RuleAnswer rule, Contributions to);

    private delegate Refusal? Refuses(RuleAnswer rule, Blow blow, Role role);

    private sealed record BonusParameters([property: JsonIgnore] Contributes Give) : RuleParameters;

    private sealed class Bonus : Rule<BonusParameters>, IContribute<Strength>
    {
        public void Contribute(RuleAnswer rule, in Strength question, Role role, Contributions to) =>
            Parameters(rule).Give(rule, to);
    }

    private sealed record VetoParameters([property: JsonIgnore] Refuses Refuse) : RuleParameters;

    private sealed class Veto : Rule<VetoParameters>, IRefuse<Blow>, IContribute<Strength>
    {
        public void Contribute(RuleAnswer rule, in Strength question, Role role, Contributions to) => to.Add(1);

        public Refusal? Refuse(RuleAnswer rule, in Blow request, Role role) => Parameters(rule).Refuse(rule, request, role);
    }

    private abstract record ShieldParameters(
        string Name, int Charges, [property: JsonIgnore] Func<double, double> Takes) : RuleParameters;

    private sealed record EarlyParameters(string Name, int Charges, Func<double, double> Takes)
        : ShieldParameters(Name, Charges, Takes);

    private sealed record LateParameters(string Name, int Charges, Func<double, double> Takes)
        : ShieldParameters(Name, Charges, Takes);

    // Absorbs as often as it has charges.
    private abstract class Shield<TParameters>(List<string> told) : Rule<TParameters, WildState>,
        IReplace<Hurt>, IReactTo<OutcomeReplaced<Hurt>>, IReactTo<Hurt>, IReactTo<Ended>
        where TParameters : ShieldParameters
    {
        private readonly List<string> _told = told;

        public abstract ReplaceStage Stage { get; }

        public Hurt Replace(RuleAnswer rule, in Hurt outcome, Role role)
        {
            double takes = Parameters(rule).Takes(outcome.Incoming);
            if (!role.IsTarget || takes == 0)
            {
                return outcome;
            }
            int used = State(rule).Calls + 1;
            SetStateIfApplied(rule, new WildState(used));
            if (used == Parameters(rule).Charges)
            {
                rule.EndIfApplied();
            }
            return outcome with { Incoming = outcome.Incoming - takes, Absorbed = outcome.Absorbed + takes };
        }

        public void React(RuleContext rule, in OutcomeReplaced<Hurt> happened) => _told.Add(
            $"{Parameters(rule).Name} took {happened.After.Absorbed - happened.Before.Absorbed}, used {State(rule).Calls}");

        public void React(RuleContext rule, in Hurt happened) => _told.Add($"{Parameters(rule).Name} hurt {happened.Incoming}");

        public void React(RuleContext rule, in Ended happened) => _told.Add($"{Parameters(rule).Name} {happened.Reason}");
    }

    private sealed class EarlyShield(List<string> told) : Shield<EarlyParameters>(told)
    {
        public override ReplaceStage Stage => ReplaceStage.Cancel;
    }

    private sealed class LateShield(List<string> told) : Shield<LateParameters>(told)
    {
        public override ReplaceStage Stage => ReplaceStage.Absorb;
    }

    private sealed record OnceParameters : RuleParameters;

    // Is used up by its contribution, so it has nothing left to replace.
    private sealed class Once : Rule<OnceParameters>, IContribute<Strength>, IRefuse<Blow>, IReplace<Hurt>
    {
        public ReplaceStage Stage => ReplaceStage.Absorb;

        public void Contribute(RuleAnswer rule, in Strength question, Role role, Contributions to)
        {
            rule.EndIfApplied();
            to.Add(1);
        }

        public Refusal? Refuse(RuleAnswer rule, in Blow request, Role role) => new("used up already");

        public Hurt Replace(RuleAnswer rule, in Hurt outcome, Role role) => new(0, 0, 0);
    }

    private sealed record StrikerParameters([property: JsonIgnore] Action<RuleContext> Act) : RuleParameters;

    private sealed class Striker : Rule<StrikerParameters>, IReactTo<Attached>, IContribute<Strength>
    {
        public void React(RuleContext rule, in Attached happened) => Parameters(rule).Act(rule);

        public void Contribute(RuleAnswer rule, in Strength question, Role role, Contributions to) => to.Add(100);
    }

    private readonly List<string> _told = [];
    private readonly StateKind<int> _gold;
    private readonly StrengthValue _strength = new();
    private readonly Strike _strike;
    private readonly World _world;
    private readonly EntityId _from;
    private readonly EntityId _to;

    public QuestionTests()
    {
        RuleSchemaBuilder rules = new();
        _gold = rules.States.AddState("gold", 1, WildForms.Default.Int32);
        _strike = new Strike(_gold, _strength);
        rules.AddOperation("strike", _strike);
        rules.AddRule("bonus", 1, new Bonus());
        rules.AddRule("veto", 1, new Veto());
        rules.AddRule("early", 1, new EarlyShield(_told), WildForms.Default.WildState);
        rules.AddRule("late", 1, new LateShield(_told), WildForms.Default.WildState);
        rules.AddRule("once", 1, new Once());
        rules.AddRule("striker", 1, new Striker());
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        _from = _world.Create(new NewEntity { States = [_gold.WithValue(1000)] });
        _to = _world.Create(new NewEntity { States = [_gold.WithValue(1000)] });
        _world.StepPaused();
    }

    private double StrengthWith(params Contributes[] bonuses)
    {
        foreach (Contributes bonus in bonuses)
        {
            _world.Attach(_from, new BonusParameters(bonus));
        }
        _world.StepPaused();
        return _world.View.Get(_strength, new Strength(_from));
    }

    private int Gold(EntityId entity) => _world.View.Get(entity, _gold);

    [TestMethod]
    public void ContributionsCountStageByStage()
    {
        Assert.AreEqual(10, _world.View.Get(_strength, new Strength(_from)));
        Assert.AreEqual(24, StrengthWith(
            (_, to) => to.Multiply(0.5), (_, to) => to.Scale(0.3), (_, to) => to.Add(22), (_, to) => to.Scale(0.2)), 1e-9);
        Assert.AreEqual(15, StrengthWith((_, to) => to.AtMost(20), (_, to) => to.AtMost(15), (_, to) => to.AtLeast(3)));
        Assert.AreEqual(8, StrengthWith((_, to) => to.Set(7, 1), (_, to) => to.Set(8, 1), (_, to) => to.Set(9, 0)));

        // The rule attached last wins, whichever of them belongs to the world.
        _world.Attach(_world.Entity, new BonusParameters((_, to) => to.Set(1, 2)));
        Assert.AreEqual(2, StrengthWith((_, to) => to.Set(2, 2)));
    }

    [TestMethod]
    public void RuleThatFailsToAnswerIsLeftOut()
    {
        double strength = StrengthWith((_, to) => to.Add(5), (rule, to) =>
        {
            to.Add(100);
            rule.EndIfApplied();
            to.Add(double.NaN);
        });

        Assert.AreEqual(15, strength);
        Assert.AreEqual("bonus", Assert.ContainsSingle(_world.Errors).Name);
        _world.Request(_strike, new Blow(_from, _to, 1));
        _world.StepPaused();
        Assert.AreEqual(984, Gold(_to));
        _world.View.Get(_strength, new Strength(_from));
        Assert.HasCount(2, _world.Errors, "The rule that failed was used up.");
    }

    [TestMethod]
    public void ValueThatNeedsItselfIsAnErrorOfWhoeverAsks()
    {
        _world.Attach(_from, new BonusParameters((rule, to) => to.Add(rule.World.Get(_strength, new Strength(rule.Owner)))));
        _world.StepPaused();

        Assert.Contains("StrengthValue", Assert.Throws<InvalidOperationException>(() =>
            _world.View.Get(_strength, new Strength(_from))).Message);
        _world.Request(_strike, new Blow(_from, _to, 1));
        _world.StepPaused();
        Assert.AreEqual("strike", Assert.ContainsSingle(_world.Errors).Name);
        Assert.AreEqual(1000, Gold(_to));
    }

    [TestMethod]
    public void ValueOfSomethingAskedToChangeIsAnError()
    {
        _world.Attach(_from, new BonusParameters((rule, to) => to.Add(rule.World.Get(_to, _gold))));
        _world.Attach(_from, new StrikerParameters(rule =>
        {
            rule.Request(_strike, new Blow(_from, _to, 1));
            rule.World.Get(_strength, new Strength(_from));
        }));
        _world.StepPaused();

        Assert.AreEqual("striker", Assert.ContainsSingle(_world.Errors).Name);
        Assert.AreEqual(1000, Gold(_to));
    }

    [TestMethod]
    public void AnyoneWhoTakesPartCanRefuse()
    {
        EntityId other = _world.Create(new NewEntity());
        foreach (EntityId owner in new[] { _to, _from, _world.Entity, other })
        {
            EntityId veto = _world.Attach(owner, new VetoParameters((rule, blow, role) =>
            {
                _told.Add($"{role.IsTarget} {role.IsSource} {role.IsPlace}");
                return blow.Amount > 5 ? new Refusal("too hard") : null;
            }));
            _world.StepPaused();
            Assert.AreEqual(owner == other ? null : "too hard", _world.Check(_strike, new Blow(_from, _to, 6))?.Reason);
            Assert.IsNull(_world.Check(_strike, new Blow(_from, _to, 5)));
            _world.End(veto);
        }
        _world.StepPaused();
        Assert.AreSequenceEqual(
            ["True False False", "True False False", "False True False", "False True False", "False False True", "False False True"],
            _told);

        // Who strikes itself is asked once, and a question uses up nothing.
        _told.Clear();
        _world.Attach(_from, new VetoParameters((rule, _, role) =>
        {
            _told.Add($"{role.IsTarget} {role.IsSource}");
            rule.EndIfApplied();
            return null;
        }));
        _world.StepPaused();
        Assert.IsNull(_world.Check(_strike, new Blow(_from, _from, 5)));
        Assert.AreSequenceEqual(["True True"], _told);
        Assert.AreEqual(11, _world.View.Get(_strength, new Strength(_from)));
    }

    [TestMethod]
    public void OutcomeIsReplacedStageByStageAndUsesUpWhatItTook()
    {
        _world.Attach(_to, new LateParameters("late", 5, incoming => Math.Min(incoming, 4)));
        _world.Attach(_to, new LateParameters("later", 5, _ => 1));
        _world.Attach(_to, new EarlyParameters("early", 1, incoming => incoming / 2));
        _world.Attach(_from, new EarlyParameters("of the source", 1, incoming => incoming));
        _world.StepPaused();

        _world.Request(_strike, new Blow(_from, _to, 10));
        _world.StepPaused();
        _world.Request(_strike, new Blow(_from, _to, 10));
        _world.StepPaused();

        Assert.AreSequenceEqual(
            [
                "early took 10, used 1", "late took 4, used 1", "later took 1, used 1",
                "late hurt 5", "later hurt 5", "early hurt 5", "early Finished",
                "late took 4, used 2", "later took 1, used 2", "late hurt 15", "later hurt 15",
            ],
            _told);
        Assert.AreEqual(980, Gold(_to));
    }

    [TestMethod]
    public void NothingIsUsedUpByARefusedOperationOrAQuestion()
    {
        _world.Attach(_to, new LateParameters("shield", 1, incoming => incoming));
        _world.Attach(_from, new BonusParameters((rule, to) =>
        {
            rule.EndIfApplied();
            to.Add(1);
        }));
        _world.StepPaused();

        Assert.AreEqual(11, _world.View.Get(_strength, new Strength(_from)));
        Assert.AreEqual(11, _world.View.Get(_strength, new Strength(_from)));
        Assert.IsNull(_world.Check(_strike, new Blow(_from, _to, 1)));
        _world.Request(_strike, new Blow(_from, _to, Fails));
        _world.StepPaused();
        Assert.AreEqual(11, _world.View.Get(_strength, new Strength(_from)));
        EntityId veto = _world.Attach(_to, new VetoParameters((_, _, _) => new Refusal("no")));
        _world.Request(_strike, new Blow(_from, _to, 1));
        _world.StepPaused();
        Assert.AreEqual(11, _world.View.Get(_strength, new Strength(_from)));

        _world.End(veto);
        _world.Request(_strike, new Blow(_from, _to, 1));
        _world.Request(_strike, new Blow(_from, _to, 1));
        _world.StepPaused();
        Assert.AreEqual(10, _world.View.Get(_strength, new Strength(_from)));
        Assert.AreSequenceEqual(["shield took 12, used 1", "shield hurt 0", "shield Finished"], _told);
        Assert.AreEqual(989, Gold(_to));
    }

    [TestMethod]
    public void WhatARuleHasUsedUpIsNotForgottenWhenTheNextOneChecksSomething()
    {
        _world.Attach(_from, new BonusParameters((rule, to) =>
        {
            rule.EndIfApplied();
            to.Add(1);
        }));
        _world.Attach(_to, new LateParameters("shield", 5, incoming =>
        {
            _world.View.Check(new ChooseSet(_to, 1));
            return 1;
        }));
        _world.Request(_strike, new Blow(_from, _to, 1));
        _world.StepPaused();
        Assert.AreEqual(10, _world.View.Get(_strength, new Strength(_from)));
    }

    [TestMethod]
    public void RuleThatIsUsedUpIsNotAskedAgain()
    {
        _world.Attach(_from, new BonusParameters((rule, to) =>
        {
            rule.EndIfApplied();
            to.Add(5);
        }));
        _world.Request(_strike, new Blow(_from, _to, Twice));
        _world.StepPaused();

        Assert.AreEqual(1000 - 200 - 15 - 10, Gold(_to));
    }

    [TestMethod]
    public void RuleThatIsUsedUpWhileOthersAreAskedIsLeftOut()
    {
        _world.Attach(_from, new VetoParameters((rule, _, _) =>
        {
            rule.World.Get(_strength, new Strength(_from));
            return null;
        }));
        _world.Attach(_from, new OnceParameters());
        _world.Request(_strike, new Blow(_from, _to, 1));
        _world.StepPaused();

        // The second question, for the strength of the blow, finds it used up too. The veto adds 1.
        Assert.AreEqual(1000 - 12, Gold(_to));
    }

    [TestMethod]
    public void ValueThatIsNoNumberIsAnError()
    {
        Assert.AreEqual(10, StrengthWith((_, to) => to.Multiply(double.PositiveInfinity)));
        Assert.AreEqual("bonus", Assert.ContainsSingle(_world.Errors).Name);

        Assert.Contains("StrengthValue", Assert.Throws<InvalidOperationException>(() => StrengthWith(
            (_, to) => to.Multiply(double.MaxValue), (_, to) => to.Multiply(double.MaxValue), (_, to) => to.Multiply(0))).Message);
    }

    [TestMethod]
    public void RuleThatEndsAnswersOnlyForWhatItAskedItself()
    {
        EntityId helper = _world.Create(new NewEntity());
        _world.Attach(_from, new StrikerParameters(rule =>
        {
            rule.Request(_strike, new Blow(_from, _to, 0));
            rule.Attach(helper, new StrikerParameters(other => other.Request(_strike, new Blow(_from, _to, 0))), Lasts.ByItself);
            rule.End();
        }));
        _world.StepPaused();

        // 110 with its own bonus, and then 10 without.
        Assert.AreEqual(880, Gold(_to));
        Assert.IsEmpty(_world.Errors);
    }

    [TestMethod]
    [DoNotParallelize]
    public void SteadyQuestionsAllocateNothing()
    {
        for (int i = 0; i < 5; i++)
        {
            _world.Attach(_from, new BonusParameters(static (_, to) => to.Add(-2)));
            _world.Attach(_to, new LateParameters("shield", -1, static incoming => incoming / 2));
        }
        Run(50);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _world.Check(_strike, new Blow(_from, _to, 1));
            _world.View.Get(_strength, new Strength(_from));
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                _world.Request(_strike, new Blow(_from, _to, 1));
                _world.StepPaused();
                _world.Check(_strike, new Blow(_from, _to, 1));
                _world.View.Get(_strength, new Strength(_from));
            }
        }
    }
}

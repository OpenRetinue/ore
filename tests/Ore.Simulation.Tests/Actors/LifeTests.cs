// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Tests.Rules;

namespace Ore.Simulation.Tests.Actors;

[TestClass]
public sealed class LifeTests
{
    private static readonly DefinitionId Fire = new("fire");

    private static readonly LifeSettings Hero = new() { CanGoDown = true, DeathLine = 0.66, WakesAt = 0.4 };

    private readonly record struct FullMana(EntityId Of);

    private sealed class LifeValue : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed class ManaValue : Value<FullMana>
    {
        protected internal override void Describe(in FullMana question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullMana question, WorldView world) => 50;
    }

    private sealed record RingParameters(double Life, double Mana = 0) : RuleParameters;

    private sealed class Ring : Rule<RingParameters>, IContribute<FullLife>, IContribute<FullMana>
    {
        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions to) =>
            to.Add(Parameters(rule).Life);

        public void Contribute(RuleAnswer rule, in FullMana question, Role role, Contributions to) =>
            to.Add(Parameters(rule).Mana);
    }

    private sealed record RageParameters : RuleParameters;

    // Full life that depends on mana, so it falls without a rule that ends.
    private sealed class Rage(Func<Amount> mana) : Rule<RageParameters>, IContribute<FullLife>
    {
        private readonly Func<Amount> _mana = mana;

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions to) =>
            to.Add(rule.World.Get(question.Of, _mana()));
    }

    private sealed record RegrowParameters(double Amount) : RuleParameters;

    private enum RegrowTimer
    {
        Pulse,
    }

    private sealed class Regrow(Func<Life> life) : Rule<RegrowParameters>, IReactTo<Attached>, IReactToTimer<RegrowTimer>
    {
        private readonly Func<Life> _life = life;

        public void React(RuleContext rule, in Attached happened) => rule.StartTimer(RegrowTimer.Pulse, 1, repeat: true);

        public void ReactToTimer(RuleContext rule, RegrowTimer timer, int times) =>
            rule.Request(_life().Heal, new Heal(rule.Owner, Parameters(rule).Amount));
    }

    private sealed record ManaShieldParameters(double Share, bool Fails = false) : RuleParameters;

    private sealed class ManaShield(Func<Amount> mana) : Rule<ManaShieldParameters>, IReplace<HarmOutcome>
    {
        private readonly Func<Amount> _mana = mana;

        public ReplaceStage Stage => ReplaceStage.Absorb;

        public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role)
        {
            double paid = rule.PayIfApplied(_mana(), outcome.Left * Parameters(rule).Share);
            return Parameters(rule).Fails ? throw new FormatException() : outcome.Absorb(paid);
        }
    }

    private sealed record WardParameters(double Absorbs, double? LeastLife = null) : RuleParameters;

    private sealed class Ward : Rule<WardParameters>, IReplace<HarmOutcome>
    {
        public ReplaceStage Stage => ReplaceStage.Floor;

        public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role)
        {
            HarmOutcome absorbed = outcome.Absorb(Parameters(rule).Absorbs);
            return Parameters(rule).LeastLife is { } least ? absorbed.KeepLife(least) : absorbed;
        }
    }

    private sealed record ArmourParameters(double Resists, double Adds, double Heals = 0) : RuleParameters;

    // Resists fire, and strengthens what is done with its owner.
    private sealed class Armour : Rule<ArmourParameters>, IContribute<Resistance>, IContribute<HarmBound<AtLanding>>,
        IContribute<Heal>
    {
        public void Contribute(RuleAnswer rule, in Heal question, Role role, Contributions to)
        {
            to.Add(Parameters(rule).Heals);
            to.Add(Parameters(rule).Heals);
        }

        public void Contribute(RuleAnswer rule, in Resistance question, Role role, Contributions to)
        {
            if (role.IsTarget && question.Kind == Fire)
            {
                to.Add(Parameters(rule).Resists);
            }
        }

        public void Contribute(RuleAnswer rule, in HarmBound<AtLanding> question, Role role, Contributions to)
        {
            if (role.IsMeans)
            {
                to.Add(Parameters(rule).Adds);
            }
        }
    }

    private sealed record NoDeathParameters : RuleParameters;

    private sealed class NoDeath : Rule<NoDeathParameters>, IRefuse<Kill>, IRefuse<Revive>
    {
        protected internal override Lifetime? GetLifetime(NoDeathParameters parameters) => Lifetime.UntilRemoved;

        protected internal override SleepReasons GetStaysAwakeWhile(NoDeathParameters parameters) => SleepReasons.OwnerDead;

        public Refusal? Refuse(RuleAnswer rule, in Kill request, Role role) => new("not now");

        public Refusal? Refuse(RuleAnswer rule, in Revive request, Role role) => new("not now");
    }

    private sealed record EarParameters(string Name, bool HearsWhenDead = false) : RuleParameters;

    private sealed class Ear(List<string> told) : Rule<EarParameters>, IReactTo<LifeChanged>, IReactTo<WentDown>, IReactTo<Woke>,
        IReactTo<Died>, IReactTo<Revived>, IReactTo<AmountChanged>, IReactTo<AmountFilled>, IReactTo<Attached>, IReactInRole<Died, AsSource>
    {
        private readonly List<string> _told = told;

        protected internal override Lifetime? GetLifetime(EarParameters parameters) =>
            parameters.HearsWhenDead ? Lifetime.UntilRemoved : null;

        protected internal override SleepReasons GetStaysAwakeWhile(EarParameters parameters) =>
            parameters.HearsWhenDead ? SleepReasons.OwnerDead : SleepReasons.None;

        public void React(RuleContext rule, in Attached happened) => Hear(rule, "attached");

        public void React(RuleContext rule, in LifeChanged happened) =>
            Hear(rule, $"life {happened.Before} to {happened.After}{(happened.Source == default ? "" : " by someone")}"
                + (happened.Reason is LifeChangeReason.Setting or LifeChangeReason.LowerMaximum ? $" {happened.Reason}" : ""));

        public void React(RuleContext rule, in WentDown happened) => Hear(rule, "down");

        public void React(RuleContext rule, in Woke happened) => Hear(rule, "woke");

        public void React(RuleContext rule, in Died happened) => Hear(rule, "died");

        public void React(RuleContext rule, in Revived happened) => Hear(rule, "revived");

        public void React(RuleContext rule, in AmountChanged happened) =>
            Hear(rule, $"{happened.Amount} {happened.Before} to {happened.After}");

        public void React(RuleContext rule, in AmountFilled happened) => Hear(rule, $"{happened.Amount} full");

        public void ReactInRole(RuleContext rule, in Died happened, AsSource role) => Hear(rule, "killed");

        private void Hear(RuleContext rule, string what) => _told.Add($"{Parameters(rule).Name} {what}");
    }

    private sealed record AskParameters([property: JsonIgnore] Action<RuleContext> Act) : RuleParameters;

    private sealed class Ask : Rule<AskParameters>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened) => Parameters(rule).Act(rule);
    }

    // A game's own operation, which takes life from one and gives it to another in one go, and mana with it.
    private readonly record struct Drain(EntityId From, EntityId To, double Amount, double Mana = 0);

    private readonly record struct Drained(LifeChange Lost, LifeChange Gained);

    private sealed class DrainOperation(Life life, Amount mana) : Operation<Drain, Drained>
    {
        private readonly Life _life = life;
        private readonly Amount _mana = mana;

        protected internal override void Describe(in Drain request, OperationScope scope)
        {
            scope.AddTarget(request.From);
            scope.AddTarget(request.To);
            scope.AllowChange(request.From, _life);
            scope.AllowChange(request.To, _life);
            scope.AllowChange(request.From, _mana);
            scope.AllowChange(request.To, _mana);
        }

        protected internal override Drained Resolve(in Drain request, OperationRolls rolls)
        {
            LifeChange lost = _life.WorkOutHarm(rolls.World, request.From, request.Amount);
            return new Drained(lost, _life.WorkOutHealing(rolls.World, request.To, lost.Before - lost.After));
        }

        protected internal override void Apply(in Drain request, in Drained outcome, OperationChanges changes)
        {
            _life.Apply(outcome.Lost, source: default, changes);
            _life.Apply(outcome.Gained, source: default, changes);
            changes.Change(request.From, _mana, -15);
            changes.Change(request.From, _mana, -5);
            if (request.Mana > 0)
            {
                changes.Change(request.To, _mana, request.Mana);
            }
        }

        protected internal override void Tell(in Drain request, in Drained outcome, OperationEvents events)
        {
            Life.Tell(outcome.Lost, request.To, events);
            Life.Tell(outcome.Gained, request.To, events);
        }
    }

    private sealed class LevelLogger : ILogger<World>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Levels.Add(logLevel);
    }

    private readonly List<string> _told = [];
    private readonly LevelLogger _log = new();
    private readonly Life _life;
    private readonly Amount _mana;
    private readonly DrainOperation _drain;
    private readonly RuleSchema _schema;
    private readonly World _world;
    private LifeSettings _settings = Hero;

    public LifeTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new LifeValue(), (_, _) => _settings);
        _mana = rules.AddAmount("mana", new ManaValue(), static entity => new FullMana(entity));
        _drain = new DrainOperation(_life, _mana);
        rules.AddOperation("drain", _drain);
        rules.AddRule("ring", 1, new Ring());
        rules.AddRule("rage", 1, new Rage(() => _mana));
        rules.AddRule("regrow", 1, new Regrow(() => _life));
        rules.AddRule("mana shield", 1, new ManaShield(() => _mana));
        rules.AddRule("ward", 1, new Ward());
        rules.AddRule("armour", 1, new Armour());
        rules.AddRule("no death", 1, new NoDeath());
        rules.AddRule("ear", 1, new Ear(_told));
        rules.AddRule("ask", 1, new Ask());
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, _log);
    }

    private EntityId Create(double life, double mana = 50, params RuleParameters[] rules)
    {
        EntityId actor = _world.Create(new NewEntity { States = [_life.WithValue(life), _mana.WithValue(mana)], Rules = rules });
        _world.StepPaused();
        return actor;
    }

    private HarmOutcome? Harm(EntityId target, double amount) => Harm(new Harm(target, amount));

    // What came of it, or null when it was refused.
    private HarmOutcome? Harm(Harm harm)
    {
        HarmOutcome? result = null;
        _world.Attach(_world.Entity, new AskParameters(rule =>
        {
            rule.Request(_life.Harm, harm).Then((_, outcome) => result = outcome);
            rule.End();
        }));
        _world.StepPaused();
        return result;
    }

    private void Heal(EntityId target, double amount)
    {
        _world.Request(_life.Heal, new Heal(target, amount));
        _world.StepPaused();
    }

    private void End(EntityId rule)
    {
        _world.End(rule);
        _world.StepPaused();
    }

    private EntityId Attach(EntityId owner, RuleParameters parameters)
    {
        EntityId rule = _world.Attach(owner, parameters);
        _world.StepPaused();
        return rule;
    }

    private void AssertLife(double life, LifeCondition condition, EntityId actor)
    {
        Assert.AreEqual(life, _world.View.Get(actor, _life), 1e-9);
        Assert.AreEqual(condition, _life.GetCondition(_world.View, actor));
        Assert.IsEmpty(_world.Errors);
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    [TestMethod]
    public void HeroFallsWakesAndDies()
    {
        EntityId hero = Create(10);
        Attach(hero, new EarParameters("hero"));
        EntityId foe = Create(100, rules: new EarParameters("foe"));
        _told.Clear();

        Harm(new Harm(hero, 30) { Source = foe });
        AssertLife(-20, LifeCondition.Down, hero);
        AssertTold("hero life 10 to -20 by someone", "hero down");

        Heal(hero, 59);
        AssertLife(39, LifeCondition.Down, hero);
        Heal(hero, 1);
        AssertLife(40, LifeCondition.Up, hero);
        AssertTold("hero life -20 to 39", "hero life 39 to 40", "hero woke");

        Harm(hero, 50);
        AssertTold("hero life 40 to -10", "hero down");
        HarmOutcome? last = Harm(new Harm(hero, 500) { Source = foe });
        AssertLife(-66, LifeCondition.Dead, hero);
        Assert.AreEqual(56, last?.LifeLost);
        AssertTold("hero life -10 to -66 by someone", "hero died", "foe killed");
    }

    [TestMethod]
    public void ActorThatCannotGoDownDiesAtOnce()
    {
        _settings = new LifeSettings { LeastLife = 5 };
        EntityId creature = Create(10, rules: new EarParameters("creature"));
        _told.Clear();

        Harm(creature, 5);
        AssertLife(5, LifeCondition.Up, creature);
        Harm(creature, 30);
        AssertLife(0, LifeCondition.Dead, creature);
        AssertTold("creature life 10 to 5", "creature life 5 to 0", "creature died");

        EntityId weak = Create(10);
        Harm(weak, 7);
        AssertLife(3, LifeCondition.Dead, weak);

        // One that was created down, though it cannot go there by harm.
        EntityId fallen = _world.Create(new NewEntity { States = [_life.WithValue(2), _life.WithCondition(LifeCondition.Down)] });
        Harm(fallen, 1);
        AssertLife(1, LifeCondition.Down, fallen);
        Harm(fallen, 1);
        AssertLife(0, LifeCondition.Dead, fallen);
    }

    [TestMethod]
    public void WithoutADeathLineOnlyKillingEndsIt()
    {
        _settings = new LifeSettings { CanGoDown = true };
        EntityId hero = Create(10);

        Harm(hero, 30);
        Harm(hero, 30);
        AssertLife(0, LifeCondition.Down, hero);
        EntityId guard = Attach(hero, new NoDeathParameters());
        _world.Request(_life.Kill, new Kill(hero));
        _world.StepPaused();
        AssertLife(0, LifeCondition.Down, hero);

        Heal(hero, 1);
        AssertLife(1, LifeCondition.Up, hero);
        End(guard);
        Attach(hero, new EarParameters("hero"));
        _world.Request(_life.Kill, new Kill(hero));
        _world.StepPaused();
        AssertLife(0, LifeCondition.Dead, hero);
        AssertTold("hero attached", "hero life 1 to 0", "hero died");
    }

    [TestMethod]
    public void DeadAreBroughtBackAndNotHealed()
    {
        EntityId hero = Create(100);
        Assert.AreEqual("it is not dead", _world.Check(_life.Revive, new Revive(hero, 50))?.Reason);
        _world.Request(_life.Kill, new Kill(hero));
        _world.StepPaused();
        EntityId guard = Attach(hero, new NoDeathParameters());
        _log.Levels.Clear();

        Heal(hero, 50);
        Assert.IsNull(Harm(hero, 50));
        _world.Request(_life.Kill, new Kill(hero));
        _world.StepPaused();
        AssertLife(0, LifeCondition.Dead, hero);
        Assert.AreSequenceEqual([LogLevel.Debug, LogLevel.Debug, LogLevel.Debug], _log.Levels);

        Assert.AreEqual("not now", _world.Check(_life.Revive, new Revive(hero, 50))?.Reason);
        End(guard);
        Attach(hero, new EarParameters("hero", HearsWhenDead: true));
        _world.Request(_life.Revive, new Revive(hero, 500));
        _world.StepPaused();
        AssertLife(100, LifeCondition.Up, hero);
        AssertTold("hero attached", "hero life 0 to 100", "hero revived");
    }

    [TestMethod]
    public void WhoeverIsBroughtBackHasTheLeastLifeWithWhichTheyStand()
    {
        _settings = new LifeSettings { LeastLife = 5 };
        EntityId hero = Create(100);
        _world.Request(_life.Kill, new Kill(hero));
        _world.StepPaused();
        _world.Request(_life.Revive, new Revive(hero, 1));
        _world.StepPaused();
        AssertLife(5, LifeCondition.Up, hero);

        _world.Request(_life.Kill, new Kill(hero));
        _world.StepPaused();
        _settings = new LifeSettings { LeastLife = 5000 };
        Assert.AreEqual(new DefinitionId("ore:could-not-stand"), _world.Check(_life.Revive, new Revive(hero, 50))?.Kind);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RuleGoesOnHealingWhoIsDownAndNotWhoIsDead(bool isKilled)
    {
        EntityId hero = Create(10, rules: new RegrowParameters(15));
        Harm(hero, 30);
        if (isKilled)
        {
            _world.Request(_life.Kill, new Kill(hero));
        }

        for (int step = 0; step < 30; step++)
        {
            _world.Step();
        }
        AssertLife(isKilled ? -20 : 25, isKilled ? LifeCondition.Dead : LifeCondition.Down, hero);
        for (int step = 0; step < 10; step++)
        {
            _world.Step();
        }
        AssertLife(isKilled ? -20 : 40, isKilled ? LifeCondition.Dead : LifeCondition.Up, hero);
    }

    [TestMethod]
    public void OutcomeNamesFourAmounts()
    {
        EntityId foe = Create(100, rules: new ArmourParameters(1, 60));
        EntityId target = Create(5, rules: [new ArmourParameters(0.25, 1000), new WardParameters(10)]);

        HarmOutcome outcome = Harm(new Harm(target, 40, Fire) { Means = foe })!.Value;
        Assert.AreEqual(100, outcome.BeforeResistance);
        Assert.AreEqual(75, outcome.AfterResistance);
        Assert.AreEqual(10, outcome.Absorbed);
        Assert.AreEqual(65, outcome.Left);
        Assert.AreEqual(65, outcome.LifeLost);
        AssertLife(-60, LifeCondition.Down, target);

        Assert.AreEqual(0, Harm(new Harm(foe, 40, Fire))!.Value.AfterResistance);
        Assert.AreEqual(40, Harm(foe, 40)!.Value.LifeLost);
    }

    [TestMethod]
    public void ShieldPaysFromManaAndTheNextSeesWhatIsLeft()
    {
        EntityId hero = Create(100, 40, new ManaShieldParameters(0.5), new ManaShieldParameters(0.5), new EarParameters("hero"));
        Assert.IsNull(_world.Check(_life.Harm, new Harm(hero, 60)));
        _told.Clear();

        // 30 of 60, and then only 10 of the 15 that the second one wants.
        Assert.AreEqual(40, Harm(hero, 60)?.Absorbed);
        AssertLife(80, LifeCondition.Up, hero);
        Assert.AreEqual(0, _world.View.Get(hero, _mana));
        AssertTold("hero life 100 to 80", "hero mana 40 to 0");

        EntityId other = Create(100, 40, new ManaShieldParameters(0.5, Fails: true));
        Assert.AreEqual(0, Harm(other, 60)?.Absorbed);
        Assert.AreEqual(40, _world.View.Get(other, _mana));

        EntityId dead = Create(100, 40, new ManaShieldParameters(0.5));
        _world.Request(_life.Kill, new Kill(dead));
        Assert.IsNull(Harm(dead, 60));
        Assert.AreEqual(40, _world.View.Get(dead, _mana));
    }

    [TestMethod]
    public void RuleThatKeepsLifeKeepsFromFallingAndDying()
    {
        EntityId friend = Create(10);
        EntityId ward = Attach(friend, new WardParameters(0, LeastLife: 1));
        HarmOutcome? outcome = Harm(friend, 500);
        AssertLife(1, LifeCondition.Up, friend);
        Assert.AreEqual(9, outcome?.LifeLost);
        Assert.AreEqual(500, outcome?.Left);

        End(ward);
        Harm(friend, 31);
        Attach(friend, new WardParameters(0, LeastLife: 1));
        Harm(friend, 500);
        AssertLife(-30, LifeCondition.Down, friend);
    }

    [TestMethod]
    [DataRow(false, LifeCondition.Up)]
    [DataRow(true, LifeCondition.Down)]
    public void RuleThatKeepsLifeKeepsFromDyingWhereNobodyCouldStand(bool canGoDown, LifeCondition expected)
    {
        _settings = new LifeSettings { CanGoDown = canGoDown, LeastLife = 5 };
        EntityId friend = Create(10);
        EntityId ward = Attach(friend, new WardParameters(0, LeastLife: 1));
        Harm(friend, 500);
        AssertLife(1, expected, friend);

        // Keeping it from going below 0 keeps nobody alive.
        End(ward);
        EntityId other = Create(10, rules: new WardParameters(0, LeastLife: 0));
        Harm(other, 500);
        AssertLife(0, canGoDown ? LifeCondition.Down : LifeCondition.Dead, other);
    }

    [TestMethod]
    public void AskingForHarmToWhatHasNoLifeIsAWarning()
    {
        EntityId chest = _world.Create(new NewEntity());
        _world.Request(_life.Harm, new Harm(chest, 1));
        _world.Request(_life.Heal, new Heal(chest, 1));
        _world.Request(_life.Kill, new Kill(chest));
        _world.StepPaused();
        Assert.AreSequenceEqual([LogLevel.Warning, LogLevel.Warning, LogLevel.Warning], _log.Levels);

        _log.Levels.Clear();
        _world.Remove(chest);
        _world.Request(_life.Harm, new Harm(chest, 1));
        _world.StepPaused();
        Assert.AreSequenceEqual([LogLevel.Debug], _log.Levels);
    }

    [TestMethod]
    public void HarmThatIsAbsorbedDecidesNothing()
    {
        EntityId hero = Create(150, rules: new EarParameters("hero"));
        EntityId ring = Attach(hero, new RingParameters(50));
        Heal(hero, 50);
        Harm(hero, 230);
        End(ring);
        EntityId ward = Attach(hero, new WardParameters(1000));
        _told.Clear();

        // It lies below the death line of 66 already.
        Harm(hero, 10);
        AssertLife(-80, LifeCondition.Down, hero);
        End(ward);
        ward = Attach(hero, new WardParameters(0, LeastLife: 1));
        Harm(hero, 10);
        AssertLife(-80, LifeCondition.Down, hero);
        AssertTold();
        End(ward);
        Assert.AreEqual(0, Harm(hero, 10)?.LifeLost);
        AssertLife(-80, LifeCondition.Dead, hero);
        AssertTold("hero died");
    }

    [TestMethod]
    public void MaximumThatFallsWithARuleCutsForGood()
    {
        EntityId hero = Create(100, rules: new EarParameters("hero"));
        EntityId ring = Attach(hero, new RingParameters(50, 10));
        AssertLife(100, LifeCondition.Up, hero);
        Assert.AreEqual(150, _world.View.GetMaximum(hero, _life));
        Heal(hero, 500);
        _told.Clear();

        End(ring);
        AssertTold("hero life 150 to 100 LowerMaximum");
        Attach(hero, new RingParameters(50));
        AssertLife(100, LifeCondition.Up, hero);
        Attach(hero, new RingParameters(-70, -20));
        AssertLife(80, LifeCondition.Up, hero);
        Assert.AreEqual(30, _world.View.Get(hero, _mana));
        AssertTold("hero life 100 to 80 LowerMaximum", "hero mana 50 to 30");
    }

    [TestMethod]
    public void CutNeitherWakesNorFells()
    {
        EntityId hero = Create(100);
        EntityId ring = Attach(hero, new RingParameters(50));
        Harm(hero, 120);
        Heal(hero, 65);
        AssertLife(45, LifeCondition.Down, hero);
        End(ring);
        AssertLife(45, LifeCondition.Down, hero);
        Heal(hero, 0);
        AssertLife(45, LifeCondition.Down, hero);
        Heal(hero, 1);
        AssertLife(46, LifeCondition.Up, hero);

        EntityId curse = Attach(hero, new RingParameters(-500));
        AssertLife(1, LifeCondition.Up, hero);
        End(curse);
        AssertLife(1, LifeCondition.Up, hero);
        Harm(hero, 2);
        AssertLife(-1, LifeCondition.Down, hero);
    }

    [TestMethod]
    public void NobodyCanHaveLessThanOneLifeAtMost()
    {
        EntityId hero = Create(100, 50, new RingParameters(-500, -500));
        AssertLife(1, LifeCondition.Up, hero);
        Assert.AreEqual(0, _world.View.Get(hero, _mana));
        _world.Request(_life.Kill, new Kill(hero));
        _world.StepPaused();
        _world.Request(_life.Revive, new Revive(hero, 50));
        _world.StepPaused();
        AssertLife(1, LifeCondition.Up, hero);
    }

    [TestMethod]
    public void WhoeverIsUpWithoutLifeInASaveCanBeHealedAndFalls()
    {
        EntityId healed = Create(0), struck = Create(0);
        World loaded = Load();
        Assert.AreEqual(0, loaded.View.Get(healed, _life));
        loaded.Request(_life.Heal, new Heal(healed, 5));
        loaded.Request(_life.Harm, new Harm(struck, 1));
        loaded.StepPaused();
        Assert.AreEqual(5, loaded.View.Get(healed, _life));
        Assert.AreEqual(LifeCondition.Up, _life.GetCondition(loaded.View, healed));
        Assert.AreEqual(-1, loaded.View.Get(struck, _life));
        Assert.AreEqual(LifeCondition.Down, _life.GetCondition(loaded.View, struck));
    }

    [TestMethod]
    public void RuleOfTheWorldCutsEveryoneInOrder()
    {
        EntityId[] heroes = [.. Enumerable.Range(0, 5).Select(i => Create(60 + (10 * i), rules: new EarParameters($"{i}")))];
        _told.Clear();

        Attach(_world.Entity, new RingParameters(-25));
        AssertTold("2 life 80 to 75 LowerMaximum", "3 life 90 to 75 LowerMaximum", "4 life 100 to 75 LowerMaximum");
        AssertLife(70, LifeCondition.Up, heroes[1]);
    }

    [TestMethod]
    public void AmountTellsOnceThatItIsFull()
    {
        EntityId giver = Create(100);
        double most = _world.View.GetMaximum(giver, _mana);
        EntityId taker = Create(10, most - 30, new EarParameters("taker"));
        _told.Clear();
        for (int times = 0; times < 3; times++)
        {
            _world.Request(_drain, new Drain(giver, taker, 1, Mana: 20));
            _world.StepPaused();
        }
        _told.RemoveAll(static told => told.Contains("life", StringComparison.Ordinal));
        AssertTold($"taker mana {most - 30} to {most - 10}", $"taker mana {most - 10} to {most}", "taker mana full");
    }

    [TestMethod]
    public void MaximumThatFallsByItselfOnlyLimits()
    {
        EntityId hero = Create(150, 50, new RageParameters());
        AssertLife(150, LifeCondition.Up, hero);

        EntityId other = Create(50);
        _world.Request(_drain, new Drain(hero, other, 0));
        _world.StepPaused();
        AssertLife(130, LifeCondition.Up, hero);
        Attach(hero, new RingParameters(0, 100));
        AssertLife(130, LifeCondition.Up, hero);

        // The life was not cut, so it is back once the maximum is.
        EntityId ring = Attach(hero, new RingParameters(30));
        AssertLife(150, LifeCondition.Up, hero);
        End(ring);
        Attach(hero, new EarParameters("hero"));
        Harm(hero, 10);
        AssertLife(120, LifeCondition.Up, hero);

        _world.Request(_drain, new Drain(hero, other, 0));
        _world.StepPaused();
        _told.Clear();
        Attach(hero, new RingParameters(-5));
        AssertTold("hero life 110 to 105 LowerMaximum");
    }

    [TestMethod]
    public void NewActorBeginsWithTheFullLifeOfItsRules()
    {
        EntityId hero = _world.Create(new NewEntity
        {
            States = [_life.WithFull(), _mana.WithFull()],
            Rules = [new RingParameters(50), new EarParameters("hero")],
        });
        EntityId body = _world.Create(new NewEntity { States = [_life.WithValue(-5), _life.WithCondition(LifeCondition.Down)] });
        _world.StepPaused();

        AssertLife(150, LifeCondition.Up, hero);
        Assert.AreEqual(50, _world.View.Get(hero, _mana));
        AssertLife(-5, LifeCondition.Down, body);
        AssertTold("hero attached");
        Attach(hero, new RingParameters(50));
        AssertLife(150, LifeCondition.Up, hero);
    }

    [TestMethod]
    public void AFullAmountOfSomebodyMadeDeadIsTheirMaximum()
    {
        EntityId hero = _world.Create(new NewEntity
        {
            States = [_life.WithValue(0), _life.WithCondition(LifeCondition.Dead), _mana.WithFull()],
            Rules = [new EarParameters("hero", HearsWhenDead: true)],
        });
        _world.StepPaused();
        _world.Request(_life.Revive, new Revive(hero, 50));
        _world.StepPaused();

        Attach(hero, new RingParameters(0, 10));

        Assert.AreEqual(50, _world.View.Get(hero, _mana));
    }

    [TestMethod]
    public void AnAmountAboveAMaximumThatFellWhileDeadIsCutOnRevival()
    {
        EntityId hero = _world.Create(new NewEntity
        {
            States = [_life.WithFull(), _mana.WithFull()],
            Rules = [new EarParameters("hero", HearsWhenDead: true)],
        });
        _world.StepPaused();
        Attach(hero, new RingParameters(0, 50));
        _world.ChangeAmount(new ChangeAmount(hero, _mana, 50));
        _world.StepPaused();
        Assert.AreEqual(100, _world.View.Get(hero, _mana));
        _world.Request(_life.Kill, new Kill(hero));
        _world.StepPaused();

        _world.Request(_life.Revive, new Revive(hero, 50));
        _world.StepPaused();
        Attach(hero, new RingParameters(0, 50));

        Assert.AreEqual(50, _world.View.Get(hero, _mana));
    }

    [TestMethod]
    public void LifeThatIsSetNeitherFellsNorKillsNorWakes()
    {
        _settings = Hero with { LeastLife = 5 };
        EntityId hero = Create(50, rules: new EarParameters("hero"));
        _told.Clear();

        Set(500);
        AssertLife(100, LifeCondition.Up, hero);
        AssertTold("hero life 50 to 100 Setting");
        Set(5);
        AssertLife(5, LifeCondition.Up, hero);
        Set(4);
        AssertLife(5, LifeCondition.Up, hero);
        Harm(hero, 15);
        _told.Clear();

        Set(80);
        AssertLife(80, LifeCondition.Down, hero);
        Set(-500);
        AssertLife(-66, LifeCondition.Down, hero);
        AssertTold("hero life -10 to 80 Setting", "hero life 80 to -66 Setting");
        Harm(hero, 1);
        Set(50);
        AssertLife(-66, LifeCondition.Dead, hero);
        Assert.Throws<ArgumentOutOfRangeException>(() => Set(double.PositiveInfinity));

        void Set(double life)
        {
            _world.Request(_life.SetLife, new SetLife(hero, life));
            _world.StepPaused();
        }
    }

    [TestMethod]
    public void GameCanBuildItsOwnOperationOnLife()
    {
        EntityId from = Create(10, rules: new EarParameters("from"));
        EntityId to = Create(95, rules: new EarParameters("to"));
        _told.Clear();

        _world.Request(_drain, new Drain(from, to, 30));
        _world.StepPaused();
        AssertLife(-20, LifeCondition.Down, from);
        AssertLife(100, LifeCondition.Up, to);
        AssertTold(
            "from life 10 to -20 by someone", "from down", "to life 95 to 100 by someone", "from mana 50 to 30");
    }

    [TestMethod]
    public void AskingForWhatCannotBeIsAnErrorOfWhoeverAsks()
    {
        EntityId hero = Create(100);
        Assert.Throws<ArgumentOutOfRangeException>(() => _world.Request(_life.Harm, new Harm(hero, -1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => _world.Request(_life.Heal, new Heal(hero, double.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() => _world.Request(_life.Revive, new Revive(hero, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => _mana.WithValue(-1));

        _world.Attach(hero, new AskParameters(rule =>
        {
            rule.Request(_life.Harm, new Harm(hero, 1));
            rule.World.Get(hero, _life);
        }));
        _world.StepPaused();
        Assert.AreEqual("ask", Assert.ContainsSingle(_world.Errors).Name);
    }

    [TestMethod]
    [DataRow(0, double.MaxValue, 0)]
    [DataRow(-double.MaxValue, 0, 0)]
    [DataRow(0, 0, double.MaxValue)]
    public void AmountThatIsNotFiniteNeverReachesLife(double resists, double adds, double heals)
    {
        EntityId hero = Create(50);
        _world.Attach(hero, new ArmourParameters(resists, adds, heals));
        _world.Attach(hero, new ArmourParameters(0, adds));
        _world.StepPaused();

        _world.Request(_life.Harm, new Harm(hero, heals > 0 ? 0 : 10, Fire) { Means = hero });
        _world.Request(_life.Heal, new Heal(hero, 0));
        _world.StepPaused();
        Assert.AreEqual(heals > 0 ? "ore:heal" : "ore:harm", Assert.ContainsSingle(_world.Errors).Name);
        Assert.AreEqual(50, _world.View.Get(hero, _life));
        Assert.AreEqual(LifeCondition.Up, _life.GetCondition(_world.View, hero));
    }

    [TestMethod]
    public void WhoIsDownIsDownAfterALoad()
    {
        EntityId hero = Create(10, 20, new RingParameters(50));
        Harm(hero, 30);

        World loaded = Load();
        Assert.AreEqual(-20, loaded.View.Get(hero, _life));
        Assert.AreEqual(20, loaded.View.Get(hero, _mana));
        Assert.AreEqual(LifeCondition.Down, _life.GetCondition(loaded.View, hero));
    }

    private World Load()
    {
        _world.StepPaused();
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        ArrayBufferWriter<byte> json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return World.Load(_schema, json.WrittenSpan);
    }

    [TestMethod]
    [DoNotParallelize]
    public void SteadyHarmAllocatesNothing()
    {
        EntityId hero = Create(100, 50, new ManaShieldParameters(0.01), new WardParameters(1), new RingParameters(1));
        Run(50);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Run(500);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                _world.Request(_life.Harm, new Harm(hero, 3));
                _world.Request(_life.Heal, new Heal(hero, 5));
                _world.StepPaused();
            }
        }
    }
}

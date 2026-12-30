// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Growth;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Amounts;

[TestClass]
public sealed class AmountTests
{
    private const string Attributes = """
        [{ "id": "level", "is": 1, "grows": { "experience": [0, 10] } }, { "id": "intellect", "is": 10 }, { "id": "full_life", "is": 100 }, { "id": "life_regeneration", "is": 5 }]
        """;

    private const string Amounts = """
        [
          { "id": "mana", "most": "intellect * 2", "regains": "intellect / 5", "pause": 2 },
          { "id": "fury", "most": 100, "starts": 50, "regains": -10 }
        ]
        """;

    private const string Entities = """
        [
          { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["mana", "fury"] },
          { "id": "sage", "inherits": "hero", "attributes": { "intellect": 20 } },
          { "id": "clever", "inherits": "hero", "rules": { "wits": { "rule": "attributes:change", "of": "intellect", "add": 5 } } },
          { "id": "learner", "inherits": "hero", "learns": true, "rules": { "restore": { "rule": "growth:on-level", "of": "level", "attach": [
            { "rule": "amounts:fill", "amount": "mana" }, { "rule": "amounts:fill", "amount": "life" }, { "rule": "things:end-cooldowns" }] } } }
        ]
        """;

    private sealed record Spring(double PerSecond) : RuleParameters;

    private sealed class SpringRule : Rule<Spring>, IContribute<Regain>
    {
        public void Contribute(RuleAnswer rule, in Regain question, Role role, Contributions to)
        {
            if (question.Amount.ToString() == "amounts:mana")
            {
                to.Add(Parameters(rule).PerSecond);
            }
        }
    }

    private sealed record DieWhenHealed : RuleParameters;

    private sealed class DieWhenHealedRule(Func<Life> life) : Rule<DieWhenHealed>, IReactTo<LifeChanged>
    {
        private readonly Func<Life> _life = life;

        public void React(RuleContext rule, in LifeChanged happened)
        {
            if (happened.After > happened.Before)
            {
                rule.Request(_life().Kill, new Kill(rule.Owner));
            }
        }
    }

    private sealed record HurtsWhenItFades(EntityId Whom) : RuleParameters;

    private sealed class HurtsWhenItFadesRule(Func<Life> life) : Rule<HurtsWhenItFades>, IReactTo<AmountChanged>
    {
        private readonly Func<Life> _life = life;

        public void React(RuleContext rule, in AmountChanged happened) => rule.Request(_life().Harm, new Harm(Parameters(rule).Whom, 10));
    }

    private sealed record Leak : RuleParameters;

    private sealed class LeakRule : Rule<Leak>, IContribute<ChangeAmount>
    {
        public void Contribute(RuleAnswer rule, in ChangeAmount question, Role role, Contributions to) => to.Add(-5);
    }

    private sealed record Calm : RuleParameters;

    private sealed class CalmRule : Rule<Calm>, IContribute<AmountMaximum>
    {
        public void Contribute(RuleAnswer rule, in AmountMaximum question, Role role, Contributions to) => to.AtMost(30);
    }

    private GameAmounts _amounts = null!;
    private GameAttributes _attributes = null!;
    private EntityDefinitions _entities = null!;
    private Life _life = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string[] Load(string amounts = Amounts, string entities = Entities, string? life = null, string attributes = Attributes, bool givesLife = true, Func<FullLife, double, double>? workOut = null)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/a.json"] = attributes,
            ["amounts/a.json"] = amounts,
            ["entities/a.json"] = entities,
            ["combat/life.json"] = life ?? "{}",
        });
        setup.Facts.AddRole("target");
        _entities = setup.AddEntities(new EntityOptions { GetStates = givesLife ? _ => [_life.WithValue(40)] : null });
        _attributes = setup.AddAttributes();
        GameAttributes read = _attributes;
        setup.AddClocks();
        setup.Rules.AddGroups(new GroupOptions());
        _amounts = setup.AddAmounts();
        setup.AddSlowTime();
        _life = setup.Rules.AddLife(
            read.AsValue("full_life", static question => question.Of, workOut),
            static (_, _) => new LifeSettings { CanGoDown = true, WakesAt = 0.3 });
        setup.AddHarmBonuses(_life);
        if (life is null)
        {
            setup.Rules.AddRegaining(_life, read.AsValue<Regain>("life_regeneration", static question => question.Of));
        }
        else
        {
            setup.AddLifeRegaining(_life);
        }
        setup.Rules.AddRule("spring", 1, new SpringRule());
        setup.Rules.AddRule("calm", 1, new CalmRule());
        setup.Rules.AddRule("die-when-healed", 1, new DieWhenHealedRule(() => _life));
        setup.Rules.AddRule("hurts-when-it-fades", 1, new HurtsWhenItFadesRule(() => _life));
        setup.Rules.AddRule("leak", 1, new LeakRule());
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        return [];
    }

    private EntityId Create(string definition) => _world.Create(_entities.Make(new DefinitionId(definition), new NavigationPlace(default)));

    private double MostOf(EntityId who, string amount) => _world.View.GetMaximum(who, _amounts[new(amount)]);

    private double Get(EntityId who, string amount) => _world.View.Get(who, _amounts[new(amount)]);

    private void Wait(int seconds)
    {
        for (int step = 0; step < seconds * 10; step++)
        {
            _world.Step();
        }
    }

    [TestMethod]
    [DataRow("""[{ "id": "life", "most": 5 }, { "id": "mana", "most": 5 }, { "id": "fury", "most": 5 }]""", "mana", "'life' is the name of life")]
    [DataRow(Amounts, "mena", "there is no amount 'mena'")]
    public void WrongAmountOrFillIsAProblem(string amounts, string filled, string message)
    {
        string[] problems = Load(amounts, Entities.Replace("\"amount\": \"mana\"", $"\"amount\": \"{filled}\"", StringComparison.Ordinal));

        Assert.Contains(message, Assert.ContainsSingle(problems));
    }

    [TestMethod]
    public void AmountComesBackAfterAPauseUntilItIsFull()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId sage) = (Create("hero"), Create("sage"));
        Amount mana = _amounts[new("mana")];
        int filled = 0;
        _world.Events.Listen<AmountFilled>(told => filled++);
        _world.Step();
        Assert.AreEqual((20, 40), (Get(hero, "mana"), Get(sage, "mana")));

        _world.ChangeAmount(new ChangeAmount(hero, mana, -7));
        _world.Step();
        Assert.AreEqual(0, mana.GetRegained(_world.View, hero));
        Wait(1);
        Assert.AreEqual(13, Get(hero, "mana"));

        _world = World.Load(_schema, Save());
        _world.Events.Listen<AmountFilled>(told => filled++);
        Wait(3);
        Assert.AreEqual((2, 17), (mana.GetRegained(_world.View, hero), Get(hero, "mana")));
        Wait(4);
        _world.Events.Deliver();
        Assert.AreEqual((20, 1), (Get(hero, "mana"), filled));
    }

    [TestMethod]
    public void WhoeverHasAnAmountFilledOrPaysTheLastOfItIsNamed()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId other) = (Create("hero"), Create("hero"));
        List<(string, EntityId)> told = [];
        _world.Events.Listen<AmountFilled>(one => told.Add(($"{one.Event.Amount} full", one.Event.Source)));
        _world.Events.Listen<AmountEmptied>(one => told.Add(($"{one.Event.Amount} empty", one.Event.Source)));

        _world.Attach(new Attach(hero, new Fill("fury")) { Source = other });
        Assert.IsTrue(_world.TryRequest(_amounts.Pay, new PayAmounts(hero, _amounts[new("mana")], 20), out _, out _));
        _world.Step();
        _world.Events.Deliver();

        Assert.AreSequenceEqual([("amounts:fury full", other), ("amounts:mana empty", hero)], told);
    }

    // Mana is twice the intellect of 10.
    [TestMethod]
    public void AMaximumThatFallsEmptiesOnlyAtZeroAndFillsNothing()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId other) = (Create("hero"), Create("hero"));
        List<string> told = [];
        _world.Events.Listen<AmountEmptied>(one => told.Add($"{one.Event.Amount} empty {one.Event.Source == other}"));
        _world.Events.Listen<AmountFilled>(one => told.Add($"{one.Event.Amount} full"));
        AttributeChange Lower(int by) => new(new DefinitionReference<AttributeDefinition>(_attributes[new("intellect")])) { Add = Formula.FromNumber(-by) };
        _world.Step();

        EntityId half = _world.Attach(hero, Lower(5));
        _world.Step();
        Assert.AreEqual(10, Get(hero, "mana"));
        _world.End(half);
        _world.Step();
        _world.Events.Deliver();
        Assert.IsEmpty(told);

        _world.Attach(new Attach(hero, Lower(10)) { Source = other });
        _world.Step();
        _world.Events.Deliver();
        Assert.AreEqual("amounts:mana empty True", Assert.ContainsSingle(told));
    }

    // The most fury is a plain number, so nothing that it reads can change.
    [TestMethod]
    public void AMaximumThatReadsNothingFollowsARuleOfTheWorld()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        _world.Step();
        Assert.AreEqual((50, 100), (Get(hero, "fury"), MostOf(hero, "fury")));

        EntityId calm = _world.Attach(_world.Entity, new Calm());
        _world.Step();
        Assert.AreEqual(30, MostOf(hero, "fury"));

        _world.End(calm);
        _world.Step();
        Assert.AreEqual((30, 100), (Get(hero, "fury"), MostOf(hero, "fury")));
    }

    [TestMethod]
    public void WhatSleepsWithTheDeadAndTheAwayStillCountsForTheirMaximum()
    {
        Assert.IsEmpty(Load());
        (EntityId dead, EntityId away) = (Create("clever"), Create("clever"));
        _world.Step();
        Assert.AreEqual((30, 30), (MostOf(dead, "mana"), MostOf(away, "mana")));

        _world.Request(_life.Kill, new Kill(dead));
        _world.Leave(away);
        _world.Step();

        Assert.AreEqual((30, 30), (MostOf(dead, "mana"), MostOf(away, "mana")));
    }

    [TestMethod]
    public void AFunctionOfTheGameIsAskedForEachMaximum()
    {
        double share = 1;
        Assert.IsEmpty(Load(workOut: (_, full) => full * share));
        EntityId hero = Create("hero");
        _world.Step();
        Assert.AreEqual(100, _world.View.GetMaximum(hero, _life));

        share = 0.5;

        Assert.AreEqual(50, _world.View.GetMaximum(hero, _life));
    }

    [TestMethod]
    public void RateBelowZeroTakesAndWhatRulesContributeCounts()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        _world.Step();
        Wait(2);
        Assert.AreEqual(30, Get(hero, "fury"));
        Wait(4);
        Assert.AreEqual(0, Get(hero, "fury"));

        _world.Attach(hero, new Spring(-3));
        Wait(3);
        Assert.AreEqual(17, Get(hero, "mana"));
    }

    [TestMethod]
    public void LifeWakesWhoIsDownAndNothingComesBackToTheDeadAndTheAway()
    {
        Assert.IsEmpty(Load());
        (EntityId fallen, EntityId dead, EntityId away) = (Create("hero"), Create("hero"), Create("hero"));
        _world.Step();
        int healed = 0;
        _world.Events.Listen<Healed>(told => healed++);
        _world.Request(_life.Harm, new Harm(fallen, 55));
        _world.Request(_life.Kill, new Kill(dead));
        _world.Step();
        _world.Leave(away);
        _world.Step();
        (double deadLife, double awayLife) = (_world.View.Get(dead, _life), _world.View.Get(away, _life));

        Wait(4);
        Assert.AreEqual(LifeCondition.Down, _life.GetCondition(_world.View, fallen));
        Wait(3);
        _world.Events.Deliver();
        Assert.AreEqual((LifeCondition.Up, 0), (_life.GetCondition(_world.View, fallen), healed));
        Assert.AreEqual((deadLife, awayLife), (_world.View.Get(dead, _life), _world.View.Get(away, _life)));
    }

    // Life falls from 40, in the first step, by 30 to stay up and by 55 to go down.
    [TestMethod]
    [DataRow("""{ "regains": "full_life * 0.02" }""", 30, 3, 6)]
    [DataRow("""{ "regains": "is_down ? 0 : 2" }""", 55, 6, 0)]
    [DataRow("""{ "regains": 2, "pause": "is_down ? 4 : 0" }""", 30, 3, 6)]
    [DataRow("""{ "regains": 2, "pause": "is_down ? 4 : 0" }""", 55, 4, 0)]
    [DataRow("""{ "regains": 2, "pause": "is_down ? 4 : 0" }""", 55, 6, 4)]
    [DataRow("""{ "regains": "seconds_since_down < 4 ? 0 : 2" }""", 30, 3, 6)]
    [DataRow("""{ "regains": "seconds_since_down < 4 ? 0 : 2" }""", 55, 6, 6)]
    [DataRow("""{ "regains": "seconds_since_down < 15 ? 5 : 0" }""", 55, 20, 70)]
    [DataRow("""{ "regains": 2, "pause": 4, "beat": 0.5 }""", 30, 5, 2)]
    [DataRow("{}", 30, 6, 0)]
    public void LifeComesBackAsTheContentSaysAlsoWhileDown(string life, int harm, int seconds, double back)
    {
        Assert.IsEmpty(Load(life: life));
        EntityId hero = Create("hero");
        _world.Request(_life.Harm, new Harm(hero, harm));
        _world.Step();
        double before = _world.View.Get(hero, _life);

        Wait(seconds);

        Assert.AreEqual(back, _world.View.Get(hero, _life) - before, 1e-5);
    }

    [TestMethod]
    public void WhoeverWasFullAgainAndIsStruckInTheSameSecondWaitsAWholeSecond()
    {
        Assert.IsEmpty(Load(life: """{ "regains": 2 }"""));
        EntityId hero = Create("hero");
        _world.Request(_life.SetLife, new SetLife(hero, 100));
        _world.Step();
        _world.Request(_life.Harm, new Harm(hero, 10));
        Step(5);
        _world.Request(_life.Heal, new Heal(hero, 10));
        _world.Step();
        Assert.AreEqual(100, _world.View.Get(hero, _life));
        _world.Request(_life.Harm, new Harm(hero, 10));

        Step(10);
        Assert.AreEqual(90, _world.View.Get(hero, _life));
        // Another blow does not move the beat.
        _world.Request(_life.Harm, new Harm(hero, 10));
        _world.Step();
        Assert.AreEqual(82, _world.View.Get(hero, _life));
    }

    [TestMethod]
    public void WhoeverBecameFullWhileDeadWaitsAWholeSecondAfterTheNextLoss()
    {
        Assert.IsEmpty(Load("""[{ "id": "mana", "most": "intellect * 2", "regains": 2 }, { "id": "fury", "most": 1 }]"""));
        EntityId hero = Create("hero");
        _world.Attach(hero, new AttributeChange(new DefinitionReference<AttributeDefinition>(_attributes[new("intellect")])) { Add = Formula.FromNumber(5) });
        _world.Step();
        _world.ChangeAmount(new ChangeAmount(hero, _amounts[new("mana")], 8));
        _world.ChangeAmount(new ChangeAmount(hero, _amounts[new("mana")], -2));
        _world.Step();
        _world.Request(_life.Kill, new Kill(hero));
        Step(13);
        Assert.AreEqual((20, 20), (Get(hero, "mana"), MostOf(hero, "mana")));

        _world.Request(_life.Revive, new Revive(hero, 50));
        _world.Step();
        _world.ChangeAmount(new ChangeAmount(hero, _amounts[new("mana")], -10));

        Step(10);
        Assert.AreEqual(10, Get(hero, "mana"));
        _world.Step();
        Assert.AreEqual(12, Get(hero, "mana"));
    }

    [TestMethod]
    [DataRow("""{ "regains": "target.full_life" }""", "$.regains")]
    [DataRow("""{ "pause": -1 }""", "$.pause")]
    [DataRow("""{ "beat": 0 }""", "$.beat")]
    public void WrongLifeIsAProblem(string life, string path) => Assert.StartsWith(path, Assert.ContainsSingle(Load(life: life)));

    private const string Runner = """[{ "id": "runner", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["slow", "quick"] }]""";

    [TestMethod]
    [DataRow(100, 5, 30, DisplayName = "after a loss")]
    [DataRow(20, 5, 0, DisplayName = "made with a part of it")]
    [DataRow(100, -5, 0, DisplayName = "taken from the full")]
    public void AShortBeatGivesAsMuchInEachSecondAsALongOne(double starts, double regains, double lost)
    {
        string members = FormattableString.Invariant($"\"most\": 100, \"starts\": {starts}, \"regains\": {regains}");
        Assert.IsEmpty(Load($$"""[{ "id": "slow", {{members}} }, { "id": "quick", {{members}}, "beat": 0.1 }]""", Runner));
        EntityId runner = Create("runner");
        Step(3);
        foreach (string amount in lost > 0 ? new[] { "slow", "quick" } : [])
        {
            _world.ChangeAmount(new ChangeAmount(runner, _amounts[new(amount)], -lost));
        }
        int beats = 0;
        int quickBeats = 0;
        for (int step = 0; step < 40; step++)
        {
            (double slow, double quick) = (Get(runner, "slow"), Get(runner, "quick"));
            Step(1);
            quickBeats += Get(runner, "quick") != quick ? 1 : 0;
            if (step > 0 && Get(runner, "slow") != slow)
            {
                beats++;
                Assert.AreEqual(Get(runner, "slow"), Get(runner, "quick"), 1e-6);
            }
        }
        Assert.IsGreaterThanOrEqualTo(3, beats);
        Assert.IsGreaterThan(25, quickBeats);
    }

    [TestMethod]
    public void WhatFadesInShortBeatsFadesEvenlyAlsoWhenItRisesFromNothing()
    {
        Assert.IsEmpty(Load("""[{ "id": "slow", "most": 1 }, { "id": "quick", "most": 100, "starts": 0, "regains": -10, "beat": 0.1 }]""", Runner));
        EntityId runner = Create("runner");
        Step(13);
        _world.ChangeAmount(new ChangeAmount(runner, _amounts[new("quick")], 5));
        Step(1);
        double risen = Get(runner, "quick");
        Step(3);
        Assert.AreEqual((5, 2), (risen, Math.Round(Get(runner, "quick"), 6)));
    }

    private void Step(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            _world.Step();
        }
    }

    [TestMethod]
    public void NothingComesBackToWhoDiesInTheBeatOfAnotherAmount()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        _world.Step();
        _world.Attach(hero, new DieWhenHealed());
        double fury = Get(hero, "fury");

        Wait(2);

        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(_world.View, hero));
        Assert.AreEqual(fury, Get(hero, "fury"));
    }

    [TestMethod]
    public void NoLifeComesBackToWhoIsHurtInTheBeatOfSomebodyElse()
    {
        Assert.IsEmpty(Load(life: """{ "regains": 2, "pause": 4 }"""));
        (EntityId fading, EntityId hurt) = (Create("hero"), Create("hero"));
        _world.Step();
        _world.Attach(fading, new HurtsWhenItFades(hurt));

        Wait(1);

        Assert.AreEqual((42, 30), (_world.View.Get(fading, _life), _world.View.Get(hurt, _life)));
    }

    [TestMethod]
    public void FillingMakesAnAmountFullWhatRulesContributeToChanges()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        _world.Step();
        _world.Attach(hero, new Leak());

        _world.Attach(hero, new Fill("mana"));
        _world.StepPaused();

        Assert.AreEqual(20, Get(hero, "mana"));
    }

    [TestMethod]
    public void LevelRestoresWhatTheContentSays()
    {
        Assert.IsEmpty(Load());
        EntityId learner = Create("learner");
        _world.Step();
        _world.ChangeAmount(new ChangeAmount(learner, _amounts[new("mana")], -15));
        _world.Request(_life.Harm, new Harm(learner, 30));
        _world.Attach(learner, new Cooldown(new("bolt"), 30));
        _world.Step();

        _world.Request(_attributes.Gain, new GainExperience(learner, _attributes[new("level")], 10));
        _world.Step();
        _world.Step();

        Assert.AreEqual((20, 100), (Get(learner, "mana"), _world.View.Get(learner, _life)));
        Assert.IsNull(Cooldowns.Check(_world.View, learner, new("bolt")));
    }

    [TestMethod]
    public void FillWakesWhoIsDownOnlyWhenTheContentSaysSo()
    {
        Assert.IsEmpty(Load());
        EntityId fallen = Create("hero");
        _world.Step();
        _world.Request(_life.Harm, new Harm(fallen, 55));
        _world.Step();

        _world.Attach(fallen, new Fill("life"));
        _world.Step();
        Assert.AreEqual((LifeCondition.Down, 100), (_life.GetCondition(_world.View, fallen), _world.View.Get(fallen, _life)));
        _world.Request(_life.Harm, new Harm(fallen, 60));
        _world.Step();
        _world.Attach(fallen, new Fill("life") { Wakes = true });
        _world.Step();
        Assert.AreEqual((LifeCondition.Up, 100), (_life.GetCondition(_world.View, fallen), _world.View.Get(fallen, _life)));
    }

    [TestMethod]
    public void SaveKeepsAnAmountWhoseIdIsNowWrittenInAnotherCase()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        _world.ChangeAmount(new ChangeAmount(hero, _amounts[new("mana")], -7));
        _world.Step();
        byte[] save = Save();

        Assert.IsEmpty(Load(Amounts.Replace("mana", "Mana", StringComparison.Ordinal)));
        _world = World.Load(_schema, save);

        Assert.AreEqual(13, Get(hero, "mana"));
    }

    [TestMethod]
    public void AFormulaReadsAnAmountOfSomebodyOrOfTheirGroup()
    {
        Assert.IsEmpty(Load(
            """[{ "id": "mana", "most": 20 }, { "id": "gold", "most": 1000, "starts": 30 }]""",
            """[{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["mana"] }, { "id": "party", "isGroup": true, "amounts": ["gold"] }]""",
            attributes: Attributes.Replace("""{ "id": "intellect", "is": 10 }""", """{ "id": "intellect", "is": "amount(mana) / 2" }, { "id": "wealth", "is": "amount(gold)" }""", StringComparison.Ordinal)));
        EntityId hero = Create("hero");
        _world.Step();
        Assert.AreEqual((10, 0), (Read("intellect"), Read("wealth")));

        _world.Attach(hero, new Member(_world.Create(_entities.Make(new DefinitionId("party")))));
        _world.ChangeAmount(new ChangeAmount(hero, _amounts[new("mana")], -8));
        _world.Step();
        Assert.AreEqual((6, 30), (Read("intellect"), Read("wealth")));

        double Read(string attribute) => _attributes.Get(_world.View, hero, _attributes[new(attribute)]);
    }

    private const string Wolves = """
        [{ "id": "wolf", "body": { "radius": 0.4, "height": 1 }, "amounts": ["life", "mana"] }, { "id": "cub", "inherits": "wolf", "amounts": ["mana"] }]
        """;

    [TestMethod]
    public void WhoeverHasLifeAmongTheirAmountsBeginsWithFullLife()
    {
        Assert.IsEmpty(Load(entities: Wolves, givesLife: false));
        (EntityId wolf, EntityId cub) = (Create("wolf"), Create("cub"));
        _world.Step();
        Assert.AreEqual(100, _world.View.Get(wolf, _life));
        Assert.IsFalse(_world.View.Has(cub, _life));
    }

    [TestMethod]
    [DataRow("life", "gives it life already")]
    [DataRow("silver", "There is no amount 'silver'")]
    public void AnAmountThatAnEntityCannotHaveIsAProblem(string amount, string message)
    {
        string problem = Assert.ContainsSingle(Load(entities: $$"""[{ "id": "wolf", "body": { "radius": 0.4, "height": 1 }, "amounts": ["mana", "{{amount}}"] }]"""));
        Assert.StartsWith("$[0].amounts[1]", problem);
        Assert.Contains(message, problem);
    }

    [TestMethod]
    public void LifeInAGameWithoutItIsAProblem()
    {
        GameSetup setup = new(new MemoryContentFiles { ["entities/a.json"] = """[{ "id": "wolf", "body": { "radius": 0.4, "height": 1 }, "amounts": ["life"] }]""" });
        setup.AddEntities(new EntityOptions());

        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));
        Assert.Contains("AddLife", Assert.ContainsSingle(problems).Message);
    }

    [TestMethod]
    public void ASkillThatGivesRulesCannotReadAnAmount() =>
        Assert.Contains("'amount' cannot give rules", Assert.ContainsSingle(Load(attributes: Attributes.Replace(
            """{ "id": "intellect", "is": 10 }""", """{ "id": "intellect", "is": 10 }, { "id": "rage", "is": "amount(fury)", "gives": [{ "rule": "leak" }] }""", StringComparison.Ordinal))));

    [TestMethod]
    [DataRow("\"most\": \"target.intellect\"", "$[0].most")]
    [DataRow("\"most\": \"10 + amount(mana)\"", "$[0].most")]
    [DataRow("\"most\": 10, \"regains\": \"amount(silver)\"", "$[0].regains")]
    [DataRow("\"most\": 10, \"pause\": -1", "$[0].pause")]
    [DataRow("\"most\": 10, \"starts\": -1", "$[0].starts")]
    [DataRow("\"most\": 10, \"beat\": 0", "$[0].beat")]
    [DataRow("\"most\": 10, \"beat\": -0.1", "$[0].beat")]
    public void WrongAmountIsAProblem(string members, string path) =>
        Assert.Contains(problem => problem.StartsWith(path, StringComparison.Ordinal), Load($$"""[{ "id": "mana", {{members}} }]""", "[]"));

    private const string TimeAmounts = """[{ "id": "time", "most": 10, "regains": 2, "pause": 1 }, { "id": "mana", "most": 10 }]""";

    private const string TimeEntities = """
        [{ "id": "party", "isGroup": true, "amounts": ["time", "mana"] }, { "id": "mage", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["mana"] }]
        """;

    private static SlowTime SlowedFor(float time, float needs) =>
        new() { Scale = 0.25f, Costs = new Dictionary<string, float> { ["time"] = time }, Needs = new Dictionary<string, float> { ["time"] = needs } };

    [TestMethod]
    public void SlowMotionEndsWithTheLastOfItsAmountAndNeedsSomeOfItToBeginAgain()
    {
        Assert.IsEmpty(Load(TimeAmounts, TimeEntities));
        EntityId party = Create("party");
        _world.Step();
        List<DefinitionId?> ends = [];
        _world.Events.Listen<Ended>(one => ends.Add(one.Event.Why?.Kind));

        Assert.IsTrue(_world.TryAttach(new Attach(party, SlowedFor(time: 10, needs: 3)), out _, out _));
        Assert.AreEqual((0.25f, 9.0), (_world.View.GetTimeScale(), Math.Round(Get(party, "time"), 6)), "The first tenth of a second is paid as it begins.");
        Step(9);
        Assert.AreEqual((0.25f, 0.0), (_world.View.GetTimeScale(), Math.Round(Get(party, "time"), 6)));
        Step(1);
        _world.Events.Deliver();
        Assert.AreEqual(1, _world.View.GetTimeScale());
        Assert.AreEqual(new DefinitionId("ore:not-enough"), Assert.ContainsSingle(ends));

        while (Get(party, "time") < 3)
        {
            Assert.IsFalse(_world.TryAttach(new Attach(party, SlowedFor(time: 10, needs: 3)), out _, out Refusal? refusal));
            Assert.AreEqual(new DefinitionId("ore:not-enough"), refusal.Kind);
            Step(10);
        }
        Assert.IsTrue(_world.TryAttach(new Attach(party, SlowedFor(time: 10, needs: 3)), out _, out _));
    }

    [TestMethod]
    public void TheSlowestCountsAndGoesOnAfterALoad()
    {
        Assert.IsEmpty(Load(TimeAmounts, TimeEntities));
        EntityId party = Create("party");
        EntityId mage = Create("mage");
        _world.Step();
        _world.Attach(mage, new SlowTime { Scale = 0.5f });
        EntityId bar = _world.Attach(party, SlowedFor(time: 1, needs: 1));
        Step(5);
        double left = Get(party, "time");

        _world = World.Load(_schema, Save());
        Assert.AreEqual((0.25f, left), (_world.View.GetTimeScale(), Get(party, "time")));
        Step(10);
        Assert.AreEqual(left - 1, Get(party, "time"), 1e-6);
        _world.End(bar);
        Step(1);
        Assert.AreEqual(0.5f, _world.View.GetTimeScale());
        _world.Leave(mage);
        Step(1);
        Assert.AreEqual(1, _world.View.GetTimeScale(), "Somebody who is away slows nothing.");
    }

    [TestMethod]
    public void SeveralAmountsArePaidTogetherOrNotAtAll()
    {
        Assert.IsEmpty(Load(TimeAmounts, TimeEntities));
        EntityId party = Create("party");
        _world.Step();
        Amount time = _amounts[new("time")], mana = _amounts[new("mana")];

        Assert.IsFalse(_world.TryRequest(_amounts.Pay, new PayAmounts(party, [new(time, 4), new(mana, 11)]), out _, out Refusal? refusal));
        Assert.AreEqual((new DefinitionId("ore:not-enough"), 10.0, 10.0), (refusal.Kind, Get(party, "time"), Get(party, "mana")));
        Assert.IsTrue(_world.TryRequest(_amounts.Pay, new PayAmounts(party, [new(time, 4), new(mana, 10)]), out _, out _));
        Assert.AreEqual((6.0, 0.0), (Get(party, "time"), Get(party, "mana")));
    }

    [TestMethod]
    [DataRow("\"scale\": 0", "'scale'")]
    [DataRow("\"scale\": 1.5", "'scale'")]
    [DataRow("\"scale\": 0.5, \"costs\": { \"silver\": 1 }", "'silver'")]
    public void WrongSlowTimeIsAProblem(string members, string fault) =>
        Assert.Contains(fault, Assert.ContainsSingle(Load(entities: $$"""[{ "id": "party", "isGroup": true, "rules": { "slow": { "rule": "ore:slow-time", {{members}} } } }]""")));

    private byte[] Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }
}

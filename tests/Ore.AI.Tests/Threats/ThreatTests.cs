// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.AI.Threats;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Threats;

[TestClass]
public sealed class ThreatTests
{
    private const int TicksPerSecond = 20;

    private RuleSchema? _schema;
    private World? _world;
    private Life? _life;
    private Awareness? _awareness;
    private EntityDefinitions? _entities;
    private GameCommands? _commands;
    private FactDefinition? _calm;

    private World World => _world!;

    [TestMethod]
    public void AKindTakesItsFormulaAndAnyOtherTheThreatOfTheGame()
    {
        Build("""{ "rule": "ai:threat", "kinds": { "ai:harm": "amount * 3 + (amount > 20 ? 1 : 0)", "ai:friend": "-amount" } }""");
        (EntityId observer, EntityId enemy) = (Create("observer", 0), Create("plain", 5));
        Harm(observer, enemy, 30);
        AssertThreat(91, observer, enemy);

        World.Attach(observer, new Tells(enemy, NoticedBy.Healing, 10));
        Step();
        AssertThreat(96, observer, enemy);
        World.Attach(observer, new Tells(enemy, NoticedBy.Friend, 10));
        Step();
        AssertThreat(96, observer, enemy);
    }

    [TestMethod]
    // (10 + 5) * 1.5 * 2, and what is about another kind or does not hold counts for nothing.
    [DataRow("observer", "felt")]
    [DataRow("enemy", "made")]
    public void ABonusChangesTheThreatOfTheSideThatHasIt(string whose, string of)
    {
        Build(
            whose == "observer" ? Bonuses(of) : null,
            whose == "enemy" ? Bonuses(of) : null);
        (EntityId observer, EntityId enemy) = (Create("observer", 0), Create("enemy", 5));
        Harm(observer, enemy, 10);
        AssertThreat(45, observer, enemy);
        // The other way round it is neither made nor felt.
        Harm(enemy, observer, 10);
        AssertThreat(10, enemy, observer);
    }

    private static string Bonuses(string of) => $$"""
        { "rule": "ai:threat-bonus", "of": "{{of}}", "kinds": ["ai:harm"], "add": 5, "share": 0.5, "factor": 2, "when": "amount >= 10" },
        "b": { "rule": "ai:threat-bonus", "of": "{{of}}", "kinds": ["ai:healing"], "factor": 7 },
        "c": { "rule": "ai:threat-bonus", "of": "{{of}}", "factor": 7, "when": "amount > 10" }
        """;

    [TestMethod]
    public void HealingThatIsNoThreatToAnObserverIsNotNoticed()
    {
        Build("""{ "rule": "ai:threat", "kinds": { "ai:healing": 0 } }""");
        EntityId observer = Create("observer", 0);
        EntityId other = Create("plain", 1);
        EntityId fighter = Create("plain", 5);
        EntityId healer = Create("plain", 40);
        Step(TicksPerSecond);
        World.Request(_life!.Harm, new Harm(fighter, 50));
        Step();
        World.Request(_life.Heal, new Heal(fighter, 20) { Source = healer });
        Step(2);
        Assert.IsFalse(_awareness!.TryGetKnown(World.View, observer, healer, out _));
        AssertThreat(10, other, healer);
    }

    [TestMethod]
    public void AThreatFadesByTheRuleOnlyFromWhenItCameToWhenItGoes()
    {
        Build();
        (EntityId observer, EntityId enemy) = (Create("plain", 0), Create("plain", 5));
        Harm(observer, enemy, 80);
        double before = Threat(observer, enemy);
        // The game lets it halve in 2 s.
        Step(2 * TicksPerSecond);
        AssertThreat(before / 2, observer, enemy);

        World.Attach(observer, new FeelsThreat { HalvesIn = 1 });
        Step();
        double changed = Threat(observer, enemy);
        Assert.AreEqual(before / 2, changed, 1);
        Step(TicksPerSecond / 2);
        SaveAndLoad();
        Step(TicksPerSecond / 2);
        AssertThreat(changed / 2, observer, enemy);

        List<EntityId> rules = [];
        World.View.FindRules(observer, rules);
        World.End(rules.Find(rule => World.View.GetParameters(rule) is FeelsThreat));
        Step();
        double ended = Threat(observer, enemy);
        Assert.AreEqual(changed / 2, ended, 1);
        Step(2 * TicksPerSecond);
        AssertThreat(ended / 2, observer, enemy);
    }

    [TestMethod]
    public void AThreatFadesByTheRuleOfWhoeverKnewNobodyBefore()
    {
        Build("""{ "rule": "ai:threat", "halvesIn": 0.5 }""");
        (EntityId observer, EntityId enemy) = (Create("observer", 0), Create("plain", 40));
        Harm(observer, enemy, 80);
        double before = Threat(observer, enemy);
        Step(TicksPerSecond / 2);
        AssertThreat(before / 2, observer, enemy);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Changed while they were away")]
    public void AThreatFadesByTheRuleOnlyWhileItsConditionHolds(bool isAway)
    {
        Build("""{ "rule": "ai:threat", "kinds": { "ai:harm": "amount * 3" }, "halvesIn": 0.5, "while": "not calm" }""");
        (EntityId observer, EntityId enemy) = (Create("observer", 0), Create("plain", 5));
        Harm(observer, enemy, 80);
        double before = Threat(observer, enemy);
        Assert.AreEqual(240, before, 12);
        SetCalm(true);
        double calm = Threat(observer, enemy);
        // Without it a threat halves in 2 s.
        Step(2 * TicksPerSecond);
        AssertThreat(calm / 2, observer, enemy);

        SetCalm(false);
        double again = Threat(observer, enemy);
        Step(TicksPerSecond / 2);
        AssertThreat(again / 2, observer, enemy);

        void SetCalm(bool isCalm)
        {
            if (isAway)
            {
                World.Leave(observer);
                Step();
            }
            World.SetFact(new SetFact(_calm!, isCalm ? 1 : 0));
            Step();
            if (isAway)
            {
                World.Return(observer);
                Step();
            }
        }
    }

    [TestMethod]
    public void ARuleCanGoByTheAbilityAlsoForThoseWhoShareTheHarm()
    {
        Build();
        (EntityId struck, EntityId friend, EntityId enemy) = (Create("plain", 0), Create("plain", 1), Create("plain", 5));
        EntityId group = World.Create(new NewEntity { IsGroup = true });
        World.Attach(struck, new Member(group));
        World.Attach(friend, new Member(group));
        World.Attach(group, new SharedAwareness(0.5));
        World.Attach(enemy, new Loud(new DefinitionId("shout")));
        Step();
        World.Request(_life!.Harm, new Harm(struck, 20) { Source = enemy, Ability = new DefinitionId("shout") });
        Step(2);
        AssertThreat(60, struck, enemy);
        AssertThreat(30, friend, enemy);
    }

    [TestMethod]
    [DataRow("""{ "rule": "ai:threat", "halvesIn": 0 }""", "no threat halves in 0 s")]
    [DataRow("""{ "rule": "ai:threat", "kinds": { "ai:harm": "target.life_share" } }""", "'ai:harm'")]
    [DataRow("""{ "rule": "ai:threat", "kinds": { "ai:healing": "healed.life_share", "ai:harm": "healed.life_share" } }""", "'ai:harm'")]
    [DataRow("""{ "rule": "ai:threat-bonus", "of": "made", "factor": -1 }""", "its factor is 0 or more")]
    [DataRow("""{ "rule": "ai:threat-bonus", "of": "made", "when": "life_share < 1" }""", "reads a role")]
    [DataRow("""{ "rule": "ai:threat-bonus", "of": "made", "kinds": ["ai:harm", "ai:heal"] }""", "no kind 'ai:heal'")]
    [DataRow("""{ "rule": "ai:threat", "kinds": { "ai:heal": "amount" } }""", "no kind 'ai:heal'")]
    public void AWrongRuleIsAProblemWhenTheContentLoads(string rule, string message)
    {
        Assert.IsFalse(TryBuild(rule, null, out IReadOnlyList<ContentProblem> problems));
        Assert.Contains(message, Assert.ContainsSingle(problems).Message);
    }

    // Neither counts for what a command adds.
    private const string FeelsNoChangeOnPurpose = """
        { "rule": "ai:threat", "kinds": { "ai:change-threat": 1000 }, "halvesIn": 1000 },
        "b": { "rule": "ai:threat-bonus", "of": "felt", "kinds": ["ai:change-threat"], "factor": 7 }
        """;

    [TestMethod]
    // The observer feels 20 from the enemy and 40 from the other. The factor comes first.
    [DataRow("""{ "who": "source", "of": "target", "factor": 0.5, "add": 5 }""", 15, 40)]
    [DataRow("""{ "who": "source", "of": "target", "add": -100 }""", 0, 40)]
    [DataRow("""{ "who": "source", "of": "target", "shareOfGreatest": 1.1 }""", 44, 40)]
    [DataRow("""{ "who": "source", "of": "target", "shareOfGreatest": 0.1 }""", 20, 40)]
    [DataRow("""{ "who": "source", "factor": 0 }""", 0, 0)]
    public void ACommandChangesAThreatOnPurpose(string command, double expected, double expectedOther)
    {
        Build(FeelsNoChangeOnPurpose);
        (EntityId observer, EntityId enemy, EntityId other) = (Create("observer", 0), Create("plain", 5), Create("plain", 6));
        Harm(observer, enemy, 20);
        Harm(observer, other, 40);
        List<string> told = [];
        World.Events.Listen<ThreatRose>(rose => told.Add("rose"));
        World.Events.Listen<ThreatFell>(fell => told.Add("fell"));
        Step();
        World.Events.Deliver();
        told.Clear();
        Give(command, observer, enemy);
        if (command.Contains("shareOfGreatest"))
        {
            // It is of the threat of the others, so it does not grow with each use.
            Give(command, observer, enemy);
        }
        World.Events.Deliver();
        AssertThreat(expected, observer, enemy);
        AssertThreat(expectedOther, observer, other);
        string[] changes = expected == 20 ? [] : expected > 20 ? ["rose"] : expectedOther == 0 ? ["fell", "fell"] : ["fell"];
        Assert.AreSequenceEqual(changes, told);
    }

    [TestMethod]
    public void WhoeverVanishesIsNoThreatToAnybodyWhoKnowsThem()
    {
        Build();
        EntityId enemy = Create("plain", 0);
        EntityId[] observers = [Create("plain", 5), Create("plain", 6), Create("plain", 7)];
        EntityId stranger = Create("plain", 60);
        foreach (EntityId observer in observers)
        {
            Harm(observer, enemy, 40);
        }
        World.Request(_life!.Kill, new Kill(observers[1]));
        World.Leave(observers[2]);
        Step(2);
        Give("""{ "of": "target", "factor": 0 }""", enemy, enemy);
        Assert.AreEqual(0, Threat(observers[0], enemy));
        Assert.AreEqual(0, Threat(observers[2], enemy));
        Assert.IsFalse(_awareness!.TryGetKnown(World.View, stranger, enemy, out _));
        Give("""{ "who": "source", "of": "target", "add": 10 }""", observers[2], enemy);
        AssertThreat(10, observers[2], enemy);
        // The dead know nobody, and nothing makes them.
        Give("""{ "who": "source", "of": "target", "add": 10 }""", observers[1], enemy);
        Assert.IsFalse(_awareness.TryGetKnown(World.View, observers[1], enemy, out _));
    }

    [TestMethod]
    public void SomebodyUnknownBecomesKnownOnlyByAThreat()
    {
        Build(FeelsNoChangeOnPurpose);
        (EntityId observer, EntityId enemy) = (Create("observer", 0), Create("plain", 60));
        Give("""{ "who": "source", "of": "target", "factor": 5 }""", observer, enemy);
        Assert.IsFalse(_awareness!.TryGetKnown(World.View, observer, enemy, out _));
        Give("""{ "who": "source", "of": "target", "factor": 0, "add": "10 + 10 * target.life_share" }""", observer, enemy);
        AssertThreat(20, observer, enemy);
    }

    [TestMethod]
    [DataRow("""{ "factor": 0 }""", "needs 'who', 'of' or both")]
    [DataRow("""{ "who": "source", "of": "target" }""", "or else 'shareOfGreatest' alone")]
    [DataRow("""{ "who": "source", "of": "target", "add": 1, "shareOfGreatest": 1 }""", "or else 'shareOfGreatest' alone")]
    [DataRow("""{ "who": "source", "shareOfGreatest": 1 }""", "needs 'of'")]
    public void AChangeOfThreatThatSaysTooLittleOrTooMuchIsAProblem(string command, string message)
    {
        Build();
        Assert.IsFalse(_commands!.TryRead("change_threat", JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(command)!, out _, out string? problem));
        Assert.Contains(message, problem);
    }

    // The source and the target are roles of the command.
    private void Give(string command, EntityId source, EntityId target)
    {
        World.Attach(World.View.Entity, new Gives("change_threat", command, source, target));
        Step(2);
    }

    private void Build(string? observer = null, string? enemy = null) =>
        Assert.IsTrue(TryBuild(observer, enemy, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));

    private bool TryBuild(string? observer, string? enemy, out IReadOnlyList<ContentProblem> problems)
    {
        static string With(string? rule) => rule is null ? "" : $", \"a\": {rule}";
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "calm", "type": "flag" }]""",
            ["entities/all.json"] = $$"""
                [{ "id": "plain", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "sight": { "rule": "ai:sight", "range": 20 } } },
                 { "id": "observer", "inherits": "plain", "rules": { "sight": { "rule": "ai:sight", "range": 20 }{{With(observer)}} } },
                 { "id": "enemy", "inherits": "plain", "rules": { "sight": { "rule": "ai:sight", "range": 20 }{{With(enemy)}} } }]
                """,
        });
        _life = setup.Rules.AddLife(new Full());
        setup.AddHarmBonuses(_life);
        setup.Rules.AddGroups(new GroupOptions());
        _awareness = setup.Rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = static (_, _, _) => true, ThreatHalvesIn = 2 });
        setup.AddThreat(_awareness);
        _commands = setup.Commands;
        setup.Rules.AddRule("gives", 1, new GivesRule(setup.Facts, setup.Commands));
        setup.Rules.AddRule("loud", 1, new LoudRule());
        setup.Rules.AddRule("tells", 1, new TellsRule(_awareness));
        _entities = setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] });
        if (!setup.TryBuild(out _schema, out problems))
        {
            return false;
        }
        _calm = setup.Facts["calm"];
        _world = new World(_schema, TicksPerSecond, seed: 1) { ThrowsOnRuleError = true };
        return true;
    }

    private void SaveAndLoad()
    {
        StateSnapshot snapshot = World.CreateSnapshot();
        World.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema!, json.ToArray());
        _world.ThrowsOnRuleError = true;
    }

    private EntityId Create(string id, float z) => World.Create(_entities!.Make(new DefinitionId(id), new NavigationPlace(new(0, 0, z))));

    private void Harm(EntityId target, EntityId source, double amount)
    {
        World.Request(_life!.Harm, new Harm(target, amount) { Source = source });
        Step();
    }

    private void Step(int ticks = 1)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            World.Step();
        }
    }

    private double Threat(EntityId observer, EntityId other)
    {
        Assert.IsTrue(_awareness!.TryGetKnown(World.View, observer, other, out KnownOther known));
        return known.Threat;
    }

    // A step or two of fading, in which 2 s halve it, are within 5 %.
    private void AssertThreat(double expected, EntityId observer, EntityId other) => Assert.AreEqual(expected, Threat(observer, other), expected * 0.05);

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Loud(DefinitionId Ability) : RuleParameters;

    private sealed class LoudRule : Rule<Loud>, IContribute<ThreatMade>
    {
        public void Contribute(RuleAnswer rule, in ThreatMade question, Role role, Contributions to)
        {
            if (role.IsSource && question.Harm?.Ability == Parameters(rule).Ability)
            {
                to.Multiply(3);
            }
        }
    }

    private sealed record Tells(EntityId Other, DefinitionId How, double Amount) : RuleParameters;

    private sealed class TellsRule(Awareness awareness) : Rule<Tells>, IReactTo<Attached>
    {
        private readonly Awareness _awareness = awareness;

        public void React(RuleContext rule, in Attached happened) =>
            _awareness.Notice(rule, rule.Owner, Parameters(rule).Other, Parameters(rule).How, Parameters(rule).Amount);
    }
}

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
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Combat;

[TestClass]
public sealed class OverTimeTests
{
    private sealed record Dose(DefinitionId Id, RuleParameters Gives) : IDefinition;

    private readonly List<(EntityId Who, EntityId By)> _died = [];
    private DefinitionCatalog<Dose> _doses = null!;
    private EntityDefinitions _entities = null!;
    private GameAmounts _amounts = null!;
    private Life _life = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private bool _fails;

    private string[] Load(string dose)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["harm/all.json"] = """[{ "id": "poison", "resisted": "toughness", "dealt": "venom" }, { "id": "fire" }]""",
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "toughness", "is": 0 }, { "id": "power", "is": 0 }, { "id": "venom", "is": 0 }]""",
            ["amounts/all.json"] = """[{ "id": "mana", "most": 100 }]""",
            ["entities/all.json"] = """
                [{ "id": "wolf", "amounts": ["mana"], "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "toughness": 0.5 } },
                 { "id": "witch", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "power": 6, "venom": 0.25 } }]
                """,
            ["doses/all.json"] = $$"""[{ "id": "dose", "gives": {{dose}} }, { "id": "fire", "gives": { "rule": "ore:harm-over-time", "kind": "fire", "amount": 1 } }]""",
        });
        _doses = setup.Content.AddDefinitions<Dose>("doses");
        _entities = setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] });
        _amounts = setup.AddAmounts();
        GameAttributes attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(
            attributes.AsValue<FullLife>("max_life", static question => question.Of),
            static (_, _) => new LifeSettings { CanGoDown = true, DeathLine = 0.2 },
            kinds: setup.AddHarmKinds());
        setup.AddLifeEffects(_life);
        setup.Facts.AddActorNumber("rage", (_, _) => _fails ? throw new NotSupportedException() : 5);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => problem.Message)];
        }
        _schema = schema;
        Take(new World(schema, ticksPerSecond: 10, seed: 1));
        return [];
    }

    [TestMethod]
    public void ADoseHarmsForItsGiverAsStrongAsItWasGivenWhileTheyAreDownAndUntilTheyDie()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:harm-over-time", "kind": "poison", "amount": "2 + 3 * source.power" }"""));
        (EntityId wolf, EntityId witch) = (Create("wolf"), Create("witch"));
        Give("dose", wolf, witch);
        Run(35);
        Assert.AreEqual(62.5, LifeOf(wolf));

        _world.Remove(witch);
        SaveAndLoad();
        Run(50);
        Assert.AreEqual((0d, LifeCondition.Down), (LifeOf(wolf), _life.GetCondition(_world.View, wolf)));

        Run(60);
        Assert.AreEqual((wolf, witch), Assert.ContainsSingle(_died));
    }

    [TestMethod]
    public void ADoseWhoseAmountFailsHarmsOnceItIsRenewed()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:harm-over-time", "amount": "rage" }"""));
        EntityId wolf = Create("wolf");
        (_fails, _world.ThrowsOnRuleError) = (true, false);
        Give("dose", wolf);
        Run(12);
        Assert.AreEqual(100, LifeOf(wolf));
        _fails = false;
        Give("dose", wolf);
        Run(10);
        Assert.AreEqual(95, LifeOf(wolf));
    }

    [TestMethod]
    public void ADoseWithoutAKindGoesOnAfterALoad()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:harm-over-time", "amount": 10 }"""));
        EntityId wolf = Create("wolf");
        Give("dose", wolf);
        Run(11);
        SaveAndLoad();
        Run(10);
        Assert.AreEqual(80, LifeOf(wolf));
    }

    [TestMethod]
    [DoNotParallelize]
    public void HarmThatIsRefusedIsToldAtEachBeatWithoutGarbage()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:harm-over-time", "kind": "poison", "amount": 1, "every": 0.1 }"""));
        EntityId wolf = Create("wolf");
        Give("dose", wolf);
        _world.Attach(wolf, new Invulnerable());
        int refused = 0;
        _world.Events.Listen<HarmRefused>(_ => refused++);
        Run(5);
        int before = refused;
        Run(10);
        Assert.AreEqual((10, 100d), (refused - before, LifeOf(wolf)));
        Assert.AreEqual(0, Allocations.WhenWarm(() => Run(1)));
    }

    [TestMethod]
    [DataRow("renews", 75)]
    [DataRow("adds", 70)]
    [DataRow("refuses", 85)]
    public void ASecondDoseDoesWhatItSaysAlsoAfterALoad(string again, double left)
    {
        Assert.IsEmpty(Load($$"""{ "rule": "ore:harm-over-time", "kind": "poison", "amount": 10, "seconds": 3, "again": "{{again}}" }"""));
        EntityId wolf = Create("wolf");
        Give("dose", wolf);
        Run(21);
        SaveAndLoad();
        Give("dose", wolf);
        Give("fire", wolf);
        Run(5);
        Assert.HasCount(again == "adds" ? 3 : 2, Doses(wolf));

        _world.Remove(Doses(wolf).Single(dose => _world.View.GetParameters(dose) is HarmOverTime { Kind.Value: "fire" }));
        Run(50);

        Assert.AreEqual(left, LifeOf(wolf));
    }

    [TestMethod]
    [DataRow(true, 62.5)]
    [DataRow(false, 61.5)]
    public void AWeakDoseDoesNotTakeThePlaceOfAStrongOne(bool isStrongFirst, double left)
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:harm-over-time", "kind": "poison", "amount": "2 + 3 * source.power", "seconds": 3, "again": "keepsStronger" }"""));
        (EntityId wolf, EntityId witch) = (Create("wolf"), Create("witch"));
        Give("dose", wolf, isStrongFirst ? witch : default);
        Run(12);
        Give("dose", wolf, isStrongFirst ? default : witch);
        Run(50);

        Assert.AreEqual(left, LifeOf(wolf));
    }

    [TestMethod]
    [DataRow("life", "")]
    [DataRow("mana", "\"what\": \"mana\", ")]
    public void HealingGoesTheSameWayAlsoForAnotherAmount(string what, string members)
    {
        Assert.IsEmpty(Load($$"""{ "rule": "ore:heal-over-time", {{members}}"amount": 10, "every": 0.5, "seconds": 2 }"""));
        Amount amount = what == "life" ? _life : _amounts[new("mana")];
        EntityId wolf = Create("wolf");
        _world.Request(_life.Harm, new Harm(wolf, 90));
        _world.ChangeAmount(new(wolf, _amounts[new("mana")], -90));
        Give("dose", wolf);
        Run(12);
        SaveAndLoad();
        Assert.AreEqual((30, 20), (_world.View.Get(wolf, amount), _world.View.GetComing(wolf, amount)));
        Run(40);

        Assert.AreEqual((50, 0), (_world.View.Get(wolf, amount), _world.View.GetComing(wolf, amount)));
        Assert.AreEqual(what == "life" ? 50 : 10, LifeOf(wolf));
    }

    [TestMethod]
    public void ADoseWithItsBeatsAtTheStartHasAsManyAndNoneAtTheEnd()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:heal-over-time", "amount": 10, "every": 0.5, "seconds": 1.5, "beatsAtStart": true }"""));
        EntityId wolf = Create("wolf");
        _world.Request(_life.Harm, new Harm(wolf, 90));
        Run(1);
        Give("dose", wolf);
        _world.Step();
        Assert.AreEqual((10, 30), (LifeOf(wolf), _world.View.GetComing(wolf, _life)));
        SaveAndLoad();
        Run(1);
        Assert.AreEqual((20, 20), (LifeOf(wolf), _world.View.GetComing(wolf, _life)));
        Run(10);
        Assert.AreEqual((40, 0), (LifeOf(wolf), _world.View.GetComing(wolf, _life)));
        Assert.HasCount(1, Doses(wolf));
        Run(20);
        Assert.AreEqual(40, LifeOf(wolf));
        Assert.IsEmpty(Doses(wolf));
    }

    [TestMethod]
    [DataRow(SecondDose.Extends)]
    [DataRow(SecondDose.Joins)]
    public void DosesWithTheirBeatsAtTheStartBringTheirWholeSumTogether(SecondDose again)
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:heal-over-time", "amount": 10, "every": 0.5, "seconds": 1.5, "beatsAtStart": true }"""));
        EntityId wolf = Create("wolf");
        _world.Request(_life.Harm, new Harm(wolf, 90));
        Run(1);
        HealOverTime dose = (HealOverTime)_doses[new("dose")].Gives with { Again = again };
        _world.Attach(wolf, dose);
        Run(4);
        _world.Attach(wolf, dose);
        Run(3);
        // One beat of the first, and one of the five that are left of both.
        Assert.AreEqual((30, 40), (Math.Round(LifeOf(wolf), 3), Math.Round(_world.View.GetComing(wolf, _life), 3)));
        Run(40);
        Assert.AreEqual(70, LifeOf(wolf), 1e-3);
    }

    [TestMethod]
    public void ADoseOfAnotherAmountTakesThePlaceOfOneInTheSameStack()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:heal-over-time", "amount": 10, "seconds": 2, "stack": "potion" }"""));
        EntityId wolf = Create("wolf");
        _world.Attach(new Attach(wolf, _doses[new("dose")].Gives));
        Run(1);
        _world.Attach(new Attach(wolf, (HealOverTime)_doses[new("dose")].Gives with { What = "mana" }));
        Run(1);
        Assert.AreEqual((0, 20), (_world.View.GetComing(wolf, _life), _world.View.GetComing(wolf, _amounts[new("mana")])));
    }

    [TestMethod]
    [DataRow(30, 3, 0.6, 5)]
    [DataRow(0.6, 5, 30, 3)]
    public void ADoseThatExtendsAddsUpTheAmountsAndTheTimes(double first, float firstSeconds, double second, float secondSeconds)
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:heal-over-time", "amount": 1 }"""));
        EntityId wolf = Create("wolf");
        _world.Request(_life.Harm, new Harm(wolf, 95));
        Run(1);
        _world.Attach(wolf, Dose(first, firstSeconds));
        Run(5);
        _world.Attach(wolf, Dose(second, secondSeconds));
        Run(1);
        Assert.AreEqual(93, _world.View.GetComing(wolf, _life), 1e-3);
        Run(45);
        Assert.AreEqual(5 + (93 / 2.0), LifeOf(wolf), 1e-3);
        Run(40);
        Assert.AreEqual((98, 0), (Math.Round(LifeOf(wolf), 3), _world.View.GetComing(wolf, _life)));

        static HealOverTime Dose(double amount, float seconds) => new(Formula.FromNumber((float)amount)) { Seconds = seconds, Again = SecondDose.Extends };
    }

    [TestMethod]
    public void ADoseThatExtendsOneWithOtherBeatsTakesTheTimeOfBoth()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:heal-over-time", "amount": 1 }"""));
        EntityId wolf = Create("wolf");
        _world.Request(_life.Harm, new Harm(wolf, 95));
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(30)) { Every = 1.5f, Seconds = 1.5f });
        Run(1);
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(10)) { Seconds = 2, Again = SecondDose.Extends });
        // 50 in 3.5 seconds, with the last of three beats at the end.
        Run(33);
        Assert.AreEqual(50 / 3.0, _world.View.GetComing(wolf, _life), 1e-3);
        Run(4);
        Assert.AreEqual(55, LifeOf(wolf), 1e-3);
    }

    [TestMethod]
    [DataRow(10, 4, 15, 2)]
    [DataRow(15, 2, 10, 4)]
    public void ADoseThatExtendsSeveralTakesTheLongestOfTheirTimes(float first, float firstSeconds, float second, float secondSeconds)
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:heal-over-time", "amount": 1 }"""));
        EntityId wolf = Create("wolf");
        _world.Request(_life.Harm, new Harm(wolf, 95));
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(first)) { Seconds = firstSeconds, Again = SecondDose.Adds });
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(second)) { Seconds = secondSeconds, Again = SecondDose.Adds });
        Run(1);
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(18)) { Seconds = 1, Again = SecondDose.Extends });
        Run(1);
        Assert.HasCount(1, Doses(wolf));
        Assert.AreEqual(88, _world.View.GetComing(wolf, _life), 1e-3);
        Run(25);
        Assert.AreEqual(88 * 3 / 5.0, _world.View.GetComing(wolf, _life), 1e-3);
        Run(26);
        Assert.AreEqual(93, LifeOf(wolf), 1e-3);
    }

    [TestMethod]
    public void ADoseThatJoinsBringsWhatIsLeftOfSeveralAtItsOwnPace()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:heal-over-time", "amount": 1 }"""));
        EntityId wolf = Create("wolf");
        _world.Request(_life.Harm, new Harm(wolf, 95));
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(10)) { Seconds = 4, Again = SecondDose.Adds });
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(15)) { Seconds = 2, Again = SecondDose.Adds });
        Run(1);
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(10)) { Seconds = 2, Again = SecondDose.Joins });
        Run(1);
        Assert.HasCount(1, Doses(wolf));
        Assert.AreEqual(90, _world.View.GetComing(wolf, _life), 1e-3);
        // One of 0 has no pace, and leaves it as it is.
        _world.Attach(wolf, new HealOverTime(Formula.FromNumber(0)) { Seconds = 2, Again = SecondDose.Joins });
        Run(44);
        Assert.AreEqual(50, _world.View.GetComing(wolf, _life), 1e-3);
        Run(50);
        Assert.AreEqual(95, LifeOf(wolf), 1e-3);
    }

    [TestMethod]
    public void ADoseThatExtendsLeavesAnEndlessOneAlone()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:heal-over-time", "amount": 10, "seconds": 2, "again": "extends" }"""));
        EntityId wolf = Create("wolf");
        _world.Attach(new Attach(wolf, (HealOverTime)_doses[new("dose")].Gives with { Seconds = null }));
        Run(1);
        Give("dose", wolf);
        Run(1);
        Assert.HasCount(2, Doses(wolf));
    }

    [TestMethod]
    public void HealingOfNoAmountIsAProblem() =>
        Assert.Contains("there is no amount 'manna'", Assert.ContainsSingle(Load("""{ "rule": "ore:heal-over-time", "what": "manna", "amount": 1 }""")));

    [TestMethod]
    [DataRow("\"every\": 0, \"amount\": 1", "above 0")]
    [DataRow("\"amount\": \"killer.power\"", "reads only whoever has it")]
    [DataRow("\"amount\": 1, \"seconds\": 2, \"again\": \"extends\"", "only for what heals")]
    [DataRow("\"amount\": 1, \"kind\": \"poisson\"", "no kind of harm 'poisson'")]
    public void AWrongDoseIsAProblem(string members, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Load($$"""{ "rule": "ore:harm-over-time", {{members}} }""")));

    private EntityId Create(string what)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));
        _world.Step();
        return made;
    }

    private void Give(string dose, EntityId to, EntityId by = default) => _world.Attach(new Attach(to, _doses[new(dose)].Gives) { Source = by });

    private double LifeOf(EntityId who) => _world.View.Get(who, _life);

    private List<EntityId> Doses(EntityId who)
    {
        List<EntityId> found = [];
        _world.View.FindRules(who, found);
        return found;
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<Died>(told => _died.Add((told.Event.Who, told.Event.Source)));
    }

    private void SaveAndLoad()
    {
        _world.Step();
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        Take(World.Load(_schema, json.ToArray()));
    }
}

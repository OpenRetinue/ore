// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Combat;

[TestClass]
public sealed class HarmKindTests
{
    private const string Kinds = """
        [
          { "id": "physical", "resisted": "physical_resistance", "dealt": "physical_damage", "most": "most_resisted" },
          { "id": "slashing", "of": "physical", "resisted": "slashing_resistance" },
          { "id": "blunt", "of": "physical", "resisted": "blunt_resistance" },
          { "id": "fire", "resisted": "fire_resistance" },
          { "id": "ember", "of": "fire", "resisted": "ember_resistance" }
        ]
        """;

    private const string Attributes = """
        [
          { "id": "physical_resistance", "is": 0.1 }, { "id": "slashing_resistance", "is": 0 }, { "id": "blunt_resistance", "is": 0 },
          { "id": "fire_resistance", "is": 0 }, { "id": "ember_resistance", "is": 0 }, { "id": "physical_damage", "is": 0 }, { "id": "most_resisted", "is": 0.75 },
          { "id": "block_chance", "is": 0 },
          { "id": "barrier", "is": 0, "gives": [{ "rule": "attributes:change", "of": "block_chance", "add": "wears(shield) ? 1 : 0" }] },
          { "id": "duelist", "is": 0, "gives": [{ "rule": "attributes:change", "of": "block_chance", "add": "has_stance(dual) ? 1 : 0" }] }
        ]
        """;

    private const string Entities = """
        [
          { "id": "plated", "equipment": "human", "body": { "radius": 0.4, "height": 1.8 }, "holds": [{ "item": "plate", "slots": ["main"] }] },
          { "id": "elemental", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "fire_resistance": 1, "slashing_resistance": 3 } },
          { "id": "fencer", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "physical_damage": 0.2 } },
          { "id": "resistant", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "ember_resistance": 1 } },
          { "id": "warded", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "ember_resistance": 0.9, "fire_resistance": 0.1 } },
          { "id": "bare", "equipment": "human", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "barrier": 1 } },
          { "id": "unskilled", "inherits": "bare", "attributes": { "barrier": 0 }, "holds": [{ "item": "buckler", "slots": ["off"] }] },
          { "id": "guard", "inherits": "bare", "holds": [{ "item": "buckler", "slots": ["off"] }] },
          { "id": "stowed", "inherits": "bare", "holds": [{ "item": "buckler", "slots": ["other_off"] }] },
          { "id": "duelist", "inherits": "bare", "attributes": { "barrier": 0, "duelist": 1 }, "holds": [{ "item": "knife", "slots": ["main"] }, { "item": "knife", "slots": ["off"] }] },
          { "id": "buckler", "isItem": true, "takes": { "hand": 1 }, "marks": ["shield"] }, { "id": "knife", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"] },
          { "id": "plate", "isItem": true, "takes": { "hand": 1 }, "rules": {
            "slashing": { "rule": "attributes:change", "of": "slashing_resistance", "add": 0.4 },
            "blunt": { "rule": "attributes:change", "of": "blunt_resistance", "add": -0.2 } } }
        ]
        """;

    private sealed class Thousand : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 1000;
    }

    private sealed class Room : ItemRoom
    {
        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing) => null;
    }

    private sealed record Weapon(DefinitionId Id, HarmRange Harm, BlowNumbers Blow) : IDefinition;

    private HarmKinds _kinds = null!;
    private EntityDefinitions _entities = null!;
    private Life _life = null!;
    private World _world = null!;

    private string[] Load(string kinds, string weapon = "fire", string blow = "fire", string blows = "{}")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["combat/blows.json"] = blows,
            ["items/hands.json"] = """{ "hands": "hand", "grips": ["blade"], "stances": [{ "main": "blade", "off": "blade", "stance": "dual" }], "fallback": "none" }""",
            ["harm/a.json"] = kinds,
            ["attributes/a.json"] = Attributes,
            ["entities/a.json"] = Entities,
            ["equipment/a.json"] = """[{ "id": "human", "slots": { "main": "hand", "off": "hand", "other_main": "hand", "other_off": "hand" }, "sets": [["main", "off"], ["other_main", "other_off"]] }]""",
            ["weapons/a.json"] = $$"""[{ "id": "club", "harm": { "kind": "{{weapon}}", "least": 1, "most": 2 }, "blow": { "parts": [{ "kind": "{{blow}}", "least": 1, "most": 2 }] } }]""",
        });
        Room room = new();
        setup.Rules.AddItems(new ItemOptions { RoomOf = (_, _) => room });
        setup.Content.AddDefinitions<Weapon>("weapons");
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        setup.AddEquipment(_entities);
        setup.AddHands(_entities);
        setup.AddAttributes();
        setup.Content.AddVariant<MitigationStep, TooMuch>("too much");
        _kinds = setup.AddHarmKinds(codeKinds: [new("curse")]);
        _life = setup.Rules.AddLife(new Thousand(), kinds: _kinds, steps: setup.AddBlowSteps(make: static (record, names) => new Parry(record, names)));
        setup.AddHarmBonuses(_life);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        return [];
    }

    private EntityId Create(string definition) => _world.Create(_entities.Make(new DefinitionId(definition), new NavigationPlace(default)));

    [TestMethod]
    [DataRow("fencer", "plated", "slashing", 60)]
    [DataRow("plated", "plated", "slashing", 50)]
    [DataRow("plated", "plated", "blunt", 110)]
    [DataRow("plated", "elemental", "slashing", 25)]
    [DataRow("fencer", "elemental", "fire", 0)]
    [DataRow("fencer", "warded", "ember", 0)]
    [DataRow("fencer", "plated", "fire", 100)]
    [DataRow("fencer", "plated", "curse", 90)]
    public void SharesOfAKindAndItsFamilyAddUp(string source, string target, string kind, double left)
    {
        Assert.IsEmpty(Load(Kinds));
        (EntityId from, EntityId to) = (Create(source), Create(target));
        _world.Step();
        _world.Request(_life.Strike, new Strike(to, from, new BlowNumbers([new HarmRange(new(kind), 100, 100)], 1, 0)));
        double lost = 0;
        _world.Events.Listen<Struck>(struck => lost = struck.Event.Outcome.LifeLost);
        _world.Step();
        _world.Events.Deliver();

        Assert.AreEqual(left, lost, left == 0 ? 0 : 0.001);
    }

    [TestMethod]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "armour", "base": 20 }] }""", false, 40)]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "armour", "mode": "ratio", "base": 60 }] }""", false, 30)]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "armour", "base": 20, "kinds": ["fire"] }] }""", false, 60)]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "armour", "base": "200 * target.physical_resistance", "kinds": ["physical"] }] }""", false, 40)]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "share", "kept": "1 / (1 + 10 * target.physical_resistance)", "kinds": ["physical"] }] }""", false, 30)]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "share", "kept": 0.1, "least": 0.5 }] }""", false, 30)]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "share", "kept": 1.5 }, { "kind": "share", "kept": 0, "kinds": ["fire"] }] }""", false, 90)]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "too much" }] }""", false, 0)]
    [DataRow("fencer", "slashing", """{ "mitigation": [{ "kind": "threshold", "least": 61 }] }""", false, 0)]
    [DataRow("fencer", "slashing", """{ "avoidance": [{ "kind": "dodge", "chance": 1 }] }""", false, 0)]
    [DataRow("fencer", "slashing", """{ "mostResisted": 0.25 }""", false, 90)]
    [DataRow("plated", "curse", """{ "mitigation": [{ "kind": "armour", "base": 20 }] }""", false, 70)]
    [DataRow("plated", "blunt", """{ "leastResisted": 0 }""", false, 100)]
    [DataRow("plated", "blunt", "{}", true, 100)]
    public void TheStepsAndLimitsOfTheContentChangeWhatAHitDoes(string source, string kind, string blows, bool kindHasLeast, double left)
    {
        Assert.IsEmpty(Load(kindHasLeast ? Kinds.Replace("\"most\": \"most_resisted\"", "\"most\": \"most_resisted\", \"least\": 0", StringComparison.Ordinal) : Kinds, blows: blows));
        (EntityId from, EntityId to) = (Create(source), Create("plated"));
        _world.Step();
        _world.Request(_life.Strike, new Strike(to, from, new BlowNumbers([new HarmRange(new(kind), 100, 100)], 1, 0)));
        double lost = -1;
        _world.Events.Listen<Attacked>(attacked => lost = attacked.Event.Outcome.LifeLost);
        _world.Step();
        _world.Events.Deliver();

        Assert.AreEqual(left, lost, 0.001);
    }

    [TestMethod]
    public void AShareThatReadsASourceWhoIsGoneLeavesAllOfTheHarm()
    {
        Assert.IsEmpty(Load(Kinds, blows: """{ "mitigation": [{ "kind": "share", "kept": "source.physical_resistance" }] }"""));
        (EntityId from, EntityId to) = (Create("bare"), Create("bare"));
        _world.Step();
        _world.Remove(from);
        _world.Step();
        double lost = -1;
        _world.Events.Listen<Attacked>(attacked => lost = attacked.Event.Outcome.LifeLost);
        _world.Request(_life.Strike, new Strike(to, from, new BlowNumbers([new HarmRange(new("fire"), 50, 50)], 1, 0)) { HasLeft = true });
        _world.Step();
        _world.Events.Deliver();

        Assert.AreEqual(50, lost, 0.001);
    }

    // The target resists a tenth of what is blunt and all of what is ember, and nothing of the rest.
    [TestMethod]
    [DataRow(6, 2, "", "3+1")]
    [DataRow(60, 20, "", "6+2")]
    [DataRow(1, 0, "", "4+0")]
    [DataRow(0, 0, "", "0+0")]
    [DataRow(6, 2, """, "kinds": ["fire"] """, "4+2")]
    [DataRow(6, 2, "", "2.7+1", "blunt")]
    [DataRow(6, 2, "", "0+1", "ember")]
    public void TheLeastAmountOfAShareCountsForAllPartsTogetherBeforeResistance(double first, double second, string more, string expected, string kind = "fire")
    {
        Assert.IsEmpty(Load(Kinds, blows: $$"""{ "mitigation": [{ "kind": "share", "kept": 0.1, "leastAmount": "40 * target.physical_resistance"{{more}} }] }"""));
        EntityId to = Create("resistant");
        _world.Step();
        HarmList<HarmPart> parts = default;
        _world.Events.Listen<Attacked>(attacked => parts = attacked.Event.Outcome.Parts);
        _world.Request(_life.Strike, new Strike(to, Create("bare"), new BlowNumbers([new HarmRange(new(kind), first, first), new HarmRange(new("curse"), second, second)], 1, 0)));
        _world.Step();
        _world.Events.Deliver();

        Assert.AreEqual(expected, string.Create(CultureInfo.InvariantCulture, $"{parts[0].AfterResistance:0.###}+{parts[1].AfterResistance:0.###}"));
    }

    // Steps of a game beside the file: a tenth of what is left of curses is blocked.
    private sealed class Parry(ContentRecord<BlowSettings> record, FactNames names) : BlowSteps(record, names)
    {
        protected internal override HarmOutcome BlockPart(in Strike strike, in HarmOutcome outcome, OperationRolls rolls) =>
            outcome.Parts[0].Kind.Value == "curse" ? outcome.Absorb(10) : outcome;
    }

    private sealed record TooMuch : MitigationStep
    {
        protected internal override HarmList<HarmPart> Mitigate(in LandingBlow blow, in HarmList<HarmPart> parts) => Scale(parts, -1, [], blow.Kinds);
    }

    [TestMethod]
    public void ABonusForAFamilyCountsForItsKinds()
    {
        Assert.IsEmpty(Load(Kinds));
        (EntityId from, EntityId to) = (Create("plated"), Create("elemental"));
        _world.Attach(from, new HarmBonus { Kind = new("fire"), Share = 1 });
        _world.Step();
        double before = 0;
        _world.Events.Listen<Struck>(struck => before = struck.Event.Outcome.Parts[0].BeforeResistance);
        _world.Request(_life.Strike, new Strike(to, from, new BlowNumbers([new HarmRange(new("ember"), 100, 100)], 1, 0)));
        _world.Step();
        _world.Events.Deliver();
        Assert.AreEqual(200, before, 0.001);
    }

    [TestMethod]
    public void ContentRefusesArmourAgainstAKindThatIsNotThere() =>
        Assert.Contains("$.mitigation[0].kinds[0] There is no kind of harm 'fier'.", Load(Kinds, blows: """{ "mitigation": [{ "kind": "armour", "kinds": ["fier"] }] }"""));

    private const string Block = """{ "avoidance": [{ "kind": "block", "end": "blocked", "kept": 0.5, "chance": "target.block_chance" }] }""";

    private double Hit(EntityId target, BlowStart? leftFrom = null)
    {
        double lost = -1;
        _world.Events.Listen<Attacked>(attacked => lost = attacked.Event.Outcome.LifeLost);
        _world.Request(_life.Strike, new Strike(target, Create("plated"), new BlowNumbers([new HarmRange(new("curse"), 110, 110)], 1, 0)) { HasLeft = leftFrom is not null, LeftFrom = leftFrom });
        _world.Step();
        _world.Events.Deliver();
        return lost;
    }

    // What is left of 110, of which the fixture's own step takes 10: 45 when blocked.
    [TestMethod]
    [DataRow("guard", 45, 100)]
    [DataRow("stowed", 100, 45)]
    [DataRow("bare", 100, 100)]
    [DataRow("unskilled", 100, 100)]
    [DataRow("duelist", 45, 100)]
    public void ASkillOfTheContentBlocksWithWhatTheChosenHandsHold(string target, double first, double withTheOtherSet)
    {
        Assert.IsEmpty(Load(Kinds, blows: Block));
        EntityId who = Create(target);
        _world.Step();
        Assert.AreEqual(first, Hit(who), 0.001);
        _world.ChooseSet(new(who, 1));
        _world.Step();
        Assert.AreEqual(withTheOtherSet, Hit(who), 0.001);
    }

    [TestMethod]
    [DataRow(5, 45)]
    [DataRow(-5, 100)]
    public void AChanceReadsWhereAShotLeftFrom(float z, double left)
    {
        Assert.IsEmpty(Load(Kinds, blows: """{ "avoidance": [{ "kind": "block", "end": "blocked", "kept": 0.5, "chance": "behind ? 0 : 1" }] }"""));
        EntityId who = Create("bare");
        _world.Step();
        Assert.AreEqual(left, Hit(who, new BlowStart(new(0, 0, z))), 0.001);
    }

    // A blow that left nobody counts to the middle of the body, at 0.9 m.
    [TestMethod]
    [DataRow(null, 1.1f)]
    [DataRow(0.5f, 0.5f)]
    public void HeightCountsFromTheGroundOfABlowThatLeftSomebodyAndOtherwiseFromItsPoint(float? ground, float height)
    {
        string near = string.Create(CultureInfo.InvariantCulture, $"height > {height - 0.01f} and height < {height + 0.01f}");
        Assert.IsEmpty(Load(Kinds, blows: $$"""{ "avoidance": [{ "kind": "block", "end": "blocked", "kept": 0.5, "chance": "{{near}} ? 1 : 0" }] }"""));
        EntityId who = Create("bare");
        _world.Step();
        Assert.AreEqual(45, Hit(who, new BlowStart(new(0, 2, 5), ground)), 0.001);
    }

    [TestMethod]
    [DataRow("""{ "avoidance": [{ "kind": "block", "end": "blocked", "chance": "block_chance" }] }""", "$.avoidance[0].chance A blow has only")]
    [DataRow("""{ "mitigation": [{ "kind": "armour", "base": "block_chance" }] }""", "$.mitigation[0].base A blow has only")]
    [DataRow("""{ "avoidance": [{ "kind": "block", "end": "blocked", "chance": "target.has_stance(duel) ? 1 : 0" }] }""", "There is no stance 'duel'.")]
    public void ContentRefusesAStepThatReadsWhatIsNotThere(string blows, string problem) =>
        Assert.Contains(problem, string.Join('\n', Load(Kinds, blows: blows)));

    [TestMethod]
    [DataRow("""{ "kind": "armour", "base": -1 }""", "Its base is below 0.")]
    [DataRow("""{ "kind": "share", "kept": 0.5, "least": 1.5 }""", "Its least is from 0 to 1.")]
    [DataRow("""{ "kind": "share", "kept": 0.5, "leastAmount": -1 }""", "Its leastAmount is below 0.")]
    public void ContentRefusesAStepThatIsNotValid(string step, string problem) =>
        Assert.Contains($"$.mitigation[0] {problem}", Load(Kinds, blows: $$"""{ "mitigation": [{{step}}] }"""));

    [TestMethod]
    [DataRow("plated", "slashing", 0.5)]
    [DataRow("plated", "blunt", -0.1)]
    [DataRow("elemental", "slashing", 0.75)]
    [DataRow("plated", "slashing", 0.25, """{ "mostResisted": 0.25 }""")]
    public void ResistanceForAScreenIsAsPlayCountsIt(string target, string kind, double share, string blows = "{}")
    {
        Assert.IsEmpty(Load(Kinds, blows: blows));
        EntityId who = Create(target);
        _world.Step();

        Assert.AreEqual(share, _kinds.GetResistance(_world.View, who, new DefinitionId(kind)), 1e-6);
    }

    [TestMethod]
    [DoNotParallelize]
    public void ReadingWhatAKindResistsAllocatesNothing()
    {
        Assert.IsEmpty(Load(Kinds));
        EntityId who = Create("plated");
        _world.Step();
        DefinitionId slashing = new("slashing");
        WorldView view = _world.View;

        Assert.AreEqual(0, Allocations.WhenWarm(() =>
        {
            for (int i = 0; i < 10; i++)
            {
                _kinds.GetResisted(view, who, slashing);
            }
        }));
    }

    [TestMethod]
    public void RuleTakesAwayFromAWholeFamily()
    {
        Assert.IsEmpty(Load(Kinds));
        DefinitionId physical = new("physical");
        HarmOutcome outcome = new() { Parts = [new(new("slashing"), 10, 10, 0), new(new("blunt"), 30, 30, 0), new(new("fire"), 5, 5, 0)] };

        Assert.AreEqual(40, _kinds.GetLeft(outcome, physical));
        HarmOutcome absorbed = _kinds.Absorb(outcome, physical, 20);
        Assert.AreEqual("5 15 5", string.Join(' ', absorbed.Parts[0].Left, absorbed.Parts[1].Left, absorbed.Parts[2].Left));
        Assert.IsFalse(_kinds.IsWithin(physical, new("slashing")));
    }

    [TestMethod]
    [DataRow("""[{ "id": "fire", "of": "heat" }, { "id": "heat", "of": "fire" }]""", "fire", "$[0].of", "belongs to itself")]
    [DataRow("""[{ "id": "fire" }]""", "fier", "$[0].harm.kind", "'fier'")]
    [DataRow("""[{ "id": "fire" }]""", "fire", "$[0].blow.parts[0].kind", "'fier'", "fier")]
    public void WhatIsWrongIsFoundWhenLoading(string kinds, string weapon, string path, string message, string blow = "fire")
    {
        string[] problems = Load(kinds, weapon, blow);

        Assert.Contains(problem => problem.StartsWith(path, StringComparison.Ordinal) && problem.Contains(message), problems, string.Join('\n', problems));
    }

    [TestMethod]
    [DataRow("curse", Kinds)]
    [DataRow("anything", "[]")]
    public void KindsOfCodeGoOnWorking(string weapon, string kinds) => Assert.IsEmpty(Load(kinds, weapon, weapon));
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Characters.Progression;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Growth;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Growth;

[TestClass]
public sealed class GrowthTests
{
    private const string Attributes = """
        [
          { "id": "level", "is": 1, "grows": { "experience": [0, 100, 300, 700] } },
          { "id": "melee", "is": 1, "grows": { "experience": [0, 10, 20], "rate": "talent" } },
          { "id": "talent", "is": 0.5 },
          { "id": "skill_points", "is": "level - 1" },
          { "id": "strength", "is": "level", "buy": { "costs": { "skill_points": 1 } } },
          { "id": "cleave", "is": 0, "most": 4, "buy": { "most": 2, "costs": { "skill_points": "rank" } } },
          { "id": "thunder", "is": 0, "buy": { "costs": { "skill_points": 1 }, "needs": [
            { "if": "base(cleave) >= rank", "reason": "needs_cleave" }, { "if": "strength >= 3 + rank", "reason": "needs_strength" }] } },
          { "id": "max_life", "is": "40 + level * 10 + cleave" }
        ]
        """;

    private const string Entities = """
        [
          { "id": "warrior", "learns": true, "attributes": { "talent": 1 }, "body": { "radius": 0.4, "height": 1.8 } },
          { "id": "veteran", "learns": true, "attributes": { "level": 2 }, "body": { "radius": 0.4, "height": 1.8 },
            "rules": { "lent": { "rule": "attributes:change", "of": "level", "add": 5 } } },
          { "id": "lent", "learns": true, "attributes": { "level": 3 }, "body": { "radius": 0.4, "height": 1.8 }, "rules": {
            "level": { "rule": "attributes:change", "of": "level", "add": 1 }, "cleave": { "rule": "attributes:change", "of": "cleave", "add": 3 } } },
          { "id": "wolf", "attributes": { "level": 3 }, "body": { "radius": 0.4, "height": 1 } }
        ]
        """;

    private sealed record Counts : RuleParameters;

    // Is asked each time that the strength of its owner is worked out.
    private sealed class CountsRule(Action count) : Rule<Counts>, IContribute<AttributeValue>, INamesAttributes<Counts>
    {
        private readonly Action _count = count;

        public bool IsSteady => true;

        public void NameAttributes(Counts parameters, List<DefinitionId> attributes) => attributes.Add(new("strength"));

        public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions contributions) => _count();
    }

    private int _asked;
    private readonly List<string> _told = [];
    private Life _life = null!;
    private GameAttributes _attributes = null!;
    private EntityDefinitions _entities = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string[] Load(string attributes = Attributes, string entities = Entities)
    {
        GameSetup setup = new(new MemoryContentFiles { ["attributes/a.json"] = attributes, ["entities/a.json"] = entities });
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddRule("counts", 1, new CountsRule(() => _asked++));
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        _attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(_attributes.AsValue<FullLife>("max_life", static question => question.Of));
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
        Take(new World(_schema, ticksPerSecond: 10, seed: 1));
        return [];
    }

    private void LoadWell()
    {
        string[] problems = Load();
        Assert.IsEmpty(problems, string.Join('\n', problems));
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.ChecksKeptValues = true;
        _world.Events.Listen<ExperienceGained>(told => _told.Add($"gained {told.Event.Amount} {told.Event.Attribute}"));
        _world.Events.Listen<LevelReached>(told => _told.Add($"{told.Event.Attribute} from {told.Event.Before} to {told.Event.After}{(told.Event.IsQuiet ? " quietly" : "")}"));
    }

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

    private void SaveAndLoad() => Take(World.Load(_schema, Save()));

    private EntityId Create(string what)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));
        _world.Step();
        return made;
    }

    private void Gain(EntityId who, string attribute, double amount, bool isQuiet = false)
    {
        _world.Request(_attributes.Gain, new GainExperience(who, _attributes[new(attribute)], amount) { IsQuiet = isQuiet });
        _world.Step();
        _world.Events.Deliver();
    }

    private double Get(EntityId who, string attribute) => _attributes.Get(_world.View, who, _attributes[new(attribute)]);

    private string GetAll(EntityId who, params string[] attributes) => string.Join(' ', attributes.Select(id => Get(who, id)));

    private double GetBase(EntityId who, string attribute) => _attributes.GetBase(_world.View, who, _attributes[new(attribute)]);

    [TestMethod]
    public void ExperienceRaisesALevelByItsTable()
    {
        LoadWell();
        EntityId hero = Create("warrior");

        Gain(hero, "level", 99);
        Assert.AreEqual(50, Get(hero, "max_life"));
        Gain(hero, "level", 301, isQuiet: true);

        Assert.AreEqual(3, Get(hero, "level"));
        Assert.AreEqual(70, Get(hero, "max_life"));
        Assert.AreEqual(new LevelProgress(3, 400, 300, 700), _attributes.GetProgress(_world.View, hero, _attributes[new("level")]));
        Assert.AreSequenceEqual(["gained 99 level", "gained 301 level", "level from 1 to 3 quietly"], _told);

        SaveAndLoad();
        Assert.AreEqual(3, Get(hero, "level"));
    }

    [TestMethod]
    public void WhoBeginsHigherGoesOnFromThereUpToTheLastLevel()
    {
        LoadWell();
        EntityId veteran = Create("veteran");

        Gain(veteran, "level", 200);
        Assert.AreEqual(3, GetBase(veteran, "level"));
        Assert.AreEqual(8, Get(veteran, "level"));
        Gain(veteran, "level", 5000);

        Assert.AreEqual(4, GetBase(veteran, "level"));
        Assert.AreEqual(new LevelProgress(4, 700, 700, null), _attributes.GetProgress(_world.View, veteran, _attributes[new("level")]));
        Assert.AreEqual("gained 400 level", _told[^2]);
    }

    [TestMethod]
    public void AStartBetweenTwoLevelsCountsAsExperience()
    {
        Assert.IsEmpty(Load(Attributes.Replace("\"id\": \"level\", \"is\": 1", "\"id\": \"level\", \"is\": 2.5")));
        EntityId hero = Create("warrior");

        Assert.AreEqual((2, 0.5), (Get(hero, "level"), _attributes.GetProgress(_world.View, hero, _attributes[new("level")]).Part));
        Gain(hero, "level", 100);

        Assert.AreEqual(3, Get(hero, "level"));
        Assert.AreEqual("level from 2 to 3", _told[^1]);
    }

    [TestMethod]
    public void FormulasReadExperienceAndTheWayToTheNextLevel()
    {
        string[] problems = Load(Attributes.Replace(
            "\"id\": \"max_life\"", "\"id\": \"experience\", \"is\": 2, \"grows\": { \"experience\": [0, 8, 9] } }, { \"id\": \"both\", \"is\": \"experience(experience) + experience\" }, { \"id\": \"might\", \"is\": \"3 * (level + progress(level)) * experience(melee) / max(1, experience(level))\" }, { \"id\": \"max_life\""));
        Assert.IsEmpty(problems, string.Join('\n', problems));
        EntityId hero = Create("warrior");

        Assert.AreEqual(10, Get(hero, "both"));
        Assert.AreEqual(0, Get(hero, "might"));
        Gain(hero, "melee", 10);
        Assert.AreEqual(30, Get(hero, "might"));
        Gain(hero, "level", 200);
        Assert.AreEqual(3 * 2.5 * 10 / 200, Get(hero, "might"), 1e-6);
        Gain(hero, "level", 500);
        Assert.AreEqual(3 * 5 * 10 / 700.0, Get(hero, "might"), 1e-6);
    }

    [TestMethod]
    public void AGainWithoutALevelConcernsOnlyWhatReadsThatExperience()
    {
        Assert.IsEmpty(Load(entities: """
            [{ "id": "hero", "learns": true, "body": { "radius": 0.4, "height": 1.8 }, "rules": {
                "strong": { "rule": "attributes:change", "of": "talent", "add": 1, "while": "strength + progress(melee) >= 1.5" } } }]
            """));
        EntityId hero = Create("hero");
        _world.Attach(hero, new Counts());
        _world.Step();
        _world.ChecksKeptValues = false;
        Assert.AreEqual((1, 0.5), (Get(hero, "strength"), Get(hero, "talent")));
        (long, uint) before = Revisions();
        _asked = 0;

        Gain(hero, "level", 60);
        Assert.AreEqual((1, 0), (Get(hero, "strength"), _asked), "Neither forgotten nor judged.");
        Assert.AreNotEqual(before, Revisions());

        Gain(hero, "melee", 10);
        Assert.IsGreaterThan(0, _asked, "The condition is judged.");
        Assert.AreEqual(1.5, Get(hero, "talent"));

        Gain(hero, "level", 60);
        Assert.AreEqual(2, Get(hero, "strength"));

        (long, uint) Revisions() => (_world.View.GetRevision(hero), _world.View.GetRevision(hero, _schema.ChangeAspects.Values));
    }

    [TestMethod]
    public void ALevelThatStartsFromAChangedAttributeRisesBeforeTheBaseLevel()
    {
        Assert.IsEmpty(Load("""
            [{ "id": "talent", "is": 1 }, { "id": "max_life", "is": 40 }, { "id": "melee", "is": "talent", "grows": { "experience": [0, 10, 20] } }]
            """, """
            [{ "id": "hero", "learns": true, "body": { "radius": 0.4, "height": 1.8 }, "rules": {
                "gifted": { "rule": "attributes:change", "of": "talent", "add": 0.5 },
                "tough": { "rule": "attributes:change", "of": "max_life", "add": 5, "while": "melee >= 2" } } }]
            """));
        EntityId hero = Create("hero");
        Assert.AreEqual("1 40", GetAll(hero, "melee", "max_life"));

        Gain(hero, "melee", 6);

        Assert.AreEqual("2 45", GetAll(hero, "melee", "max_life"));
        Assert.AreEqual(1, GetBase(hero, "melee"));
    }

    [TestMethod]
    [DataRow("\"is\": \"progress(strength)\"", "'strength' does not grow")]
    [DataRow("\"is\": \"experience(nothing)\"", "'nothing'")]
    [DataRow("\"is\": \"progress(talent)\", \"grows\": { \"experience\": [0, 10] }", "from each other: experience(talent)")]
    public void WrongReadingOfExperienceIsAProblem(string members, string message)
    {
        string[] problems = Load(Attributes.Replace("\"id\": \"talent\", \"is\": 0.5", $"\"id\": \"talent\", {members}"));

        Assert.Contains(problem => problem.Contains(".is ") && problem.Contains(message), problems, string.Join('\n', problems));
    }

    [TestMethod]
    public void RateAndWhoLearnsComeFromTheContent()
    {
        LoadWell();
        (EntityId warrior, EntityId veteran, EntityId wolf) = (Create("warrior"), Create("veteran"), Create("wolf"));

        Gain(warrior, "melee", 10);
        Gain(veteran, "melee", 10);
        Gain(wolf, "level", 1000);

        Assert.AreEqual("2 1 3", string.Join(' ', Get(warrior, "melee"), Get(veteran, "melee"), Get(wolf, "level")));
    }

    private string Buy(EntityId who, params string[] ranks)
    {
        string answer = "bought";
        _world.Request(_attributes.Buy, new BuyRanks(who, [.. ranks.Select(static id => new DefinitionId(id))]));
        if (_world.Check(_attributes.Buy, new BuyRanks(who, [.. ranks.Select(static id => new DefinitionId(id))])) is { } refusal)
        {
            answer = $"{refusal.Kind} {refusal.Number}";
        }
        _world.Step();
        return answer;
    }

    [TestMethod]
    public void RanksAreBoughtAsAWholeInTheirOrder()
    {
        LoadWell();
        EntityId hero = Create("warrior");
        Gain(hero, "level", 700);

        Assert.AreEqual("growth:points 1", Buy(hero, "cleave", "strength", "thunder", "strength"));
        Assert.AreEqual("needs_cleave ", Buy(hero, "thunder", "cleave"));
        Assert.AreEqual("0 4", string.Join(' ', Get(hero, "cleave"), Get(hero, "strength")));
        Assert.AreEqual("bought", Buy(hero, "cleave", "strength", "thunder"));

        SaveAndLoad();
        Assert.AreEqual("1 5 1 81", GetAll(hero, "cleave", "strength", "thunder", "max_life"));
        Assert.AreEqual(0, _attributes.GetPlan(_world.View, hero).GetPointsLeft(new("skill_points")));
    }

    [TestMethod]
    public void WhatIsLentBringsNoPointsAndBlocksNoPurchase()
    {
        LoadWell();
        EntityId hero = Create("lent");
        RankPlan plan = _attributes.GetPlan(_world.View, hero);

        Assert.AreEqual((4, 2), (Get(hero, "level"), plan.GetPointsLeft(new("skill_points"))));
        Assert.AreEqual(3, Get(hero, "cleave"));
        Assert.AreEqual("bought", Buy(hero, "cleave"));
        Assert.AreEqual("growth:points 1", Buy(hero, "cleave"));
        Gain(hero, "level", 400);
        Assert.AreEqual(4, Get(hero, "cleave"));
        Assert.AreEqual("bought", Buy(hero, "cleave"));
        Assert.AreEqual("growth:highest_rank ", Buy(hero, "cleave"));
    }

    [TestMethod]
    public void PlannedRanksAreShownBeforeTheyAreBought()
    {
        LoadWell();
        EntityId hero = Create("warrior");
        Gain(hero, "level", 700);
        RankPlan plan = _attributes.GetPlan(_world.View, hero);

        Assert.AreSequenceEqual(
            [new RankProblem(new("thunder"), 1, RankProblemKind.Need, new("needs_cleave"))], plan.GetProblems(new("thunder")));
        Assert.IsEmpty(plan.AddAll([new("cleave"), new("cleave")]));

        Assert.AreEqual(82, _world.View.AsIf(
            _attributes.AsIfBought(_world.View, hero, plan.Bought), world => _attributes.Get(world, hero, _attributes[new("max_life")])));
        Assert.AreEqual(80, Get(hero, "max_life"));
    }

    [TestMethod]
    public void WhoDoesNotLearnCanPlanNoRank()
    {
        LoadWell();
        EntityId wolf = Create("wolf");

        Assert.AreEqual(RankProblemKind.Unavailable, Assert.ContainsSingle(_attributes.GetPlan(_world.View, wolf).GetProblems(new("strength"))).Kind);
    }

    [TestMethod]
    [DataRow("\"is\": \"rank\"", ".is", "'rank'")]
    [DataRow("\"is\": 1, \"buy\": { \"most\": \"rank\", \"costs\": { \"skill_points\": 1 } }", ".buy.most", "'rank'")]
    [DataRow("\"is\": 1, \"buy\": { \"costs\": { \"gold\": \"rank\" } }", ".buy.costs.gold", "'gold'")]
    public void WrongPurchaseIsAProblem(string members, string path, string message)
    {
        string[] problems = Load(Attributes.Replace("\"id\": \"talent\", \"is\": 0.5", $"\"id\": \"talent\", {members}"));

        Assert.Contains(problem => problem.Contains(path + ' ') && problem.Contains(message), problems, string.Join('\n', problems));
    }

    [TestMethod]
    [DataRow("[5, 10]", "has to be 0")]
    [DataRow("[0, 10, 10]", "more experience than the one before")]
    public void TableHasToRise(string table, string message)
    {
        string[] problems = Load($$"""[{ "id": "max_life", "is": 1, "grows": { "experience": {{table}} } }]""");

        Assert.Contains(problem => problem.Contains(message), problems, string.Join('\n', problems));
    }

    [TestMethod]
    [DataRow("rank * 0.01 * 100", 10000 - 15, "")]
    [DataRow("0 / (rank - 5)", 10000, "UnknownCost points")]
    public void ACostIsAWholeNumberOrNone(string cost, int left, string problem)
    {
        Assert.IsEmpty(Load(Attributes.TrimEnd()[..^1] + $$""", { "id": "points", "is": 10000 }, { "id": "part", "is": 0, "buy": { "costs": { "points": "{{cost}}" } } }]"""));
        RankPlan plan = _attributes.GetPlan(_world.View, Create("warrior"));
        for (int rank = 1; rank < 5; rank++)
        {
            Assert.IsTrue(plan.TryAdd(new("part")));
        }

        Assert.AreEqual(problem, string.Join(' ', plan.GetProblems(new("part")).Select(static one => $"{one.Kind} {one.About}")));
        Assert.AreEqual(problem.Length == 0, plan.TryAdd(new("part")));
        Assert.AreEqual(left, plan.GetPointsLeft(new("points")));
    }
}

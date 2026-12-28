// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Simulation.Attributes;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Facts;

[TestClass]
public sealed class FactsTests
{
    private const string Facts = """
        [
          { "id": "met_smith", "type": "flag" },
          { "id": "rats_killed", "type": "number" },
          { "id": "mood", "type": "choice", "values": ["neutral", "friendly", "angry"], "of": "actor" },
          { "id": "quest", "type": "choice", "values": ["unknown", "active", "done"], "onlyRises": true }
        ]
        """;

    private sealed record Item(DefinitionId Id) : IDefinition;

    private sealed record Answer(DefinitionId Id, Condition? When = null, FactChange? Then = null) : IDefinition;

    private sealed record Alarm(Condition When, EntityId Speaker) : RuleParameters;

    // Looks again when a fact changes that it reads, and then makes the smith angry.
    private sealed class AlarmRule(FactNames names) : Rule<Alarm>, IReactTo<Attached>, IReactToWatched<FactChanged>
    {
        private readonly FactNames _names = names;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.Watch(rule.World.Entity);
            rule.Watch(Parameters(rule).Speaker);
        }

        public void ReactToWatched(RuleContext rule, EntityId watched, in FactChanged happened)
        {
            (Condition when, EntityId speaker) = Parameters(rule);
            if (_names.Reads(when, happened.Fact) && when.Holds(new FactScope(_names, rule.World, ("speaker", speaker))))
            {
                rule.SetFact(new SetFact(_names["mood"], 2, speaker));
            }
        }
    }

    private sealed record Deed : RuleParameters;

    // Sets two facts in one call.
    private sealed class DeedRule(FactNames names) : Rule<Deed>, IReactTo<Attached>
    {
        private readonly FactNames _names = names;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.SetFact(new SetFact(_names["met_smith"], 1));
            if (rule.World.GetFact(_names["rats_killed"]) == 0)
            {
                rule.SetFact(new SetFact(_names["rats_killed"], 1));
            }
            _ = rule.World.GetFact(_names["met_smith"]);
        }
    }

    private sealed record Reward : RuleParameters;

    // Changes a fact through an operation of its own and reads it in the same call.
    private sealed class RewardRule(FactNames names, RewardOperation reward) : Rule<Reward>, IReactTo<Attached>
    {
        private readonly FactNames _names = names;
        private readonly RewardOperation _reward = reward;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.Request(_reward, new Rewarding(rule.World.Entity));
            _ = rule.World.GetFact(_names["rats_killed"]);
        }
    }

    private readonly record struct Rewarding(EntityId Of);

    private sealed class RewardOperation : Operation<Rewarding, Rewarding>
    {
        protected internal override void Describe(in Rewarding request, OperationScope scope) => scope.AllowFacts(request.Of);

        protected internal override Rewarding Resolve(in Rewarding request, OperationRolls rolls) => request;

        protected internal override void Apply(in Rewarding request, in Rewarding outcome, OperationChanges changes)
        {
        }

        protected internal override void Tell(in Rewarding request, in Rewarding outcome, OperationEvents events)
        {
        }
    }

    private readonly List<(string Fact, float Before, float After)> _told = [];
    private readonly FactNames _names;
    private readonly RuleSchema _schema;
    private readonly World _world;
    private readonly EntityId _smith;

    public FactsTests()
    {
        _names = Read(Facts);
        _schema = CreateSchema(_names);
        _world = new World(_schema, 10, seed: 1) { ThrowsOnRuleError = true };
        _world.Events.Listen<FactChanged>(told => _told.Add((told.Event.Fact.Id.Value, told.Event.Before, told.Event.After)));
        _smith = _world.Create(new NewEntity());
        _world.Step();
    }

    [TestMethod]
    public void ChangeIsToldOnceAndAFactCanBeAddedTo()
    {
        _world.SetFact(new SetFact(Fact("met_smith"), 1));
        _world.SetFact(new SetFact(Fact("met_smith"), 1));
        _world.SetFact(new SetFact(Fact("rats_killed"), 2) { Adds = true });
        _world.SetFact(new SetFact(Fact("rats_killed"), 3) { Adds = true });
        Step();

        Assert.AreSequenceEqual([("met_smith", 0, 1), ("rats_killed", 0, 2), ("rats_killed", 2, 5)], _told);
        Assert.AreEqual(5, _world.View.GetFact(Fact("rats_killed")));
    }

    [TestMethod]
    public void FactThatOnlyRisesFallsOnlyWhenAskedTo()
    {
        FactDefinition quest = Fact("quest");
        _world.SetFact(new SetFact(quest, quest.ValueOf("done")));
        _world.SetFact(new SetFact(quest, quest.ValueOf("active")));
        Step();
        Assert.AreEqual(quest.ValueOf("done"), _world.View.GetFact(quest));

        _world.SetFact(new SetFact(quest, quest.ValueOf("unknown")) { MayFall = true });
        Step();
        Assert.AreEqual(quest.ValueOf("unknown"), _world.View.GetFact(quest));
    }

    [TestMethod]
    public void WrongValueAndWrongOwnerAreRefused()
    {
        _world.SetFact(new SetFact(Fact("mood"), 3, _smith));
        _world.SetFact(new SetFact(Fact("met_smith"), 1) { Adds = true });
        Step();
        Assert.IsEmpty(_told);

        Assert.ThrowsExactly<ArgumentException>(() => _world.SetFact(new SetFact(Fact("mood"), 1)));
        Assert.ThrowsExactly<ArgumentException>(() => _world.View.GetFact(Fact("met_smith"), _smith));
    }

    [TestMethod]
    public void FactOfActorsCanBeReadForTheOwnerWithoutAddingTheRole()
    {
        Assert.IsTrue(_names.Variables.Any(variable => variable.Name == "owner.mood"));
    }

    [TestMethod]
    public void FactThatIsNotDeclaredCanBeNeitherSetNorRead()
    {
        FactDefinition stranger = new(new("met_smith"), FactType.Flag);
        World without = new(new RuleSchemaBuilder().Build(new ContentReader()), 10, seed: 1);

        Assert.Contains("AddFacts", Assert.ThrowsExactly<ArgumentException>(() => _world.SetFact(new SetFact(stranger, 1))).Message);
        Assert.Contains("AddFacts", Assert.ThrowsExactly<ArgumentException>(() => _world.View.GetFact(stranger)).Message);
        Assert.Contains("AddFacts", Assert.ThrowsExactly<ArgumentException>(() => without.View.GetFact(Fact("met_smith"))).Message);
    }

    [TestMethod]
    public void RuleCannotReadOnlyTheFactThatItHasAskedToSet()
    {
        _world.Attach(_world.Entity, new Deed());

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(_world.Step);

        Assert.Contains("met_smith", error.Message);
    }

    [TestMethod]
    public void RuleCannotReadWhatAnotherOperationMaySet()
    {
        _world.Attach(_world.Entity, new Reward());

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(_world.Step);

        Assert.Contains("rats_killed", error.Message);
    }

    [TestMethod]
    [DataRow("""{ "id": "a fact", "type": "flag" }""")]
    [DataRow("""{ "id": "or", "type": "flag" }""")]
    [DataRow("""{ "id": "a", "type": "choice" }""")]
    [DataRow("""{ "id": "a", "type": "number", "values": ["b"] }""")]
    [DataRow("""{ "id": "a", "type": "number", "default": true }""")]
    [DataRow("""{ "id": "a", "type": "choice", "values": ["b"], "default": "c" }""")]
    public void WrongFactIsAProblem(string fact) => Assert.AreSame(ContentErrors.Invalid, Assert.ContainsSingle(Load($"[{fact}]", out _)).Code);

    [TestMethod]
    [DataRow("\"when\": \"met_smth\"")]
    [DataRow("\"when\": \"rats_killed\"")]
    [DataRow("\"when\": \"mood == angry\"")]
    [DataRow("\"when\": \"stranger.mood == angry\"")]
    [DataRow("\"when\": \"speaker.met_smith\"")]
    [DataRow("\"when\": \"speaker.mood == hungry\"")]
    [DataRow("\"then\": { \"fact\": \"rats_kiled\", \"add\": 1 }")]
    [DataRow("\"then\": { \"fact\": \"hour\", \"add\": 1 }")]
    [DataRow("\"then\": { \"fact\": \"met_smith\", \"add\": 1 }")]
    [DataRow("\"then\": { \"fact\": \"met_smith\", \"to\": 1 }")]
    [DataRow("\"then\": { \"fact\": \"speaker.mood\", \"to\": \"hungry\" }")]
    [DataRow("\"then\": { \"fact\": \"rats_killed\" }")]
    public void WrongUseIsAProblemWithItsLine(string use)
    {
        ContentCatalog catalog = CreateAnswers($"[\n{{ \"id\": \"a\", {use} }}]", out _);

        Assert.AreEqual(2, Assert.ContainsSingle(catalog.Load()).Line);
    }

    [TestMethod]
    [DataRow("distance > 3", "'distance' exists only in a game that calls AddHarmBonuses")]
    [DataRow("speaker.life_share < 1", "'speaker.life_share' exists only in a game that calls AddHarmBonuses")]
    public void NameThatTheGameHasNotAddedSaysWhatAddsIt(string when, string expected)
    {
        ContentCatalog catalog = CreateAnswers($$"""[{ "id": "a", "when": "{{when}}" }]""", out _);

        Assert.Contains(expected, Assert.ContainsSingle(catalog.Load()).Message);
    }

    [TestMethod]
    public void ContentReadsAndChangesFactsOfTheWorldAndOfARole()
    {
        ContentCatalog catalog = CreateAnswers(
            """[{ "id": "a", "when": "speaker.mood == neutral and hour > 8", "then": { "fact": "speaker.mood", "to": "friendly" } }]""",
            out DefinitionCatalog<Answer> answers);
        Assert.IsEmpty(catalog.Load());
        (_, Condition? when, FactChange? then) = answers[new("a")];
        FactScope scope = new(_names, _world.View, ("speaker", _smith));
        Assert.IsTrue(when!.Holds(scope));
        Assert.IsFalse(_names.ReadsOnlyFacts(when));
        Assert.AreSequenceEqual(["speaker"], _names.RolesIn(when));

        _world.SetFact(then!.For(scope));
        Step();
        Assert.IsFalse(when.Holds(scope));
        Assert.AreEqual(1, _world.View.GetFact(Fact("mood"), _smith));
    }

    [TestMethod]
    public void NamesOfAModHaveItsNameInFront()
    {
        MemoryContentFiles game = new()
        {
            ["facts/a.json"] = """[{ "id": "met_king", "type": "flag" }, { "id": "mood", "type": "number", "of": "actor" }]""",
            ["attributes/a.json"] = """[{ "id": "luck", "is": 1 }]""",
            ["levels/cave.json"] = """[{ "id": "lever", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } }, "at": [0, 0, 0] }]""",
        };
        MemoryContentFiles mod = new()
        {
            ["facts/a.json"] = """[{ "id": "my_mod:met_king", "type": "flag" }, { "id": "my_mod:mood", "type": "number", "of": "actor" }]""",
            ["attributes/a.json"] = """[{ "id": "my_mod:luck", "is": "luck + 2" }, { "id": "my_mod:fate", "is": "my_mod.luck * 2" }]""",
            ["levels/cave/a.json"] = """[{ "id": "my_mod:lever", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } }, "at": [1, 0, 0] }]""",
            ["answers/a.json"] = """
                [{ "id": "my_mod:a", "when": "my_mod.met_king and not met_king and speaker.my_mod.fate == 6 and speaker.my_mod.mood > speaker.mood", "then": { "fact": "my_mod.met_king", "to": false } }]
                """,
        };
        IReadOnlyList<ContentProblem> found = Build("my_mod", out RuleSchema? schema, out FactNames names, out Levels levels, out DefinitionCatalog<Answer> answers);
        Assert.IsEmpty(found, string.Join('\n', found));
        foreach ((string name, string? role) in ((string, string?)[])[
            ("owner.mood", "owner"), ("owner.my_mod.mood", "owner"), ("my_mod.luck", "owner"), ("speaker.my_mod.mood", "speaker"), ("my_mod.met_king", null)])
        {
            Assert.AreEqual(role, names.RoleOf(name), name);
        }
        World world = new(schema!, 10, seed: 1);
        EntityId smith = world.Create(new NewEntity());
        levels.Create(world, "my_mod:cave");
        world.SetFact(new SetFact(names["my_mod:met_king"], 1));
        world.SetFact(new SetFact(names["my_mod:mood"], 1, smith));
        world.Step();
        Assert.IsTrue(world.View.TryFind(new("my_mod:lever"), out _));
        Assert.IsFalse(world.View.TryFind(new("lever"), out _));

        World loaded = World.Load(schema!, Save(world));
        Assert.IsEmpty(loaded.LoadProblems);
        (_, Condition? when, FactChange? then) = answers[new("my_mod:a")];
        FactScope scope = new(names, loaded.View, ("speaker", smith));
        Assert.IsTrue(when!.Holds(scope));
        loaded.SetFact(then!.For(scope));
        loaded.Step();
        Assert.IsFalse(when.Holds(scope));

        mod["attributes/a.json"] = """[{ "id": "my_mod:luck", "is": "my_mod.fate" }, { "id": "my_mod:fate", "is": "my_mod.luck" }]""";
        Assert.IsTrue(Build("my_mod", out _, out _, out _, out _).All(static problem => problem.Message.Contains("worked out from each other", StringComparison.Ordinal)));
        mod["attributes/a.json"] = "[]";
        Assert.Contains(static problem => problem.Message.Contains("name of a role", StringComparison.Ordinal), Build("Speaker", out _, out _, out _, out _));

        IReadOnlyList<ContentProblem> Build(string name, out RuleSchema? schema, out FactNames names, out Levels levels, out DefinitionCatalog<Answer> answers)
        {
            GameSetup setup = new(new ContentSources(game).Add(name, mod));
            names = setup.Facts;
            names.AddRole("speaker");
            answers = setup.Content.AddDefinitions<Answer>("answers");
            setup.Rules.AddVolumes(new VolumeOptions());
            setup.AddAttributes();
            levels = setup.AddLevels();
            setup.TryBuild(out schema, out IReadOnlyList<ContentProblem> problems);
            return problems;
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void RentedScopeIsHandedOutAgainWithItsOwnRoles()
    {
        WorldView view = _world.View;
        FactScope first = FactScope.Rent(_names, view, "speaker", _smith);
        FactScope second = FactScope.Rent(_names, view, "speaker", _world.Entity);
        Assert.AreNotSame(first, second);
        Assert.AreEqual(_smith, first["speaker"]);
        Assert.AreEqual(_world.Entity, second["speaker"]);
        first.Point = second.Point = default(Vector3);
        Assert.IsTrue(first.IsThere("point"));
        first.Return();
        second.Return();
        FactScope again = FactScope.Rent(_names, view, "speaker", _smith);
        Assert.IsFalse(again.Has("point"));
        again.Return();

        Assert.AreEqual(0, Allocations.WhenWarm(() => FactScope.Rent(_names, view, "speaker", _smith).Return()));
    }

#if DEBUG
    [TestMethod]
    public void ReturnedScopeCanNeitherBeReadNorReturnedAgain()
    {
        FactScope scope = FactScope.Rent(_names, _world.View, "speaker", _smith);
        scope.Return();

        Assert.ThrowsExactly<InvalidOperationException>(() => scope["speaker"]);
        Assert.ThrowsExactly<InvalidOperationException>(scope.Return);
    }
#endif

    [TestMethod]
    public void RuleHearsOfFactsThatItsConditionReadsAlsoAfterALoad()
    {
        _world.Attach(_world.Entity, new Alarm(CreateReader(_names).Read<Answer>(new ContentFile(
            "a.json", """{ "id": "a", "when": "met_smith and rats_killed >= 2" }""")).When!, _smith));
        Step();
        _world.SetFact(new SetFact(Fact("met_smith"), 1));
        _world.SetFact(new SetFact(Fact("rats_killed"), 1));
        Step();

        World loaded = World.Load(_schema, Save());
        Assert.IsEmpty(loaded.LoadProblems);
        Assert.AreEqual(0, loaded.View.GetFact(Fact("mood"), _smith));
        loaded.SetFact(new SetFact(Fact("rats_killed"), 1) { Adds = true });
        loaded.Step();
        Assert.AreEqual(2, loaded.View.GetFact(Fact("mood"), _smith));
    }

    [TestMethod]
    public void SaveGoesWithoutFactsThatTheContentNoLongerHas()
    {
        _world.SetFact(new SetFact(Fact("met_smith"), 1));
        _world.SetFact(new SetFact(Fact("rats_killed"), 3));
        _world.SetFact(new SetFact(Fact("mood"), Fact("mood").ValueOf("angry"), _smith));
        _world.SetFact(new SetFact(Fact("quest"), 1));
        Step();
        FactNames changed = Read("""
            [
              { "id": "rats_killed", "type": "flag" },
              { "id": "mood", "type": "choice", "values": ["angry", "neutral"], "default": "neutral", "of": "actor" },
              { "id": "quest", "type": "choice", "values": ["unknown", "done"] }
            ]
            """);

        World loaded = World.Load(CreateSchema(changed), Save());

        Assert.AreSequenceEqual(
            [ContentErrors.UnknownDefinition, ContentErrors.Invalid, ContentErrors.Invalid],
            loaded.LoadProblems.Select(problem => problem.Code));
        Assert.AreEqual(0, loaded.View.GetFact(changed["mood"], _smith));
        Assert.AreEqual(0, loaded.View.GetFact(changed["rats_killed"]));
    }

    private FactDefinition Fact(string name) => _names[name];

    private void Step()
    {
        _world.Step();
        _world.Events.Deliver();
    }

    private static IReadOnlyList<ContentProblem> Load(string facts, out DefinitionCatalog<FactDefinition> definitions)
    {
        ContentCatalog catalog = new(new MemoryContentFiles { ["facts/all.json"] = facts }, new ContentReader());
        definitions = catalog.AddDefinitions<FactDefinition>("facts");
        return catalog.Load();
    }

    private static FactNames Read(string facts)
    {
        Assert.IsEmpty(Load(facts, out DefinitionCatalog<FactDefinition> definitions));
        return new FactNames(definitions.All, ["speaker"], [new GameName("hour", FormulaType.Number, scope => 9)]);
    }

    private static ContentReader CreateReader(FactNames names) => new(converters: names.CreateConverters());

    private ContentCatalog CreateAnswers(string text, out DefinitionCatalog<Answer> answers)
    {
        ContentCatalog catalog = new(new MemoryContentFiles { ["answers/all.json"] = text }, CreateReader(_names));
        answers = catalog.AddDefinitions<Answer>("answers");
        return catalog;
    }

    private static RuleSchema CreateSchema(FactNames names)
    {
        RuleSchemaBuilder rules = new();
        rules.AddFacts(names);
        rules.AddRule("alarm", 1, new AlarmRule(names));
        rules.AddRule("deed", 1, new DeedRule(names));
        RewardOperation reward = new();
        rules.AddOperation("reward", reward);
        rules.AddRule("reward", 1, new RewardRule(names, reward));
        return rules.Build(CreateReader(names));
    }

    private byte[] Save() => Save(_world);

    private static byte[] Save(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }
}

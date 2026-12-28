// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Tests.Setup;

[TestClass]
public sealed class GameSetupTests
{
    private const string Facts = """
        [
          { "id": "met_smith", "type": "flag" },
          { "id": "mood", "type": "number", "of": "actor" }
        ]
        """;

    private sealed record Answer(DefinitionId Id, Condition When) : IDefinition;

    private readonly MemoryContentFiles _files = new() { ["facts/all.json"] = Facts };
    private readonly GameSetup _setup;
    private readonly DefinitionCatalog<Answer> _answers;

    public GameSetupTests()
    {
        _setup = new GameSetup(_files);
        _answers = _setup.Content.AddDefinitions<Answer>("answers");
    }

    [TestMethod]
    public void ConditionsReadFactsOfTheContentAndOfCode()
    {
        _files["answers/a.json"] = """[{ "id": "a", "when": "met_smith and gold >= 5 and hour < 10 and speaker.mood == 0" }]""";
        FactDefinition gold = _setup.Facts.Add(new FactDefinition(new("gold"), FactType.Number));
        _setup.Facts.AddName(new GameName("hour", FormulaType.Number, _ => 9));
        _setup.Facts.AddRole("speaker");

        Assert.IsTrue(_setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));

        World world = new(schema, 10, seed: 1);
        FactScope scope = new(_setup.Facts, world.View, ("speaker", world.Create(new NewEntity())));
        world.SetFact(new SetFact(gold, 5));
        world.Step();
        Assert.IsFalse(_answers.All[0].When.Holds(scope));
        world.SetFact(new SetFact(_setup.Facts["met_smith"], 1));
        world.Step();
        Assert.IsTrue(_answers.All[0].When.Holds(scope));
    }

    [TestMethod]
    public void ANameIsTakenFromWhenItIsAdded()
    {
        FactNames names = _setup.Facts;
        Assert.IsFalse(names.IsTaken("mood") || names.IsTaken("power") || names.IsTaken("fame") || names.IsTaken("wit") || names.IsRole("speaker"));

        names.AddActorNumber("mood", static (_, _) => 1);
        Assert.IsTrue(names.IsTaken("mood"));
        names.AddName(new GameName("speaker.power", FormulaType.Number, static _ => 1));
        Assert.IsFalse(names.IsTaken("power"));
        names.AddRole("speaker");
        Assert.IsTrue(names.IsTaken("power") && names.IsTaken("mood") && names.IsRole("Speaker"));
        names.Add(new FactDefinition(new("fame"), FactType.Number, of: FactOwner.Actor));
        Assert.IsTrue(names.IsTaken("fame"));
        Assert.IsFalse(names.IsTaken("wit"));
    }

    [TestMethod]
    public void TheHeadOfASaveTellsWhatIsDifferentInTheGameThatRuns()
    {
        SaveHead saved = SaveHead.FromJson(new GameSetup(
            new ContentSources(_files, "1.4").Add("gone", _files, "1").Add("a", _files, "1").Add("b", _files, "1").Add("c", _files).Add("d", _files, "1")).Head.ToJson());
        SaveHead now = new GameSetup(
            new ContentSources(_files, "1.5").Add("fresh", _files).Add("B", _files, "1").Add("a", _files, "2").Add("c", _files, "3").Add("d", _files)).Head;

        Assert.AreEqual(
            "OtherVersion , Missing gone, OtherVersion a, OtherPlace a, OtherPlace b, New fresh",
            string.Join(", ", saved.Compare(now).Select(static one => $"{one.Change} {(one.Saved ?? one.Now)!.Name}")));
        Assert.IsEmpty(now.Compare(now));
        Assert.IsEmpty(SaveHead.FromJson(_setup.Head.ToJson()).Compare(_setup.Head));
        Assert.MatchesRegex(@"^\d+\.\d+\.\d+", saved.Engine);
        Assert.ThrowsExactly<JsonException>(() => SaveHead.FromJson("{}"u8));
    }

    private sealed class Notes : List<LoadProgress>, IProgress<LoadProgress>
    {
        public void Report(LoadProgress value) => Add(value);
    }

    [TestMethod]
    public void ProgressGoesThroughAllStagesInTheirOrderAndEndsEach()
    {
        _files["answers/a.json"] = """[{ "id": "a", "when": "met_smith" }]""";
        _setup.AddLastStep(static () => []);
        Notes told = [];

        Assert.IsTrue(_setup.TryBuild(out _, out _, told));

        Assert.AreEqual(
            "Prepare 0/1, Prepare 1/1, Read 0/1, Read 1/1, Resolve 0/1, Resolve 1/1, Check 0/1, Check 1/1, Finish 0/2, Finish 1/2, Finish 2/2",
            string.Join(", ", told.Select(static one => $"{one.Stage} {one.Done}/{one.Of}")));
    }

    [TestMethod]
    public void ReportsKeepWhatTheGameTakesApart()
    {
        const int Bytes = 1_000_000;
        _files["answers/a.json"] = """[{ "id": "a", "when": "met_smith" }]""";
        _files["terrain/a.json"] = """[{ "id": "mud" }]""";
        GameSetup setup = new(_files);
        setup.AddTerrains("terrain");
        setup.Content.AddDefinitions<Answer>("answers", check: static _ => new byte[Bytes].Length == 0 ? [new DefinitionFault("$", "")] : []);
        setup.AddLastStep(static () => new byte[2 * Bytes].Length == 0 ? [new ContentProblem { Path = "", Code = ContentErrors.Invalid, Message = "" }] : []);
        Notes told = [];

        Assert.IsTrue(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems, told), string.Join('\n', problems));

        Assert.AreEqual(
            "Prepare 0, Read 0, Resolve 0, Check 1, Finish 2",
            string.Join(", ", told.GroupBy(static one => one.Stage).Select(static stage => $"{stage.Key} {stage.Last().InGame.Bytes / Bytes}")));
        Assert.AreEqual(0, told.First(static one => one is { Stage: LoadStage.Check, Done: 1 }).InGame.Bytes);
        Assert.IsTrue(told.All(static one => one.InGame.Time <= one.Took.Time));
        Assert.IsGreaterThan(TimeSpan.Zero, told[^1].InGame.Time);
    }

    [TestMethod]
    public void FaultyFactsAreReportedAlone()
    {
        _files["answers/a.json"] = """[{ "id": "a", "when": "met_smith and unknown" }]""";
        _setup.Facts.Add(new FactDefinition(new("Met_Smith"), FactType.Flag));
        _setup.Facts.AddRole("speaker");
        _setup.Facts.AddName(new GameName("speaker.mood", FormulaType.Number, _ => 9));

        Assert.IsFalse(_setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));

        Assert.AreEqual(
            "facts/all.json 2: The game declares the fact 'met_smith' in code already.\n"
                + "facts/all.json 3: The game has something else called 'speaker.mood'.",
            string.Join('\n', problems.Select(problem => $"{problem.Path} {problem.Line}: {problem.Message}")));
    }

    [TestMethod]
    public void LastStepSeesTheContentUnlessSomethingIsWrongWithIt()
    {
        int seen = 0;
        _files["answers/a.json"] = """[{ "id": "a", "when": "met_smith" }]""";
        _setup.AddLastStep(() =>
        {
            seen = _answers.All.Count;
            return [new ContentProblem { Path = "talks/a.yarn", Code = ContentErrors.Invalid, Message = "Nobody says it." }];
        });

        Assert.IsFalse(_setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems));

        Assert.IsNull(schema);
        Assert.AreEqual(1, seen);
        Assert.AreEqual("talks/a.yarn", problems.Single().Path);

        _files["answers/b.json"] = """[{ "id": "b", "when": "unknown" }]""";
        GameSetup other = new(_files);
        other.Content.AddDefinitions<Answer>("answers");
        other.AddLastStep(() => throw new InvalidOperationException("Too early."));
        Assert.IsFalse(other.TryBuild(out _, out problems));
        Assert.AreEqual("answers/b.json", problems.Single().Path);
    }

    [TestMethod]
    public void ValuesAreFoundOnlyUntilItIsBuiltAndDefinitionsAlsoAfterIt()
    {
        _files["answers/a.json"] = """[{ "id": "a", "when": "met_smith" }]""";
        int found = 0;
        _setup.AddLastStep(() =>
        {
            found = _setup.Content.FindAll<Answer>().Count;
            return [];
        });

        Assert.IsTrue(_setup.TryBuild(out _, out _));

        Assert.AreEqual(1, found);
        Assert.Contains("last step", Assert.ThrowsExactly<InvalidOperationException>(() => _setup.Content.FindAll<Answer>()).Message);
        Assert.AreSame(_answers.All[0], _setup.Content.Find(typeof(Answer), new("a")));
        Assert.AreEqual("answers/a.json", _answers.PathOf(new("a")));
    }

    [TestMethod]
    public void NothingCanBeAddedOnceItIsBuilt()
    {
        _files["answers/a.json"] = "[]";
        Assert.IsTrue(_setup.TryBuild(out _, out _));

        Assert.ThrowsExactly<InvalidOperationException>(() => _setup.TryBuild(out _, out _));
        Assert.ThrowsExactly<InvalidOperationException>(() => _setup.AddLastStep(() => []));
        Assert.ThrowsExactly<InvalidOperationException>(() => _setup.Content.AddDefinitions<Answer>("more"));
        Assert.ThrowsExactly<InvalidOperationException>(() => _setup.Facts.AddRole("listener"));
        Assert.ThrowsExactly<InvalidOperationException>(() => _setup.Rules.AddClaim("stunned"));
        Assert.ThrowsExactly<InvalidOperationException>(
            () => _setup.Commands.Add("praise", [CommandParameter.Text("how")], static call => default, waits: false));
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Content.Tests.Formulas;

[TestClass]
public sealed class ConditionTests
{
    private sealed record Item(DefinitionId Id) : IDefinition;

    private sealed record Answer(DefinitionId Id, Condition When) : IDefinition;

    private static readonly FormulaVariables Variables = new(
        [
            new("met", FormulaType.Flag),
            new("rats", FormulaType.Number),
            new("speaker.mood", FormulaType.Choice("neutral", "friendly", "angry")),
        ],
        [FormulaFunction.Of<Item>("holds", FormulaType.Flag)]);

    // Somebody was met, three rats are dead, the speaker is friendly, and the party holds the rusty key.
    private sealed class Scope : IFormulaScope
    {
        public float ValueOf(int variable) => variable switch { 0 => 1, 1 => 3, _ => 1 };

        public float ValueOf(int functionIndex, IDefinition argument) => argument is Item { Id.Value: "rusty-key" } ? 1 : 0;
    }

    private readonly MemoryContentFiles _files = new();

    [TestMethod]
    [DataRow("met and rats >= 3 and speaker.mood != angry", true)]
    [DataRow("speaker.mood == friendly", true)]
    [DataRow("speaker.mood == neutral", false)]
    [DataRow("rats == 3", true)]
    [DataRow("rats != 3", false)]
    [DataRow("not met", false)]
    [DataRow("met or rats > 5 and rats < 1", true)]
    [DataRow("(met or rats > 5) and rats < 1", false)]
    [DataRow("not (rats > 5) and met", true)]
    [DataRow("(met ? rats : 0) > 2", true)]
    [DataRow("1 < 2", true)]
    public void WordsAndComparisonsWorkTogether(string text, bool holds) =>
        Assert.AreEqual(holds, Condition.Parse(text, Variables).Holds(new Scope()));

    [TestMethod]
    [DataRow("rats", 1)]
    [DataRow("speaker.mood", 1)]
    [DataRow("met and rats", 9)]
    [DataRow("not rats", 5)]
    [DataRow("met >= 3", 1)]
    [DataRow("rats + met > 2", 8)]
    [DataRow("met == 1", 8)]
    [DataRow("speaker.mood == hungry", 17)]
    [DataRow("speaker.mood > neutral", 16)]
    [DataRow("speaker.mood ? met : met", 1)]
    [DataRow("met ? met : rats", 13)]
    [DataRow("mood == angry", 1)]
    [DataRow("holds", 1)]
    [DataRow("holds()", 6)]
    [DataRow("holds(\"\")", 6)]
    [DataRow("holds(\"key)", 6)]
    [DataRow("has(key)", 1)]
    public void ValueOfTheWrongTypeIsRefusedWhereItStands(string text, int character) => StringAssert.Contains(
        Assert.ThrowsExactly<FormatException>(() => Condition.Parse(text, Variables)).Message,
        $"is wrong at character {character}:",
        StringComparison.Ordinal);

    [TestMethod]
    public void FlagIsNoNumberInAFormula()
    {
        Assert.ThrowsExactly<FormatException>(() => Formula.Parse("met", Variables));

        Assert.AreEqual(5, Formula.Parse("met ? 5 : 0", Variables).Evaluate(new Scope()));
        Assert.AreEqual(2, Formula.Parse("2 * (rats > 2)", Variables).Evaluate(new Scope()));
    }

    [TestMethod]
    public void IdInAFunctionIsADefinitionOfItsKind()
    {
        _files["items/keys.json"] = """[{ "id": "rusty-key" }, { "id": "gold-key" }]""";
        _files["answers/smith.json"] = """
            [
              { "id": "open", "when": "met and holds(\"rusty-key\")" },
              { "id": "buy", "when": "holds( gold-key )" },
              { "id": "ask", "when": "holds(open)" }
            ]
            """;
        ContentCatalog catalog = new(_files, new ContentReader(converters: [new ConditionJsonConverter(Variables)]));
        catalog.AddDefinitions<Item>("items");
        DefinitionCatalog<Answer> answers = catalog.AddDefinitions<Answer>("answers");

        ContentProblem problem = Assert.ContainsSingle(catalog.Load());

        Assert.AreSame(ContentErrors.UnknownDefinition, problem.Code);
        Assert.AreEqual("$[2].when", problem.JsonPath);
        Assert.AreEqual(4, problem.Line);
        Assert.IsTrue(answers[new("open")].When.Holds(new Scope()));
        Assert.IsFalse(answers[new("buy")].When.Holds(new Scope()));
    }

    [TestMethod]
    public void FunctionChecksWaitForAllDefinitionsAndEveryFaultIsReported()
    {
        FormulaVariables variables = new(
            [],
            [FormulaFunction.Of<Item>("holds", FormulaType.Flag, static _ => "not held"), FormulaFunction.Of<Item>("has", FormulaType.Flag, static _ => "not had")]);
        _files["items/keys.json"] = """[{ "id": "rusty-key" }]""";

        IReadOnlyList<ContentProblem> Load(string when)
        {
            _files["answers/a.json"] = $$"""[{ "id": "open", "when": "{{when}}" }]""";
            ContentCatalog catalog = new(_files, new ContentReader(converters: [new ConditionJsonConverter(variables)]));
            catalog.AddDefinitions<Answer>("answers");
            catalog.AddDefinitions<Item>("items");
            return catalog.Load();
        }

        Assert.AreSame(ContentErrors.UnknownDefinition, Assert.ContainsSingle(Load("holds(rusty-key) and has(ghost)")).Code);
        Assert.AreEqual("not had|not held", string.Join('|', Load("holds(rusty-key) and has(rusty-key)").Select(static problem => problem.Message).Order()));
    }
}

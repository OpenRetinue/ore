// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;
using Ore.Content.Formulas;

namespace Ore.Content.Tests.Formulas;

[TestClass]
public sealed class FormulaTests
{
    private static readonly FormulaVariables Variables = new(new FormulaVariable("level", FormulaType.Number) { HasBase = true }, "bonus");

    private sealed class Scope(float level, float bonus) : IFormulaScope
    {
        public float ValueOf(int variable) => variable == 0 ? level : bonus;

        public float BaseOf(int variable) => ValueOf(variable) - 2;
    }

    private static float Evaluate(string text, float level = 7, float bonus = 3) =>
        Formula.Parse(text, Variables).Evaluate(new Scope(level, bonus));

    [TestMethod]
    [DataRow("2 + 3 * 4", 14f)]
    [DataRow("(2 + 3) * 4", 20f)]
    [DataRow("10 - 4 - 3", 3f)]
    [DataRow("24 / 4 / 2", 3f)]
    [DataRow("2 * 3 ** 2", 18f)]
    [DataRow("(2 ** 3) ** 2", 64f)]
    [DataRow("2 ** -1", 0.5f)]
    [DataRow("-(2 ** 2)", -4f)]
    [DataRow("5 - -2 * 3", 11f)]
    [DataRow("1 + 1 < 3", 1f)]
    [DataRow("2 < 2", 0f)]
    [DataRow("2 <= 2", 1f)]
    [DataRow("3 > 2", 1f)]
    [DataRow("2 > 2", 0f)]
    [DataRow("2 >= 2", 1f)]
    [DataRow("1 < 2 ? 10 + 1 : 20", 11f)]
    [DataRow("0 ? 10 : (1 ? 20 : 30)", 20f)]
    [DataRow(" .5+\t1.25e1\r\n* 2E-1 ", 3f)]
    [DataRow("bonus * 2 - level", -1f)]
    [DataRow("level * 10 + base( level )", 75f)]
    [DataRow("floor(level / 2) + ceil(level / 2)", 7f)]
    [DataRow("floor(-level / 2)", -4f)]
    [DataRow("min(level, bonus) - 1", 2f)]
    [DataRow("max(1, min(level * 2, bonus > 2 ? 10 : 20))", 10f)]
    public void OperatorsHaveTheirUsualStrength(string text, float expected) =>
        Assert.AreEqual(expected, Evaluate(text));

    [TestMethod]
    [DataRow("", 1)]
    [DataRow("level +", 8)]
    [DataRow("level level", 7)]
    [DataRow("(level", 7)]
    [DataRow("level)", 6)]
    [DataRow("2 ? 1", 6)]
    [DataRow("1 .5", 3)]
    [DataRow("2level", 2)]
    [DataRow("level % 2", 7)]
    [DataRow("level = 2", 7)]
    [DataRow("1 + leve", 5)]
    [DataRow("Level", 1)]
    [DataRow("1 + 1e99", 5)]
    [DataRow("base(bonus)", 6)]
    [DataRow("base(level + 1)", 12)]
    [DataRow("1 + least(level, 2)", 5)]
    [DataRow("1 + min(level)", 5)]
    [DataRow("max(1, 2, 3)", 1)]
    [DataRow("floor()", 1)]
    [DataRow("min(level, rusty_key)", 12)]
    [DataRow("level, 2", 6)]
    [DataRow("level (2)", 1)]
    public void WrongTextIsRefusedWithThePlaceOfTheFault(string text, int character) => StringAssert.Contains(
        Assert.ThrowsExactly<FormatException>(() => Formula.Parse(text, Variables)).Message,
        $"is wrong at character {character}:",
        StringComparison.Ordinal);

    [TestMethod]
    [DataRow("2 ** 3 ** 2", 8)]
    [DataRow("-2 ** 2", 4)]
    [DataRow("1 < 2 < 3", 7)]
    [DataRow("1 ? 2 ? 3 : 4 : 5", 7)]
    [DataRow("1 ? 2 : 3 ? 4 : 5", 11)]
    [DataRow("1 ? 2 : 3 or 4", 11)]
    [DataRow("not 1 < 2", 7)]
    public void ShapeThatLanguagesReadDifferentlyNeedsParentheses(string text, int character) => StringAssert.Matches(
        Assert.ThrowsExactly<FormatException>(() => Formula.Parse(text, Variables)).Message,
        new Regex($"at character {character}: .* needs parentheses"));

    [TestMethod]
    public void NestingIsLimited()
    {
        static string Nested(int depth) =>
            string.Concat(Enumerable.Repeat("1 ? 2 : 0 < 1 + 1 * 1 ** (", depth)) + "level" + new string(')', depth);

        Assert.AreEqual(2, Evaluate(Nested(32)));
        Assert.AreEqual(40, Evaluate(string.Join(" + ", Enumerable.Repeat("(1)", 40))));
        Assert.ThrowsExactly<FormatException>(() => Formula.Parse(Nested(33), Variables));
        Assert.ThrowsExactly<FormatException>(() => Formula.Parse(new string('(', 1_000_000), Variables));
    }

    [TestMethod]
    public void ResultThatIsNotFiniteIsRefusedUnlessItDependsOnVariables()
    {
        Assert.ThrowsExactly<FormatException>(() => Formula.Parse("1 / (2 - 2)", Variables));
        Assert.ThrowsExactly<FormatException>(() => Formula.Parse("10 ** 60", Variables));

        Assert.AreEqual(float.PositiveInfinity, Evaluate("1 / level", level: 0));
        Assert.AreEqual(5, Evaluate("level > 0 ? 1 / level : 5", level: 0));
    }

    [TestMethod]
    public void FormulaNamesTheVariablesItReads()
    {
        Assert.AreSequenceEqual([1, 0], Formula.Parse("bonus + level * bonus", Variables).Variables);
        Assert.IsEmpty(Formula.Parse("2 * 3", Variables).Variables);
    }

    private sealed record Item(DefinitionId Id) : IDefinition;

    private sealed record Price(DefinitionId Id, Formula Is) : IDefinition;

    private sealed class Asked : IFormulaScope
    {
        public List<string> Questions { get; } = [];

        public float ValueOf(int variable) => Note(variable == 0 ? "level" : "bonus", 2);

        public float BaseOf(int variable) => Note("base", 1);

        public float ValueOf(int functionIndex, IDefinition argument) => Note(argument.Id.Value, argument.Id.Value.Length);

        private float Note(string question, float answer)
        {
            Questions.Add(question);
            return question == "nothing" ? float.NaN : answer;
        }
    }

    // One that can ask for the count of an item, which is the length of its name, and has no answer for nothing.
    private static Formula ReadPrice(string text)
    {
        MemoryContentFiles files = new();
        files["items/all.json"] = """[{ "id": "key" }, { "id": "sword" }, { "id": "nothing" }]""";
        files["prices/all.json"] = $$"""[{ "id": "one", "is": "{{text}}" }]""";
        FormulaVariables variables = new([new("level", FormulaType.Number) { HasBase = true }, "bonus"], [FormulaFunction.Of<Item>("count", FormulaType.Number)]);
        ContentCatalog catalog = new(files, new ContentReader(converters: [new FormulaJsonConverter(variables)]));
        catalog.AddDefinitions<Item>("items");
        DefinitionCatalog<Price> prices = catalog.AddDefinitions<Price>("prices");
        Assert.IsEmpty(catalog.Load());
        return prices[new("one")].Is;
    }

    [TestMethod]
    [DataRow("level > 5 and count(key) > 0 ? 1 : 0", 0f, "level")]
    [DataRow("level < 5 or count(key) > 0 ? 1 : 0", 1f, "level")]
    [DataRow("level < 5 ? bonus : count(key)", 2f, "level bonus")]
    [DataRow("level > 5 ? bonus : count(key)", 3f, "level key")]
    [DataRow("level < 5 or count(nothing) > 0 ? 1 : 0", 1f, "level", DisplayName = "A skipped side without an answer")]
    [DataRow("count(nothing) > 0 or level < 5 ? 1 : 0", float.NaN, "nothing", DisplayName = "A side without an answer")]
    [DataRow("level > 5 and count(key) > 0 or count(key) > 2 ? count(key) : 0", 3f, "level key", DisplayName = "Read again after a skipped side")]
    public void WhatDecidesNothingIsNotAsked(string text, float expected, string questions)
    {
        Asked asked = new();

        Assert.AreEqual(expected, ReadPrice(text).Evaluate(asked));
        Assert.AreEqual(questions, string.Join(' ', asked.Questions));
    }

    [TestMethod]
    public void WhatStandsInAFormulaSeveralTimesIsReadOnce()
    {
        Asked asked = new();
        Formula formula = ReadPrice("level >= 3 ? 11 : (level >= 2 ? 7 + count(key) * base(level) : bonus) + count(sword) - count(key) * base(level) * level");

        Assert.AreEqual(9, formula.Evaluate(asked));

        Assert.AreSequenceEqual(["level", "key", "base", "sword"], asked.Questions);
        Assert.AreSequenceEqual(["key", "sword", "key"], formula.Calls.Select(static call => call.Argument.Value));
    }

    [TestMethod]
    [DoNotParallelize]
    public void EvaluatingAllocatesNothing()
    {
        Formula formula = Formula.Parse(
            "(level >= bonus ? 2 ** bonus : -level) - max(bonus, floor(level / 3)) * (level - 1) / 4 + 0.5", Variables);
        Scope scope = new(20, 10);

        Assert.AreEqual(0, Allocations.WhenWarm(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                formula.Evaluate(scope);
            }
        }));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("2nd")]
    [DataRow("max life")]
    [DataRow("#level")]
    [DataRow("level")]
    [DataRow("not")]
    [DataRow("a.b.c.d")]
    public void VariableNeedsAUsableNameOfItsOwn(string name) =>
        Assert.ThrowsExactly<ArgumentException>(() => new FormulaVariables("level", name));
}

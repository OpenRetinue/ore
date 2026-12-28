// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Content.Tests.Formulas;

[TestClass]
public sealed class FormulaJsonConverterTests
{
    private sealed record Spell(Formula Damage, Formula Cost, Formula? Range = null);

    private sealed class Level(float level) : IFormulaScope
    {
        public float ValueOf(int variable) => level;
    }

    private readonly ContentReader _reader =
        new(converters: [new FormulaJsonConverter(new FormulaVariables("level"))]);

    private Spell Read(string text) => _reader.Read<Spell>(new ContentFile("spell.json", text));

    [TestMethod]
    public void FormulaIsReadFromATextOrANumber()
    {
        Spell spell = Read("""{ "damage": "2 * level", "cost": -1.5 }""");

        Assert.AreEqual(8, spell.Damage.Evaluate(new Level(4)));
        Assert.AreEqual(-1.5f, spell.Cost.Evaluate(new Level(4)));
        Assert.IsNull(spell.Range);
    }

    [TestMethod]
    public void EqualTextsShareOneFormula() => Assert.AreSame(
        Read("""{ "damage": "2 * level", "cost": 1 }""").Damage, Read("""{ "damage": 3, "cost": "2 * level" }""").Cost);

    [TestMethod]
    [DataRow("\"2 * levle\"", "is wrong at character 5")]
    [DataRow("\"1 / 0\"", "does not give a finite number")]
    [DataRow("1e99", "1e99 is too large")]
    [DataRow("true", "is a text or a number")]
    public void WrongFormulaIsAProblemWithItsPlaceInTheFile(string cost, string message)
    {
        ContentProblem problem = Assert.ThrowsExactly<ContentException>(
            () => Read($$"""
                {
                  "damage": 1,
                  "cost": {{cost}}
                }
                """)).Problem;

        Assert.AreSame(ContentErrors.Invalid, problem.Code);
        Assert.AreEqual("$.cost", problem.JsonPath);
        Assert.AreEqual(3, problem.Line);
        StringAssert.Contains(problem.Message, message, StringComparison.Ordinal);
    }
}

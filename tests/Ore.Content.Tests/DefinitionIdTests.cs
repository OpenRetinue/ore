// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.Json;

namespace Ore.Content.Tests;

[TestClass]
public sealed class DefinitionIdTests
{
    [TestMethod]
    public void IdsThatDifferOnlyInCaseAreEqual()
    {
        DefinitionId lower = new("iron_sword"), mixed = new("Iron_Sword");

        Assert.AreEqual(lower, mixed);
        Assert.AreEqual(lower.GetHashCode(), mixed.GetHashCode());
        Assert.AreNotEqual(lower, new DefinitionId("iron_axe"));
        Assert.AreEqual("Iron_Sword", mixed.ToString());
    }

    // In Turkish the lower case of I is not i.
    [TestMethod]
    public void ComparisonFollowsNoCulture()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
        try
        {
            Assert.AreEqual(new DefinitionId("IRON"), new DefinitionId("iron"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow(" wolf")]
    [DataRow("wolf\t")]
    [DataRow(":wolf")]
    [DataRow("my_mod:")]
    [DataRow("my_mod:wild:wolf")]
    [DataRow("wolf)")]
    [DataRow("\"wolf\"")]
    public void WhatCannotBeAnIdIsRefused(string text) => Assert.ThrowsExactly<ArgumentException>(() => new DefinitionId(text));

    [TestMethod]
    public void IdKeepsItsSpellingThroughJson()
    {
        Dictionary<DefinitionId, DefinitionId> table = new() { [new("My_mod:Wolf")] = new("Animal") };

        Assert.AreEqual("""{"My_mod:Wolf":"Animal"}""", JsonSerializer.Serialize(table));
    }

    [TestMethod]
    public void AnIdThatNamesNothingIsNotWritten()
    {
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Serialize(default(DefinitionId)));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Serialize(new Dictionary<DefinitionId, int> { [default] = 1 }));
    }

    [TestMethod]
    public void TableKeyedByIdRefusesIdsThatDifferOnlyInCase() => Assert.ThrowsExactly<JsonException>(() =>
        JsonSerializer.Deserialize<Dictionary<DefinitionId, int>>(
            """{ "wolf": 1, "Wolf": 2 }""", JsonSerializerOptions.Strict));
}

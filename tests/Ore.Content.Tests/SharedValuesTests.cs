// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content.Formulas;

namespace Ore.Content.Tests;

/// <summary>What content writes many times is in memory once.</summary>
[TestClass]
public sealed class SharedValuesTests
{
    private sealed record Item(DefinitionId Id) : IDefinition;

    private sealed record Beast(
        DefinitionId Id, string Title, DefinitionId Kind, DefinitionReference<Item> Drops, IReadOnlyDictionary<string, LimitedFormula> Attributes, string? Note = null) : IDefinition;

    private readonly MemoryContentFiles _files = new() { ["items/all.json"] = """[{ "id": "fur" }]""" };

    private DefinitionCatalog<Beast> Load()
    {
        FormulaVariables variables = new(["level"], [FormulaFunction.Of<Item>("count", FormulaType.Number)]);
        ContentCatalog catalog = new(_files, new ContentReader(converters: [new FormulaJsonConverter(variables)]));
        catalog.AddDefinitions<Item>("items");
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");
        Assert.IsEmpty(catalog.Load());
        return beasts;
    }

    [TestMethod]
    public void EqualTextsAndLimitedFormulasAreOneObject()
    {
        const string Rest = """
            "title": "A w\u00f6lf", "kind": "canine", "drops": "fur", "attributes": { "strength": "2 * level", "speed": { "is": 3, "most": "level" } }
            """;
        _files["beasts/one.json"] = $$"""[{ "id": "wolf", {{Rest}} }]""";
        _files["beasts/two.json"] = $$"""[{ "id": "dog", {{Rest}} }]""";
        DefinitionCatalog<Beast> beasts = Load();
        (Beast wolf, Beast dog) = (beasts[new("wolf")], beasts[new("dog")]);

        Assert.AreEqual("A wölf", wolf.Title);
        Assert.AreSame(wolf.Title, dog.Title);
        Assert.AreSame(wolf.Kind.Value, dog.Kind.Value);
        Assert.AreSame(wolf.Drops.Id.Value, dog.Drops.Id.Value);
        foreach ((string one, string other) in wolf.Attributes.Keys.Zip(dog.Attributes.Keys))
        {
            Assert.AreSame(one, other);
            Assert.AreSame(wolf.Attributes[one], dog.Attributes[other]);
        }
        Assert.AreNotSame(wolf.Attributes["strength"], wolf.Attributes["speed"]);
        Assert.IsNull(wolf.Note);
    }

    [TestMethod]
    public void WhatIsNotEqualStaysApart()
    {
        string sentence = new('a', 200);
        _files["beasts/all.json"] = $$"""
            [{ "id": "wolf", "title": "{{sentence}}", "kind": "Canine", "drops": "fur", "attributes": { "strength": "count(fur)", "speed": { "is": 3, "most": 4 } } },
             { "id": "dog", "title": "{{sentence}}", "kind": "canine", "drops": "fur", "attributes": { "strength": "count(fur)", "speed": { "is": 3, "least": 4 } } }]
            """;
        DefinitionCatalog<Beast> beasts = Load();
        (Beast wolf, Beast dog) = (beasts[new("wolf")], beasts[new("dog")]);

        Assert.AreEqual(sentence, wolf.Title);
        Assert.AreEqual(wolf.Title, dog.Title);
        // Each is written as its file has it, although both are the same id.
        Assert.AreEqual(("Canine", "canine"), (wolf.Kind.Value, dog.Kind.Value));
        // Each gets its own definitions.
        Assert.AreNotSame(wolf.Attributes["strength"], dog.Attributes["strength"]);
        Assert.AreEqual(("4", null), (wolf.Attributes["speed"].Most!.ToString(), wolf.Attributes["speed"].Least?.ToString()));
        Assert.AreEqual(("4", null), (dog.Attributes["speed"].Least!.ToString(), dog.Attributes["speed"].Most?.ToString()));
    }

    [TestMethod]
    public void EqualValuesThatStayJsonAreOneObject()
    {
        Values read = new ContentReader().Read<Values>(new ContentFile("a.json", """{ "are": [7, "7", 7, "a\u0062", "ab", true, true, null, { "x": 7 }, [7], "7", 7.0] }"""));

        Assert.AreEqual("""7 "7" 7 "a\u0062" "ab" true true null { "x": 7 } [7] "7" 7.0""", string.Join(' ', read.Are.Select(static one => one.GetRawText())));
        Assert.AreEqual((7, "7", "ab", "ab"), (read.Are[2].GetInt32(), read.Are[10].GetString(), read.Are[3].GetString(), read.Are[4].GetString()));
        Assert.IsTrue(IsOne(0, 2) && IsOne(1, 10) && IsOne(5, 6));
        Assert.IsFalse(IsOne(0, 1) || IsOne(0, 11) || IsOne(3, 4));

        // Two values are equal here only if they are of one document.
        bool IsOne(int one, int other) => EqualityComparer<JsonElement>.Default.Equals(read.Are[one], read.Are[other]);
    }

    private sealed record Values(IReadOnlyList<JsonElement> Are);

    [TestMethod]
    public void AValueOfAnotherKindIsStillNoText()
    {
        ContentException error = Assert.ThrowsExactly<ContentException>(() => new ContentReader().Read<Named>(new ContentFile("a.json", """{ "name": 3 }""")));
        Assert.AreEqual("$.name", error.Problem.JsonPath);
        Assert.IsInstanceOfType<JsonException>(error.InnerException);
    }

    private sealed record Named(string Name);
}

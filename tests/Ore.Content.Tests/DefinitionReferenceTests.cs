// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Ore.Content.Tests;

[TestClass]
public sealed class DefinitionReferenceTests
{
    private sealed record Beast(
        DefinitionId Id, DefinitionReference<Beast>? Prey = null, Drop[]? Drops = null, int Legs = 4) : IDefinition
    {
        public DefinitionReference<Beast>? Meal => Prey;
    }

    private sealed record Item(DefinitionId Id) : IDefinition;

    private abstract record Drop;

    private sealed record Nothing : Drop;

    private sealed record Loot(Dictionary<DefinitionReference<Item>, int> Counts) : Drop;

    private sealed record Pack(DefinitionReference<Beast>[] Beasts);

    private sealed record Flock(
        [property: JsonConverter(typeof(OneOrMoreJsonConverter<DefinitionReference<Beast>>))] IReadOnlyList<DefinitionReference<Beast>> Beasts);

    private sealed record Level(
        Dictionary<string, Spawn> Spawns, HashSet<DefinitionReference<Beast>>? Guests = null);

    [method: JsonConstructor]
    private readonly record struct Spawn(DefinitionReference<Beast> Beast);

    private static readonly DefinitionId Wolf = new("wolf");

    private sealed record Chest(DefinitionReference<Item> Key);

    private sealed class ChestConverter : JsonConverter<Chest>
    {
        public override Chest Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            new(JsonSerializer.Deserialize<DefinitionReference<Item>>(ref reader, options)!);

        public override void Write(Utf8JsonWriter writer, Chest value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value.Key, options);
    }

    private sealed record Room(Chest[] Chests);

    private sealed record Hall([property: JsonConverter(typeof(ChestConverter))] Chest Chest);

    [TestMethod]
    public void AConverterCannotHideAReference()
    {
        ContentCatalog ofAType = new(_files, new ContentReader(converters: [new ChestConverter()]));
        ofAType.AddRecord<Room>("room.json", optional: true);
        ContentCatalog ofAMember = new(_files, new ContentReader());
        ofAMember.AddRecord<Hall>("hall.json", optional: true);

        Assert.Contains("ChestConverter reads a Chest", Assert.ThrowsExactly<InvalidOperationException>(() => ofAType.Load()).Message);
        Assert.Contains("ChestConverter reads a Chest", Assert.ThrowsExactly<InvalidOperationException>(() => ofAMember.Load()).Message);
    }

    private readonly MemoryContentFiles _files = new();

    private ContentCatalog Catalog()
    {
        JsonPolymorphismOptions drops = new() { TypeDiscriminatorPropertyName = "kind" };
        drops.DerivedTypes.Add(new JsonDerivedType(typeof(Nothing), "nothing"));
        drops.DerivedTypes.Add(new JsonDerivedType(typeof(Loot), "loot"));
        return new ContentCatalog(_files, new ContentReader(new Dictionary<Type, JsonPolymorphismOptions>
        {
            [typeof(Drop)] = drops,
        }));
    }

    private static string Text(IEnumerable<ContentProblem> problems) => string.Join('\n', problems.Select(problem =>
        $"{problem.Path} {problem.Line}:{problem.Column} {problem.JsonPath} {problem.Code}"));

    private record Kind(DefinitionId Id) : IDefinition;

    private sealed record OwnKind(DefinitionId Id, int Level) : Kind(Id);

    private sealed record Choice(DefinitionReference<Kind> Kind);

    [TestMethod]
    public void ReferenceToAGeneralKindFindsTheOneBuiltUponIt()
    {
        _files["choice.json"] = """{ "kind": "a" }""";
        _files["kinds/all.json"] = """[{ "id": "a", "level": 3 }]""";
        ContentCatalog catalog = Catalog();
        ContentRecord<Choice> choice = catalog.AddRecord<Choice>("choice.json");
        catalog.AddDefinitions<OwnKind>("kinds");

        Assert.IsEmpty(catalog.Load());

        Assert.AreEqual(3, ((OwnKind)choice.Value.Kind.Definition).Level);
        Assert.AreSame(choice.Value.Kind.Definition, catalog.Find(typeof(Kind), new("a")));

        ContentCatalog both = Catalog();
        both.AddDefinitions<OwnKind>("kinds");
        both.AddDefinitions<Kind>("kinds2", optional: true);
        Assert.IsEmpty(both.Load());
        Assert.IsNull(both.Find(typeof(Kind), new("a")));
    }

    [TestMethod]
    public void MissingTargetIsOneProblemWhereItWasWritten()
    {
        ContentCatalog catalog = Catalog();
        ContentRecord<Pack> pack = catalog.AddRecord<Pack>("pack.json");
        catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Item>("items", optional: true);
        _files["pack.json"] = """
            // The first pack.
            { "beasts": [ "Wolf",
                "owl", "bat" ] }
            """;
        _files["beasts/a.json"] = """
            [ { "id": "wolf", "inherits": "hunter" }, { "id": "bat", "inherits": "hunter", "legs": 2 } ]
            """;
        _files["beasts/b.json"] = """
            [ { "id": "hunter",
                "prey": "owl" } ]
            """;

        IReadOnlyList<ContentProblem> problems = catalog.Load();

        Assert.AreEqual(
            "beasts/b.json 2:13 $[0].prey CONTENT-UNKNOWN-DEFINITION\npack.json 3:5 $.beasts[1] CONTENT-UNKNOWN-DEFINITION",
            Text(problems));
        Assert.AreEqual("The folder 'beasts' has no definition with the id 'owl'.", problems[0].Message);
        Assert.AreEqual(4, pack.Value.Beasts[0].Definition.Legs);
        Assert.IsFalse(pack.Value.Beasts[1].TryGet(out _));
        Assert.Contains("owl", Assert.ThrowsExactly<InvalidOperationException>(
            () => pack.Value.Beasts[1].Definition).Message);
    }

    [TestMethod]
    public void DefinitionsMayReferToEachOtherInACircle()
    {
        ContentCatalog catalog = Catalog();
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Item>("items", optional: true);
        _files["beasts/a.json"] = """[ { "id": "wolf", "prey": "cat" }, { "id": "cat", "prey": "wolf" } ]""";

        Assert.IsEmpty(catalog.Load());

        Assert.AreSame(beasts[Wolf], beasts[Wolf].Prey!.Definition.Prey!.Definition);
        Assert.AreEqual(beasts[Wolf], beasts[Wolf] with { });
        Assert.Contains("cat", beasts[Wolf].ToString());
    }

    [TestMethod]
    public void ReferencesAreFoundInVariantsKeysTablesStructuresAndSets()
    {
        ContentCatalog catalog = Catalog();
        ContentRecord<Level> level = catalog.AddRecord<Level>("level.json");
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Item>("items");
        _files["level.json"] = """
            { "spawns": { "gate": { "beast": "wolf" }, "old well": { "beast": "eel" } },
              "guests": [ "wolf", "wolf", "elk" ] }
            """;
        _files["beasts/a.json"] = """
            [ { "id": "wolf", "drops": [ { "kind": "nothing" },
                { "kind": "loot", "counts": { "tooth": 2,
                    "gem.red": 1 } } ] } ]
            """;
        _files["items/a.json"] = """[ { "id": "tooth" } ]""";

        Assert.AreEqual(
            "beasts/a.json 3:20 $[0].drops[1].counts['gem.red'] CONTENT-UNKNOWN-DEFINITION\n"
                + "level.json 1:67 $.spawns['old well'].beast CONTENT-UNKNOWN-DEFINITION\n"
                + "level.json 2:13 $.guests CONTENT-UNKNOWN-DEFINITION",
            Text(catalog.Load()));
        Assert.AreSame(beasts[Wolf], level.Value.Spawns["gate"].Beast.Definition);
        Assert.AreEqual("tooth", ((Loot)beasts[Wolf].Drops![1]).Counts.Keys.First().Definition.Id.Value);
    }

    [TestMethod]
    public void RecordFromElsewhereGetsItsDefinitions()
    {
        ContentCatalog catalog = Catalog();
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Item>("items", optional: true);
        _files["beasts/a.json"] = """[ { "id": "wolf" } ]""";
        catalog.Load();
        Pack pack = new ContentReader().Read<Pack>(JsonElement.Parse("""{ "beasts": [ "wolf", "owl" ] }"""), "save");
        List<ContentProblem> problems = [];

        catalog.Resolve(pack, "save", problems);

        Assert.AreSame(beasts[Wolf], pack.Beasts[0].Definition);
        Assert.AreEqual("save : $.beasts[1] CONTENT-UNKNOWN-DEFINITION", Text(problems));
    }

    [TestMethod]
    public void MemberOfAFamilyIsResolvedAndCheckedAtEachRead()
    {
        ContentCatalog catalog = Catalog();
        ContentRecordFamily<Pack> packs = catalog.AddFamily<Pack>(name => $"packs/{name}.json", () => ["one", "two"]);
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Item>("items", optional: true);
        _files["packs/one.json"] = """{ "beasts": [ "wolf" ] }""";
        _files["packs/two.json"] = """{ "beasts": [ "owl" ] }""";
        _files["beasts/a.json"] = """[ { "id": "wolf" } ]""";

        Assert.ThrowsExactly<InvalidOperationException>(() => packs.Read("one"));
        Assert.IsEmpty(catalog.Load());

        const string Problem = "packs/two.json 1:15 $.beasts[0] CONTENT-UNKNOWN-DEFINITION";
        Assert.AreSame(beasts[Wolf], packs.Read("one").Beasts[0].Definition);
        Assert.AreEqual(Problem, Text([Assert.ThrowsExactly<ContentException>(() => packs.Read("two")).Problem]));
        Assert.AreEqual(Problem, Text(catalog.CheckFamilies()));

        List<ContentProblem> problems = [];
        Assert.IsFalse(packs.Read("two", problems)!.Beasts[0].TryGet(out _));
        Assert.IsNull(packs.Read("three", problems));
        Assert.AreEqual($"{Problem}\npacks/three.json :  CONTENT-MISSING", Text(problems));
    }

    [TestMethod]
    [DataRow("""[ { "id": "wolf" }, { "id": "owl", "legs": "two" } ]""", "beasts/a.json 1:49 $[1].legs CONTENT-INVALID")]
    [DataRow("""[ { "id": "wolf" }, { "id": "owl", "inherits": "elk" } ]""",
        "beasts/a.json 1:48 $[1].inherits CONTENT-UNKNOWN-PARENT")]
    [DataRow("""[ { "id": "wolf" } { "id": "owl" } ]""", "beasts/a.json 1:20  CONTENT-SYNTAX")]
    public void TargetThatCouldNotBeReadIsNotReportedAgain(string text, string problem)
    {
        ContentCatalog catalog = Catalog();
        catalog.AddRecord<Pack>("pack.json");
        catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Item>("items", optional: true);
        _files["pack.json"] = """{ "beasts": [ "wolf", "owl" ] }""";
        _files["beasts/a.json"] = text;

        Assert.AreEqual(problem, Text(catalog.Load()));
    }

    [TestMethod]
    public void LoadingAgainLeavesEarlierRecordsWithEarlierDefinitions()
    {
        ContentCatalog catalog = Catalog();
        ContentRecord<Pack> pack = catalog.AddRecord<Pack>("pack.json");
        catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Item>("items", optional: true);
        _files["pack.json"] = """{ "beasts": [ "wolf" ] }""";
        _files["beasts/a.json"] = """[ { "id": "wolf" } ]""";
        catalog.Load();
        Pack earlier = pack.Value;
        _files["beasts/a.json"] = """[ { "id": "wolf", "legs": 3 } ]""";

        Assert.IsEmpty(catalog.Load());

        Assert.AreEqual(4, earlier.Beasts[0].Definition.Legs);
        Assert.AreEqual(3, pack.Value.Beasts[0].Definition.Legs);
    }

    [TestMethod]
    [DataRow("[\"wolf\",\n\"owl\"]", "1 $.beasts[0], 2 $.beasts[1]")]
    [DataRow("\"wolf\"", "1 $.beasts[0]")]
    public void ReferenceToAKindWithoutAFolderIsAProblemWhereItStands(string beasts, string places)
    {
        _files["flock.json"] = $$"""{ "beasts": {{beasts}} }""";
        ContentCatalog catalog = Catalog();
        catalog.AddRecord<Flock>("flock.json");

        IReadOnlyList<ContentProblem> problems = catalog.Load();

        Assert.AreEqual(places, string.Join(", ", problems.Select(problem => $"{problem.Line} {problem.JsonPath}")));
        Assert.Contains("No part of the game reads a Beast", problems[0].Message);
    }

    [TestMethod]
    public void ReferredKindCannotHaveTwoFolders()
    {
        ContentCatalog catalog = Catalog();
        catalog.AddRecord<Pack>("pack.json");
        catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Beast>("people");

        Assert.Contains(nameof(Beast), Assert.ThrowsExactly<InvalidOperationException>(() => catalog.Load()).Message);
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Tests;

[TestClass]
public sealed class ContentCatalogTests
{
    private sealed record Settings(int Volume);

    private sealed record Level(string Title);

    private sealed record Beast(DefinitionId Id, int Legs) : IDefinition;

    private abstract record Reward;

    private sealed record Coins(int Amount) : Reward;

    private sealed record Praise : Reward;

    private sealed record Speech(Settings Voice) : Reward;

    private sealed record Task(DefinitionId Id, Reward Reward) : IDefinition;

    private readonly MemoryContentFiles _files = new();

    private ContentCatalog Catalog() => new(_files, new ContentReader());

    [TestMethod]
    public void LoadedContentIsFound()
    {
        _files["settings.json"] = """{ "volume": 3 }""";
        _files["levels/cave.json"] = """{ "title": "Cave" }""";
        _files["beasts/b.json"] = """[ { "id": "Wolf", "legs": 4 } ]""";
        _files["beasts/a/deep.json"] = """[ { "id": "spider", "legs": 8 }, { "id": "bat", "legs": 2 } ]""";
        _files["beasts/notes.txt"] = "not content";
        ContentCatalog catalog = Catalog();
        ContentRecord<Settings> settings = catalog.AddRecord<Settings>("settings.json");
        ContentRecord<Settings> extra = catalog.AddRecord<Settings>("extra.json", optional: true);
        ContentRecordFamily<Level> levels = catalog.AddFamily<Level>(name => $"levels/{name}.json", () => ["cave"]);
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");

        Assert.IsEmpty(catalog.Load());

        Assert.AreEqual(3, settings.Value.Volume);
        Assert.IsNull(extra.ValueOrDefault);
        Assert.ThrowsExactly<InvalidOperationException>(() => extra.Value);
        Assert.AreEqual("Cave", levels.Read("cave").Title);
        Assert.IsNull(levels.TryRead("tower"));
        Assert.AreSame(
            ContentErrors.Missing, Assert.ThrowsExactly<ContentException>(() => levels.Read("tower")).Problem.Code);
        Assert.AreEqual(4, beasts[new DefinitionId("WOLF")].Legs);
        Assert.AreEqual("bat spider Wolf", string.Join(' ', beasts.All.Select(beast => beast.Id)));
        Assert.IsFalse(beasts.TryGet(new DefinitionId("cat"), out _));
        Assert.ThrowsExactly<KeyNotFoundException>(() => beasts[new DefinitionId("cat")]);
    }

    [TestMethod]
    public void FilesOfAModHaveItsNameInFrontAndSoHaveItsIds()
    {
        _files["beasts/b.json"] = """[{ "id": "wolf", "legs": 4 }]""";
        MemoryContentFiles mod = new() { ["beasts/b.json"] = """[{ "id": "MY_MOD:wolf", "inherits": "wolf" }]""" };
        ContentSources sources = new ContentSources(_files).Add("my_mod", mod);
        ContentCatalog catalog = new(sources, new ContentReader());
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");
        Assert.IsEmpty(catalog.Load());
        Assert.AreEqual(4, beasts[new("my_mod:wolf")].Legs);
        Assert.AreEqual("my_mod:beasts/b.json", beasts.PathOf(new("my_mod:wolf")));

        mod["beasts/b.json"] = """[{ "id": "my_mod:bat", "legs": 2 }, { "id": "spider", "legs": 8 }, { "id": "other:cat", "legs": 4 }]""";
        Assert.AreEqual(
            "my_mod:beasts/b.json $[1].id, my_mod:beasts/b.json $[2].id",
            string.Join(", ", catalog.Load().Select(static problem => $"{problem.Path} {problem.JsonPath}")));
        foreach (string name in (string[])["MY_MOD", "ore", "1st", "my-mod", "_mod", "a:b", "and", ""])
        {
            Assert.ThrowsExactly<ArgumentException>(() => sources.Add(name, mod), name);
        }
    }

    // Registered and listed out of order on purpose: the problems come back by path, then by place.
    [TestMethod]
    public void OneLoadReturnsEveryProblemInOrder()
    {
        _files["settings.json"] = """{ "volume": "loud" }""";
        _files["locked.json"] = "{}";
        _files["levels/cave.json"] = "{ not json";
        _files["beasts/one.json"] = """
            [
              { "id": "wolf", "legs": 4 },
              { "id": "spider", "legs": "many" }, { "id": "bat", "wings": 2, "legs": 2 },
              null,
              { "id": "WOLF", "legs": 4 }
            ]
            """;
        _files["beasts/two.json"] = """
            // not a list
            { "id": "cat", "legs": 4 }
            """;
        _files["beasts/three.json"] = "[ { ]";
        _files["beasts/half_a_character.json"] = """[ { "id": "\ud800" } ]""";
        _files.Locked.Add("locked.json");
        ContentCatalog catalog = Catalog();
        catalog.AddRecord<Settings>("settings.json");
        catalog.AddRecord<Settings>("missing.json");
        catalog.AddRecord<Settings>("locked.json");
        catalog.AddFamily<Level>(name => $"levels/{name}.json", () => ["tower", "cave"]);
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");
        catalog.AddDefinitions<Beast>("plants");

        Assert.AreEqual(string.Join('\n', EveryProblem), Text(catalog.Load()));
        Assert.AreEqual(
            "levels/cave.json 1,3  CONTENT-SYNTAX\nlevels/tower.json ,  CONTENT-MISSING", Text(catalog.CheckFamilies()));
        Assert.HasCount(1, beasts.All);
    }

    private static string Text(IEnumerable<ContentProblem> problems) => string.Join('\n', problems.Select(problem =>
        $"{problem.Path} {problem.Line},{problem.Column} {problem.JsonPath} {problem.Code}"));

    private static readonly string[] EveryProblem =
    [
        "beasts/half_a_character.json 1,11  CONTENT-SYNTAX",
        "beasts/one.json 3,35 $[1].legs CONTENT-INVALID",
        "beasts/one.json 3,62 $[2].wings CONTENT-INVALID",
        "beasts/one.json 4,3 $[3] CONTENT-INVALID",
        "beasts/one.json 5,3 $[4] CONTENT-DUPLICATE",
        "beasts/three.json 1,5  CONTENT-SYNTAX",
        "beasts/two.json 2,1 $ CONTENT-INVALID",
        "locked.json ,  CONTENT-UNREADABLE",
        "missing.json ,  CONTENT-MISSING",
        "plants ,  CONTENT-MISSING",
        "settings.json 1,19 $.volume CONTENT-INVALID",
    ];

    private sealed record Stack : IDefinition
    {
        public Stack(DefinitionId id, int size)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(size);
            Id = id;
            Size = size;
        }

        public DefinitionId Id { get; }

        public int Size { get; }
    }

    [TestMethod]
    public void RecordThatRefusesAValueIsAProblemLikeAnyOther()
    {
        _files["best.json"] = """

              { "id": "best", "size": -1 }
            """;
        _files["stacks/one.json"] = """
            [
              { "id": "coins", "size": 10 },
              { "id": "gems", "size": -2 }
            ]
            """;
        ContentCatalog catalog = Catalog();
        catalog.AddRecord<Stack>("best.json");
        DefinitionCatalog<Stack> stacks = catalog.AddDefinitions<Stack>("stacks");

        string[] problems = [.. catalog.Load().Select(problem =>
            $"{problem.Path} {problem.Line},{problem.Column} {problem.JsonPath} {problem.Code}")];

        Assert.AreEqual(
            "best.json 2,3 $ CONTENT-INVALID\nstacks/one.json 3,3 $[1] CONTENT-INVALID", string.Join('\n', problems));
        Assert.HasCount(1, stacks.All);
    }

    private sealed record Plant(int Height, DefinitionId Id = default) : IDefinition;

    [TestMethod]
    public void DefinitionWithoutAUsableIdIsAProblem()
    {
        _files["plants/one.json"] = """
            [
              { "height": 1 },
              { "height": 2, "id": "fern " }
            ]
            """;
        ContentCatalog catalog = Catalog();
        DefinitionCatalog<Plant> plants = catalog.AddDefinitions<Plant>("plants");

        string[] problems = [.. catalog.Load().Select(problem => $"{problem.Line} {problem.JsonPath} {problem.Code}")];

        Assert.AreEqual("2 $[0] CONTENT-INVALID\n3 $[1].id CONTENT-INVALID", string.Join('\n', problems));
        Assert.IsEmpty(plants.All);
    }

    [TestMethod]
    public void FolderThatCannotBeListedIsAProblem()
    {
        _files.Locked.Add("beasts");
        ContentCatalog catalog = Catalog();
        catalog.AddDefinitions<Beast>("beasts");

        Assert.AreSame(ContentErrors.Unreadable, catalog.Load().Single().Code);
    }

    [TestMethod]
    public void NamesThatCannotBeListedAreAProblemOfTheCheckAlone()
    {
        _files["settings.json"] = """{ "volume": 3 }""";
        _files.Locked.Add("levels");
        ContentCatalog catalog = Catalog();
        catalog.AddFamily<Level>(name => $"levels/{name}.json", () => _files.List("levels"));
        ContentRecord<Settings> settings = catalog.AddRecord<Settings>("settings.json");

        Assert.IsEmpty(catalog.Load());
        Assert.AreEqual(3, settings.Value.Volume);
        Assert.AreSame(ContentErrors.Unreadable, catalog.CheckFamilies().Single().Code);
    }

    [TestMethod]
    public void OptionalContentMayBeAbsentButNotWrong()
    {
        ContentCatalog catalog = Catalog();
        catalog.AddRecord<Settings>("settings.json", optional: true);
        catalog.AddFamily<Level>(name => $"levels/{name}.json", () => ["cave"], optional: true);
        catalog.AddDefinitions<Beast>("beasts", optional: true);
        Assert.IsEmpty(catalog.Load());
        Assert.IsEmpty(catalog.CheckFamilies());

        _files["settings.json"] = "{}";
        _files["levels/cave.json"] = "{}";
        _files["beasts/one.json"] = "{}";
        Assert.HasCount(2, catalog.Load());
        Assert.HasCount(1, catalog.CheckFamilies());
    }

    [TestMethod]
    public void LoadingAgainReplacesWhatWasLoaded()
    {
        _files["settings.json"] = """{ "volume": 3 }""";
        _files["beasts/one.json"] = """[ { "id": "wolf", "legs": 4 } ]""";
        ContentCatalog catalog = Catalog();
        ContentRecord<Settings> settings = catalog.AddRecord<Settings>("settings.json");
        DefinitionCatalog<Beast> beasts = catalog.AddDefinitions<Beast>("beasts");
        Assert.ThrowsExactly<InvalidOperationException>(() => settings.Value);
        catalog.Load();

        _files["settings.json"] = "{}";
        _files["beasts/one.json"] = """[ { "id": "bat", "legs": 2 } ]""";
        Assert.HasCount(1, catalog.Load());

        Assert.ThrowsExactly<InvalidOperationException>(() => settings.Value);
        Assert.AreEqual("bat", beasts.All.Single().Id.Value);
    }

    [TestMethod]
    public void CheckSeesAllContentAndNamesWhereTheFaultWasWritten()
    {
        _files["beasts/a.json"] = """
            [
              { "id": "wolf", "inherits": "beast" },
              { "id": "beast",
                "legs": 5 }
            ]
            """;
        ContentCatalog catalog = Catalog();
        DefinitionCatalog<Beast>? beasts = null;
        beasts = catalog.AddDefinitions<Beast>("beasts", check: beast =>
            beast.Id == new DefinitionId("wolf") && beasts!.All.Count == 2 ? [new DefinitionFault("$.legs", "An odd number.")] : []);

        ContentProblem problem = Assert.ContainsSingle(catalog.Load());

        Assert.AreEqual(4, problem.Line);
        Assert.AreEqual("An odd number.", problem.Message);
    }

    [TestMethod]
    public void FaultOfAParentIsReportedOnceNotForEveryChild()
    {
        _files["beasts/a.json"] = """
            [
              { "id": "beast", "legs": 5 },
              { "id": "wolf", "inherits": "beast" },
              { "id": "dog", "inherits": "beast" }
            ]
            """;
        ContentCatalog catalog = Catalog();
        catalog.AddDefinitions<Beast>("beasts", check: beast => beast.Legs == 5 ? [new DefinitionFault("$.legs", "An odd number.")] : []);

        ContentProblem problem = Assert.ContainsSingle(catalog.Load());

        Assert.AreEqual(2, problem.Line);
    }

    // All faults of a folder stand where the parent wrote the value, so only the order in which they were found tells them apart.
    [TestMethod]
    public void ManyDefinitionsGiveTheSameProblemsInTheSameOrderEachTime()
    {
        string[] folders = ["beasts", "birds", "fish"];
        foreach (string folder in folders)
        {
            _files[$"{folder}/a.json"] = "[{ \"id\": \"parent\", \"legs\": 5 }," + string.Join(',', Enumerable.Range(0, 300).Select(static index => $$"""{ "id": "b{{index}}", "inherits": "parent" }""")) + "]";
        }
        ContentCatalog catalog = Catalog();
        foreach (string folder in folders)
        {
            catalog.AddDefinitions<Beast>(folder, check: static beast => [new DefinitionFault("$.legs", $"'{beast.Id}' has an odd number.")]);
        }
        string Load() => string.Join('\n', catalog.Load().Select(static problem => $"{problem.Path} {problem.Message}"));

        string first = Load();

        Assert.HasCount(903, first.Split('\n'));
        for (int time = 0; time < 20; time++)
        {
            Assert.AreEqual(first, Load());
        }
    }

    [TestMethod]
    public void OfSeveralErrorsInChecksTheFirstIsThrown()
    {
        _files["beasts/a.json"] = "[" + string.Join(',', Enumerable.Range(0, 300).Select(static index => $$"""{ "id": "b{{index}}", "legs": {{index}} }""")) + "]";
        ContentCatalog catalog = Catalog();
        catalog.AddDefinitions<Beast>("beasts", check: static beast => beast.Legs < 40 ? [] : throw new InvalidOperationException($"{beast.Legs}"));

        for (int time = 0; time < 20; time++)
        {
            Assert.AreEqual("40", Assert.ThrowsExactly<InvalidOperationException>(() => catalog.Load()).Message);
        }
    }

    [TestMethod]
    public void WhatIsAddedBeforeLoadingCanBeRead()
    {
        _files["tasks/a.json"] = """[ { "id": "rats", "reward": { "kind": "coins", "amount": 3 } } ]""";
        ContentCatalog catalog = new(_files);
        DefinitionCatalog<Task> tasks = catalog.AddDefinitions<Task>("tasks");
        catalog.AddVariant<Reward, Coins>("coins");
        Assert.ThrowsExactly<ArgumentException>(() => catalog.AddVariant<Reward, Praise>("coins"));
        Assert.ThrowsExactly<ArgumentException>(() => catalog.AddVariant<Reward, Praise>("praise", member: "type"));
        Assert.ThrowsExactly<InvalidOperationException>(() => tasks.All);

        Assert.IsEmpty(catalog.Load());

        Assert.AreEqual(new Coins(3), tasks.All[0].Reward);
        Assert.ThrowsExactly<InvalidOperationException>(() => catalog.AddVariant<Reward, Praise>("praise"));
        Assert.ThrowsExactly<InvalidOperationException>(() => catalog.AddDefinitions<Beast>("beasts"));
    }

    [TestMethod]
    public void ValueIsFoundInARecordThatOnlyTheGameKnows()
    {
        _files["tasks/a.json"] = """[ { "id": "rats", "reward": { "kind": "speech", "voice": { "volume": 3 } } } ]""";
        ContentCatalog catalog = new(_files);
        catalog.AddDefinitions<Task>("tasks");
        catalog.AddVariant<Reward, Speech>("speech");
        Assert.IsEmpty(catalog.Load());

        FoundValue<Settings> found = Assert.ContainsSingle(catalog.FindAll<Settings>());

        Assert.AreEqual(3, found.Value.Volume);
    }

    [TestMethod]
    public void ValuesAreFoundInTheOrderOfTheContentWithTheirPaths()
    {
        _files["crates/a.json"] = """
            [ { "id": "large", "part": { "name": "one", "parts": [{ "name": "two", "named": { "x y": { "name": "three" } } }], "loose": [{ "name": "four" }] } },
              { "id": "small", "part": { "name": "five" } } ]
            """;
        ContentCatalog catalog = new(_files);
        catalog.AddDefinitions<Crate>("crates");
        Assert.IsEmpty(catalog.Load());

        Assert.AreSequenceEqual(["one $.part", "five $.part"], Find(nested: false));
        Assert.AreSequenceEqual(
            ["one $.part", "two $.part.parts[0]", "three $.part.parts[0].named['x y']", "four $.part.loose", "five $.part"], Find(nested: true));
        Assert.AreSequenceEqual(["one", "two", "x y", "three", "four", "five"], catalog.FindAll<string>().Select(static found => found.Value));

        _files["crates/a.json"] = """[ { "id": "large", "part": { "name": "six" } } ]""";
        Assert.IsEmpty(catalog.Load());
        Assert.AreSequenceEqual(["six $.part"], Find(nested: true));

        IEnumerable<string> Find(bool nested) => catalog.FindAll<Part>(nested).Select(static found => $"{found.Value.Name} {found.JsonPath}");
    }

    [TestMethod]
    public void PathIsRegisteredOnce()
    {
        ContentCatalog catalog = Catalog();
        catalog.AddRecord<Settings>("settings.json");

        Assert.ThrowsExactly<ArgumentException>(() => catalog.AddRecord<Level>("settings.json"));

        catalog.AddDefinitions<Beast>("beasts");
        Assert.ThrowsExactly<ArgumentException>(() => catalog.AddDefinitions<Beast>("beasts/"));
        Assert.ThrowsExactly<ArgumentException>(() => catalog.AddDefinitions<Beast>("beasts/small"));
    }

    private sealed record Crate(DefinitionId Id, Part Part) : IDefinition;

    private sealed record Part(string Name, IReadOnlyList<Part>? Parts = null, IReadOnlyDictionary<string, Part>? Named = null, HashSet<Part>? Loose = null);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CsCheck;

namespace Ore.Content.Tests;

[TestClass]
public sealed class DefinitionInheritanceTests
{
    private sealed record Unit(
        DefinitionId Id, Body Body, string?[] Tags, Dictionary<string, int> Skills, Dictionary<string, Order> Orders,
        Dictionary<string, string?>? Notes = null, string? Sound = null, int Armor = 3) : IDefinition;

    private sealed record Body(int Health, int Speed);

    private sealed record Order(int Range, int Delay);

    private sealed record Reserved(DefinitionId Id, string Inherits) : IDefinition;

    private const string Base = """
        {
          "id": "unit", "body": { "health": 10, "speed": 2 }, "tags": ["any", "all"], "skills": { "run": 1, "swim": 2 },
          "orders": { "guard": { "range": 5, "delay": 1 } }, "sound": "grunt", "armor": 8
        }
        """;

    private readonly MemoryContentFiles _files = new();

    private (DefinitionCatalog<Unit> Units, string[] Problems) Load(params string[] replacedWhole) =>
        Load(_files, replacedWhole);

    private static (DefinitionCatalog<Unit> Units, string[] Problems) Load(
        MemoryContentFiles files, params string[] replacedWhole)
    {
        ContentCatalog catalog = new(files, new ContentReader());
        DefinitionCatalog<Unit> units = catalog.AddDefinitions<Unit>("units", replacedWhole: replacedWhole);
        return (units, [.. catalog.Load().Select(problem =>
            $"{problem.Path} {problem.Line} {problem.JsonPath} {problem.Code}")]);
    }

    private sealed record Sign(string? Title, int? Size, DefinitionId Id) : IDefinition;

    [TestMethod]
    public void NullReadsTheSameWithAndWithoutAParent()
    {
        _files["signs/a.json"] = """
            [ { "id": "inn", "title": "The Inn", "size": 2 },
              { "id": "bare" },
              { "id": "null", "title": null, "size": null },
              { "id": "child", "inherits": "inn", "title": null, "size": null } ]
            """;
        ContentCatalog catalog = new(_files, new ContentReader());
        DefinitionCatalog<Sign> signs = catalog.AddDefinitions<Sign>("signs");

        Assert.IsEmpty(catalog.Load());

        foreach (string id in (string[])["bare", "null", "child"])
        {
            Assert.AreEqual(new Sign(null, null, new DefinitionId(id)), signs[new DefinitionId(id)]);
        }
    }

    private sealed record Plan(DefinitionId Id, Order[]? Orders, Dictionary<string, Order>? Named, string?[]? Notes) : IDefinition;

    [TestMethod]
    [DataRow("\"orders\": [{ \"range\": 1, \"delay\": 1 }, null]", "$[0].orders[1]")]
    [DataRow("\"named\": { \"guard\": null }", "$[0].named.guard")]
    public void NullEntryIsAProblemUnlessItsTypeAllowsIt(string member, string path)
    {
        _files["plans/a.json"] = $$"""
            [ { "id": "plan", "notes": ["a", null],
                {{member}} } ]
            """;
        ContentCatalog catalog = new(_files, new ContentReader());
        catalog.AddDefinitions<Plan>("plans");

        ContentProblem problem = Assert.ContainsSingle(catalog.Load());

        Assert.AreEqual($"2 {path} CONTENT-INVALID", $"{problem.Line} {problem.JsonPath} {problem.Code}");
    }

    private static string Text(Dictionary<string, int> table) =>
        string.Join(' ', table.Select(entry => $"{entry.Key}={entry.Value}").Order(StringComparer.Ordinal));

    [TestMethod]
    public void ValuesAreLaidOverTheParentsThroughSeveralLevelsAndFiles()
    {
        _files["units/a.json"] = """
            [
              { "id": "chief", "inherits": "Wolf", "body": { "health": 30 } },
              { "id": "wolf", "inherits": "unit", "body": { "speed": 6 }, "tags": ["beast"], "skills": { "run": 5 } }
            ]
            """;
        _files["units/b.json"] = $"[ {Base} ]";

        (DefinitionCatalog<Unit> units, string[] problems) = Load();

        Assert.IsEmpty(problems);
        Unit chief = units[new DefinitionId("chief")];
        Assert.AreEqual(new Body(30, 6), chief.Body);
        Assert.AreEqual("beast", chief.Tags.Single());
        Assert.AreEqual("run=5 swim=2", Text(chief.Skills));
        Assert.AreEqual("grunt", chief.Sound);
        Assert.AreEqual("run=1 swim=2", Text(units[new DefinitionId("unit")].Skills));
        Assert.AreEqual(new DefinitionId("wolf"), units.ParentsOf(chief.Id).Single());
        Assert.IsEmpty(units.ParentsOf(new DefinitionId("unit")));
        Assert.ThrowsExactly<KeyNotFoundException>(() => units.ParentsOf(new DefinitionId("cat")));
    }

    [TestMethod]
    public void SeveralParentsAreLaidInTheirOrderAndACommonOneOnlyOnce()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              { "id": "chief", "inherits": ["fast", "loud"], "body": { "health": 30 } },
              { "id": "fast", "inherits": "unit", "body": { "speed": 9 }, "skills": { "run": 5 } },
              { "id": "loud", "inherits": "unit", "sound": "roar", "skills": { "swim": null } },
              { "id": "young", "inherits": ["chief", "unit"], "armor": 1 } ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load();

        Assert.IsEmpty(problems);
        foreach (string id in (string[])["chief", "young"])
        {
            Unit unit = units[new DefinitionId(id)];
            Assert.AreEqual(new Body(30, 9), unit.Body);
            Assert.AreEqual("roar", unit.Sound);
            Assert.AreEqual("run=5", Text(unit.Skills));
        }
        Assert.AreEqual("fast loud", string.Join(' ', units.ParentsOf(new DefinitionId("chief"))));
    }

    [TestMethod]
    public void ParentsThatDisagreeAreAProblemUnlessTheDefinitionDecides()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              { "id": "fast", "inherits": "unit", "body": { "speed": 9 }, "tags": ["a"] },
              { "id": "slow", "inherits": "unit", "body": { "speed": 1 }, "tags": ["a"] },
              { "id": "slower", "inherits": "slow" },
              { "id": "torn", "inherits": ["fast", "slower"] },
              { "id": "below_torn", "inherits": ["torn", "slow"] },
              { "id": "decided", "inherits": ["fast", "slower"], "body": { "speed": 4 } },
              { "id": "below_decided", "inherits": ["decided", "slow"] },
              { "id": "noted", "inherits": "unit", "notes": { "a": "shy" } },
              { "id": "unnoted", "inherits": "unit", "notes": null },
              { "id": "added_to", "inherits": ["noted", "unnoted"], "notes": { "b": "old" } },
              { "id": "written_over", "inherits": ["noted", "unnoted"], "notes": { "a": "bold" } },
              { "id": "lost", "inherits": ["unit", "nobody"] },
              { "id": "twice", "inherits": ["unit", "unit"] } ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load();

        Assert.AreEqual(
            """
            units/a.json 8 $[4].inherits CONTENT-CONFLICT
            units/a.json 14 $[10].inherits CONTENT-CONFLICT
            units/a.json 16 $[12].inherits CONTENT-UNKNOWN-PARENT
            units/a.json 17 $[13].inherits CONTENT-INVALID
            """,
            string.Join('\n', problems));
        Assert.AreEqual(4, units[new DefinitionId("below_decided")].Body.Speed);
    }

    [TestMethod]
    public void ChosenMembersAreReplacedWhole()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              {
                "id": "wolf", "inherits": "unit", "body": { "speed": 6 }, "skills": { "bite": 1 },
                "orders": { "hunt": { "range": 9, "delay": 0 } }
              } ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load("skills");

        Assert.IsEmpty(problems);
        Unit wolf = units[new DefinitionId("wolf")];
        Assert.AreEqual("bite=1", Text(wolf.Skills));
        Assert.AreEqual(new Body(10, 6), wolf.Body);
        Assert.HasCount(2, wolf.Orders);
    }

    [TestMethod]
    public void EntriesOfATableCanBeReplacedWholeWhileTheTableMerges()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              { "id": "wolf", "inherits": "unit", "orders": { "guard": { "range": 9 } } },
              { "id": "bear", "inherits": "unit", "orders": { "hunt": { "range": 9, "delay": 0 } } } ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load("orders.*");

        Assert.AreEqual("units/a.json 5 $[1].orders.guard CONTENT-INVALID", problems.Single());
        Assert.HasCount(2, units[new DefinitionId("bear")].Orders);
    }

    [TestMethod]
    public void NullRemovesAnInheritedMemberOrEntry()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              {
                "id": "wolf", "inherits": "unit", "sound": null, "armor": null, "tags": ["beast", null],
                "skills": { "run": null, "fly": null }, "notes": { "a": null, "b": "shy" }
              } ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load();

        Assert.IsEmpty(problems);
        Unit wolf = units[new DefinitionId("wolf")];
        Assert.IsNull(wolf.Sound);
        Assert.AreEqual(3, wolf.Armor);
        Assert.HasCount(2, wolf.Tags);
        Assert.AreEqual("swim=2", Text(wolf.Skills));
        Assert.AreEqual("b", wolf.Notes!.Keys.Single());
    }

    [TestMethod]
    public void NullStaysWithoutAParentAndInAMemberReplacedWhole()
    {
        _files["units/a.json"] = $$"""
            [ {{Base.Replace("\"grunt\"", "null, \"notes\": { \"a\": null }", StringComparison.Ordinal)}},
              { "id": "wolf", "inherits": "unit", "notes": { "b": null } } ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load("notes");

        Assert.IsEmpty(problems);
        Assert.AreEqual("a", units[new DefinitionId("unit")].Notes!.Keys.Single());
        Assert.AreEqual("b", units[new DefinitionId("wolf")].Notes!.Keys.Single());
    }

    [TestMethod]
    public void RemovingAMemberWithoutADefaultIsAProblemWhereItIsRemoved()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              { "id": "wolf", "inherits": "unit",
                "body": { "speed": null } } ]
            """;

        Assert.AreEqual("units/a.json 6 $[1].body CONTENT-INVALID", Load().Problems.Single());
    }

    [TestMethod]
    [DataRow("skils")]
    [DataRow("body.weight")]
    [DataRow("Skills")]
    [DataRow("body.*")]
    [DataRow("")]
    public void PathOfNoMemberIsRefused(string path) =>
        Assert.ThrowsExactly<InvalidOperationException>(() => Load("skills", path));

    [TestMethod]
    public void RecordCannotHaveAMemberCalledInherits()
    {
        ContentCatalog catalog = new(_files);
        catalog.AddDefinitions<Reserved>("units");

        Assert.ThrowsExactly<InvalidOperationException>(() => catalog.Load());
    }

    // What inherits from one of these cannot be read either, and is not reported again.
    [TestMethod]
    public void WrongParentsAreReportedOnceAndTheRestLoads()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              { "id": "lost", "inherits": "nobody" },
              { "id": "below_lost", "inherits": "lost" },
              { "id": "below_cycle", "inherits": "one" },
              { "id": "one", "inherits": "two" },
              { "id": "two", "inherits": "ONE" },
              { "id": "self", "inherits": "self" },
              { "id": "wolf", "inherits": "unit" },
              { "id": "unnamed", "inherits": 5 },
              { "id": "below_unnamed", "inherits": "unnamed" },
              { "id": "twice", "inherits": "unit", "sound": "a", "sound": "b" },
              { "id": "below_twice", "inherits": "twice" },
              [ { "sound": "a", "sound": "b" } ] ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load();

        Assert.AreEqual(
            """
            units/a.json 5 $[1].inherits CONTENT-UNKNOWN-PARENT
            units/a.json 8 $[4].inherits CONTENT-CYCLE
            units/a.json 10 $[6].inherits CONTENT-CYCLE
            units/a.json 12 $[8].inherits CONTENT-INVALID
            units/a.json 14 $[10] CONTENT-INVALID
            units/a.json 16 $[12] CONTENT-INVALID
            """,
            string.Join('\n', problems));
        Assert.AreEqual("unit wolf", string.Join(' ', units.All.Select(unit => unit.Id)));
    }

    [TestMethod]
    public void BadValueInABaseIsOneProblemAndNotOneForEachDescendant()
    {
        _files["units/a.json"] = """
            [ { "id": "wolf", "inherits": "unit" },
              { "id": "chief", "inherits": "wolf", "body": { "speed": 6 } },
              { "id": "bear", "inherits": "unit", "body": { "health": "lots" } } ]
            """;
        _files["units/b.json"] =
            $"[ {Base.Replace("\"health\": 10", "\"health\": \"ten\"", StringComparison.Ordinal)} ]";

        (DefinitionCatalog<Unit> units, string[] problems) = Load();

        Assert.AreEqual(
            "units/a.json 3 $[2].body.health CONTENT-INVALID\nunits/b.json 2 $[0].body.health CONTENT-INVALID",
            string.Join('\n', problems));
        Assert.IsEmpty(units.All);
    }

    [TestMethod]
    public void MemberMissingFromABaseIsOneProblemAndNothingBelowItLoads()
    {
        _files["units/a.json"] = $$"""
            [ {{Base.Replace(", \"speed\": 2", "", StringComparison.Ordinal)}},
              { "id": "wolf", "inherits": "unit" },
              { "id": "bear", "inherits": "unit", "body": { "health": 5 } },
              { "id": "bat", "inherits": "unit", "body": { "speed": 9 } } ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load();

        Assert.AreEqual("units/a.json 2 $[0].body CONTENT-INVALID", problems.Single());
        Assert.IsEmpty(units.All);
    }

    // Reading stops at the first fault. A child that mends it shows the second, which is still in the base.
    [TestMethod]
    public void FaultSeenOnlyInAChildIsReportedWhereTheValueIsDeclared()
    {
        _files["units/a.json"] = """
            [ { "id": "wolf", "inherits": "unit", "body": { "health": 5 } },
              { "id": "bear", "inherits": "unit", "body": { "health": 6 } } ]
            """;
        _files["units/b.json"] = $"[ {Base
            .Replace("\"health\": 10", "\"health\": \"ten\"", StringComparison.Ordinal)
            .Replace("\"run\": 1", "\"run.fast\": true", StringComparison.Ordinal)} ]";

        Assert.AreEqual(
            "units/b.json 2 $[0].body.health CONTENT-INVALID\nunits/b.json 2 $[0].skills['run.fast'] CONTENT-INVALID",
            string.Join('\n', Load().Problems));
    }

    private abstract record Attack;

    private sealed record Melee(int Reach, int Swing) : Attack;

    private sealed record Ranged(int Range) : Attack;

    private sealed record Beast(DefinitionId Id, Attack Attack) : IDefinition;

    private string[] LoadBeasts()
    {
        JsonPolymorphismOptions attacks = new() { TypeDiscriminatorPropertyName = "kind" };
        attacks.DerivedTypes.Add(new JsonDerivedType(typeof(Melee), "melee"));
        attacks.DerivedTypes.Add(new JsonDerivedType(typeof(Ranged), "ranged"));
        ContentCatalog catalog = new(_files, new ContentReader(new Dictionary<Type, JsonPolymorphismOptions>
        {
            [typeof(Attack)] = attacks,
        }));
        catalog.AddDefinitions<Beast>("beasts");
        return [.. catalog.Load().Select(problem =>
            $"{problem.Path} {problem.Line} {problem.JsonPath} {problem.Message[^35..]}")];
    }

    [TestMethod]
    public void InheritedValueThatAChildMakesUnfitIsAProblemOfEachSuchChild()
    {
        _files["beasts/base.json"] =
            """[ { "id": "wolf", "attack": { "kind": "melee", "reach": 2, "swing": 1 } } ]""";
        _files["beasts/kids.json"] = """
            [ { "id": "spitter", "inherits": "wolf", "attack": { "kind": "ranged", "range": 9 } },
              { "id": "archer", "inherits": "wolf", "attack": { "kind": "ranged", "range": 7 } },
              { "id": "old_archer", "inherits": "archer", "attack": { "range": 3 } } ]
            """;

        Assert.AreEqual(
            "beasts/kids.json 1 $[0].attack The value is inherited from 'wolf'.\n"
                + "beasts/kids.json 2 $[1].attack The value is inherited from 'wolf'.",
            string.Join('\n', LoadBeasts()));
    }

    // Removing the first value that does not fit shows the second, which came in at the same definition.
    [TestMethod]
    public void FaultSeenOnlyInAChildIsReportedWhereTheInheritedValueBecameUnfit()
    {
        _files["beasts/a.json"] = """
            [ { "id": "wolf", "attack": { "kind": "melee", "reach": 2, "swing": 1 } },
              { "id": "archer", "inherits": "wolf", "attack": { "kind": "ranged", "range": 7 } },
              { "id": "old_archer", "inherits": "archer", "attack": { "reach": null } } ]
            """;

        Assert.AreEqual(
            "beasts/a.json 2 $[1].attack The value is inherited from 'wolf'.\n"
                + "beasts/a.json 2 $[1].attack The value is inherited from 'wolf'.",
            string.Join('\n', LoadBeasts()));
    }

    private sealed record Part(int Size = 0, string? Name = null);

    [ShortForm("amount")]
    private sealed record Price(int Amount, string Of = "user");

    private sealed record Offer(DefinitionId Id, Part[]? Parts = null, Price? Price = null, Dictionary<string, Price>? Prices = null) : IDefinition;

    private string[] LoadOffers(string text, out DefinitionCatalog<Offer> offers, Func<Offer, IEnumerable<DefinitionFault>>? check = null)
    {
        _files["offers/a.json"] = text;
        ContentCatalog catalog = new(_files, new ContentReader());
        offers = catalog.AddDefinitions<Offer>("offers", check: check);
        return [.. catalog.Load().Select(static problem => $"{problem.Line} {problem.JsonPath} {problem.Message}")];
    }

    [TestMethod]
    public void AValueAloneChangesOneMemberAndLeavesTheOthers()
    {
        Assert.IsEmpty(LoadOffers("""
            [{ "id": "short", "price": 5, "prices": { "gold": 1 } }, { "id": "long", "price": { "amount": 5, "of": "group" }, "prices": { "gold": { "amount": 1, "of": "group" } } },
             { "id": "short_over_long", "inherits": "long", "price": 6, "prices": { "gold": 2 } }, { "id": "long_over_short", "inherits": "short", "price": { "of": "group" } }]
            """, out DefinitionCatalog<Offer> offers));

        Assert.AreEqual((new Price(5), new Price(6, "group"), new Price(5, "group")), (offers[new("short")].Price, offers[new("short_over_long")].Price, offers[new("long_over_short")].Price));
        Assert.AreEqual(new Price(2, "group"), offers[new("short_over_long")].Prices!["gold"]);

        Assert.StartsWith("2 $[1].price ", Assert.ContainsSingle(LoadOffers("""
            [{ "id": "a" },
             { "id": "b", "price": "much" }]
            """, out _)));
    }

    [TestMethod]
    public void AFaultBelowWhatAChildWroteWholeIsReportedAtTheChild()
    {
        const string Text = """
            [{ "id": "parent", "parts": [{ "size": 5 }], "price": { "amount": 5, "of": "nobody" } },
             { "id": "list", "inherits": "parent", "parts": [{ "name": "new" }] },
             { "id": "alone", "inherits": "parent", "price": 6 }]
            """;
        Assert.AreSequenceEqual(["2 $[1].parts[0].size list"], LoadOffers(Text, out _, static one => one.Parts![0].Size > 0 ? [] : [new("$.parts[0].size", one.Id.Value)]));
        Assert.AreSequenceEqual(["3 $[2].price alone"], LoadOffers(Text, out _, static one => one.Price!.Amount < 6 ? [] : [new("$.price.amount", one.Id.Value)]));
        Assert.AreSequenceEqual(["1 $[0].price.of alone"], LoadOffers(Text, out _, static one => one.Price!.Amount < 6 ? [] : [new("$.price.of", one.Id.Value)]));
    }

    private sealed record Team(DefinitionId Id) : IDefinition
    {
        [JsonConverter(typeof(OneOrMoreJsonConverter<Part>))]
        public IReadOnlyList<Part> Members { get; init; } = [];

        public Price? Price { get; init; }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("\"inherits\": \"base\",")]
    public void AFaultInsideAConverterHasThePlaceOfTheValue(string inherits)
    {
        _files["teams/a.json"] = $$"""
            [{ "id": "base" },
             { "id": "list", {{inherits}}
               "members": [{ "size": 1 },
                 { "sise": 1 }] },
             { "id": "one", {{inherits}} "members": { "size": "big" } },
             { "id": "price", {{inherits}} "price": { "amount": 1,
                 "off": "group" } }]
            """;
        ContentCatalog catalog = new(_files, new ContentReader());
        catalog.AddDefinitions<Team>("teams");
        Assert.AreSequenceEqual(
            ["4 $[1].members[1].sise", "5 $[2].members.size", "7 $[3].price.off"], catalog.Load().Select(static problem => $"{problem.Line} {problem.JsonPath}").ToArray());
    }

    [TestMethod]
    [DataRow("\"skills\": { \"Run\": 3 }", "2 $.skills.Run 'Run' is written 'run' in 'unit'. Write it the same.")]
    [DataRow("\"skills\": { \"Run\": null }", "2 $.skills.Run 'Run' is written 'run' in 'unit'. Write it the same.")]
    [DataRow("\"Armor\": null", "2 $.Armor 'Armor' is written 'armor' in 'unit'. Write it the same.")]
    [DataRow("\"skills\": { \"dive\": 3 }", null)]
    public void WhatAParentHasIsWrittenInTheSameCase(string member, string? problem)
    {
        _files["units/a.json"] = $"[{Base.ReplaceLineEndings("")},\n {{ \"id\": \"child\", \"inherits\": \"unit\", {member} }}, {{ \"id\": \"below\", \"inherits\": \"child\" }}]";
        ContentCatalog catalog = new(_files, new ContentReader());
        catalog.AddDefinitions<Unit>("units");
        Assert.AreEqual(problem?.Replace("$", "$[1]", StringComparison.Ordinal), catalog.Load().Select(static one => $"{one.Line} {one.JsonPath} {one.Message}").SingleOrDefault());
    }

    [TestMethod]
    public void TwoParentsWriteWhatBothHaveInTheSameCase()
    {
        Assert.StartsWith("3 $[2].prices 'Gold' is written 'gold' in 'a'.", Assert.ContainsSingle(LoadOffers("""
            [{ "id": "a", "prices": { "gold": 1 } },
             { "id": "b", "prices": { "Gold": 1 } },
             { "id": "both", "inherits": ["a", "b"], "prices": { "iron": 1 } }]
            """, out _)));
    }

    [TestMethod]
    public void IdIsNotInherited()
    {
        _files["units/a.json"] = $$"""[ {{Base}}, { "inherits": "unit" } ]""";

        Assert.AreEqual("units/a.json 4 $[1] CONTENT-INVALID", Load().Problems.Single());
    }

    private const int EntriesInFile = 100;

    // What one entry is made of, as shares of a range, so that an entry does not depend on how many there are.
    private readonly record struct Pick(
        int CopiesBase, int Repeats, double RepeatedAt, int Lacks, double Inherits, int Sets, int Speed,
        int Raises, int Sick, int Health, int Skills, int Skill, int Level, int Clears);

    private static readonly Gen<Pick> Picks = Gen.Select(
        Gen.Int[0, 4], Gen.Int[0, 49], Gen.Double[0, 1], Gen.Int[0, 49], Gen.Double[0, 1], Gen.Int[0, 2], Gen.Int[0, 8],
        (copiesBase, repeats, repeatedAt, lacks, inherits, sets, speed) =>
            new Pick(copiesBase, repeats, repeatedAt, lacks, inherits, sets, speed, 0, 0, 0, 0, 0, 0, 0))
        .SelectMany(first => Gen.Select(
            Gen.Int[0, 2], Gen.Int[0, 29], Gen.Int[0, 98], Gen.Int[0, 2], Gen.Int[0, 4], Gen.Int[0, 8], Gen.Int[0, 4],
            (raises, sick, health, skills, skill, level, clears) =>
                first with { Raises = raises, Sick = sick, Health = health, Skills = skills, Skill = skill, Level = level, Clears = clears }));

    [TestMethod]
    [TestCategory("Slow")]
    public void RandomContentLoadsAsOneDefinitionAfterTheOtherWould() =>
        Gen.Int[2, 500].SelectMany(count => Picks.List[count]).Sample(
            picks =>
            {
                JsonObject[] entries = [.. picks.Select((pick, number) => Entry(pick, number, picks.Count))];
                MemoryContentFiles files = new();
                foreach ((int file, JsonObject[] part) in entries.Chunk(EntriesInFile).Index())
                {
                    files[$"units/{file}.json"] =
                        $"[ {string.Join(",\n", part.Select(entry => entry.ToJsonString()))} ]";
                }
                (List<Unit> expected, List<string> expectedProblems) = LoadOneAfterTheOther(entries);

                (DefinitionCatalog<Unit> units, string[] problems) = Load(files);

                Assert.AreEqual(
                    string.Join('\n', expectedProblems.Order(StringComparer.Ordinal)),
                    string.Join('\n', problems.Order(StringComparer.Ordinal)));
                Assert.AreEqual(
                    JsonSerializer.Serialize(expected.OrderBy(unit => unit.Id.Value, StringComparer.Ordinal)),
                    JsonSerializer.Serialize(units.All));
            },
            iter: 25,
            print: picks => $"{picks.Count} entries");

    private static JsonObject Entry(Pick pick, int number, int count)
    {
        JsonObject entry = pick.CopiesBase == 0 ? JsonNode.Parse(Base)!.AsObject() : [];
        entry["id"] = $"unit_{(pick.Repeats == 0 ? (int)(pick.RepeatedAt * count) : number)}";
        if (entry.Count == 1)
        {
            entry["inherits"] = pick.Lacks == 0 ? "nobody" : $"unit_{(int)(pick.Inherits * count)}";
        }
        if (pick.Sets == 0)
        {
            entry["body"] = new JsonObject { ["speed"] = pick.Speed };
        }
        if (pick.Raises == 0 || !entry.ContainsKey("inherits"))
        {
            entry["body"] ??= new JsonObject { ["speed"] = 1 };
            entry["body"]!["health"] = pick.Sick == 0 ? "ten" : pick.Health;
        }
        if (pick.Skills == 0)
        {
            entry["skills"] = new JsonObject { [$"skill {pick.Skill}"] = pick.Level };
        }
        if (pick.Clears == 0 && entry.ContainsKey("inherits"))
        {
            entry["skills"] ??= new JsonObject();
            entry["skills"]!["run"] = null;
            entry["sound"] = null;
        }
        return entry;
    }

    private static (List<Unit> Units, List<string> Problems) LoadOneAfterTheOther(JsonObject[] entries)
    {
        ContentReader reader = new();
        List<Unit> units = [];
        List<string> problems = [];
        Dictionary<string, int> byId = [];
        HashSet<int> walking = [];
        HashSet<int> failed = [];
        Dictionary<int, JsonObject?> read = [];
        List<int> declared = [];
        for (int number = 0; number < entries.Length; number++)
        {
            if (byId.TryAdd((string)entries[number]["id"]!, number))
            {
                declared.Add(number);
            }
            else
            {
                Report(number, "", ContentErrors.Duplicate);
            }
        }
        foreach (int number in declared)
        {
            Read(number);
        }
        return (units, problems);

        void Report(int number, string at, ContentErrorCode code)
        {
            (int file, int index) = Math.DivRem(number, EntriesInFile);
            problems.Add($"units/{file}.json {index + 1} $[{index}]{at} {code}");
        }

        JsonObject? Read(int number)
        {
            if (read.TryGetValue(number, out JsonObject? known))
            {
                return known;
            }
            if (!walking.Add(number))
            {
                Report(number, ".inherits", ContentErrors.Cycle);
                return null;
            }
            return read[number] = ReadNew(number);
        }

        JsonObject? ReadNew(int number)
        {
            JsonObject? inherited = [];
            if ((string?)entries[number]["inherits"] is { } parentId)
            {
                if (!byId.TryGetValue(parentId, out int parent))
                {
                    Report(number, ".inherits", ContentErrors.UnknownParent);
                    return null;
                }
                inherited = Read(parent);
                if (inherited is null)
                {
                    return null;
                }
                if (failed.Contains(parent))
                {
                    failed.Add(number);
                }
            }
            JsonObject values = Merge(inherited, entries[number]);
            values.Remove("inherits");
            if (entries[number]["body"]?["health"]?.GetValueKind() == JsonValueKind.String)
            {
                Report(number, ".body.health", ContentErrors.Invalid);
                failed.Add(number);
            }
            if (!failed.Contains(number))
            {
                units.Add(reader.Read<Unit>(values, "units"));
            }
            return values;
        }
    }

    [TestMethod]
    public void AFormerIdLeadsToTheIdOfTodayAndIsNoMemberOfTheRecord()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              { "formerIds": ["dog", "hound"], // and before, that
                "id": "wolf", "inherits": "unit", "armor": 1 },
              { "id": "cub", "inherits": "wolf", "formerIds": ["unit", "pup"] } ]
            """;

        (DefinitionCatalog<Unit> units, string[] problems) = Load();

        Assert.IsEmpty(problems);
        Assert.AreEqual("wolf wolf unit cub cat", string.Join(' ', ((string[])["dog", "Hound", "unit", "pup", "cat"]).Select(id => units.CurrentIdOf(new(id)))));
        Assert.IsFalse(units.TryGet(new("dog"), out _));
        Assert.AreEqual("wolf3 wolf4 cub5 cat6", Bring("dog1", "hound2", "wolf3", "wolf4", "pup5", "cat6"));
        Assert.AreEqual("wolf2 wolf3", Bring("hound2", "hound3", "dog1"));

        string Bring(params string[] entries) =>
            string.Join(' ', units.WithCurrentIds(entries, static entry => new(entry[..^1]), static (entry, id) => id.Value + entry[^1]));
    }

    [TestMethod]
    public void WrongFormerIdsAreAProblemAndOtherFaultsKeepTheirPlace()
    {
        _files["units/a.json"] = $$"""
            [ {{Base}},
              { "id": "one", "inherits": "unit", "formerIds": ["old", "older"] },
              { "id": "two", "inherits": "unit",
                "formerIds": ["Old"] },
              { "id": "text", "inherits": "unit", "formerIds": "ancient" },
              { "id": "twice", "inherits": "unit", "formerIds": ["a", "a"] } ]
            """;
        _files["units/b.json"] = """
            [ { "formerIds": ["b"], "id": "whole", "body": { "health": "x", "speed": 1 }, "tags": [], "skills": {}, "orders": {} } ]
            """;

        (_, string[] problems) = Load();

        Assert.AreSequenceEqual(
            [
                "units/a.json 7 $[2].formerIds CONTENT-DUPLICATE",
                "units/a.json 8 $[3].formerIds CONTENT-INVALID",
                "units/a.json 9 $[4].formerIds CONTENT-INVALID",
                "units/b.json 1 $[0].body.health CONTENT-INVALID",
            ],
            problems);
    }

    private static JsonObject Merge(JsonObject inherited, JsonObject own)
    {
        JsonObject merged = inherited.DeepClone().AsObject();
        foreach ((string name, JsonNode? value) in own)
        {
            if (value is null)
            {
                merged.Remove(name);
            }
            else
            {
                merged[name] = value is JsonObject members
                    ? Merge(merged[name] as JsonObject ?? [], members)
                    : value.DeepClone();
            }
        }
        return merged;
    }
}

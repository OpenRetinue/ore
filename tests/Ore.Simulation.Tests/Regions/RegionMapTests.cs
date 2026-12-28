// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Simulation.Definitions;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Regions;

[TestClass]
public sealed class RegionMapTests
{
    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/west.json"] = """
            [{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8], "links": [{ "to": "field", "at": [16, 0, 4] }, { "to": "cellar", "at": [2, 0, 2] }] },
             { "id": "cellar", "min": [0, -4, 0], "max": [16, 0.5, 8] }]
            """,
        ["pieces/east/land.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [32, 6, 8] }]""",
    };

    [TestMethod]
    public void PiecesJoinWithinAndAcrossRegionsAndFloorsAboveEachOtherAreApart()
    {
        RegionMap map = Build(out IReadOnlyList<ContentProblem> problems);
        Assert.IsEmpty(problems);
        int hall = map.FindPiece(new("hall"));

        Assert.AreSequenceEqual(["east", "west"], [map.GetRegionName(0), map.GetRegionName(1)]);
        Assert.AreEqual(map.FindRegion("west"), map.RegionOf(hall));
        Assert.AreEqual(2, map.Pieces.GetLinkCount(hall));
        Assert.AreEqual(new AreaLink(map.FindRegion("west"), new(16, 0, 4)), map.Regions.GetLink(map.FindRegion("east"), 0));
        Assert.AreEqual(hall, map.FindPieceAt(new(4, 0.2f, 4)));
        Assert.AreEqual(map.FindPiece(new("cellar")), map.FindPieceAt(new(4, -3, 4)));
        Assert.AreEqual(-1, map.FindPieceAt(new(40, 0, 4)));
    }

    [TestMethod]
    public void AnIndexOfThePiecesFindsTheSamePieceAsALookAtEachOfThem()
    {
        RegionMap map = Build(out _);
        using BepuSpatialIndexProvider indexes = new();
        ISpatialIndex index = indexes.CreateIndex();
        map.AddPieces(index);

        // Also on the sides that two pieces share, and where floors lie above each other.
        for (float x = -1; x <= 33; x += 0.5f)
        {
            for (float y = -5; y <= 7; y += 0.25f)
            {
                Vector3 feet = new(x, y, 4);
                Assert.AreEqual(map.FindPieceAt(feet), map.FindPieceAt(feet, index), $"at {feet}");
            }
        }
    }

    [TestMethod]
    public void PiecesWithTheSameBoxAreAProblem()
    {
        _files["pieces/east/land.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [32, 6, 8] }, { "id": "meadow", "min": [16, 0, 0], "max": [32, 6, 8] }]""";

        Build(out IReadOnlyList<ContentProblem> problems);

        Assert.Contains("It has the box of 'field'", Assert.ContainsSingle(problems).Message);
    }

    [TestMethod]
    public void PiecesByPlaceFindTheSameAsALookAtEachOfThem()
    {
        Random random = new(1);
        Piece[] pieces =
        [
            .. Enumerable.Range(0, 300).Select(index =>
            {
                Vector3 min = new(random.Next(100), 0, random.Next(100));
                return new Piece(new($"p{index}"), min, min + new Vector3(random.Next(6), 1, random.Next(6)));
            }),
        ];
        PiecesByPlace places = new(pieces);

        // Whole numbers also lie on the sides of the boxes.
        string[] found = [.. Points().Select(point => Name(places.FindAt(point)))];
        Assert.AreSequenceEqual([.. Points().Select(point => Name(pieces.Where(piece => piece.Holds(point))))], found);
        Assert.Contains("", found);
        Assert.IsTrue(found.Any(static names => names.Contains(' ', StringComparison.Ordinal)));

        static string Name(IEnumerable<Piece> all) => string.Join(' ', all.Select(static piece => piece.Id.Value).Order(StringComparer.Ordinal));

        static IEnumerable<Vector3> Points() => Enumerable.Range(0, 210 * 210).Select(static index => new Vector3((index % 210 * 0.5f) - 1, index % 4 * 0.5f, (index / 210 * 0.5f) - 1));
    }

    [TestMethod]
    public void PieceWithoutRoomIsRefused()
    {
        _files["pieces/east/land.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [32, 6, -8] }]""";

        Build(out IReadOnlyList<ContentProblem> problems);

        Assert.AreEqual("$[0].max", problems.Single().JsonPath);
    }

    [TestMethod]
    public void PieceFartherThanEightKilometresFromTheOriginIsRefused()
    {
        _files["pieces/east/land.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [8200, 6, 8] }]""";

        Build(out IReadOnlyList<ContentProblem> problems);

        Assert.AreEqual("$[0].max", problems.Single().JsonPath);
    }

    [TestMethod]
    public void ThingThatNamesAPieceOfAnotherRegionIsRefused()
    {
        _files["levels/west.json"] = """[{ "id": "post", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [20, 0, 4], "piece": "field" }]""";

        Build(out IReadOnlyList<ContentProblem> problems, withLevels: true);

        Assert.Contains("'east'", problems.Single().Message);
        Assert.Contains("'west'", problems.Single().Message);
    }

    [TestMethod]
    [DataRow("attic", "No piece lies in a region 'attic'")]
    [DataRow("east", "cannot be apart from itself")]
    [DataRow("west", "joins 'east' and 'west'")]
    [DataRow("tower", null)]
    public void ARegionIsApartFromAnotherThatNothingJoinsToIt(string apart, string? message)
    {
        _files["pieces/tower.json"] = """[{ "id": "stair", "min": [16, 7, 0], "max": [32, 9, 8] }]""";
        _files["pieces/east/land.json"] = $$"""[{ "id": "field", "min": [16, 0, 0], "max": [32, 6, 8], "apart": ["{{apart}}"] }]""";

        RegionMap map = Build(out IReadOnlyList<ContentProblem> problems);

        if (message is null)
        {
            Assert.IsEmpty(problems);
            Assert.AreSequenceEqual([("east", "tower")], map.RegionsApart);
            return;
        }
        Assert.Contains(message, Assert.ContainsSingle(problems).Message);
        Assert.AreEqual("$[0].apart[0]", problems[0].JsonPath);
    }

    [TestMethod]
    public void TheWayToAnotherRegionBeginsAtTheNearestLinkOrAtTheExit()
    {
        const string Box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/west.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8], "links": [{ "to": "field", "at": [16, 0, 1] }, { "to": "field", "at": [16, 0, 7] }] }]""",
            ["pieces/east.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [32, 6, 8] }]""",
            ["pieces/cellar.json"] = """[{ "id": "vault", "min": [100, 0, 0], "max": [116, 6, 8] }]""",
            ["arrivals/cellar.json"] = """[{ "id": "cellar_foot", "at": [104, 0, 4] }]""",
            ["entities/all.json"] = "[]",
            ["levels/east.json"] = $$"""[{ "id": "stairs", {{Box}}, "at": [30, 0, 4], "rules": { "exit": { "rule": "regions:exit", "to": "cellar_foot", "when": "enter" } } }, { "id": "well", {{Box}}, "at": [20, 0, 4] }]""",
        });
        setup.Rules.AddVolumes(new VolumeOptions());
        RegionMap map = setup.AddPieces();
        Arrivals arrivals = setup.AddArrivals(map);
        Levels levels = setup.AddLevels(setup.AddEntities(), pieces: map);
        Assert.IsTrue(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        RegionWays ways = new(map, levels, arrivals);
        NamedPlace foot = new(new("cellar_foot"), default, new(104, 0, 4), "cellar", IsHidden: false);
        NamedPlace well = new(new("well"), default, new(20, 0, 4), Region: null, IsHidden: false);

        Assert.AreEqual(new Vector3(16, 0, 7), First(new(2, 0, 6), foot));
        Assert.AreEqual(new Vector3(16, 0, 1), First(new(2, 0, 2), well));
        Assert.AreEqual(new Vector3(30, 0, 4), First(new(18, 0, 1), foot));
        Assert.AreEqual(foot.At, First(new(110, 0, 4), foot));
        Assert.IsNull(First(new(110, 0, 4), well), "nothing leads back");
        Assert.IsNull(First(new(60, 0, 4), foot), "that is in no piece");

        Vector3? First(Vector3 from, NamedPlace to) => ways.TryFindFirst(from, to, out Vector3 at) ? at : null;
    }

    private RegionMap Build(out IReadOnlyList<ContentProblem> problems, bool withLevels = false)
    {
        GameSetup setup = new(_files);
        RegionMap map = setup.AddPieces();
        if (withLevels)
        {
            setup.Rules.AddVolumes(new Simulation.Volumes.VolumeOptions());
            setup.AddLevels(pieces: map);
        }
        setup.TryBuild(out RuleSchema? _, out problems);
        return map;
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast.Tests;

/// <summary>Regions with ground in one tile: a border at an angle, a cellar under a field, a door on the border, and three that meet.</summary>
[TestClass]
public sealed class SharedTileTests
{
    private static readonly NavigationAgentType Walker = new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };

    // From one side to the other, on both sides of a border that goes from 10, 0 to 15, 24 through the middle of tiles.
    private static readonly Vector3 West = new(3, 0, 11), East = new(22, 0, 13);

    [TestMethod]
    [DataRow("west", "east")]
    [DataRow("east", "west")]
    public void ABorderAtAnAngleIsCrossedOnlyWhileBothRegionsAreThere(string first, string second)
    {
        Dictionary<string, NavigationMesh> regions = ReadBack(BuildAngled());
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        int walker = navigator.AddAgentType(Walker);
        (Vector3 own, Vector3 other) = first == "west" ? (West, East) : (East, West);
        // Beside the border, in a tile of both.
        (Vector3 near, Vector3 beyond) = first == "west" ? (new Vector3(11, 0, 12), new Vector3(14, 0, 12)) : (new Vector3(14, 0, 12), new Vector3(11, 0, 12));

        navigator.Add(regions[first]);
        AssertOnlyTheFirst();

        long version = navigator.Additions;
        navigator.Add(regions[second]);
        Assert.AreNotEqual(version, navigator.Additions);
        Assert.IsTrue(navigator.CanStand(walker, new(beyond), 0));
        AssertStraight(navigator, walker, own, other);

        long revision = navigator.Revision;
        navigator.Remove(second);
        Assert.AreNotEqual(revision, navigator.Revision);
        AssertOnlyTheFirst();

        // The one that the tile was placed from goes, and the other one stays.
        navigator.Add(regions[second]);
        navigator.Remove(first);
        Assert.IsTrue(navigator.CanStand(walker, new(beyond), 0));
        Assert.IsFalse(navigator.TryLocate(walker, new(near), out _));
        navigator.Add(regions[first]);
        AssertStraight(navigator, walker, other, own);

        void AssertOnlyTheFirst()
        {
            Assert.IsTrue(navigator.CanStand(walker, new(near), 0));
            Assert.IsFalse(navigator.TryLocate(walker, new(beyond), out _), "there is no ground of a region that is not there");
            Assert.AreEqual(new NavigationPlace(beyond), navigator.MoveAlong(walker, new(beyond), own), "whoever stands on it stays");
            Assert.IsFalse(navigator.CanReach(walker, new(own), new(other), 0));
            float border = 10 + (5 * 12 / 24f);
            Assert.AreEqual(border, navigator.MoveAlong(walker, new(near), beyond).Position.X, 0.3f);
        }
    }

    [TestMethod]
    public void TheSharedTilesAreListedWithTheirRegions()
    {
        Dictionary<string, NavigationMesh> regions = ReadBack(BuildAngled());

        Assert.AreSequenceEqual(
            ["1 0 east west", "1 1 east west", "1 2 east west"],
            regions["west"].SharedTiles.Select(static tile => $"{tile.X} {tile.Z} {string.Join(' ', tile.Regions)}"));
        Assert.HasCount(3, regions["east"].SharedTiles);
        Assert.IsEmpty(NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry> { ["a"] = Ground((0, 0), (0, 8), (16, 8), (16, 0)), ["b"] = Ground((16, 0), (16, 8), (32, 8), (32, 0)) },
            new NavigationMeshSettings()).SelectMany(static mesh => mesh.SharedTiles));
    }

    [TestMethod]
    public void ACellarUnderAFieldIsReachedByItsStairAndIsNotThereWithoutItsRegion()
    {
        // The field has a hole of 2 by 6 m, in which the stair of the cellar goes down.
        Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
        {
            ["field"] = Join(Ground((0, 0), (0, 16), (6, 16), (6, 0)), Ground((8, 0), (8, 16), (16, 16), (16, 0)), Ground((6, 0), (6, 4), (8, 4), (8, 0)), Ground((6, 10), (6, 16), (8, 16), (8, 10))),
            ["cellar"] = Join(Quad(new(6, 0, 4), new(6, -4, 10), new(8, -4, 10), new(8, 0, 4)), Quad(new(2, -4, 10), new(2, -4, 15), new(14, -4, 15), new(14, -4, 10))),
        });
        DotRecastNavigator navigator = new(regions["field"]);
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace above = new(new(12, 0, 13)), below = new(new(12, -4, 13));
        Assert.IsTrue(navigator.CanStand(walker, above, 0));
        Assert.IsFalse(navigator.TryLocate(walker, below, out _));

        navigator.Add(regions["cellar"]);
        Assert.IsTrue(navigator.CanReach(walker, above, below, 0));

        navigator.Remove("field");
        Assert.IsFalse(navigator.TryLocate(walker, above, out _));
        Assert.IsTrue(navigator.CanStand(walker, below, 0));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ADoorOnTheBorderClosesTheGroundOfBothWhicheverCameFirst(bool isPrepared)
    {
        // Along the whole border, turned as it is.
        NavigationObstacle door = new(new(12.5f, 1, 12), new(0.3f, 2, 30), MathF.Atan2(5, 24));
        Dictionary<string, NavigationGeometry> geometry = BuildAngled();
        if (isPrepared)
        {
            geometry["west"] = geometry["west"] with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [7] = door } };
        }
        Dictionary<string, NavigationMesh> regions = ReadBack(geometry);
        DotRecastNavigator navigator = new(regions["west"]);
        int walker = navigator.AddAgentType(Walker);
        navigator.Add(regions["east"]);

        Assert.AreEqual(isPrepared, navigator.SetObstacle(1, door));
        AssertClosed();
        navigator.Remove("west");
        Assert.IsFalse(navigator.CanStand(walker, new(new(12.8f, 0, 12)), 0), "it is closed also where only the other region is left");
        navigator.Add(regions["west"]);
        AssertClosed();
        navigator.Remove("east");
        navigator.RemoveObstacle(1);
        navigator.Add(regions["east"]);
        AssertStraight(navigator, walker, West, East);

        void AssertClosed() => Assert.IsFalse(navigator.CanReach(walker, new(West), new(East), 0));
    }

    [TestMethod]
    public void ThreeRegionsThatMeetInsideTilesJoinWithoutGaps()
    {
        Dictionary<string, NavigationGeometry> geometry = BuildAngled();
        geometry["south"] = Ground((0, 24), (0, 40), (24, 40), (24, 24));
        // Another one that only touches a tile of two.
        geometry["north"] = Ground((0, -16), (0, 0), (24, 0), (24, -16));
        Dictionary<string, NavigationMesh> regions = ReadBack(geometry);
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        int walker = navigator.AddAgentType(Walker);
        foreach (string region in (string[])["south", "east", "north", "west"])
        {
            navigator.Add(regions[region]);
        }

        for (float x = 1; x < 24; x += 0.5f)
        {
            AssertStraight(navigator, walker, new(x, 0, -10), new(x, 0, 36));
        }
    }

    // Which of two layers counts where their ground overlaps goes by the numbers of the kinds, so those have to be in the same order in both.
    [TestMethod]
    public void BothRegionsHaveTheSameTileWhereTheirGroundOfDifferentLayersOverlaps()
    {
        Random random = new(1);
        for (int run = 0; run < 30; run++)
        {
            float a = 4 + (random.NextSingle() * 16), b = 4 + (random.NextSingle() * 16);
            uint west = (uint)random.Next(1, 4), east = (uint)random.Next(1, 4);
            Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
            {
                ["west"] = Ground((0, 0), (0, 24), (a + 1, 24), (b + 1, 0)) with { TriangleLayers = [west, west] },
                ["east"] = Ground((b, 0), (a, 24), (24, 24), (24, 0)) with { TriangleLayers = [east, east] },
                ["far"] = Ground((24, 0), (24, 24), (32, 24), (32, 0)) with { TriangleLayers = [2, 2] },
            });
            (DotRecastNavigator one, DotRecastNavigator other) = (new(regions["west"]), new(regions["east"]));
            one.Add(regions["east"]);
            other.Add(regions["west"]);
            Assert.AreEqual(Standing(one), Standing(other), $"run {run}");

            // What it was placed from goes, and the other region numbers its ground in another way.
            one.Remove("west");
            Assert.AreEqual(Standing(new(regions["east"])), Standing(one), $"run {run}");
            other.Remove("east");
            Assert.AreEqual(Standing(new(regions["west"])), Standing(other), $"run {run}");
        }

        static string Standing(DotRecastNavigator navigator)
        {
            int[] walkers = [.. ((uint[])[1, 2]).Select(layer => navigator.AddAgentType(Walker with { StandingLayers = layer, PathLayers = layer }))];
            return string.Concat(
                from x in Enumerable.Range(1, 46)
                from z in Enumerable.Range(1, 11)
                from walker in walkers
                select navigator.CanStand(walker, new(new(x * 0.5f, 0, z * 2)), 0) ? '1' : '0');
        }
    }

    [TestMethod]
    public void WhoeverLeavesGroundThatIsNotTheirsDoesNotCrossThatOfARegionThatIsNotThere()
    {
        Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
        {
            ["bank"] = Join(Ground((0, 0), (0, 8), (2.5f, 8), (2.5f, 0)) with { TriangleLayers = [2, 2] }, Ground((5, 0), (5, 8), (8, 8), (8, 0))),
            ["bridge"] = Ground((2.5f, 0), (2.5f, 8), (5, 8), (5, 0)),
        });
        DotRecastNavigator navigator = new(regions["bank"]);
        int walker = navigator.AddAgentType(Walker);
        Assert.IsLessThan(2.6f, navigator.MoveAlong(walker, new(new(1, 0, 4)), new(7, 0, 4)).Position.X);

        navigator.Add(regions["bridge"]);
        Assert.AreEqual(7, navigator.MoveAlong(walker, new(new(1, 0, 4)), new(7, 0, 4)).Position.X, 0.01f);
    }

    [TestMethod]
    public void TheTerrainIsThatOfTheGroundUnderAPointAlsoWhereRegionsShareATile()
    {
        // A strip of road lies on the floor.
        NavigationGeometry east = Join(
            Ground((12, 0), (12, 24), (24, 24), (24, 0)), Ground((12, 10), (12, 13), (24, 13), (24, 10)), Ground((24, 0), (24, 24), (32, 24), (32, 0)));
        Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
        {
            ["west"] = Ground((0, 0), (0, 24), (12, 24), (12, 0)),
            ["east"] = east with { TriangleTerrains = [null, null, "road", "road", "swamp", "swamp"] },
        });
        DotRecastNavigator navigator = new(regions["west"]);
        Assert.IsNull(navigator.GetTerrain(new(new(14, 0, 11.5f))));

        navigator.Add(regions["east"]);
        AssertTerrains();
        AssertStraight(navigator, navigator.AddAgentType(Walker), new(4, 0, 4), new(28, 0, 20));

        navigator.Remove("west");
        AssertTerrains();

        void AssertTerrains() => Assert.AreEqual(
            "  road swamp ",
            string.Join(' ', ((Vector3[])[new(10, 0, 11.5f), new(14, 0, 4), new(14, 0, 11.5f), new(28, 0, 11.5f), new(40, 0, 4)])
                .Select(point => navigator.GetTerrain(new(point)))));
    }

    [TestMethod]
    public void TheTerrainIsFoundBesideARegionThatIsOnlyOnItsWay()
    {
        Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
        {
            ["west"] = Ground((0, 0), (0, 16), (16, 16), (16, 0)) with { TriangleTerrains = ["swamp", "swamp"] },
            ["east"] = Ground((16, 0), (16, 16), (32, 16), (32, 0)),
        });
        DotRecastNavigator navigator = new(regions["west"]);
        navigator.SetTerrainCost("swamp", 3);
        Assert.IsTrue(navigator.AddAhead(regions["east"], 100));

        Assert.AreEqual("swamp", navigator.GetTerrain(new(new(14, 0, 4))));
    }

    [TestMethod]
    public void TheLinesOfASharedTileAreThereAsSoonAsTheRegionItWasPlacedFromIsGone()
    {
        // The west has one kind of ground more, so that it numbers those in the tile otherwise.
        Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
        {
            ["west"] = Join(Ground((-32, 0), (-32, 8), (-16, 8), (-16, 0)), Ground((-16, 0), (-16, 8), (4, 8), (4, 0))) with { TriangleTerrains = ["road", "road", "sand", "sand"] },
            ["east"] = Ground((4, 0), (4, 8), (24, 8), (24, 0)) with { TriangleTerrains = ["swamp", "swamp"] },
        });
        DotRecastNavigator navigator = new(regions["west"]);
        navigator.Add(regions["east"]);
        navigator.Remove("west");

        List<GroundLine> atOnce = [], afterAQuestion = [];
        navigator.FindLines(new(6, 0, 4), 3, atOnce);
        Assert.AreEqual("swamp", navigator.GetTerrain(new(new(6, 0, 4))));
        navigator.FindLines(new(6, 0, 4), 3, afterAQuestion);
        Assert.IsNotEmpty(atOnce);
        Assert.AreSequenceEqual(afterAQuestion, atOnce);
    }

    // Two regions beside each other over two others, 2 m apart, whose borders cross in the middle of a tile.
    [TestMethod]
    public void FourRegionsInOneTileAreThereEachWithItsOwnGround()
    {
        string[] names = ["low west", "low east", "high north", "high south"];
        Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
        {
            [names[0]] = Ground((0, 0), (0, 16), (12, 16), (12, 0)),
            [names[1]] = Ground((12, 0), (12, 16), (24, 16), (24, 0)),
            [names[2]] = Raise(Ground((0, 0), (0, 12), (24, 12), (24, 0))),
            [names[3]] = Raise(Ground((0, 12), (0, 16), (24, 16), (24, 12))),
        }, new NavigationMeshSettings { AgentRadius = 0.25f });
        Assert.HasCount(1, regions[names[0]].SharedTiles.Where(static tile => tile.Regions.Count == 4));
        DotRecastNavigator navigator = new(new NavigationMeshSettings { AgentRadius = 0.25f });
        int walker = navigator.AddAgentType(Walker with { Radius = 0.25f });
        Random random = new(1);
        for (int step = 0; step < 200; step++)
        {
            string name = names[random.Next(names.Length)];
            if (!navigator.Remove(name))
            {
                navigator.Add(regions[name]);
            }
            string there = string.Join(", ", navigator.Pieces);
            for (int point = 0; point < 20; point++)
            {
                Vector3 at = new(0.5f + (23 * random.NextSingle()), 2 * random.Next(2), 0.5f + (15 * random.NextSingle()));
                string owner = at.Y == 0 ? (at.X < 12 ? names[0] : names[1]) : (at.Z < 12 ? names[2] : names[3]);
                if (Math.Abs(at.Y == 0 ? at.X - 12 : at.Z - 12) < 0.6f)
                {
                    continue;
                }
                bool isThere = navigator.Pieces.Contains(owner);
                Assert.AreEqual(isThere, navigator.CanStand(walker, new(at), 0), $"{at} with {there}");
                Assert.AreEqual(isThere, navigator.TryLocate(walker, new(at), out _), $"{at} with {there}");
                Vector3 across = at.Y == 0 ? at with { X = 24 - at.X } : at with { Z = at.Z < 12 ? 14 : 4 };
                string neighbour = at.Y == 0 ? (across.X < 12 ? names[0] : names[1]) : (across.Z < 12 ? names[2] : names[3]);
                Assert.AreEqual(isThere && navigator.Pieces.Contains(neighbour), navigator.CanReach(walker, new(at), new(across), 0), $"{at} to {across} with {there}");
                Assert.IsFalse(isThere && navigator.CanReach(walker, new(at), new(at with { Y = 2 - at.Y }), 0), "no stair joins the floors");
            }
        }

        static NavigationGeometry Raise(NavigationGeometry ground) => ground with { Vertices = [.. ground.Vertices.Select(static vertex => vertex with { Y = 2 })] };
    }

    [TestMethod]
    public void GroundThatWasMadeReadyOnAnotherThreadServesTwoNavigators()
    {
        // The east is one tile wide, so that a path has to go around through the west where a link along it is lost.
        Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
        {
            ["west"] = Ground((0, 0), (0, 24), (16, 24), (16, 0)),
            ["east"] = Ground((16, 0), (16, 24), (24, 24), (24, 0)),
        });
        (DotRecastNavigator both, DotRecastNavigator alone) = (new(regions["west"]), new(new NavigationMeshSettings()));
        int walker = both.AddAgentType(Walker);
        alone.AddAgentType(Walker);
        for (int round = 0; round < 3; round++)
        {
            Task making = Task.Run(regions["east"].MakeReady);
            while (!making.IsCompleted)
            {
                Assert.IsTrue(both.CanStand(walker, new(West), 0));
            }

            // Detour writes into the ground of a navigator how it joins its neighbours, so the two cannot have the same.
            both.Add(regions["east"]);
            alone.Add(regions["east"]);
            AssertStraight(both, walker, new(22, 0, 2), new(22, 0, 22));
            AssertStraight(both, walker, new(22, 0, 22), new(22, 0, 2));
            AssertStraight(both, walker, West, new(22, 0, 11));
            AssertStraight(alone, walker, new(18, 0, 3), new(22, 0, 22));
            Assert.IsFalse(alone.TryLocate(walker, new(West), out _));
            both.Remove("east");
            alone.Remove("east");
        }
    }

    [TestMethod]
    public void ARegionThatWasOnlyBegunIsGivenUpWithoutHarmToOneThatSharesItsTiles()
    {
        Dictionary<string, NavigationMesh> regions = ReadBack(BuildAngled());
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        int walker = navigator.AddAgentType(Walker);
        while (!navigator.AddAhead(regions["west"], 2))
        {
        }
        navigator.Add(regions["east"]);
        // To a tile that was placed from the west.
        (NavigationPlace from, NavigationPlace to) = (new(East), new(new(14, 0, 9)));
        Assert.IsTrue(navigator.CanReach(walker, from, to, 0));
        Assert.IsFalse(navigator.TryLocate(walker, new(new(11, 0, 12)), out _));

        Assert.IsTrue(navigator.Remove("west"));

        Assert.IsTrue(navigator.CanReach(walker, from, to, 0));
        Assert.AreSequenceEqual(["east"], navigator.Pieces);
    }

    // Ground with holes in four regions that meet at angles, with doors and boxes. What is kept from one change to the next must not show.
    [TestMethod]
    public void WhatCanBeReachedDoesNotDependOnTheChangesBefore()
    {
        Random random = new(1);
        Dictionary<ulong, NavigationObstacle> doors = Enumerable.Range(0, 12).ToDictionary(static key => (ulong)key, _ => Box());
        string[] names = ["a", "b", "c", "d"];
        Dictionary<string, NavigationMesh> regions = ReadBack(names.ToDictionary(static name => name, name => Patches(Array.IndexOf(names, name))));
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        int[] walkers = AddWalkers(navigator);
        HashSet<ulong> closed = [];
        Dictionary<ulong, NavigationObstacle> boxes = [];
        int reached = 0, asked = 0;
        for (int step = 0; step < 150; step++)
        {
            string name = names[random.Next(names.Length)];
            ulong key = (ulong)random.Next(doors.Count);
            switch (random.Next(6))
            {
                case 0 when navigator.Pieces.Contains(name) || random.Next(6) == 0:
                    navigator.Remove(name);
                    break;
                case 4 or 5 when navigator.Pieces.Contains(name):
                    break;
                case 0 or 4 when random.Next(3) > 0:
                    (long revision, long additions) = (navigator.Revision, navigator.Additions);
                    navigator.AddAhead(regions[name], 1 + random.Next(6));
                    Assert.AreEqual((revision, additions), (navigator.Revision, navigator.Additions));
                    break;
                case 0 or 4 or 5:
                    navigator.Add(regions[name]);
                    break;
                case 1 or 2:
                    navigator.SetClosed(key, closed.Add(key) || !closed.Remove(key));
                    break;
                case 3 when boxes.Remove(key):
                    navigator.RemoveObstacle(100 + key);
                    break;
                case 3:
                    navigator.SetObstacle(100 + key, boxes[key] = Box());
                    break;
            }
            DotRecastNavigator fresh = new(new NavigationMeshSettings());
            AddWalkers(fresh);
            foreach (string piece in navigator.Pieces)
            {
                fresh.Add(regions[piece]);
            }
            foreach (ulong door in closed)
            {
                fresh.SetClosed(door, true);
            }
            foreach ((ulong box, NavigationObstacle obstacle) in boxes)
            {
                fresh.SetObstacle(100 + box, obstacle);
            }
            for (int pair = 0; pair < 40; pair++)
            {
                (NavigationPlace from, NavigationPlace to) = (new(Point()), new(Point()));
                int walker = walkers[pair % walkers.Length];
                Assert.AreEqual(fresh.IsLoaded(from.Position), navigator.IsLoaded(from.Position), $"step {step}, {from}");
                Assert.AreEqual(fresh.CanStand(walker, from, 0), navigator.CanStand(walker, from, 0), $"step {step}, walker {walker} at {from}");
                Assert.AreEqual(0, Vector3.Distance(fresh.MoveAlong(walker, from, to.Position).Position, navigator.MoveAlong(walker, from, to.Position).Position), 0.01f, $"step {step}, walker {walker} from {from} along to {to}");
                bool canReach = fresh.CanReach(walker, from, to, 0);
                Assert.AreEqual(canReach, navigator.CanReach(walker, from, to, 0), $"step {step}, walker {walker} from {from} to {to}");
                (reached, asked) = (reached + (canReach ? 1 : 0), asked + 1);
            }
        }
        Assert.IsInRange(asked / 20, asked * 19 / 20, reached, "both answers have to occur");

        Vector3 Point() => new(random.NextSingle() * 48, 0, random.NextSingle() * 48);

        NavigationObstacle Box() => new(Point() with { Y = 1 }, new(0.5f, 2, 4 + (random.NextSingle() * 12)), random.NextSingle() * 3);

        static int[] AddWalkers(DotRecastNavigator navigator) =>
            [.. ((uint[])[1, 2, 3]).Select(layers => navigator.AddAgentType(Walker with { StandingLayers = layers, PathLayers = layers }))];

        NavigationGeometry Patches(int region)
        {
            List<NavigationGeometry> patches = [];
            for (int z = 0; z < 12; z++)
            {
                for (int x = 0; x < 12; x++)
                {
                    // The borders are at an angle to the tiles.
                    int owner = (x + (z / 3) < 7 ? 0 : 1) + (z - (x / 4) < 5 ? 0 : 2);
                    int kind = random.Next(8);
                    if (owner == region && kind > 0)
                    {
                        uint layers = kind == 1 ? 2u : kind == 2 ? 1u : 3u;
                        patches.Add(Ground((x * 4, z * 4), (x * 4, (z + 1) * 4), ((x + 1) * 4, (z + 1) * 4), ((x + 1) * 4, z * 4)) with { TriangleLayers = [layers, layers] });
                    }
                }
            }
            return Join([.. patches]) with { PreparedObstacles = doors };
        }
    }

    [TestMethod]
    public void ABoxThatGoesWhileARegionIsComingLeavesNothingOnItsGround()
    {
        Dictionary<string, NavigationMesh> regions = ReadBack(BuildAngled());
        DotRecastNavigator navigator = new(regions["east"]);
        int walker = navigator.AddAgentType(Walker);
        // On the ground of the one that comes, in a tile of both.
        NavigationPlace place = new(new(11, 0, 12));
        navigator.AddAhead(regions["west"], int.MaxValue);
        navigator.SetObstacle(1, new(place.Position with { Y = 1 }, new(1, 2, 1), 0));

        navigator.Remove("east");
        navigator.RemoveObstacle(1);
        navigator.Add(regions["west"]);

        Assert.IsTrue(navigator.CanStand(walker, place, 0));
    }

    [TestMethod]
    public void RegionsThatWereNotBuiltTogetherAreRefusedInOneTile()
    {
        NavigationMesh west = ReadBack(BuildAngled())["west"];
        NavigationMesh other = ReadBack(new Dictionary<string, NavigationGeometry> { ["alone"] = Ground((0, 0), (0, 8), (16, 8), (16, 0)) })["alone"];
        DotRecastNavigator navigator = new(west);

        Assert.ThrowsExactly<ArgumentException>(() => navigator.Add(other));
    }

    // Straight on open ground, so that neither a gap nor an edge is where the regions meet.
    private static void AssertStraight(DotRecastNavigator navigator, int walker, Vector3 from, Vector3 to)
    {
        List<NavigationPlace> corners = [];
        Assert.AreEqual(PathStatus.Found, navigator.FindPath(new PathRequest { AgentType = walker, Start = new(from), Goals = [new(to)] }, corners).Status);
        // Detour chooses among polygons and not among ways, so that a path can bend a little on open ground, and more polygons meet at a border.
        float length = corners.Zip(corners.Skip(1), static (one, next) => Vector3.Distance(one.Position, next.Position)).Sum();
        Assert.AreEqual(Vector3.Distance(from, to), length, Vector3.Distance(from, to) * 0.05f, string.Join(' ', corners.Select(static corner => corner.Position)));
        Assert.IsTrue(navigator.IsClear(walker, [new(from), new(to)]));
        // The mesh lies up to a cell above the ground.
        Assert.AreEqual(0, Vector3.Distance(to, navigator.MoveAlong(walker, new(from), to).Position with { Y = to.Y }), 0.01f);
    }

    [TestMethod]
    public void TheSurfaceOfARegionIsItsOwnGroundAndEndsWhereNoGroundIs()
    {
        Dictionary<string, NavigationMesh> regions = ReadBack(BuildAngled());
        foreach ((string region, float width) in (ReadOnlySpan<(string, float)>)[("west", 12.5f), ("east", 11.5f)])
        {
            GroundSurface surface = regions[region].GetSurface();
            float area = 0;
            for (int first = 0; first < surface.Triangles.Count; first += 3)
            {
                (Vector3 a, Vector3 b, Vector3 c) = (surface.Vertices[surface.Triangles[first]], surface.Vertices[surface.Triangles[first + 1]], surface.Vertices[surface.Triangles[first + 2]]);
                area += Vector3.Cross(b - a, c - a).Length() / 2;
            }
            // The rim is as wide as a walker's radius, up to a cell more, on all sides but that of the other region.
            Assert.IsInRange((width - 0.7f) * (24 - 1.4f), (width - 0.4f) * (24 - 0.8f), area, region);
            float length = 0;
            for (int first = 0; first < surface.Borders.Count; first += 2)
            {
                (Vector3 start, Vector3 end) = (surface.Vertices[surface.Borders[first]], surface.Vertices[surface.Borders[first + 1]]);
                Vector3 middle = (start + end) / 2;
                Assert.IsTrue(middle.X is < 1 or > 23 || middle.Z is < 1 or > 23, $"{region}: ground goes on at {middle}");
                length += Vector3.Distance(start, end);
            }
            Assert.AreEqual((2 * width) + 24, length, 3, region);
        }
    }

    private static Dictionary<string, NavigationGeometry> BuildAngled() => new()
    {
        ["west"] = Ground((0, 0), (0, 24), (15, 24), (10, 0)),
        ["east"] = Ground((10, 0), (15, 24), (24, 24), (24, 0)),
    };

    // The terrace lies 1.5 m above a corner of the cellar, and the yard beside both, in the same tiles. A door in the cellar would close the terrace above it.
    [TestMethod]
    public void RegionsThatAreApartHaveTheirOwnGroundInATileAndThatOfAThirdFitsWhicheverIsThere()
    {
        const ulong Door = 7;
        Dictionary<string, NavigationGeometry> geometry = new()
        {
            ["cellar"] = Ground((0, 0), (0, 12), (16, 12), (16, 0)) with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [Door] = new(new(12, 1, 4), new(3, 2, 0.5f), 0) } },
            ["terrace"] = Quad(new(8, 1.5f, 0), new(8, 1.5f, 12), new(24, 1.5f, 12), new(24, 1.5f, 0)),
            ["yard"] = Ground((0, 12), (0, 24), (32, 24), (32, 12)),
        };
        Dictionary<string, NavigationMesh> regions = ReadBack(geometry, apart: [("terrace", "cellar")]);
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        int walker = navigator.AddAgentType(Walker);
        navigator.SetClosed(Door, true);

        navigator.Add(regions["yard"]);
        AssertSameAsWithout("cellar", "terrace");
        navigator.Add(regions["cellar"]);
        AssertSameAsWithout("terrace");
        Assert.IsTrue(navigator.CanReach(walker, new(new(12, 0, 8)), new(new(20, 0, 16)), 0));
        Assert.ThrowsExactly<ArgumentException>(() => navigator.Add(regions["terrace"]));
        navigator.Remove("cellar");
        AssertSameAsWithout("cellar", "terrace");
        navigator.Add(regions["terrace"]);
        AssertSameAsWithout("cellar");
        navigator.Remove("terrace");
        navigator.Add(regions["cellar"]);
        AssertSameAsWithout("terrace");

        void AssertSameAsWithout(params string[] away)
        {
            DotRecastNavigator alone = new(new NavigationMeshSettings());
            alone.AddAgentType(Walker);
            alone.SetClosed(Door, true);
            foreach (NavigationMesh mesh in NavigationMesh.BuildRegions(geometry.Where(region => !away.Contains(region.Key)).ToDictionary(), new NavigationMeshSettings()))
            {
                alone.Add(mesh);
            }
            for (float x = 0.25f; x < 32; x += 0.5f)
            {
                for (float z = 0.25f; z < 24; z += 0.5f)
                {
                    foreach (float y in (float[])[0, 1.5f])
                    {
                        // At the border the ground goes to one of the two, and that of a region that is away ends without a walker's radius.
                        if (Math.Abs(z - 12) > 1)
                        {
                            Vector3 at = new(x, y, z);
                            Assert.AreEqual(alone.CanStand(walker, new(at), 0), navigator.CanStand(walker, new(at), 0), $"{at} without {string.Join(' ', away)}");
                        }
                    }
                }
            }
        }
    }

    // The terrace is apart from the cellar alone, so the yard has one door more in their tile, and numbers them otherwise.
    [TestMethod]
    public void ADoorClosesInASharedTileWhoseGroundWasPlacedByARegionThatHasJustGone()
    {
        const ulong OnTerrace = 7, InYard = 8;
        Dictionary<string, NavigationMesh> regions = ReadBack(new Dictionary<string, NavigationGeometry>
        {
            ["cellar"] = Ground((0, 0), (0, 12), (16, 12), (16, 0)),
            ["terrace"] = Quad(new(0, 4, 0), new(0, 4, 12), new(16, 4, 12), new(16, 4, 0)) with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [OnTerrace] = new(new(4, 5, 10), new(3, 2, 0.5f), 0) } },
            ["yard"] = Ground((0, 12), (0, 24), (32, 24), (32, 12)) with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [InYard] = new(new(4, 1, 12), new(3, 2, 0.5f), 0) } },
        }, apart: [("terrace", "cellar")]);
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        int walker = navigator.AddAgentType(Walker);
        navigator.Add(regions["yard"]);
        navigator.Add(regions["cellar"]);
        navigator.Remove("yard");

        navigator.SetClosed(InYard, true);

        Assert.IsFalse(navigator.CanStand(walker, new(new(4, 0, 11)), 0) && navigator.CanStand(walker, new(new(4, 0, 11.6f)), 0));
        Assert.IsTrue(navigator.CanStand(walker, new(new(4, 0, 4)), 0));
    }

    private static Dictionary<string, NavigationMesh> ReadBack(
        Dictionary<string, NavigationGeometry> regions, NavigationMeshSettings? settings = null, params (string One, string Other)[] apart)
    {
        using MemoryStream file = new();
        NavigationMesh.SaveRegions(file, NavigationMesh.BuildRegions(regions, settings ?? new NavigationMeshSettings(), apart));
        return regions.Keys.ToDictionary(static region => region, region =>
        {
            file.Position = 0;
            return NavigationMesh.LoadRegion(file, region);
        });
    }

    private static NavigationGeometry Ground(params (float X, float Z)[] corners) =>
        Quad(new(corners[0].X, 0, corners[0].Z), new(corners[1].X, 0, corners[1].Z), new(corners[2].X, 0, corners[2].Z), new(corners[3].X, 0, corners[3].Z));

    private static NavigationGeometry Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
        new() { Vertices = [a, b, c, d], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] };

    private static NavigationGeometry Join(params NavigationGeometry[] parts) => new()
    {
        Vertices = [.. parts.SelectMany(static part => part.Vertices)],
        Triangles = [.. parts.SelectMany(static (part, index) => part.Triangles.Select(corner => corner + (index * 4)))],
        TriangleLayers = [.. parts.SelectMany(static part => part.TriangleLayers)],
    };
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast.Tests;

/// <summary>Decks of 3 m by 3 m beside a landing that ends at 4 m on the X axis, with nothing below them.</summary>
[TestClass]
public sealed class NavigationStopTests
{
    private const float Gap = 0.1f;
    private const float DeckMiddle = 4 + Gap + 1.5f;

    private static readonly NavigationAgentType Walker = new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };

    [TestMethod]
    public void OfTwoStopsSideBySideOnlyTheOpenOneIsWalkedOn()
    {
        using MemoryStream file = new();
        Build(new() { [1] = Stop("one", new(DeckMiddle, 0.3f, 0)), [2] = Stop("other", new(DeckMiddle, 0.3f, 3.3f)) }).Save(file);
        file.Position = 0;
        DotRecastNavigator navigator = new(NavigationMesh.Load(file));
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace landing = new(new(0, 0, 0));
        NavigationPlace one = new(new(DeckMiddle, 0.3f, 0));
        NavigationPlace other = new(new(DeckMiddle, 0.3f, 3.3f));
        Assert.IsFalse(navigator.CanReach(walker, landing, one, 0.1f), "a stop is closed at first");
        Assert.IsTrue(navigator.CanStand(walker, new(new(3.5f, 0, 0)), 0.1f), "the landing goes on up to a walker's radius from the edge");

        navigator.SetClosed(1, false);

        Assert.IsTrue(navigator.CanReach(walker, landing, one, 0.1f));
        Assert.IsTrue(navigator.CanReach(walker, one, landing, 0.1f));
        Assert.IsFalse(navigator.CanReach(walker, landing, other, 0.1f));
        Assert.IsFalse(navigator.CanReach(walker, one, other, 0.1f));
        for (float z = 1.6f; z < 5; z += 0.1f)
        {
            Assert.IsFalse(navigator.CanStand(walker, new(new(DeckMiddle, 0.3f, z)), 0), $"at {z}");
        }

        navigator.SetClosed(1, true);
        Assert.IsFalse(navigator.CanReach(walker, landing, one, 0.1f));
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(-0.3f, DisplayName = "A small step lower")]
    [DataRow(-2.5f, DisplayName = "A storey lower")]
    public void OfTwoFloorsThatTakeTurnsAtOnePlaceTheOneThatIsThereIsWalkedOn(float height)
    {
        // The broken one is a frame of 1.5 m around a hole of 3 m.
        NavigationStop whole = Stop("whole", new(7, 0, 0), width: 6) with { HasRim = false };
        NavigationStop broken = whole with
        {
            Name = "broken",
            Position = whole.Position with { Y = height },
            Joins = height > -1,
            Vertices = [new(-3, 0, -3), new(-3, 0, 3), new(3, 0, 3), new(3, 0, -3), new(-1.5f, 0, -1.5f), new(-1.5f, 0, 1.5f), new(1.5f, 0, 1.5f), new(1.5f, 0, -1.5f)],
            Triangles = [0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7],
        };
        using MemoryStream file = new();
        NavigationMesh mesh = Build(new() { [1] = whole, [2] = broken });
        Assert.IsEmpty(mesh.UnjoinedStops);
        mesh.Save(file);
        file.Position = 0;
        DotRecastNavigator navigator = new(NavigationMesh.Load(file));
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace landing = new(new(0, 0, 0));
        Vector3 hole = whole.Position;
        Vector3 end = whole.Position + new Vector3(2.2f, 0, 0);
        AssertOpen(isWhole: false, isBroken: false);
        foreach ((bool isWhole, bool isBroken) in ((bool, bool)[])[(true, false), (false, false), (false, true), (true, true), (true, false), (false, true), (false, false)])
        {
            navigator.SetClosed(1, !isWhole);
            navigator.SetClosed(2, !isBroken);
            AssertOpen(isWhole, isBroken);
        }

        void AssertOpen(bool isWhole, bool isBroken)
        {
            string now = $"whole {isWhole}, broken {isBroken}";
            bool isStorey = height < -1;
            Assert.AreEqual(isWhole, navigator.CanReach(walker, landing, new(hole), 0.1f), now);
            Assert.AreEqual(isWhole || (isBroken && !isStorey), navigator.CanReach(walker, landing, new(end), 0.1f), now);
            Assert.AreEqual(isBroken || (isWhole && !isStorey), navigator.CanStand(walker, new(end with { Y = height }), 0), now);
            Assert.AreEqual(isWhole || (isBroken && !isStorey), navigator.CanStand(walker, new(new(3.8f, 0, 0)), 0), $"the edge of the landing, {now}");
            Assert.IsTrue(navigator.CanStand(walker, new(new(3.4f, 0, 0)), 0), now);
        }
    }

    [TestMethod]
    [DataRow(1, 0f)]
    [DataRow(1, 0.05f, DisplayName = "With the middle of a cell in the gap before the floor")]
    [DataRow(2, 0f, DisplayName = "Two such places that overlap")]
    public void AWayLeadsAcrossWhereAFloorIsAndTheDeckOfAPlatformIsAway(int places, float cellsBegin)
    {
        const float Width = 6;
        const float Overlap = 1;
        Dictionary<ulong, NavigationStop> stops = [];
        for (int place = 0; place < places; place++)
        {
            NavigationStop deck = Stop($"deck {place}", new(4 + (Width / 2) + (place * (Width - Overlap)), -0.1f, 0), Width) with { GivesWayToFloor = true };
            stops.Add((ulong)(2 * place), deck);
            stops.Add((ulong)(2 * place) + 1, deck with { Name = $"floor {place}", HasRim = false, Position = deck.Position + new Vector3(0.01f, 0.1f, 0), YawRadians = MathF.PI / 2 });
        }
        float end = 4 + (places * (Width - Overlap)) + Overlap;
        NavigationMesh mesh = Build(stops, Landing(-6 - cellsBegin, 10 + cellsBegin), Landing(end));
        Assert.IsEmpty(mesh.UnjoinedStops);
        DotRecastNavigator navigator = new(mesh);
        int walker = navigator.AddAgentType(Walker);
        for (int state = 0; state < 1 << stops.Count; state++)
        {
            foreach (ulong stop in stops.Keys)
            {
                navigator.SetClosed(stop, (state & (1 << (int)stop)) == 0);
            }
            bool[] isOneThere = [.. Enumerable.Range(0, places).Select(place => ((state >> (2 * place)) & 3) != 0)];
            Assert.AreEqual(isOneThere.All(static there => there), navigator.CanReach(walker, new(Vector3.Zero), new(new(end + 2, 0, 0)), 0.1f), $"state {state}");
            Assert.AreEqual(isOneThere[0], navigator.CanStand(walker, new(new(3.8f, 0, 0)), 0), $"the edge of the landing in state {state}");
            Assert.IsFalse(navigator.CanStand(walker, new(new(7, 0, (Width / 2) + 0.15f)), 0), $"beside the floor in state {state}");
        }
    }

    [TestMethod]
    [DataRow(0.1f, 4f)]
    [DataRow(0.1f, 4.05f)]
    [DataRow(0.02f, 4.03f)]
    public void AThinWalkerGetsOntoAFloorWhereTheRimOfADeckThatIsAwayReachesFurtherThanTheWalker(float radius, float edge)
    {
        NavigationStop floor = Stop("floor", new(edge + 2.5f, 0, 0), width: 5) with { HasRim = false };
        Dictionary<ulong, NavigationStop> stops = new() { [1] = floor, [2] = floor with { Name = "deck", HasRim = true } };
        DotRecastNavigator navigator = new(NavigationMesh.Build(Landing(edge - 8, 8) with { Stops = stops }, new() { AgentRadius = radius }));
        int walker = navigator.AddAgentType(Walker with { Radius = radius });
        NavigationPlace landing = new(new(0, 0, 0));
        NavigationPlace middle = new(floor.Position);

        Assert.IsFalse(navigator.CanStand(walker, middle, 0));
        navigator.SetClosed(1, false);
        Assert.IsTrue(navigator.CanReach(walker, landing, middle, 0.1f));
    }

    [TestMethod]
    public void TheRimOfADeckClosesWithItAlsoWhereItReachesFurtherThanAThinWalker()
    {
        const float Radius = 0.05f;
        DotRecastNavigator navigator = new(NavigationMesh.Build(Landing() with { Stops = new Dictionary<ulong, NavigationStop> { [1] = Stop("deck", new(5.5f, 0, 0)) } }, new() { AgentRadius = Radius }));
        int walker = navigator.AddAgentType(Walker with { Radius = Radius });

        for (float beside = 0; beside < 0.4f; beside += 0.02f)
        {
            Assert.IsFalse(navigator.CanStand(walker, new(new(5.5f, 0, 1.5f + beside)), 0), $"{beside} m beside the deck");
        }
    }

    [TestMethod]
    public void OfThreeStopsThatEndUpTo10CentimetresApartEachLeadsAcrossAlone()
    {
        NavigationStop floor = Stop("floor", new(7, 0, 0), width: 6) with { HasRim = false };
        NavigationMesh mesh = Build(new() { [1] = floor, [2] = Stop("deck", floor.Position, width: 5.9f), [3] = Stop("shorter deck", floor.Position, width: 5.8f) }, Landing(), Landing(10));
        Assert.IsEmpty(mesh.UnjoinedStops);
        DotRecastNavigator navigator = new(mesh);
        int walker = navigator.AddAgentType(Walker);
        for (ulong stop = 1; stop <= 3; stop++)
        {
            navigator.SetClosed(stop, false);
            Assert.IsTrue(navigator.CanReach(walker, new(Vector3.Zero), new(new(12, 0, 0)), 0.1f), $"stop {stop}");
            navigator.SetClosed(stop, true);
            Assert.IsFalse(navigator.CanStand(walker, new(new(3.55f, 0, 0)), 0), $"the edge of the landing once stop {stop} is away");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OfFloorsSideBySideEachLeadsAcrossAloneWhereAWholeFloorCanBeToo(bool hasRim)
    {
        const float Width = 1.2f;
        Dictionary<ulong, NavigationStop> stops = new() { [3] = Stop("whole", new(7, 0, 0), width: 6) with { HasRim = hasRim } };
        for (int plank = 0; plank < 3; plank++)
        {
            stops.Add((ulong)plank, stops[3] with
            {
                Name = $"plank {plank}",
                Position = new(7, 0, (plank - 1) * Width),
                Vertices = [new(-3, 0, -Width / 2), new(-3, 0, Width / 2), new(3, 0, Width / 2), new(3, 0, -Width / 2)],
            });
        }
        DotRecastNavigator navigator = new(Build(stops, Landing(), Landing(10)));
        int walker = navigator.AddAgentType(Walker);
        foreach ((ulong key, NavigationStop stop) in stops)
        {
            navigator.SetClosed(key, false);
            Assert.IsTrue(navigator.CanReach(walker, new(Vector3.Zero), new(new(12, 0, 0)), 0.1f), stop.Name);
            navigator.SetClosed(key, true);
        }
    }

    [TestMethod]
    [DataRow(0f, -8f, 0f, DisplayName = "Along the floor")]
    [DataRow(0f, 0f, -2.2f, DisplayName = "As a valley from one landing to the other")]
    public void AHoleInAFloorStaysClosedWhereASlopeBeginsAtTheHeightOfTheFloor(float near, float far, float middle)
    {
        NavigationStop whole = Stop("whole", new(7, 0, 0), width: 6) with { HasRim = false };
        NavigationStop broken = whole with
        {
            Name = "broken",
            Vertices = [new(-3, 0, -3), new(-3, 0, 3), new(-1.5f, 0, 3), new(-1.5f, 0, -3), new(1.5f, 0, -3), new(1.5f, 0, 3), new(3, 0, 3), new(3, 0, -3)],
            Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
        };
        NavigationGeometry slope = new()
        {
            Vertices = [new(4, near, -10), new(4, far, 3), new(7, far + middle, 3), new(7, near + middle, -10), new(10, far, 3), new(10, near, -10)],
            Triangles = [0, 1, 2, 0, 2, 3, 3, 2, 4, 3, 4, 5],
            TriangleLayers = [1, 1, 1, 1],
        };
        DotRecastNavigator navigator = new(Build(new() { [1] = whole, [2] = broken }, Landing(), Landing(10), slope));
        int walker = navigator.AddAgentType(Walker);
        navigator.SetClosed(2, false);

        Assert.IsTrue(navigator.CanStand(walker, new(new(5, 0, 0)), 0), "the floor beside the hole");
        Assert.IsFalse(navigator.CanStand(walker, new(new(7, 0, 0)), 0), "the hole");
        Assert.IsFalse(navigator.IsClear(walker, [new(new(5, 0, 0)), new(new(9, 0, 0))]));
    }

    [TestMethod]
    public void AFloorThatIsThereLeavesTheEdgeOfAnotherHoleClosed()
    {
        NavigationStop near = Stop("near", new(5.5f, 0, 0)) with { HasRim = false };
        NavigationStop far = near with { Name = "far", Position = new(5.5f, 0, 3) };
        DotRecastNavigator navigator = new(Build(new() { [1] = near, [2] = near with { Name = "near, broken" }, [3] = far, [4] = far with { Name = "far, broken" } }));
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace between = new(new(3.8f, 0, 1.5f));

        navigator.SetClosed(3, false);
        Assert.IsFalse(navigator.CanStand(walker, between, 0), "no floor is at the near place");
        navigator.SetClosed(2, false);
        Assert.IsTrue(navigator.CanStand(walker, between, 0));
    }

    [TestMethod]
    public void ThreeFloorsTakeTurnsAtEachOfThreePlacesInOneTile()
    {
        // The second covers the near two thirds of the place, and the third the far ones.
        float[] places = [-3.6f, 0, 3.6f];
        (float Near, float Far)[] floors = [(-1.5f, 1.5f), (-1.5f, 0.5f), (-0.5f, 1.5f)];
        Dictionary<ulong, NavigationStop> stops = [];
        foreach (float z in places)
        {
            foreach ((float near, float far) in floors)
            {
                stops.Add((ulong)stops.Count, new()
                {
                    Name = $"floor {stops.Count}",
                    HasRim = false,
                    Position = new(5.5f, 0, z),
                    Vertices = [new(-1.5f, 0, near), new(-1.5f, 0, far), new(1.5f, 0, far), new(1.5f, 0, near)],
                    Triangles = [0, 1, 2, 0, 2, 3],
                });
            }
        }
        DotRecastNavigator navigator = new(Build(stops));
        int walker = navigator.AddAgentType(Walker);
        for (int state = 0; state < 64; state++)
        {
            int[] there = [state % 4, state / 4 % 4, state / 16];
            for (int stop = 0; stop < stops.Count; stop++)
            {
                navigator.SetClosed((ulong)stop, there[stop / 3] != stop % 3);
            }
            for (int place = 0; place < places.Length; place++)
            {
                string now = $"floor {there[place]} of place {place} in state {state}";
                Assert.AreEqual(there[place] is 0 or 1, navigator.CanReach(walker, new(Vector3.Zero), new(new(5.5f, 0, places[place] - 1)), 0.1f), now);
                Assert.AreEqual(there[place] is 0 or 2, navigator.CanReach(walker, new(Vector3.Zero), new(new(5.5f, 0, places[place] + 1)), 0.1f), now);
            }
        }
    }

    [TestMethod]
    [DataRow(-3.1f, 3, null, DisplayName = "The broken one reaches onto the landing")]
    [DataRow(-2.9f, 1, "broken", DisplayName = "The broken one ends before the landing")]
    public void OfTwoFloorsThatEndAtDifferentEdgesTheOneThatNobodyStepsOntoIsNamed(float edge, float side, string? unjoined)
    {
        NavigationStop whole = Stop("whole", new(7, 0, 0), width: 6) with { HasRim = false };
        NavigationStop broken = whole with { Name = "broken", Vertices = [new(edge, 0, -3), new(edge, 0, side), new(3, 0, side), new(3, 0, -3)] };

        NavigationMesh mesh = Build(new() { [1] = whole, [2] = broken });

        Assert.AreSequenceEqual(unjoined is null ? [] : [unjoined], mesh.UnjoinedStops);
        DotRecastNavigator navigator = new(mesh);
        int walker = navigator.AddAgentType(Walker);
        foreach ((ulong key, string name) in ((ulong, string)[])[(1, "whole"), (2, "broken")])
        {
            navigator.SetClosed(key, false);
            Assert.AreEqual(name != unjoined, navigator.CanReach(walker, new(new(0, 0, 0)), new(new(7, 0, -1)), 0.1f), name);
            navigator.SetClosed(key, true);
        }
    }

    [TestMethod]
    public void AStopThatJoinsNothingIsNamedUnlessItIsMeantTo()
    {
        Dictionary<ulong, NavigationStop> stops = new()
        {
            [1] = Stop("joined", new(DeckMiddle, 0.4f, 0)),
            [2] = Stop("too high", new(DeckMiddle, 0.6f, -8)),
            [3] = Stop("too far", new(DeckMiddle + 0.3f, 0, 8)),
            [4] = Stop("in a pit", new(12, -5, 0)) with { Joins = false },
        };

        Assert.AreSequenceEqual(["too far", "too high"], Build(stops).UnjoinedStops);
    }

    [TestMethod]
    [DataRow(0f, 0f)]
    [DataRow(0.05f, 0.5f)]
    public void AWayLeadsAcrossTwoDecksThatTouchOnlyEachOtherWhileBothAreThere(float gap, float yaw)
    {
        NavigationStop one = Stop("one", new(20, 0, 10)) with { YawRadians = yaw };
        NavigationStop other = one with { Name = "other", Position = one.Position + Vector3.Transform(new(3 + gap, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)) };
        DotRecastNavigator navigator = new(Build(new() { [1] = one, [2] = other }));
        int walker = navigator.AddAgentType(Walker);

        navigator.SetClosed(1, false);
        Assert.IsFalse(navigator.CanReach(walker, new(one.Position), new(other.Position), 0.1f));
        navigator.SetClosed(2, false);
        Assert.IsTrue(navigator.CanReach(walker, new(one.Position), new(other.Position), 0.1f));
        Assert.IsTrue(navigator.CanReach(walker, new(other.Position), new(one.Position), 0.1f));
    }

    [TestMethod]
    [DataRow(3, 0, 0)]
    [DataRow(1, -1.3f, -2.7f)]
    public void AStopAboveALandingThatGoesOnUnderItJoinsIt(float width, float x, float z)
    {
        NavigationPlace deck = new(new(x, 0.4f, z));
        NavigationMesh mesh = Build(new() { [1] = Stop("over the landing", deck.Position, width) });
        DotRecastNavigator navigator = new(mesh);
        int walker = navigator.AddAgentType(Walker);
        navigator.SetClosed(1, false);

        Assert.IsTrue(navigator.CanReach(walker, new(new(3.5f, 0, 0)), deck, 0.1f));
        Assert.IsEmpty(mesh.UnjoinedStops);
    }

    [TestMethod]
    [DataRow(0.05f, 0f, null, true)]
    [DataRow(-1f, 0f, null, true, DisplayName = "Under the floor")]
    [DataRow(0f, 2.5f, null, true, DisplayName = "Up to the edge of the floor")]
    [DataRow(0f, 0f, 0.5f, true, DisplayName = "With a step that nobody climbs")]
    [DataRow(0f, 0f, 0.3f, false, DisplayName = "With a step that leads up")]
    [DataRow(0.3f, 0f, null, false, DisplayName = "Above the floor")]
    [DataRow(0f, 3f, null, false, DisplayName = "Partly beside the floor")]
    public void AStopThatGivesWayClosesNoFloorOnWhichItsWholeDeckLies(float height, float x, float? step, bool givesWay)
    {
        NavigationStop stop = Stop("aside", new(x, height, 0)) with { GivesWayToFloor = true };
        if (step is { } up)
        {
            stop = stop with
            {
                Vertices = [.. stop.Vertices, new(0.5f, up, -1.5f), new(0.5f, up, 1.5f), new(1.5f, up, 1.5f), new(1.5f, up, -1.5f)],
                Triangles = [.. stop.Triangles, 4, 5, 6, 4, 6, 7],
            };
        }
        using MemoryStream file = new();
        NavigationMesh mesh = Build(new() { [1] = stop });
        Assert.IsEmpty(mesh.UnjoinedStops);
        mesh.Save(file);
        file.Position = 0;
        DotRecastNavigator navigator = new(NavigationMesh.Load(file));
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace start = new(new(-4, 0, 0));
        NavigationPlace floor = new(new(x, 0, 0));

        Assert.AreEqual(givesWay, navigator.CanReach(walker, start, floor, 0.1f));
        navigator.SetClosed(1, false);
        Assert.IsTrue(navigator.CanReach(walker, start, floor, 0.1f));
        navigator.SetClosed(1, true);
        Assert.AreEqual(givesWay, navigator.IsClear(walker, [start, floor]));
    }

    [TestMethod]
    public void AStopJoinsTheGroundOfAnotherRegionAndIsOpenIfItWasOpenedBeforeItCame()
    {
        IReadOnlyList<NavigationMesh> regions = NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry>
            {
                ["landing"] = Landing(),
                ["shaft"] = Landing(20) with { Stops = new Dictionary<ulong, NavigationStop> { [1] = Stop("lift", new(DeckMiddle, 0, 0)) } },
            },
            new NavigationMeshSettings());
        Assert.IsEmpty(regions.SelectMany(static region => region.UnjoinedStops));
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        int walker = navigator.AddAgentType(Walker);
        navigator.SetClosed(1, false);
        foreach (NavigationMesh region in regions)
        {
            navigator.Add(region);
        }

        Assert.IsTrue(navigator.CanReach(walker, new(new(0, 0, 0)), new(new(DeckMiddle, 0, 0)), 0.1f));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Of a region")]
    public void TheGroundOfADeckHasItsHoleItsNotchAndItsStairsAndIsTheSameFromEachStop(bool isRegion)
    {
        NavigationStop low = DeckWithAHole("low", new(20, 0, 0));
        NavigationStop high = low with { Name = "high", Position = new(-20, 7, 3), YawRadians = 1, Terrain = "planks", Joins = false };
        Dictionary<ulong, NavigationStop> stops = new() { [1] = low, [2] = high, [3] = Stop("aside", Vector3.Zero) with { GivesWayToFloor = true } };
        using MemoryStream file = new();
        (isRegion ? NavigationMesh.BuildRegions(new Dictionary<string, NavigationGeometry> { ["shaft"] = Landing() with { Stops = stops } }, new NavigationMeshSettings())[0] : Build(stops)).Save(file);
        file.Position = 0;
        DotRecastNavigator navigator = new(NavigationMesh.Load(file));
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace left = new(new(-2, 0, 0.5f));
        NavigationPlace right = new(new(2, 0, 0.5f));

        Assert.IsNull(navigator.FindDeck(4));
        Assert.IsTrue(MakeDeck(3).CanStand(walker, new(Vector3.Zero), 0), "a stop that lies on floor has a deck too");
        List<NavigationPlace>[] ways = [[], []];
        foreach ((ulong key, NavigationStop stop) in stops.Where(static stop => stop.Key < 3))
        {
            DeckGround found = navigator.FindDeck(key)!.Value;
            Assert.AreEqual((stop.Position, stop.YawRadians), (found.Position, found.YawRadians));
            INavigator deck = MakeDeck(key);
            Assert.IsFalse(deck.IsClear(walker, [left, right]), "the hole is in the way");
            Assert.AreEqual(PathStatus.Found, deck.FindPath(new() { AgentType = walker, Start = left, Goals = [right] }, ways[key - 1]).Status);
            Assert.IsTrue(deck.CanReach(walker, right, new(new(-2, 1.2f, -5.6f)), 0.1f), "the stairs lead up");
            Assert.IsFalse(deck.CanStand(walker, new(new(2, 0, 2)), 0), "the notch");
            Assert.IsFalse(deck.CanStand(walker, new(new(-2.8f, 0, 0)), 0), "the edge");
        }
        Assert.IsGreaterThan(2, ways[0].Count);
        Assert.AreSequenceEqual(ways[0], ways[1]);

        INavigator MakeDeck(ulong key) => navigator.MakeDeck(navigator.FindDeck(key)!.Value.Shape)!;
    }

    [TestMethod]
    public void AtAStopNobodyStandsInTheHoleOrTheNotchOfTheDeck()
    {
        NavigationStop deck = DeckWithAHole("lift", new(4 + Gap + 3, 0.2f, 0));
        NavigationMesh mesh = Build(new() { [1] = deck });
        DotRecastNavigator navigator = new(mesh);
        int walker = navigator.AddAgentType(Walker);
        navigator.SetClosed(1, false);

        Assert.IsTrue(navigator.CanReach(walker, new(Vector3.Zero), new(deck.Position + new Vector3(2, 0, 0.5f)), 0.1f), "a way leads around the hole");
        Assert.IsFalse(navigator.CanStand(walker, new(deck.Position), 0), "the hole");
        Assert.IsFalse(navigator.CanStand(walker, new(deck.Position + new Vector3(2, 0, 2)), 0), "the notch");
        Assert.IsEmpty(mesh.UnjoinedStops);
    }

    [TestMethod]
    [DataRow(2f, true)]
    [DataRow(1f, false, DisplayName = "Too small for a walker")]
    public void ASmallDeckHasGroundIfSomebodyCanStandOnIt(float width, bool hasGround)
    {
        DotRecastNavigator navigator = new(Build(new() { [1] = Stop("lift", new(20, 0, 0), width) }));
        int walker = navigator.AddAgentType(Walker);

        DeckGround? deck = navigator.FindDeck(1);
        Assert.AreEqual(hasGround, deck is not null);
        Assert.AreEqual(hasGround, deck is { Shape: var shape } && navigator.MakeDeck(shape)!.CanStand(walker, new(new(0.3f, 0, 0.3f)), 0));
    }

    // 6 m by 6 m with a hole of 2 m in the middle, a corner of 2 m that is missing, and stairs up to a landing of 1.2 m.
    private static NavigationStop DeckWithAHole(string name, Vector3 at)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        Add(-3, -3, 3, -1, 0);
        Add(-3, -1, -1, 1, 0);
        Add(1, -1, 3, 1, 0);
        Add(-3, 1, 1, 3, 0);
        for (int step = 1; step <= 3; step++)
        {
            Add(-3, -3 - (0.4f * step), -1, -3 - (0.4f * (step - 1)), 0.3f * step);
        }
        Add(-3, -6.6f, -1, -4.2f, 1.2f);
        return new() { Name = name, Vertices = vertices, Triangles = triangles, Position = at };

        void Add(float x, float z, float toX, float toZ, float height)
        {
            int first = vertices.Count;
            vertices.AddRange([new(x, height, z), new(x, height, toZ), new(toX, height, toZ), new(toX, height, z)]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
    }

    private static NavigationMesh Build(Dictionary<ulong, NavigationStop> stops) =>
        NavigationMesh.Build(Landing() with { Stops = stops }, new NavigationMeshSettings());

    private static NavigationMesh Build(Dictionary<ulong, NavigationStop> stops, params NavigationGeometry[] grounds)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        foreach (NavigationGeometry ground in grounds)
        {
            triangles.AddRange(ground.Triangles.Select(corner => corner + vertices.Count).ToArray());
            vertices.AddRange(ground.Vertices);
        }
        return NavigationMesh.Build(
            new() { Vertices = vertices, Triangles = triangles, TriangleLayers = [.. grounds.SelectMany(static ground => ground.TriangleLayers)], Stops = stops },
            new NavigationMeshSettings());
    }

    private static NavigationGeometry Landing(float from = -6, float length = 10) => new()
    {
        Vertices = [new(from, 0, -12), new(from, 0, 12), new(from + length, 0, 12), new(from + length, 0, -12)],
        Triangles = [0, 1, 2, 0, 2, 3],
        TriangleLayers = [1, 1],
    };

    private static NavigationStop Stop(string name, Vector3 at, float width = 3) => new()
    {
        Name = name,
        Vertices = [new(-width / 2, 0, -width / 2), new(-width / 2, 0, width / 2), new(width / 2, 0, width / 2), new(width / 2, 0, -width / 2)],
        Triangles = [0, 1, 2, 0, 2, 3],
        Position = at,
    };
}

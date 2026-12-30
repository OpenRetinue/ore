// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using System.Text;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Regions;

[TestClass]
public sealed class WorldRegionsTests : IDisposable
{
    private const string Plate = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";

    private static readonly Vector3 InHall = new(4, 0, 4);
    private static readonly Vector3 InField = new(20, 0, 4);
    private static readonly Vector3 FarInField = new(28, 0, 4);

    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/west.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8], "links": [{ "to": "field", "at": [16, 0, 4] }] }]""",
        ["pieces/east.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [32, 6, 8] }]""",
        ["levels/west.json"] = $$"""[{ "id": "bench", {{Plate}}, "at": [2, 0, 2] }]""",
        ["levels/east.json"] = $$"""[{ "id": "well", {{Plate}}, "at": [24, 0, 4] }]""",
        ["entities/all.json"] = """[{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 } }, { "id": "coin", "isItem": true }]""",
    };

    private World _world = null!;
    private WorldRegions _regions = null!;
    private RuleSchema _schema = null!;
    private RegionMap _map = null!;
    private Levels _levels = null!;
    private Life _life = null!;
    private FactNames _facts = null!;
    private Spawners _spawners = null!;
    private EntityDefinitions _entities = null!;
    private bool _isFailing;
    private readonly List<RuleError> _errors = [];

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Unknown : RuleParameters;

    private sealed record Frail : RuleParameters;

    private sealed class FrailRule(Func<bool> isFailing) : Rule<Frail>
    {
        private readonly Func<bool> _isFailing = isFailing;

        protected internal override bool IsLasting(Frail parameters) => true;

        protected internal override Lifetime? GetLifetime(Frail parameters) =>
            _isFailing() ? throw new InvalidOperationException("The game does not know.") : Lifetime.UntilRemoved;
    }

    [TestMethod]
    public void WhatIsLeftBehindSleepsAndGoesAndIsMadeAgainOnReturn()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(2), Away = static (_, _) => new DepartureDelay(10) });
        _regions.SetSource("party", InHall);
        Run(2);
        Assert.AreEqual((true, false), (Find("bench", out EntityId bench), Find("well", out _)));
        Assert.AreSequenceEqual(["west"], _regions.WantedRegions);
        HashSet<string> wanted = ["east"];
        _regions.FillWantedRegions(wanted);
        Assert.AreEqual(0, Allocations.During(() => _regions.FillWantedRegions(wanted)));
        Assert.AreSequenceEqual(["west"], wanted);

        _regions.SetSource("party", FarInField);
        Run(2);
        Assert.IsTrue(Find("well", out _));
        Assert.IsTrue(_world.View.IsAway(bench));
        Run(10 * 10);
        Assert.AreEqual((false, false), (_world.Exists(bench), _regions.IsLoaded("west")));

        _regions.SetSource("party", InHall);
        Run(2);
        Assert.IsTrue(Find("bench", out EntityId again));
        Assert.IsFalse(_world.View.IsAway(again));
    }

    [TestMethod]
    public void AskingWhetherAPlaceIsReadyMakesNoGarbageAlsoIfNothingIsPlacedThere()
    {
        _files["levels/west.json"] = "[]";
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(2) });
        _regions.SetSource("party", InHall);
        Run(2);

        Assert.IsTrue(_regions.IsReadyAt(InHall, "west"));
        Assert.AreEqual(0, Allocations.During(() => _regions.IsReadyAt(InHall, "west")));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoIsTransientIsInNoRecordOfARegionAlsoWithAName(bool isTransient)
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(2) });
        _regions.SetSource("party", InHall);
        Run(2);
        _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(InHall)) with { Name = new("actor"), Rules = isTransient ? [new Transient()] : [] });
        Run(2);

        Assert.AreEqual(!isTransient, Encoding.UTF8.GetString(WorldRecord.Take(_world, []).ToJson()).Contains("actor", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AddingAKnownSourceAndASteadyUpdateAllocateNothing()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(2) });
        EntityId walker = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall) });
        _regions.SetSource("party", InHall);
        _regions.AddSource(walker);
        Run(3);

        Assert.AreEqual(0, Allocations.WhenWarm(() => _regions.AddSource(walker)));
        Assert.AreEqual(0, Allocations.WhenWarm(_regions.Update));
    }

    [TestMethod]
    public void ARegionIsLetGoOnceTheSourceThatKeptItIsGone()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(2) });
        _regions.SetSource("party", InHall);
        EntityId walker = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(FarInField) });
        Run(1);
        _regions.AddSource(walker);
        Run(2);
        List<EntityId> keeping = [];
        List<string> places = [];
        _regions.FindSourcesKeeping("east", keeping, places);
        Assert.AreEqual((true, true), (_regions.GetStatus("east").IsKept, _regions.IsLoaded("east")));
        Assert.AreSequenceEqual([walker], keeping);
        Assert.IsEmpty(places);

        _world.Remove(walker);
        Run(10 * 10);
        Assert.IsFalse(_regions.IsLoaded("east"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARuleKeepsItsOwnerOrAPlaceAwakeUntilItEndsAlsoAfterALoad(bool isPlace)
    {
        RegionOptions options = new() { Awake = ReachShape.Round(5), Regions = Reach(2) };
        Build(options);
        _regions.SetSource("party", InHall);
        EntityId walker = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(FarInField) });
        EntityId keeper = _world.Attach(new Attach(isPlace ? _world.Entity : walker, new KeepsAwake { At = isPlace ? FarInField : null }));
        Assert.IsFalse(WorldRegions.IsReadyAround(_world.View, keeper));
        Run(5);
        Assert.AreEqual((true, true, false), (WorldRegions.IsReadyAround(_world.View, keeper), Find("well", out EntityId well), _world.View.IsAway(well)));
        Assert.IsFalse(_world.View.IsAway(walker));
        Assert.AreEqual(0, Allocations.WhenWarm(_regions.Update));

        SaveAndLoad(options);
        Run(5);
        Assert.AreEqual((true, false, false), (WorldRegions.IsReadyAround(_world.View, keeper), _world.View.IsAway(well), _world.View.IsAway(walker)));

        _world.End(keeper);
        Run(2);
        Assert.AreEqual((true, true), (_world.View.IsAway(well), _world.View.IsAway(walker)));
        Run(10 * 10);
        Assert.IsFalse(_regions.IsLoaded("east"));
    }

    [TestMethod]
    public void WhatLeftIsMadeAgainWhenSomebodyComesBackWhileItsRegionStaysLoaded()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(1) });
        _regions.SetSource("party", InHall);
        Run(2);
        _regions.SetSource("party", InField);
        Run(3 * 10);
        Assert.AreEqual((false, true), (Find("bench", out _), _regions.IsLoaded("west")));

        _regions.SetSource("party", InHall);
        Run(1);

        Assert.IsTrue(Find("bench", out EntityId bench) && !_world.View.IsAway(bench));
    }

    [TestMethod]
    public void WhatSeveralSourcesComeBackToIsMadeOnce()
    {
        int made = 0;
        Build(new RegionOptions
        {
            Awake = ReachShape.Round(3),
            Regions = Reach(8),
            Away = static (_, _) => new DepartureDelay(1),
            Making = (_, thing, one) =>
            {
                made += thing.Id == new DefinitionId("bench") ? 1 : 0;
                return one;
            },
        });
        _regions.SetSource("hero", InHall);
        _regions.SetSource("mage", InHall);
        Run(2);
        _regions.SetSource("hero", InField);
        _regions.SetSource("mage", InField);
        Run(3 * 10);
        Assert.IsFalse(Find("bench", out _));
        int before = made;

        _regions.SetSource("hero", InHall);
        _regions.SetSource("mage", InHall);
        Run(2);

        Assert.AreEqual((before + 1, true), (made, Find("bench", out _)));
    }

    [TestMethod]
    public void WhatIsUsedUpOrRemovedWithoutDyingIsNotMadeAgain()
    {
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8) };
        Build(options);
        _regions.SetSource("party", InHall);
        Run(2);
        Find("bench", out EntityId bench);

        _world.Remove(bench);
        _world.Step();
        _world.Events.Deliver();
        SaveAndLoad(options);
        Run(3);

        Assert.IsFalse(Find("bench", out _));
    }

    [TestMethod]
    public void WhatGoesWithSomebodyWhomTheRegionsRemoveIsMadeAgain()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(1) });
        EntityId wolf = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall + Vector3.UnitX) });
        _world.Create(new NewEntity { Name = new DefinitionId("bench"), Volume = new Volume(VolumeShape.Sphere(1), wolf) });
        _regions.SetSource("party", InHall);
        Run(2);
        _regions.SetSource("party", FarInField);
        Run(3 * 10);
        Assert.AreEqual((false, false), (_world.View.Exists(wolf), Find("bench", out _)));

        _regions.SetSource("party", InHall);
        Run(2);

        Assert.IsTrue(Find("bench", out _));
    }

    [TestMethod]
    public void WhatRespawnsIsMadeAgainOnlyOnceNobodyWasNear()
    {
        _files["levels/west.json"] = $$"""[{ "id": "bench", {{Plate}}, "at": [2, 0, 2], "respawns": true }]""";
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8) };
        Build(options);
        _regions.SetSource("party", InHall);
        Run(2);
        Find("bench", out EntityId bench);
        _world.Remove(bench);
        Run(3);
        SaveAndLoad(options);
        Run(3);
        Assert.IsFalse(Find("bench", out _));

        _regions.SetSource("party", FarInField);
        Run(2);
        SaveAndLoad(options);
        _regions.SetSource("party", InHall);
        Run(2);

        Assert.IsTrue(Find("bench", out _));
    }

    [TestMethod]
    public void WhomTheGameBringsBackElsewhereIsNotRemovedLaterAndSleepsAgain()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(1) });
        EntityId companion = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall) });
        _regions.SetSource("party", FarInField);
        Run(2);
        Assert.IsTrue(_world.View.IsAway(companion));
        _world.Return(companion);
        _world.Step();
        _world.PutBodies([new BodyPlacement(companion, new(FarInField))]);
        Run(3 * 10);
        Assert.IsTrue(_world.View.Exists(companion));

        _regions.SetSource("party", InHall);
        Run(2);

        Assert.IsTrue(_world.View.IsAway(companion));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhomTheGameSendsAwayWhileTheySleepLeavesTheirVolumeAndOnlyTheGameBringsThemBack(bool isLoaded)
    {
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(1) };
        Build(options);
        EntityId companion = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(2, 0, 2)), States = [_life.WithFull()] });
        _regions.SetSource("party", InHall);
        Run(2);
        Assert.IsTrue(Find("bench", out EntityId bench));
        _regions.SetSource("party", FarInField);
        Run(2);
        List<EntityId> inside = [];
        _world.View.FindInside(bench, inside);
        Assert.AreSequenceEqual([companion], inside);
        List<LeftVolumeReason> left = [];
        _world.Events.Listen<LeftVolume>(happened => left.Add(happened.Event.Reason));

        _world.Leave(companion);
        Run(1);

        _world.View.FindInside(bench, inside);
        Assert.AreSequenceEqual([], inside);
        Assert.AreSequenceEqual([LeftVolumeReason.Away], left);
        if (isLoaded)
        {
            SaveAndLoad(options);
        }
        Run(3 * 10);
        _regions.SetSource("party", InHall);
        Run(2);
        Assert.AreEqual((true, true), (_world.Exists(companion), _world.View.IsAway(companion)));

        _world.Return(companion);
        Run(2);
        Assert.IsTrue(Find("bench", out bench));
        _world.View.FindInside(bench, inside);
        Assert.AreSequenceEqual([companion], inside);
        Assert.IsFalse(_world.View.IsAway(companion));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    public void WhoIsPutElsewhereWhileTheySleepWakesWhereTheyAreNow(int stepsLater)
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8) });
        EntityId companion = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(2, 0, 2)) });
        _regions.SetSource("party", InHall);
        Run(2);
        _regions.SetSource("party", FarInField);
        Run(stepsLater);
        _regions.Update();
        _world.PutBodies([new BodyPlacement(companion, new(new(13, 0, 4)))]);
        _world.Step();
        _world.Events.Deliver();

        _regions.SetSource("party", InHall);
        Run(1);
        Assert.IsTrue(_world.View.IsAway(companion));
        _regions.SetSource("party", new(12, 0, 4));
        Run(2);
        Assert.IsFalse(_world.View.IsAway(companion));
    }

    [TestMethod]
    [DataRow("hero")]
    [DataRow("sleeper")]
    [DataRow("ground")]
    public void AnItemThatIsMovedWhileItSleepsStaysAndIsAwakeWhereItsHolderIs(string to)
    {
        _files["levels/west.json"] = """[{ "id": "lost_coin", "what": "coin", "at": [2, 0, 2] }]""";
        // Also in the step in which its time is up.
        for (int wait = 1; wait <= 14; wait++)
        {
            Build(new RegionOptions
            {
                Awake = ReachShape.Round(3),
                Regions = Reach(8),
                Away = static (world, who) => world.IsItem(who) ? new DepartureDelay(1) : DepartureDelay.Never,
            });
            EntityId hero = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(FarInField) });
            EntityId sleeper = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall) });
            _regions.SetSource("party", InHall);
            Run(2);
            Assert.IsTrue(Find("lost_coin", out EntityId coin));
            _regions.SetSource("party", FarInField);
            Run(wait);
            if (!_world.Exists(coin))
            {
                Assert.IsGreaterThan(8, wait);
                break;
            }
            Assert.IsTrue(_world.View.IsAway(coin));

            EntityId holder = to switch { "hero" => hero, "sleeper" => sleeper, _ => default };
            _world.MoveItems(new MoveItems([new ItemMove(coin, default, holder) { Place = holder == default ? new(FarInField) : null }]));
            Run(30);

            Assert.IsTrue(_world.Exists(coin), $"after {wait} steps");
            Assert.AreEqual(holder != default, _world.View.TryGetHolder(coin, out EntityId held));
            Assert.AreEqual((holder, to == "sleeper"), (held, _world.View.IsAway(coin)));
            _regions.Dispose();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoIsMovedOrGivenSomethingInEachStepStillWakesBesideASource(bool isGiven)
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => DepartureDelay.Never });
        EntityId sleeper = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall) });
        EntityId giver = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(FarInField) });
        _regions.SetSource("party", FarInField);
        Run(10);
        Assert.IsTrue(_world.View.IsAway(sleeper));

        _regions.SetSource("party", InHall);
        for (int step = 0; step < 3; step++)
        {
            if (isGiven)
            {
                EntityId coin = _world.Create(new NewEntity { Item = new NewItem(giver) });
                _world.MoveItems(new MoveItems([new ItemMove(coin, giver, sleeper)]));
            }
            else
            {
                _world.PutBodies([new BodyPlacement(sleeper, new(InHall + new Vector3(0.1f * step, 0, 0)))]);
            }
            Run(1);
        }

        Assert.IsFalse(_world.View.IsAway(sleeper));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void WhomTheGameSendsAwayIsNeitherRemovedNorWokenInThatStep(bool isSentAway, bool isSomebodyNear)
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(1) });
        EntityId companion = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall) });
        _regions.SetSource("party", InHall);
        Run(2);
        _regions.SetSource("party", FarInField);
        Run(10);
        Assert.AreEqual((true, true), (_world.Exists(companion), _world.View.IsAway(companion)));

        if (isSentAway)
        {
            _world.Leave(companion);
        }
        if (isSomebodyNear)
        {
            _regions.SetSource("party", InHall);
        }
        Run(3);

        Assert.AreEqual((isSentAway, isSentAway), (_world.Exists(companion), _world.Exists(companion) && _world.View.IsAway(companion)));
    }

    [TestMethod]
    public void WhoCarriesAVolumeSleepsAfterThoseInIt()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8) });
        _regions.SetSource("party", InHall);
        EntityId near = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall + Vector3.UnitX), States = [_life.WithFull()] });
        EntityId bard = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall + (6 * Vector3.UnitX)), States = [_life.WithFull()] });
        _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(6), near) });
        _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(6), bard) });
        List<LeftVolume> left = [];
        _world.Events.Listen<LeftVolume>(happened => left.Add(happened.Event));
        Run(3);
        Assert.AreEqual((false, false), (_world.View.IsAway(near), _world.View.IsAway(bard)));

        // Each is in the volume of the other, and neither may wait for that.
        _regions.SetSource("party", FarInField);
        Run(3);
        Assert.AreEqual((true, true), (_world.View.IsAway(near), _world.View.IsAway(bard)));
        Assert.IsEmpty(left);
        _regions.SetSource("party", InHall);
        Run(3);

        Assert.AreEqual((false, 0), (_world.View.IsAway(near), left.Count));
    }

    [TestMethod]
    public void ALoadedWorldKeepsWhoLeavesInTheSameOrder()
    {
        string Play(bool isLoaded)
        {
            RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8), MostWokenInAStep = 10, Away = static (_, _) => new DepartureDelay(10) };
            Build(options);
            EntityId gone = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(15, 0, 1)) });
            foreach (Vector3 at in (Vector3[])[new(1, 0, 1), new(1, 0, 2), new(8, 0, 4), new(8, 0, 5), new(15, 0, 2)])
            {
                _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(at) });
            }
            _regions.SetSource("party", new(8, 0, 4));
            Run(3);
            _regions.SetSource("scout", new(1, 0, 1));
            Run(3);
            // Somebody asleep who has just gone is still in the storage, and not in the save.
            _world.Remove(gone);
            Run(1);
            if (isLoaded)
            {
                SaveAndLoad(options);
            }
            _regions.RemoveSource("party");
            Run(3);
            return Save();
        }

        string played = Play(isLoaded: false);
        _regions.Dispose();
        Assert.AreEqual(played, Play(isLoaded: true));
    }

    [TestMethod]
    public void ALoadedWorldKeepsWhoLeavesInTheSameOrderAlsoWhenOneWakesAfterAnotherIsRemoved()
    {
        _files["levels/west.json"] = "[]";
        string Play(bool isLoaded)
        {
            RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(10) };
            Build(options);
            List<EntityId> all = [.. new Vector3[] { new(15, 0, 1), new(1, 0, 1), new(1, 0, 2), new(15, 0, 2), new(15, 0, 3) }
                .Select(at => _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(at) }))];
            EntityId hero = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(8, 0, 4)) });
            _regions.AddSource(hero);
            Run(3);
            _world.Remove(all[2]);
            _world.PutBodies([new(hero, new(new Vector3(2, 0, 1)))]);
            Run(1);
            if (isLoaded)
            {
                SaveAndLoad(options);
            }
            Run(3);
            return Save();
        }

        string played = Play(isLoaded: false);
        _regions.Dispose();
        Assert.AreEqual(played, Play(isLoaded: true));
    }

    [TestMethod]
    public void TheGameGivesBackWhatAThingWasWhenItIsMadeAgain()
    {
        Vector3? stood = null;
        Build(new RegionOptions
        {
            Awake = ReachShape.Round(3),
            Regions = Reach(8),
            Away = static (_, _) => new DepartureDelay(1),
            Departing = (world, gone) => stood = world.TryGetName(gone.Who, out DefinitionId name) && name == new DefinitionId("bench") ? world.GetVolume(gone.Who).Position + Vector3.UnitX : stood,
            Making = (_, thing, made) => stood is { } at && thing.Id == new DefinitionId("bench") ? made with { Volume = made.Volume!.Value with { Position = at } } : made,
        });
        _regions.SetSource("party", InHall);
        Run(2);
        _regions.SetSource("party", FarInField);
        Run(3 * 10);
        _regions.SetSource("party", InHall);
        Run(2);

        Assert.IsTrue(Find("bench", out EntityId bench));
        Assert.AreEqual(3, _world.View.GetVolume(bench).Position.X);
    }

    [TestMethod]
    public void WhatSomebodyCarriesStaysWithThemWhileTheyFight()
    {
        (EntityId hero, EntityId wolf) = (default, default);
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8), TargetOf = (_, who) => who == wolf ? hero : default });
        hero = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(FarInField) });
        wolf = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(10, 0, 4)) });
        EntityId aura = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(1), wolf) });
        _regions.AddSource(hero);

        Run(3);

        Assert.AreEqual((false, false), (_world.View.IsAway(wolf), _world.View.IsAway(aura)));
    }

    [TestMethod]
    public void APlacedThingThatMovedCountsWhereItStands()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(2) });
        _regions.SetSource("party", InHall);
        EntityId walker = _world.Create(new NewEntity { Name = new DefinitionId("well"), Body = new(0.4f, 1.8f), Place = new(InHall + Vector3.UnitX) });

        Run(3);

        Assert.AreEqual((false, false), (_world.View.IsAway(walker), _regions.IsLoaded("east")));
    }

    [TestMethod]
    public void WhoFightsSomebodyAwakeStaysAwake()
    {
        bool fights = true;
        Build(new RegionOptions
        {
            Awake = ReachShape.Round(3),
            Regions = Reach(8),
            TargetOf = (world, who) => fights && world.TryGetName(who, out DefinitionId name) && name == new DefinitionId("bench")
                && world.TryFind(new("well"), out EntityId well) ? well : default,
        });
        _regions.SetSource("party", InHall);
        _regions.SetSource("scout", new(24, 0, 4));
        Run(4);
        _regions.SetSource("party", InField);
        Run(2);
        Find("bench", out EntityId bench);
        Assert.IsFalse(_world.View.IsAway(bench));

        fights = false;
        Run(1);

        Assert.IsTrue(_world.View.IsAway(bench));
    }

    // Twelve around the hall, whose numbers do not follow how near they are. Number 7 is the farthest.
    private List<EntityId> PutAPackToSleep(Func<WorldView, EntityId, EntityId> targetOf, List<EntityId> pack)
    {
        Build(new RegionOptions { Awake = ReachShape.Round(4), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(1), TargetOf = targetOf, MostWokenInAStep = 5 });
        _regions.SetSource("party", InHall);
        Run(1);
        for (int wolf = 0; wolf < 12; wolf++)
        {
            (float sin, float cos) = MathF.SinCos(wolf * 2.4f);
            Vector3 at = InHall + (new Vector3(cos, 0, sin) * (1 + (wolf * 5 % 12 * 0.2f)));
            pack.Add(_world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(at) }));
        }
        Run(1);
        _regions.SetSource("party", InField);
        Run(1);
        Assert.IsTrue(pack.All(_world.View.IsAway));
        return pack;
    }

    [TestMethod]
    public void AFewWakeInAStepFightersFirstAndThenTheNearest()
    {
        List<EntityId> pack = [];
        bool fights = false;
        PutAPackToSleep((world, who) => fights && who == pack[7] && world.TryFind(new("well"), out EntityId well) ? well : default, pack);
        Run(2);

        fights = true;
        _regions.SetSource("party", InHall);
        Run(1);
        Assert.AreSequenceEqual([0, 3, 5, 7, 10], Enumerable.Range(0, 12).Where(wolf => !_world.View.IsAway(pack[wolf])));

        // The bench of the hall is the thirteenth.
        Run(2);
        Assert.IsFalse(pack.Any(_world.View.IsAway));
    }

    [TestMethod]
    [DataRow(5, 3)]
    [DataRow(int.MaxValue, 1)]
    public void APlaceIsReadyOnceAllWhoWakeNearItAreAwake(int mostWoken, int expected)
    {
        List<EntityId> pack = PutAPackToSleep(static (_, _) => default, []);
        // The game keeps one away, and for the others nobody is near yet.
        _world.Leave(pack[2]);
        Run(1);
        Assert.IsTrue(pack.All(_world.View.IsAway));
        Assert.IsTrue(_regions.IsReadyAt(InHall, "west"));

        _regions.MostWokenInAStep = mostWoken;
        _regions.SetSource("party", InHall);
        Assert.IsFalse(_regions.IsReadyAt(InHall, "west"));
        // One dies and one is removed while they wait.
        _world.Request(_life.Kill, new Kill(pack[8]));
        _world.Remove(pack[7]);
        int steps = 0;
        for (; !_regions.IsReadyAt(InHall, "west") && steps < 10; steps++)
        {
            _regions.Update();
            Assert.IsFalse(_regions.IsReadyAt(InHall, "west"), "Those who wake last are asked to, and not awake yet.");
            _world.Step();
            _world.Events.Deliver();
        }

        Assert.AreEqual(expected, steps);
        Assert.AreSequenceEqual([2], Enumerable.Range(0, 12).Where(wolf => _world.Exists(pack[wolf]) && _world.View.IsAway(pack[wolf])));
    }

    [TestMethod]
    public void WhoIsAboutToWakeIsNotRemoved()
    {
        List<EntityId> pack = PutAPackToSleep(static (_, _) => default, []);
        Run(9);
        Assert.IsTrue(pack.All(_world.Exists));

        _regions.SetSource("party", InHall);
        Run(4);

        Assert.IsTrue(pack.All(who => _world.Exists(who) && !_world.View.IsAway(who)));
    }

    [TestMethod]
    public void SavedOnEitherSideItGoesOnAsItWas()
    {
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(2), Away = static (_, _) => new DepartureDelay(10) };
        Build(options);
        _regions.SetSource("party", InHall);
        Run(2);
        SaveAndLoad(options);

        _regions.SetSource("party", FarInField);
        Run(1 + (5 * 10));
        Find("bench", out EntityId bench);
        Assert.IsTrue(_world.View.IsAway(bench));
        SaveAndLoad(options);

        Run(5 * 10);
        Assert.AreEqual((false, true), (Find("bench", out _), Find("well", out _)));
        Assert.AreSequenceEqual(["east"], _regions.WantedRegions);
        _regions.SetSource("party", InHall);
        Run(2);
        Assert.IsTrue(Find("bench", out _));
    }

    [TestMethod]
    public void WhatChangesBetweenAnUpdateAndASaveIsInTheSaveAndALoadedWorldWaitsForItsGround()
    {
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8) };
        Build(options);
        _regions.SetSource("party", InHall);
        _regions.Update();
        _regions.MarkLoaded("west");
        _regions.RemoveSource("party");
        _world.Step();

        SaveAndLoad(options);
        _regions.Update();

        Assert.AreEqual((false, 0), (_regions.IsLoaded("west"), _regions.WantedRegions.Count()));
        Assert.AreSequenceEqual(["west"], _regions.RegionsToBring);
    }

    [TestMethod]
    public void NobodyFallsAsleepAfterALoadBeforeTheirGroundIsBack()
    {
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8) };
        Build(options);
        _regions.SetSource("party", InHall);
        EntityId wolf = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall + Vector3.UnitX) });
        Run(2);

        SaveAndLoad(options);
        _regions.Update();
        _regions.MarkLoaded("west");
        _world.Step();

        Assert.IsFalse(_world.View.IsAway(wolf));
        _regions.RemoveSource("party");
        Run(1);
        Assert.IsTrue(_world.View.IsAway(wolf));
    }

    [TestMethod]
    public void ADeathJustBeforeASaveIsInTheSave()
    {
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8), Died = static (_, _) => new DepartureDelay(1) };
        Build(options);
        _regions.SetSource("party", InHall);
        EntityId wolf = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(InHall + Vector3.UnitX), States = [_life.WithFull()] });
        Run(1);
        _world.Request(_life.Kill, new Kill(wolf));
        _world.Step();
        _world.Events.Deliver();

        SaveAndLoad(options);
        Run(3 * 10);

        Assert.IsFalse(_world.View.Exists(wolf));
    }

    [TestMethod]
    public void WhoWasRevivedIsNotGoneAfterALoad()
    {
        _files["levels/west.json"] = """[{ "id": "guard", "what": "wolf", "at": [2, 0, 2] }]""";
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8), Died = static (_, _) => new DepartureDelay(1) };
        Build(options);
        _regions.SetSource("party", InHall);
        Run(2);
        Assert.IsTrue(Find("guard", out EntityId guard));
        _world.Request(_life.Kill, new Kill(guard));
        Run(2);
        Assert.IsEmpty(_regions.Gone);

        _world.Request(_life.Revive, new Revive(guard, 1));
        Run(2);
        SaveAndLoad(options);
        Run(2 * 10);

        Assert.AreEqual((0, true), (_regions.Gone.Count, _world.Exists(guard)));
    }

    [TestMethod]
    public void SavingTwiceGivesTheSameAndChangesNothing()
    {
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(10) });
        _regions.SetSource("party", InHall);
        Run(1);
        _regions.SetSource("party", InField);
        Run(2);
        long revision = _world.Revision;

        string first = Save();

        Assert.AreEqual((first, revision), (Save(), _world.Revision));
        Assert.Contains("regions:departure", first);
    }

    [TestMethod]
    public void AnAmbushThatTheRegionsLetGoIsThereAgainWithoutTheOneThatWasKilled()
    {
        RegionOptions options = BuildWithNest("\"inAll\": 3");
        Run(6);
        List<EntityId> wolves = Wolves();
        Assert.HasCount(3, wolves);
        _world.Request(_life.Kill, new Kill(wolves[0]));
        Run(2);

        _regions.SetSource("party", FarInField);
        Run(3 * 10);
        Assert.IsEmpty(Wolves());
        Assert.IsFalse(_world.View.Exists(wolves[1]));
        SaveAndLoad(options);
        List<EntityId> cleared = [];
        _world.Events.Listen<SpawnerCleared>(told => cleared.Add(told.Event.Spawner));
        List<(int, bool)> made = [];
        _world.Events.Listen<SpawnedOne>(told => made.Add((told.Event.Number, told.Event.IsReturning)));
        _regions.SetSource("party", InHall);
        Run(8);

        Assert.HasCount(2, Wolves());
        Assert.AreSequenceEqual([(2, true), (3, true)], made);
        Assert.IsTrue(Find("nest", out EntityId nest) && Spawners.TryGet(_world.View, nest, out SpawnerStatus status) && (status.Made, status.Alive) == (3, 2));
        Assert.IsEmpty(cleared);
        foreach (EntityId wolf in Wolves())
        {
            _world.Request(_life.Kill, new Kill(wolf));
        }
        Run(3);
        Assert.AreSequenceEqual([nest], cleared);
    }

    [TestMethod]
    [DataRow("\"alive\": 2, \"replacesAfter\": 2", 2)]
    [DataRow("\"alive\": 2, \"every\": 2, \"keepsBeat\": true, \"atOnce\": 2", 2)]
    [DataRow("\"inAll\": 2, \"respawnsAfter\": 2", 2)]
    [DataRow("\"inAll\": 3, \"every\": 2", 1)]
    [DataRow("\"waves\": [{ \"what\": \"wolf\", \"inAll\": 3, \"every\": 100, \"nextAfter\": 5 }, { \"what\": \"wolf\", \"inAll\": 2 }]", 2)]
    public void ANestGoesOnAfterASaveAtAWaypointThatWasTakenWhileItWaited(string spawner, int alive)
    {
        RegionOptions options = BuildWithNest(spawner);
        Run(25);
        foreach (EntityId wolf in Wolves())
        {
            _world.Request(_life.Kill, new Kill(wolf));
        }
        Run(5);
        Assert.IsEmpty(Wolves());

        WorldRecord save = WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson());
        _regions.Dispose();
        _world = save.CreateWorld(_schema);
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, options);
        _regions.SetSource("party", InHall);
        Run(40);
        Assert.HasCount(alive, Wolves());
    }

    [TestMethod]
    public void ANestThatNobodyHasComeNearSinceASaveAtAWaypointStillKnowsWhatItMade()
    {
        RegionOptions options = BuildWithNest("\"inAll\": 3");
        Run(6);
        _world.Request(_life.Kill, new Kill(Wolves()[0]));
        Run(2);
        Assert.AreEqual((3, 2), Count());

        WorldRecord save = WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson());
        _regions.Dispose();
        _world = save.CreateWorld(_schema);
        _regions = new WorldRegions(_world, _map, _levels, options);
        Assert.IsFalse(Find("nest", out _));
        Assert.AreEqual((3, 2), Count());

        (double Made, double Alive) Count()
        {
            FactScope scope = new(_facts, _world.View);
            return (scope.Ask("made_by", _levels.Find(new("nest"))!), scope.Ask("alive_from", _levels.Find(new("nest"))!));
        }
    }

    [TestMethod]
    public void WhoLiesBesideThePiecesIsThereAgainAfterASaveAtAWaypoint()
    {
        _files["levels/west.json"] = """[{ "id": "guard", "what": "wolf", "at": [4, 0, 6] }]""";
        RegionOptions options = new() { Awake = ReachShape.Round(6), Regions = Reach(8) };
        Build(options);
        _regions.SetSource("party", InHall);
        Run(2);
        Assert.IsTrue(Find("guard", out EntityId guard));
        _world.PutBodies([new BodyPlacement(guard, new(new(4, 0, 9)))]);
        _world.Request(_life.Kill, new Kill(guard));
        Run(2);

        WorldRecord save = WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson());
        _regions.Dispose();
        _world = save.CreateWorld(_schema);
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, options);
        _regions.SetSource("party", InHall);
        Run(5);

        Assert.IsTrue(Find("guard", out guard));
        Assert.AreEqual((new Vector3(4, 0, 9), false), (_world.View.GetPlace(guard).Position, _world.View.IsAway(guard)));
    }

    [TestMethod]
    [DataRow("guard", true)]
    [DataRow("stray", false)]
    public void WhoIsInTheAirDuringASaveAtAWaypointIsOnTheGroundAfterIt(string who, bool dies)
    {
        _files["levels/west.json"] = """[{ "id": "guard", "what": "wolf", "at": [4, 0, 6] }]""";
        RegionOptions options = new() { Awake = ReachShape.Round(6), Regions = Reach(8) };
        Build(options);
        _regions.SetSource("party", InHall);
        _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new Vector3(6, 0, 4))) with { Name = new("stray") });
        Run(5);
        Assert.IsTrue(Find(who, out EntityId lifted));
        Vector3 stood = _world.View.GetPlace(lifted).Position;
        _world.Attach(lifted, new Lift { Height = 5 });
        Run(5);
        if (dies)
        {
            _world.Request(_life.Kill, new Kill(lifted));
            Run(3);
        }
        Assert.IsGreaterThan(1, _world.View.GetPlace(lifted).Position.Y);

        WorldRecord save = WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson());
        _regions.Dispose();
        _world = save.CreateWorld(_schema);
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, options);
        _regions.SetSource("party", InHall);
        Run(20);

        Assert.IsTrue(Find(who, out lifted));
        Assert.AreEqual(stood, _world.View.GetPlace(lifted).Position);
    }

    [TestMethod]
    public void ANestIsWholeAgainIfItsTimeIsOverWhileNobodyIsNear()
    {
        RegionOptions options = BuildWithNest("\"inAll\": 3, \"respawnsAfter\": 2");
        Run(6);
        foreach (EntityId wolf in Wolves().Take(2))
        {
            _world.Request(_life.Kill, new Kill(wolf));
        }
        Run(1);
        _regions.SetSource("party", FarInField);
        Run(3 * 10);
        Assert.IsEmpty(Wolves());
        SaveAndLoad(options);
        _regions.SetSource("party", InHall);
        Run(8);

        Assert.HasCount(3, Wolves());
        Assert.IsTrue(Find("nest", out EntityId nest) && Spawners.TryGet(_world.View, nest, out SpawnerStatus status) && status.Made == 5);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OneOfANestWhoIsKilledOrTakenAwayInTheStepInWhichTheRegionsRemoveThemDoesNotComeBack(bool dies)
    {
        for (int steps = 0; ; steps++)
        {
            BuildWithNest("\"inAll\": 2");
            Run(6);
            _regions.SetSource("party", FarInField);
            Run(steps);
            if (Wolves().Count < 2)
            {
                Assert.IsGreaterThan(5, steps);
                return;
            }
            EntityId wolf = Wolves()[0];
            if (dies)
            {
                _world.Request(_life.Kill, new Kill(wolf));
            }
            else
            {
                _world.Remove(wolf);
            }
            Run(3 * 10);
            _regions.SetSource("party", InHall);
            Run(8);
            Assert.HasCount(1, Wolves(), $"after {steps} steps");
            _regions.Dispose();
        }
    }

    [TestMethod]
    public void ANestThatWakesMakesNobodyWhereOneOfItsOwnWakesToo()
    {
        BuildWithNest("\"inAll\": 2, \"every\": 0.5", x: 5.9f);
        Run(4);
        // Across the edge of a cell of sleepers, so that the nest is come upon first.
        _world.PutBodies([new BodyPlacement(Assert.ContainsSingle(Wolves()), new(new Vector3(6.1f, 0, 4)))]);
        Run(1);
        _regions.SetSource("party", FarInField);
        Run(7);
        Assert.IsTrue(_world.View.IsAway(Assert.ContainsSingle(Wolves())));

        _regions.SetSource("party", InHall);
        Run(4);

        List<EntityId> wolves = Wolves();
        Assert.HasCount(2, wolves);
        Assert.IsGreaterThan(0.7f, Vector3.Distance(_world.View.GetPlace(wolves[0]).Position, _world.View.GetPlace(wolves[1]).Position));
    }

    [TestMethod]
    public void ANestKnowsItsBossThatHasFollowedThePartyWhileItSlept()
    {
        BuildWithNest("\"inAll\": 1");
        Run(4);
        EntityId boss = Assert.ContainsSingle(Wolves());
        Lead(boss, FarInField);
        Run(3 * 10);
        Assert.IsFalse(_world.View.IsAway(boss));

        Lead(boss, InHall);
        Run(8);

        Assert.AreEqual(boss, Assert.ContainsSingle(Wolves()));

        // Both places are awake while they walk from one to the other.
        void Lead(EntityId who, Vector3 to)
        {
            _regions.SetSource("scout", to);
            Run(1);
            _world.PutBodies([new BodyPlacement(who, new(to))]);
            Run(1);
            _regions.SetSource("party", to);
            _regions.RemoveSource("scout");
        }
    }

    [TestMethod]
    [DataRow(16)]
    [DataRow(1)]
    public void ASpawnerOfASaveThatIsMadeBeforeItsPointsWaitsForThem(int mostMade)
    {
        _files["levels/west.json"] = $$"""
            [{ "id": "nest", {{Plate}}, "at": [4, 0, 4], "rules": { "spawner": { "rule": "entities:spawner", "what": "wolf", "alive": 2, "at": ["hole"] } } },
             { "id": "hole", {{Plate}}, "at": [6, 0, 4] }]
            """;
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8), MostMadeInAStep = mostMade };
        Build(options);
        _regions.SetSource("party", InHall);
        Run(6);
        Assert.HasCount(2, Wolves());

        byte[] save = WorldRecord.Take(_world, []).ToJson();
        _regions.Dispose();
        _world = WorldRecord.FromJson(save).CreateWorld(_schema);
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, options);
        _regions.SetSource("party", InHall);
        Run(20);

        Assert.HasCount(2, Wolves());

        // One that never comes is a fault.
        Find("hole", out EntityId hole);
        _world.Remove(hole);
        _world.Remove(Wolves()[0]);
        InvalidOperationException fault = Assert.ThrowsExactly<InvalidOperationException>(() => Run(30));
        Assert.StartsWith("It is nowhere", fault.Message);
    }

    [TestMethod]
    public void ASpawnerThatMakesNoMoreByItselfMakesItsOwnAgain()
    {
        BuildWithNest("\"alive\": 2, \"startsOff\": true");
        Run(2);
        Find("nest", out EntityId nest);
        _world.Request(_spawners.SpawnFrom, new SpawnFrom(nest, 1));
        Run(3);
        Assert.HasCount(1, Wolves());

        _regions.SetSource("party", FarInField);
        Run(3 * 10);
        Assert.IsEmpty(Wolves());
        Assert.IsTrue(Spawners.TryGet(_world.View, nest, out SpawnerStatus status));
        Assert.AreEqual((1, 1), (status.Alive, status.Made));
        _regions.SetSource("party", InHall);
        Run(5);

        Assert.HasCount(1, Wolves());
    }

    [TestMethod]
    public void WhatCannotBeMadeIsLeftOutUntilItsRegionComesAgainAndKeepsWhatItWas()
    {
        _files["levels/west.json"] = """[{ "id": "bad", "what": "wolf", "at": [4, 0, 2] }, { "id": "good", "what": "wolf", "at": [6, 0, 2] }]""";
        bool isBad = false;
        Build(new RegionOptions
        {
            Awake = ReachShape.Round(3),
            Regions = Reach(2),
            Lasts = static (_, _) => true,
            Away = static (_, _) => new DepartureDelay(1),
            Making = (_, thing, made) => isBad && thing.Id == new DefinitionId("bad") ? made with { Rules = [new Unknown()] } : made,
        });
        _world.ThrowsOnRuleError = false;
        _regions.SetSource("party", InHall);
        Run(3);
        Assert.IsTrue(Find("bad", out EntityId bad));
        _world.Request(_life.Kill, new Kill(bad));
        _world.Create(_entities.Make(new DefinitionId("coin"), new NavigationPlace(new Vector3(4, 0, 5))));
        Run(2);
        Assert.AreEqual(1, CountCoins());
        Leave();

        isBad = true;
        _regions.SetSource("party", InHall);
        Run(10);

        Assert.AreEqual((false, true, 1), (Find("bad", out _), Find("good", out _), CountCoins()));
        Assert.Contains("'bad'", Assert.ContainsSingle(_errors).Exception.Message);
        Assert.IsTrue(_regions.IsReady("west"));

        isBad = false;
        Leave();
        _regions.SetSource("party", InHall);
        Run(10);

        Assert.IsTrue(Find("bad", out bad));
        Assert.IsTrue(_life.IsDead(_world.View, bad));
        Assert.HasCount(1, _errors);

        void Leave()
        {
            _regions.SetSource("party", FarInField);
            Run(100);
            Assert.AreEqual((false, 0), (_regions.IsLoaded("west"), CountCoins()));
        }

        int CountCoins()
        {
            List<EntityId> all = [];
            _world.View.FindPlaced(all, alsoAway: true);
            return all.Count(_world.View.IsItem);
        }
    }

    [TestMethod]
    public void WhatCannotBeTakenDownIsRemovedAndTheOthersTooAndComesBackAsNew()
    {
        _files["levels/west.json"] = """
            [{ "id": "bad", "what": "wolf", "at": [4, 0, 2], "rules": { "frail": { "rule": "test:frail" } } }, { "id": "good", "what": "wolf", "at": [6, 0, 2] }]
            """;
        Build(new RegionOptions { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(1) });
        _world.ThrowsOnRuleError = false;
        _regions.SetSource("party", InHall);
        Run(3);
        Assert.IsTrue(Find("bad", out _));

        _isFailing = true;
        _regions.SetSource("party", FarInField);
        Run(30);

        Assert.AreEqual((false, false), (Find("bad", out _), Find("good", out _)));
        Assert.ContainsSingle(_errors);

        _isFailing = false;
        _regions.SetSource("party", InHall);
        Run(5);

        Assert.AreEqual((true, true), (Find("bad", out _), Find("good", out _)));
    }

    public void Dispose() => _regions?.Dispose();

    private RegionOptions BuildWithNest(string spawner, float x = 4)
    {
        string what = spawner.Contains("waves", StringComparison.Ordinal) ? "" : "\"what\": \"wolf\", ";
        _files["levels/west.json"] = $$"""[{ "id": "nest", {{Plate}}, "at": [{{x}}, 0, 4], "rules": { "spawner": { "rule": "entities:spawner", {{what}}{{spawner}} } } }]""";
        RegionOptions options = new() { Awake = ReachShape.Round(3), Regions = Reach(8), Away = static (_, _) => new DepartureDelay(1) };
        Build(options);
        _regions.SetSource("party", InHall);
        return options;
    }

    private List<EntityId> Wolves()
    {
        List<EntityId> found = [];
        if (Find("nest", out EntityId nest))
        {
            Spawners.FindAlive(_world.View, nest, found);
        }
        return found;
    }

    private string Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream save = new();
        using (Utf8JsonWriter writer = new(save))
        {
            snapshot.Write(writer);
        }
        return System.Text.Encoding.UTF8.GetString(save.ToArray());
    }

    private void SaveAndLoad(RegionOptions options)
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream save = new();
        using (Utf8JsonWriter writer = new(save))
        {
            snapshot.Write(writer);
        }
        _regions.Dispose();
        _world = World.Load(_schema, save.ToArray());
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, options);
    }

    private static InterestSettings Reach(float radius) =>
        new(ReachShape.Round(radius * 2), ReachShape.Round(radius * 3), KeptSeconds: 5, RecheckDistance: 0.5f);

    private bool Find(string name, out EntityId found) => _world.View.TryFind(new(name), out found);

    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            // As a host does, which brings each region at once.
            foreach (string region in _regions.WantedRegions.Concat(_regions.RegionsToBring).Where(region => !_regions.IsLoaded(region)).ToList())
            {
                _regions.MarkLoaded(region);
            }
            while (_regions.TryLetGo(static _ => false, out _))
            {
            }
            int before = _world.Errors.Count;
            _regions.Update();
            _errors.AddRange(_world.Errors.Skip(before));
            _world.Step();
            _errors.AddRange(_world.Errors);
            _world.Events.Deliver();
        }
    }

    private void Build(RegionOptions options)
    {
        GameSetup setup = new(_files);
        setup.Rules.AddVolumes(new VolumeOptions());
        _life = setup.Rules.AddLife(new Hundred());
        RegionMap map = setup.AddPieces();
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [],
        });
        setup.Rules.AddRule("test:frail", 1, new FrailRule(() => _isFailing));
        EntityDefinitions entities = _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.IsItem ? [] : [_life.WithFull()] });
        setup.AddTransient();
        _facts = setup.Facts;
        _spawners = setup.AddSpawners(new SpawnerOptions { Entities = entities });
        Levels levels = setup.AddLevels(entities);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        (_schema, _map, _levels) = (schema!, map, levels);
        _world = new World(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _regions = new WorldRegions(_world, map, levels, options);
    }
}

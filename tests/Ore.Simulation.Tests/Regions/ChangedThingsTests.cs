// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.Stances;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Trade;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Regions;

/// <summary>What the levels place, changed by somebody, after everybody has gone far away and come back.</summary>
[TestClass]
public sealed class ChangedThingsTests : IDisposable
{
    private const string Box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";
    private const string Opens = "\"rules\": { \"mechanism\": { \"rule\": \"things:mechanism\", \"positions\": [\"closed\", \"open\"], \"seconds\": 0.2 } }";

    private const string West = $$"""
        [{ "id": "guard", "what": "wolf", "at": [2, 0, 2] }, { "id": "old_chest", "what": "chest", "at": [6, 0, 2] }, { "id": "north_door", "what": "door", "at": [4, 0, 7] },
         { "id": "lever", {{Box}}, "at": [7, 0, 7], {{Opens}} }, { "id": "coin_on_the_table", "what": "coin", "at": [1, 0, 6] }]
        """;

    private static readonly Vector3 InHall = new(4, 0, 4);
    private static readonly Vector3 FarInField = new(60, 0, 4);

    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/west.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8], "links": [{ "to": "field", "at": [16, 0, 4] }] }]""",
        ["pieces/east.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [64, 6, 8] }]""",
        ["levels/west.json"] = West,
        ["amounts/all.json"] = """[{ "id": "gold", "most": 100 }]""",
        ["stances/all.json"] = """[{ "id": "stay", "members": { "home": { "rule": "test:home", "at": [2, 0, 2] } } }]""",
        ["entities/all.json"] = $$"""
            [{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 }, "holds": [{ "item": "coin" }] }, { "id": "chest", {{Box}}, "holds": [{ "item": "sword" }, { "item": "coin" }] },
             { "id": "door", {{Box}}, {{Opens}} }, { "id": "sword", "isItem": true }, { "id": "coin", "isItem": true },
             { "id": "band", "isGroup": true, "rules": { "stances": { "rule": "stances:offered", "of": ["stay"] } } }]
            """,
    };

    private sealed class Warnings(List<string> found) : ILogger<World>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                found.Add(formatter(state, exception));
            }
        }
    }

    private readonly List<string> _warnings = [];
    private World _world = null!;
    private WorldRegions _regions = null!;
    private RuleSchema _schema = null!;
    private RegionMap _map = null!;
    private Levels _levels = null!;
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private Mechanisms _mechanisms = null!;
    private Usables _usables = null!;
    private Stores _stores = null!;
    private FactNames _facts = null!;
    private RegionOptions _options = new()
    {
        Awake = ReachShape.Round(12),
        Regions = new(ReachShape.Round(4), ReachShape.Round(6), KeptSeconds: 2, RecheckDistance: 0.5f),
        MostWokenInAStep = 100,
        MostMadeInAStep = 100,
        MostRemovedInAStep = 100,
        Away = static (_, _) => new DepartureDelay(1),
    };

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Home(Vector3 At) : RuleParameters;

    private sealed class HomeRule : Rule<Home>
    {
        protected internal override bool IsLasting(Home parameters) => true;
    }

    private sealed record Shuts : RuleParameters;

    private sealed class ShutsRule : Rule<Shuts>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened) => rule.ChangeVolume(new(rule.Owner) { IsOff = true });
    }

    private sealed record Warms : RuleParameters;

    private sealed class WarmsRule : Rule<Warms>, IReactTo<EnteredVolume>
    {
        public void React(RuleContext rule, in EnteredVolume happened) => rule.Attach(new Attach(happened.Who, new Warm()) { WhileInside = happened.Volume }, out _);
    }

    private sealed record Warm : RuleParameters;

    private sealed class WarmRule : Rule<Warm>;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EachIsAsItWasLeftButTheLivingAreWhole(bool isLoaded)
    {
        Start();
        Assert.AreEqual("coin", Held("guard"));
        _world.Request(_mechanisms.Move, new(Find("north_door"), "open"));
        _world.Request(_mechanisms.Move, new(Find("lever"), "open"));
        _world.Request(_life.SetLife, new(Find("north_door"), 40));
        _world.Request(_life.SetLife, new(Find("guard"), 40));
        List<EntityId> held = [];
        _world.View.FindHeld(Find("old_chest"), held);
        _world.Remove(held[0]);
        Run(5);

        GoAway(isLoaded);
        Assert.AreEqual("lever north_door old_chest", Changed());
        ComeBack();

        Assert.AreEqual(("open", "open", "coin", "coin"), (PositionOf("north_door"), PositionOf("lever"), Held("old_chest"), Held("guard")));
        Assert.AreEqual((40d, 100d), (LifeOf("north_door"), LifeOf("guard")));
        Assert.AreEqual("", Changed());
    }

    [TestMethod]
    public void AChestAtWhichSomebodyStaysIsClosedAfterALoad()
    {
        _files["levels/west.json"] = $$"""
            [{ "id": "stash", {{Box}}, "at": [6, 0, 2], "rules": {
                "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.2 }, "usable": { "rule": "things:usable", "staysWithUser": true } } }]
            """;
        Start();
        EntityId user = _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new(7, 0, 2))));
        _world.Attach(user, new Use(Find("stash"), "open", 2));
        Run(20);
        Assert.IsTrue(Usables.TryGetUser(_world.View, Find("stash"), out _));
        Assert.AreEqual("open", PositionOf("stash"));

        Load("waypoint");
        ComeBack();

        Assert.AreEqual("closed", PositionOf("stash"));
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("full")]
    [DataRow("waypoint")]
    public void AThingThatWaitsAfterItsUseGoesOnWaitingWhileNobodyIsThere(string save)
    {
        _files["levels/west.json"] = $$"""[{ "id": "spring", {{Box}}, "at": [6, 0, 2], "rules": { "usable": { "rule": "things:usable", "cooldown": 20 } } }]""";
        Start();
        EntityId user = _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new(7, 0, 2))));
        _world.Request(_usables.Use, new UseThing(user, Find("spring"), null));
        Run(1);

        GoAway(isLoaded: false);
        Load(save);
        Assert.IsFalse(_world.View.TryFind(new("spring"), out _));
        ComeBack();

        Assert.IsTrue(Cooldowns.TryGet(_world.View, Find("spring"), Usables.UseCooldown, out CooldownLeft left));
        Assert.AreEqual(20 - 5.4f, left.Seconds, 0.5f);
        Run(160);
        Assert.IsFalse(Cooldowns.TryGet(_world.View, Find("spring"), Usables.UseCooldown, out _));
    }

    [TestMethod]
    public void WhatHasChangedIsFoundUnderItsIdOfTodayAfterAWaypoint()
    {
        Start();
        _world.Request(_mechanisms.Move, new(Find("north_door"), "open"));
        Run(5);
        GoAway(isLoaded: false);
        byte[] save = WorldRecord.Take(_world, []).ToJson();

        _files["levels/west.json"] = West.Replace("\"id\": \"north_door\"", "\"id\": \"gate\", \"formerIds\": [\"north_door\"]", StringComparison.Ordinal);
        Build();
        UseWorld(WorldRecord.FromJson(save).CreateWorld(_schema));
        ComeBack();

        Assert.AreEqual("open", PositionOf("gate"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhateverTheGameFailsToSayNobodyIsLost(bool hasNoDelay)
    {
        static T Fail<T>() => throw new NotSupportedException();
        _options = _options with
        {
            Away = (_, _) => hasNoDelay ? new DepartureDelay(-1) : new DepartureDelay(1),
            Died = static (_, _) => Fail<DepartureDelay>(),
            AmountsLast = static (_, _) => Fail<bool>(),
            Lasts = static (_, _) => Fail<bool>(),
            TargetOf = static (_, _) => Fail<EntityId>(),
            Departing = static (_, _) => Fail<int>(),
            Making = static (_, _, _) => Fail<NewEntity>(),
        };
        Build();
        _world.ThrowsOnRuleError = false;
        ComeBack();
        _world.Request(_mechanisms.Move, new(Find("north_door"), "open"));
        _world.Request(_life.SetLife, new(Find("north_door"), 40));
        _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new Vector3(9, 0, 5))) with { Name = new("stray") });
        Run(5);

        GoAway(isLoaded: false);
        Assert.AreEqual(hasNoDelay, _world.View.TryFind(new("guard"), out _));
        ComeBack();

        Assert.AreEqual(("open", 40d, "coin"), (PositionOf("north_door"), LifeOf("north_door"), Held("guard")));
        Assert.IsTrue(_world.View.TryFind(new("stray"), out _));
        _world.Request(_life.Kill, new Kill(Find("guard")));
        Run(5);
        Assert.AreEqual(0, LifeOf("guard"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SomebodyOfALevelKeepsTheirFacts(bool isLoaded)
    {
        _files["facts/all.json"] = """[{ "id": "sleep", "type": "choice", "of": "actor", "values": ["asleep", "awake"], "onlyRises": true }]""";
        Start();
        _world.SetFact(new(_facts["sleep"], 1, Find("guard")));
        Run(2);

        GoAway(isLoaded);
        ComeBack();

        Assert.AreEqual(1, _world.View.GetFact(_facts["sleep"], Find("guard")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AVolumeStaysOnOrOffUnlessItsRuleSaysOtherwise(bool isLoaded)
    {
        const string Volumes = $$"""[{ "id": "bridge", {{Box}}, "at": [1, 0, 1] }, { "id": "hidden_pit", {{Box}}, "at": [3, 0, 1] }, { "id": "sluice", {{Box}}, "at": [5, 0, 1] }, { "id": "mud", {{Box}}, "at": [7, 0, 1] }]""";
        _files["levels/west.json"] = Volumes;
        Start(_options with
        {
            Making = static (_, thing, one) => thing.Id.Value switch
            {
                "hidden_pit" => one with { Volume = one.Volume!.Value with { IsOff = true } },
                "sluice" => one with { Rules = [new Shuts()] },
                _ => one,
            },
        });
        string OnOrOff() => string.Join(' ', _levels.All.Select(thing => _world.View.GetVolume(Find(thing.Id.Value)).IsOff ? "off" : "on"));
        Assert.AreEqual("on off on off", OnOrOff());
        _world.ChangeVolume(new(Find("bridge")) { IsOff = true });
        _world.ChangeVolume(new(Find("hidden_pit")) { IsOff = false });
        _world.ChangeVolume(new(Find("sluice")) { IsOff = false });
        Run(2);
        Assert.AreEqual("off on on on", OnOrOff());

        GoAway(isLoaded);
        Assert.AreEqual("bridge hidden_pit", Changed());
        ComeBack();

        Assert.AreEqual("off on on off", OnOrOff());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFewAreMadeAndRemovedInEachStepAndNobodyWakesBeforeAllAreThere(bool isLoaded)
    {
        _options = _options with { MostMadeInAStep = 2, MostRemovedInAStep = 2 };
        Build();
        List<string> steps = [];
        void Count(int most)
        {
            for (int step = 0; step < most; step++)
            {
                Run(1);
                EntityId[] there = [.. _levels.All.Select(thing => _world.View.TryFind(thing.Id, out EntityId found) ? found : default).Where(static found => found != default)];
                steps.Add($"{there.Length}/{there.Count(who => !_world.View.IsAway(who))}");
                if (isLoaded)
                {
                    SaveAndLoad();
                }
            }
        }
        _regions.SetSource("party", InHall);
        Run(1);
        Count(6);
        // The wolf and the chest come alone, since what they hold counts too. The chest, the door and the lever are volumes, which nobody has to wait for.
        Assert.AreSequenceEqual(["1/0", "2/1", "4/2", "5/3", "5/5", "5/5"], steps);

        steps.Clear();
        _regions.SetSource("party", FarInField);
        Count(14);
        Assert.AreSequenceEqual(["5/0", "3/0", "1/0", "0/0"], steps.Distinct());
        Assert.AreEqual("", Changed());

        _regions.SetSource("party", InHall);
        Run(1);
        _regions.MostMadeInAStep = int.MaxValue;
        Run(1);
        Assert.IsTrue(_levels.All.All(thing => _world.View.TryFind(thing.Id, out _)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatIsAskedInTheStepOfTheRemovalIsKept(bool isLoaded)
    {
        Start();
        _regions.SetSource("party", FarInField);
        int step = 0;
        for (; _world.View.TryFind(new("north_door"), out EntityId door); step++)
        {
            _world.Request(_life.SetLife, new(door, 90 - step));
            _world.ChangeVolume(new(Find("lever")) { IsOff = step % 2 == 0 });
            Run(1);
        }
        if (isLoaded)
        {
            SaveAndLoad();
        }
        ComeBack();
        Assert.AreEqual((91d - step, step % 2 == 1), (LifeOf("north_door"), _world.View.GetVolume(Find("lever")).IsOff));

        Start();
        _regions.SetSource("party", FarInField);
        Run(step - 1);
        _world.Remove(Find("old_chest"));
        Run(1);
        Assert.IsFalse(_world.View.TryFind(new("north_door"), out _));
        Assert.AreEqual("old_chest", string.Join(' ', _regions.Gone));
    }

    [TestMethod]
    public void APlaceIsReadyOnceWhatWasRemovedThereWhileItsRegionStayedIsMadeAgain()
    {
        // Its region stays wherever the party goes.
        Start(_options with { MostMadeInAStep = 1, Regions = new(ReachShape.Round(110), ReachShape.Round(120), KeptSeconds: 2, RecheckDistance: 0.5f) });
        Run(10);
        Assert.IsTrue(_regions.IsReadyAt(InHall, "west"));
        _regions.SetSource("party", FarInField);
        Run(5 * 10);
        Assert.IsFalse(_levels.All.Any(thing => _world.View.TryFind(thing.Id, out _)));
        Assert.IsTrue(_regions.IsReady("west"));

        _regions.SetSource("party", InHall);
        int steps = 0;
        for (; !_regions.IsReadyAt(InHall, "west"); steps++)
        {
            Run(1);
        }
        Assert.IsTrue(steps is > 2 and < 20, $"after {steps} steps");
        Assert.IsTrue(_levels.All.All(thing => _world.View.TryFind(thing.Id, out _)));
    }

    [TestMethod]
    public void WhatWaitsForTheRestOfItsRegionIsNotRemovedMeanwhile()
    {
        _options = _options with { MostMadeInAStep = 1, Away = static (_, _) => new DepartureDelay(0) };
        Build();
        _regions.SetSource("party", InHall);
        Run(12);
        Assert.IsTrue(_regions.IsReady("west"));
        Assert.IsFalse(_levels.All.Any(thing => _world.View.IsAway(Find(thing.Id.Value))));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatWasMadeAgainWhereItLiesWaitsForTheRegionThereAndNotForItsFirst(bool isLoaded)
    {
        double seconds = 1;
        Start(_options with { MostMadeInAStep = 1, Away = (_, _) => new DepartureDelay(seconds) });
        Run(10);
        EntityId coin = Find("coin_on_the_table");
        _world.MoveItems(new MoveItems([new ItemMove(coin, default, Find("guard"))]));
        Run(1);
        _world.MoveItems(new MoveItems([new ItemMove(coin, Find("guard"), default) { Place = new(new Vector3(30.5f, 0, 4)) }]));
        Run(1);
        GoAway(isLoaded: false);
        Assert.IsFalse(_world.View.TryFind(new("coin_on_the_table"), out _));
        _regions.SetSource("party", new Vector3(36, 0, 4));
        Run(5);
        Assert.IsFalse(_world.View.IsAway(Find("coin_on_the_table")));
        seconds = 100;
        GoAway(isLoaded);

        _regions.SetSource("party", new Vector3(18, 0, 4));
        Run(2);
        Assert.IsTrue(_world.View.IsAway(Find("coin_on_the_table")));
        _regions.SetSource("party", new Vector3(18.6f, 0, 4));
        Run(2);
        Assert.IsTrue(_regions.IsLoaded("west") && !_regions.IsReady("west"));
        Assert.IsFalse(_world.View.IsAway(Find("coin_on_the_table")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARoomThatIsMadeAsleepGivesWhatItGivesToWhoeverIsInItOnceItWakes(bool isLoaded)
    {
        _files["levels/west.json"] = """
            [{ "id": "room", "volume": { "shape": { "kind": "box", "size": [4, 4, 4], "facing": 0 } }, "at": [3, 0, 3] }, { "id": "guard", "what": "wolf", "at": [2, 0, 2] }]
            """;
        _options = _options with { Making = static (_, thing, one) => thing.IsVolume ? one with { Rules = [new Warms()] } : one };
        Build();
        int CountWarm()
        {
            List<EntityId> rules = [];
            _world.View.FindRules(Find("guard"), rules);
            return rules.Count(rule => _world.View.GetParameters(rule) is Warm);
        }
        // Near enough for the region to be there, and too far for anybody in it to wake.
        _regions.SetSource("party", new Vector3(17, 0, 4));
        Run(5);
        Assert.IsTrue(_world.View.IsAway(Find("guard")) && _world.View.IsAway(Find("room")));
        Assert.AreEqual(0, CountWarm());
        if (isLoaded)
        {
            SaveAndLoad();
        }

        ComeBack();
        Assert.AreEqual(1, CountWarm());
    }

    [TestMethod]
    public void SpikesThatAreMadeAgainKeepTheirWave()
    {
        const string Spikes = "\"mechanism\": { \"rule\": \"things:mechanism\", \"positions\": [\"down\", \"up\"] }";
        _files["levels/west.json"] = $$"""
            [{ "id": "first", {{Box}}, "at": [1, 0, 1], "rules": { {{Spikes}}, "cycle": { "rule": "things:cycle", "every": [0.7, 0.6] } } },
             { "id": "second", {{Box}}, "at": [3, 0, 1], "rules": { {{Spikes}}, "cycle": { "rule": "things:cycle", "every": [0.7, 0.6], "startsAfter": 0.3 } } }]
            """;
        string Watch()
        {
            List<string> seen = [];
            for (int step = 0; step < 30; step++)
            {
                Run(1);
                seen.Add($"{_world.Tick} {PositionOf("first")} {PositionOf("second")}");
            }
            return string.Join(", ", seen);
        }
        Start();
        Run(5 * 10);
        ComeBack();
        Run(2);
        string stayed = Watch();

        Start();
        GoAway(isLoaded: false);
        Assert.IsFalse(_world.View.TryFind(new("first"), out _));
        ComeBack();
        Run(2);
        Assert.AreEqual(stayed, Watch());

        EntityId fuse = _world.Create(new NewEntity { Rules = [new Mechanism(["down", "up"]), new Cycle([0.7f])] });
        Run(7);
        Assert.IsTrue(_mechanisms.TryGet(_world.View, fuse, out MechanismStatus status));
        Assert.AreEqual("down", status.To);
        Run(2);
        _mechanisms.TryGet(_world.View, fuse, out status);
        Assert.AreEqual("up", status.To);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APlatformStandsAtTheStopWhereItWasLeft(bool isLoaded)
    {
        _files["levels/west.json"] = $$$"""
            [{ "id": "lift", {{{Box}}}, "at": [4, 0, 4], "rules": {
                 "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 1 },
                 "platform": { "rule": "things:platform", "stops": { "up": { "at": [8, 3, 4] } } } } }]
            """;
        Start();
        Vector3 down = _world.View.GetVolume(Find("lift")).Position;
        _world.Request(_mechanisms.Move, new(Find("lift"), "up"));
        Run(15);

        GoAway(isLoaded);
        Assert.IsFalse(_world.View.TryFind(new("lift"), out _));
        ComeBack();

        Assert.AreEqual(down + new Vector3(4, 3, 0), _world.View.GetVolume(Find("lift")).Position);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMemberWhoComesBackWithTheirRegionHasNothingOfTheStanceUntilTheyJoinAgain(bool isLoaded)
    {
        Start();
        EntityId band = _world.Create(_entities.Make(new DefinitionId("band")));
        EntityId other = _world.Create(new NewEntity());
        _world.Attach(other, new Member(band));
        _world.Attach(Find("guard"), new Member(band));
        Run(1);
        Assert.AreEqual(1, CountHomes());

        GoAway(isLoaded);
        Assert.AreEqual("", Changed());
        ComeBack();
        Assert.AreEqual(0, CountHomes());

        _world.Attach(Find("guard"), new Member(band));
        Run(1);
        Assert.AreEqual(1, CountHomes());

        int CountHomes()
        {
            List<EntityId> rules = [];
            _world.View.FindRules(Find("guard"), rules);
            return rules.Count(rule => _world.View.GetParameters(rule) is Home);
        }
    }

    [TestMethod]
    public void WhatIsAsNewCostsNothingAlsoWithWhatTheGameGaveIt()
    {
        int made = 0;
        Start(_options with
        {
            Making = (_, thing, one) =>
            {
                made++;
                return thing.Id == new DefinitionId("guard") ? one with { Rules = [.. one.Rules, new Home(thing.At)] } : one;
            },
        });
        Assert.AreEqual(5, made);

        GoAway(isLoaded: false);

        Assert.IsFalse(_world.View.TryFind(new("guard"), out _));
        Assert.AreEqual("", Changed());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheDeadLieWhereTheyDiedWithTheirThingsAndTheBrokenStaysBroken(bool isLoaded)
    {
        double bodySeconds = double.PositiveInfinity;
        Start(_options with { Died = (_, _) => new DepartureDelay(bodySeconds) });
        Vector3 there = new(9, 0, 3);
        _world.PutBodies([new BodyPlacement(Find("guard"), new(there), 1)]);
        _world.Step();
        _world.Request(_life.Kill, new Kill(Find("guard")));
        _world.Request(_life.Kill, new Kill(Find("north_door")));
        Run(2);

        GoAway(isLoaded);
        Assert.AreEqual("guard north_door", Changed());
        Assert.IsEmpty(_regions.Gone);
        bodySeconds = 3;
        ComeBack();

        EntityId guard = Find("guard");
        Assert.AreEqual((LifeCondition.Dead, LifeCondition.Dead), (_life.GetCondition(_world.View, guard), _life.GetCondition(_world.View, Find("north_door"))));
        Assert.IsTrue(_world.View.TryGetPlace(guard, out NavigationPlace place));
        Assert.AreEqual((there, 1f, "coin"), (place.Position, _world.View.GetFacing(guard), Held("guard")));

        Run(3 * 10);
        Assert.AreSequenceEqual(["guard", "north_door"], _regions.Gone.Select(static name => name.Value).Order());
        GoAway(isLoaded);
        ComeBack();
        Assert.IsFalse(_world.View.TryFind(new("guard"), out _));
    }

    [TestMethod]
    [DataRow(8, true)]
    [DataRow(4, false)]
    public void ABodyThatContentRemovesGoesInTheTimeThatWasLeft(int seconds, bool isStillThere)
    {
        _files["entities/all.json"] = $$"""[{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 }, "death": { "kind": "remove", "removeAfterSeconds": {{seconds}} } }]""";
        _files["levels/west.json"] = """[{ "id": "guard", "what": "wolf", "at": [2, 0, 2] }]""";
        Start();
        _world.Request(_life.Kill, new Kill(Find("guard")));

        GoAway(isLoaded: false);
        ComeBack();

        Assert.AreEqual(isStillThere, _world.View.TryFind(new("guard"), out _));
        Run(3 * 10);
        Assert.AreSequenceEqual([new DefinitionId("guard")], _regions.Gone);
    }

    [TestMethod]
    public void WhoDiesOrLiesAtTheirPlaceKeepsHowTheyWereTurned()
    {
        Start();
        EntityId guard = Find("guard");
        _world.PutBodies([new BodyPlacement(guard, _world.View.GetPlace(guard), 1)]);
        _world.Request(_life.Kill, new Kill(guard));
        EntityId coin = Find("coin_on_the_table");
        _world.MoveItems(new MoveItems([new ItemMove(coin, default, Find("old_chest"))]));
        Run(1);
        _world.MoveItems(new MoveItems([new ItemMove(coin, Find("old_chest"), default) { Place = new(new Vector3(1, 0, 6)), Facing = 2 }]));
        Run(1);

        GoAway(isLoaded: false);
        ComeBack();

        Assert.AreEqual((1f, 2f), (_world.View.GetFacing(Find("guard")), _world.View.GetFacing(Find("coin_on_the_table"))));
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("full")]
    [DataRow("waypoint")]
    public void WhatRespawnsWithAChanceIsDrawnOnceEachTimeThatItIsGone(string save)
    {
        string[] names = [.. Enumerable.Range(0, 40).Select(static index => $"chest_{index}")];
        _files["levels/west.json"] = $"[{string.Join(',', names.Select(static name => $$$"""{ "id": "{{{name}}}", "what": "chest", "at": [2, 0, 2], "respawns": { "chance": 0.5 } }"""))}]";
        Start();
        Run(20);
        foreach (string name in names)
        {
            _world.Remove(Find(name));
        }
        Run(2);

        string first = Visit();
        Assert.IsTrue(first.Split(' ').Length is > 5 and < 35, first);
        Assert.AreEqual(first, Visit());

        foreach (string name in first.Split(' '))
        {
            _world.Remove(Find(name));
        }
        Run(2);
        int left = Visit().Split(' ').Length;
        Assert.IsTrue(left > 0 && left < first.Split(' ').Length);

        string Visit()
        {
            GoAway(isLoaded: false);
            Load(save);
            ComeBack();
            Run(20);
            return string.Join(' ', names.Where(name => _world.View.TryFind(new(name), out _)));
        }
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("full")]
    [DataRow("waypoint")]
    public void WhatTheGameAddsLivesAsAThingOfTheLevel(string save)
    {
        _files["facts/all.json"] = """[{ "id": "seed", "type": "number" }]""";
        List<string> asked = [];
        _options = _options with
        {
            AddedThings = (view, region) =>
            {
                asked.Add($"{region} {view.GetFact(_facts["seed"])}");
                return region == "west"
                    ? [Added("once", new(3, 0, 6)), Added("again", new(5, 0, 6), respawnChance: 1), Added("purse", new(9, 0, 3), "coin"), Added("snare", new(7, 0, 6), resetsOnLoad: true)] : [];
            },
        };
        Build();
        // As a loading screen does that prepares the first region before the world makes a step.
        _regions.SetSource("party", InHall);
        _regions.Update();
        _regions.MarkLoaded("west");
        _regions.Update();
        Assert.IsFalse(_regions.IsReady("west"));
        _world.SetFact(new(_facts["seed"], 7));
        ComeBack();
        Assert.IsTrue(_regions.IsReady("west"));
        Assert.AreEqual(100, LifeOf("once"));

        _world.Remove(Find("once"));
        _world.Remove(Find("again"));
        _world.Remove(Find("snare"));
        _world.MoveItems(new MoveItems([new ItemMove(Find("purse"), default, Find("guard"))]));
        Run(2);
        _world.MoveItems(new MoveItems([new ItemMove(Find("purse"), Find("guard"), default) { Place = new(new Vector3(20, 0, 4)) }]));
        Run(2);
        for (int visit = 0; visit < 2; visit++)
        {
            GoAway(isLoaded: false);
            Load(save);
            ComeBack();
        }

        Assert.IsFalse(_world.View.TryFind(new("once"), out _));
        Assert.AreEqual(save == "waypoint", _world.View.TryFind(new("snare"), out _));
        Assert.AreEqual(100, LifeOf("again"));
        _regions.SetSource("party", new Vector3(20, 0, 4));
        Run(3);
        Assert.IsTrue(_world.View.TryGetGround(Find("purse"), out NavigationPlace place));
        Assert.AreEqual(20, place.Position.X);
        Assert.AreSequenceEqual(["east 7", "west 7"], asked.Distinct().Order());
        Assert.HasCount(save == "none" ? 2 : 6, asked);
    }

    [TestMethod]
    public void MuchThatTheGameAddsComesOverSeveralStepsAlsoWithASaveInBetween()
    {
        PlacedThing[] many = [];
        _options = _options with { AddedThings = (_, region) => region == "west" ? many : [] };
        Build();
        many = [.. Enumerable.Range(0, 600).Select(index => Added($"coin_{index}", new(1 + (index % 12), 0, 1 + (index % 6)), "coin"))];
        _regions.SetSource("party", InHall);
        Run(3);
        Assert.IsFalse(_regions.IsReady("west"));
        SaveAndLoad();
        ComeBack();
        Run(20);

        Assert.IsTrue(_regions.IsReady("west"));
        Assert.IsTrue(Array.TrueForAll(many, thing => _world.View.TryFind(thing.Id, out _)));
    }

    [TestMethod]
    public void WhatTheGameAddsWronglyIsReportedAndLeftOut()
    {
        EntityVolume box = new(VolumeShape.Box(Vector3.One, 0));
        _options = _options with
        {
            AddedThings = (_, region) => region != "west" ? throw new InvalidOperationException("no") :
            [
                Added("guard", new(3, 0, 6)), Added("far", FarInField), Added("nowhere", new(3, 0, 60)), Added("chest", new(3, 0, 6), "chest"),
                Added("twice", new(3, 0, 6)), Added("twice", new(4, 0, 6)), new(new("place"), new(3, 0, 6), volume: box),
            ],
        };
        Build();
        _world.ThrowsOnRuleError = false;
        Run(1);
        _regions.SetSource("party", InHall);
        _regions.SetSource("other", FarInField);
        _regions.Update();
        _regions.MarkLoaded("west");
        _regions.MarkLoaded("east");
        _regions.Update();
        Assert.AreSequenceEqual(
            ["'chest'", "'far'", "'guard'", "'nowhere'", "'place'", "'twice'", "What"], _world.Errors.Select(static error => error.Exception.Message.Split([',', ' '])[0]).Order(StringComparer.Ordinal));
        Run(3);
        Assert.AreEqual(3, _world.View.GetPlace(Find("twice")).Position.X);
        Assert.IsFalse(_world.View.TryFind(new("nowhere"), out _));
    }

    private PlacedThing Added(string id, Vector3 at, string what = "wolf", float respawnChance = 0, bool resetsOnLoad = false) =>
        new(new(id), at, new DefinitionReference<EntityDefinition>(_entities.Find(new(what))!), respawnChance: respawnChance, resetsOnLoad: resetsOnLoad);

    [TestMethod]
    public void WhatRespawnsIsNotMadeAgainDead()
    {
        _files["levels/west.json"] = """[{ "id": "guard", "what": "wolf", "at": [2, 0, 2], "respawns": true }]""";
        Start();
        _world.Request(_life.Kill, new Kill(Find("guard")));
        Run(2);

        GoAway(isLoaded: false);
        Assert.AreEqual("", Changed());
        ComeBack();

        Assert.AreEqual(100, LifeOf("guard"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnItemThatSomebodyTookIsGoneFromItsPlaceUntilItIsLaidDown(bool isLoaded)
    {
        Start();
        EntityId coin = Find("coin_on_the_table");
        EntityId guard = Find("guard");
        _world.MoveItems(new MoveItems([new ItemMove(coin, default, guard)]));
        Run(2);
        Assert.AreSequenceEqual([new DefinitionId("coin_on_the_table")], _regions.Gone);

        GoAway(isLoaded);
        ComeBack();
        Assert.AreEqual("coin coin", Held("guard"));
        Assert.IsTrue(_world.View.TryGetHolder(coin = Find("coin_on_the_table"), out guard));

        Vector3 there = new(9, 0, 3);
        _world.MoveItems(new MoveItems([new ItemMove(coin, guard, default) { Place = new(there), Facing = 1 }]));
        Run(2);
        GoAway(isLoaded);
        ComeBack();

        coin = Find("coin_on_the_table");
        Assert.IsTrue(_world.View.TryGetGround(coin, out NavigationPlace place));
        Assert.AreEqual((there, 1f, "coin"), (place.Position, _world.View.GetFacing(coin), Held("guard")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AsManyOfAPileLieThereAsWereLeft(bool isLoaded)
    {
        _files["entities/arrow.json"] = """[{ "id": "arrow", "isItem": true, "stack": 20 }]""";
        _files["levels/west.json"] = """[{ "id": "guard", "what": "wolf", "at": [2, 0, 2] }, { "id": "arrows", "what": "arrow", "amount": 12, "at": [1, 0, 6] }]""";
        Start();
        GoAway(isLoaded);
        Assert.AreEqual("", Changed());
        ComeBack();
        Assert.AreEqual(12, _world.View.GetCount(Find("arrows")));

        // One that is left is as its definition says, though not as the level says.
        _world.MoveItems(new MoveItems([new ItemMove(Find("arrows"), default, Find("guard")) { Count = 11 }]));
        Run(2);
        UseWorld(WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema));
        ComeBack();
        Assert.AreEqual(1, _world.View.GetCount(Find("arrows")));

        GoAway(isLoaded);
        ComeBack();
        Assert.AreEqual(1, _world.View.GetCount(Find("arrows")));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void PilesThatWereTakenIntoOneDoNotComeBackUnlessTheyRespawn(bool isLoaded, bool isSavedBetween)
    {
        _files["entities/arrow.json"] = """[{ "id": "arrow", "isItem": true, "stack": 20 }]""";
        _files["levels/west.json"] = """
            [{ "id": "guard", "what": "wolf", "at": [2, 0, 2] }, { "id": "arrows", "what": "arrow", "amount": 12, "at": [1, 0, 6] },
             { "id": "more_arrows", "what": "arrow", "amount": 5, "at": [2, 0, 6] }, { "id": "new_arrows", "what": "arrow", "amount": 3, "at": [3, 0, 6], "respawns": true }]
            """;
        Start();
        ItemMove[] takes = [Take("arrows"), Take("more_arrows"), Take("new_arrows")];
        if (isSavedBetween)
        {
            _world.MoveItems(new MoveItems(takes[..1]));
            Run(1);
            SaveAndLoad();
            takes = takes[1..];
        }
        _world.MoveItems(new MoveItems(takes));
        Run(2);
        Assert.AreEqual("20", Arrows());

        GoAway(isLoaded);
        ComeBack();

        Assert.AreEqual("20 3", Arrows());
        Assert.AreEqual((false, false, 3), (_world.View.TryFind(new("arrows"), out _), _world.View.TryFind(new("more_arrows"), out _), _world.View.GetCount(Find("new_arrows"))));

        ItemMove Take(string name) => new(Find(name), default, Find("guard")) { Joins = true };
    }

    [TestMethod]
    public void APileRespawnsAlsoIfItsNameEndsWhileSomebodyHasIt()
    {
        _files["entities/arrow.json"] = """[{ "id": "arrow", "isItem": true, "stack": 20 }]""";
        _files["levels/west.json"] = """[{ "id": "arrows", "what": "arrow", "amount": 3, "at": [3, 0, 6], "respawns": true }]""";
        Start();
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(FarInField)) with { Name = new("hero") });
        Run(1);
        _world.MoveItems(new MoveItems([new ItemMove(Find("arrows"), default, hero)]));
        GoAway(isLoaded: false);
        ComeBack();
        Assert.AreEqual("3", Arrows());

        GoAway(isLoaded: false);
        _world.Create(_entities.Make(new DefinitionId("arrow")) with { Item = new NewItem(hero) { Count = 2, Joins = true } });
        Run(1);
        ComeBack();
        Assert.AreEqual("5 3", Arrows());
    }

    // The largest first, wherever they are.
    private string Arrows()
    {
        List<EntityId> all = [];
        _world.View.FindItemsNear(InHall, 100, all);
        foreach (string name in (string[])["guard", "hero"])
        {
            if (_world.View.TryFind(new(name), out EntityId who))
            {
                List<EntityId> held = [];
                _world.View.FindHeld(who, held);
                all.AddRange(held);
            }
        }
        return string.Join(' ', all.Where(one => _entities.IsOrHasMark(_world.View, one, new("arrow"))).Select(_world.View.GetCount).OrderDescending());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatIsTakenFromAChestOrPutIntoItAsItIsRemovedIsThereOnce(bool isPutIn)
    {
        int moved = 0;
        // Also in the step in which the time of the chest is up.
        for (int wait = 1; wait <= 40; wait++)
        {
            Build();
            _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(FarInField)) with { Name = new("hero") });
            ComeBack();
            _regions.SetSource("party", FarInField);
            Run(wait);
            if (!_world.View.TryFind(new("old_chest"), out EntityId chest))
            {
                break;
            }
            (EntityId from, EntityId to) = isPutIn ? (Find("hero"), chest) : (chest, Find("hero"));
            List<EntityId> held = [];
            _world.View.FindHeld(from, held);
            _world.MoveItems(new MoveItems([new ItemMove(held[0], from, to)]));
            Run(50);
            moved += Held("hero") == "coin" ? 0 : 1;
            ComeBack();

            Assert.AreEqual("coin coin sword", string.Join(' ', $"{Held("hero")} {Held("old_chest")}".Split(' ', StringSplitOptions.RemoveEmptyEntries).Order()), $"after {wait} steps");
        }
        Assert.IsGreaterThan(5, moved);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStoreKeepsItsGoodsAndWhatItHasDrawn(bool isLoaded)
    {
        _files["loot/all.json"] = """[{ "id": "coins", "pools": [{ "entries": [{ "item": "coin", "endless": true }] }] }]""";
        _files["entities/stall.json"] = $$"""
            [{ "id": "stall", {{Box}}, "rules": { "store": { "rule": "items:store", "price": { "gold": 1 }, "stock": { "drawn": { "table": "coins" }, "other": { "takesRest": true } } } } }]
            """;
        _files["levels/west.json"] = """[{ "id": "stall", "what": "stall", "at": [6, 0, 2] }, { "id": "coin_on_the_table", "what": "coin", "at": [1, 0, 6] }]""";
        Start();
        _world.Attach(Find("stall"), new DrawStock(new("drawn")));
        _world.MoveItems(new MoveItems([new ItemMove(Find("coin_on_the_table"), default, Find("stall"))]));
        Run(3);
        Assert.AreEqual((true, 1, 1), Stock());

        GoAway(isLoaded);
        ComeBack();

        Assert.AreEqual((true, 1, 1), Stock());
        _world.MoveItems(new MoveItems([new ItemMove(Goods("drawn")[0], Find("stall"), default) { Place = new(new(1, 0, 6)) }]));
        Run(3);
        Assert.AreEqual((true, 1, 1), Stock());

        (bool IsDrawn, int Drawn, int Other) Stock() => (_stores.IsDrawn(_world.View, Find("stall"), new("drawn")), Count("drawn"), Count("other"));

        int Count(string group) => Goods(group).Count;

        List<EntityId> Goods(string group)
        {
            List<EntityId> goods = [];
            _stores.GetGoods(_world.View, Find("stall"), new(group), goods);
            return goods;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoHasANameIsWhereTheyWereLeftAndWhatTheGameNames(bool isLoaded)
    {
        Start(_options with { Lasts = (view, who) => view.TryGetName(who, out _) || _entities.IsOrHasMark(view, who, new("sword")) });
        Vector3 there = new(9, 0, 5);
        EntityId tom = _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(there), facing: 1) with { Name = new("old_tom") });
        _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new(12, 0, 5))));
        _world.Create(_entities.Make(new DefinitionId("sword"), new NavigationPlace(new(11, 0, 2)), facing: 2));
        _world.Create(_entities.Make(new DefinitionId("coin"), new NavigationPlace(new(11, 0, 3))));
        _world.Create(_entities.Make(new DefinitionId("door"), new NavigationPlace(new(13, 0, 2)), facing: 0.5f) with { Name = new("tent") });
        Run(2);
        _world.Create(new NewEntity { Name = new("ring"), States = _entities.Make(new DefinitionId("coin")).States, Item = new NewItem(tom) });
        _world.Request(_life.SetLife, new(tom, 40));
        _world.Request(_mechanisms.Move, new(Find("tent"), "open"));
        Run(10);
        Volume tent = _world.View.GetVolume(Find("tent"));

        // Twice, since a record that is not dropped would make each once more.
        for (int visit = 0; visit < 2; visit++)
        {
            GoAway(isLoaded);
            Assert.IsFalse(_world.View.TryFind(new("old_tom"), out _));
            ComeBack();
            if (isLoaded)
            {
                SaveAndLoad();
                ComeBack();
            }

            Assert.AreEqual((there, 1f, 100.0, "coin coin"), (_world.View.GetPlace(Find("old_tom")).Position, _world.View.GetFacing(Find("old_tom")), LifeOf("old_tom"), Held("old_tom")));
            Assert.IsTrue(_world.View.TryGetHolder(Find("ring"), out _));
            Assert.AreEqual("open", PositionOf("tent"));
            Volume now = _world.View.GetVolume(Find("tent"));
            Assert.AreEqual(0, Vector3.Distance(tent.Position, now.Position) + MathF.Abs(tent.Shape.Facing - now.Shape.Facing), 0.001f);
            Assert.AreEqual("coin sword wolf wolf", Around());
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoDiedWhereNoLevelPlacesThemLiesThereWithTheirThings(bool isLoaded)
    {
        Start();
        Vector3 there = new(9, 0, 5);
        EntityId tom = _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(there), facing: 1) with { Name = new("old_tom") });
        Run(2);
        _world.Request(_life.Kill, new Kill(tom));
        Run(2);

        GoAway(isLoaded);
        Assert.IsFalse(_world.View.TryFind(new("old_tom"), out _));
        ComeBack();

        tom = Find("old_tom");
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(_world.View, tom));
        Assert.AreEqual((there, 1f, "coin"), (_world.View.GetPlace(tom).Position, _world.View.GetFacing(tom), Held("old_tom")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SomebodyOfALevelWhoLeftItAndWasMadeAgainElsewhereStaysThere(bool isLoaded)
    {
        Start();
        ThingRecord record = _entities.TakeRecord(_world.View, Find("guard"), withAmounts: false);
        _world.Remove(Find("guard"));
        Run(2);
        Vector3 there = new(9, 0, 5);
        _world.Create(_entities.Make(record, new NavigationPlace(there), facing: 1));
        Run(2);

        GoAway(isLoaded);
        Assert.IsTrue(WorldRegions.WillBeMade(_world.View, new("guard")));
        ComeBack();

        Assert.AreEqual((there, 1f), (_world.View.GetPlace(Find("guard")).Position, _world.View.GetFacing(Find("guard"))));
        Assert.AreEqual("coin wolf", Around());

        _world.Remove(Find("guard"));
        Run(2);
        GoAway(isLoaded);
        ComeBack();
        Assert.IsFalse(_world.View.TryFind(new("guard"), out _));
    }

    [TestMethod]
    public void WhoWasLeftIsNotMadeAgainIfSomebodyElseHasTheirName()
    {
        Start();
        foreach (string name in (string[])["old_tom", "young_tom"])
        {
            _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new(9, 0, 5))) with { Name = new(name) });
        }
        Run(2);
        GoAway(isLoaded: false);
        List<LeftThingDropped> told = [];
        _world.Events.Listen<LeftThingDropped>(happened => told.Add(happened.Event));
        EntityId other = _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(FarInField)) with { Name = new("old_tom") });
        _regions.AddSource(other);
        Run(2);

        for (int visit = 0; visit < 2; visit++)
        {
            ComeBack();
            Find("young_tom");
            Assert.AreEqual(other, Find("old_tom"));
            GoAway(isLoaded: false);
        }

        LeftThingDropped dropped = Assert.ContainsSingle(told);
        Assert.AreEqual((other, new DefinitionId("old_tom")), (dropped.Other, dropped.Record.Name!.Value));
    }

    [TestMethod]
    public void ASaveTakesDownWhatTheRegionsWouldKeepAndTheWorldGoesOn()
    {
        Start(_options with { Lasts = (view, who) => view.TryGetName(who, out _) || _entities.IsOrHasMark(view, who, new("sword")) });
        _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new(9, 0, 5)), facing: 1) with { Name = new("old_tom") });
        _world.Create(_entities.Make(new DefinitionId("sword"), new NavigationPlace(new(11, 0, 2)), facing: 2));
        _world.Request(_mechanisms.Move, new(Find("north_door"), "open"));
        _world.Request(_life.Kill, new Kill(Find("guard")));
        _world.Remove(Find("coin_on_the_table"));
        List<EntityId> held = [];
        _world.View.FindHeld(Find("old_chest"), held);
        _world.Remove(held[0]);
        Run(5);

        byte[] before = Save();
        string awake = Describe(_regions.TakeRecords([]));
        WorldRecord record = WorldRecord.Take(_world, []);
        byte[] atOnce = WorldRecord.Take(_world, []).ToJson();
        Assert.AreSequenceEqual(before, Save());
        _regions.SetSource("party", FarInField);
        Run(3);
        Assert.IsTrue(_world.View.IsAway(Find("guard")));
        string asleep = Describe(_regions.TakeRecords([]));
        GoAway(isLoaded: false);
        string kept = Describe(_regions.TakeRecords([]));

        Assert.StartsWith("coin_on_the_table | guard north_door old_chest | ", kept);
        Assert.AreEqual((kept, kept), (awake, asleep));

        ComeBack();
        RegionRecords apart = _regions.TakeRecords([Find("guard"), Find("old_tom")]);
        Assert.AreEqual("coin_on_the_table guard", string.Join(' ', apart.Gone));
        Assert.AreEqual("north_door old_chest", string.Join(' ', apart.Changed.Select(static one => one.Name)));
        Assert.ContainsSingle(apart.Left);

        Assert.AreSequenceEqual(atOnce, record.ToJson());
        UseWorld(WorldRecord.FromJson(atOnce).CreateWorld(_schema));
        Assert.AreEqual(kept, Describe(_regions.TakeRecords([])));
        ComeBack();
        Assert.AreEqual(("open", "coin", LifeCondition.Dead), (PositionOf("north_door"), Held("old_chest"), _life.GetCondition(_world.View, Find("guard"))));
        Assert.AreEqual("sword wolf wolf", Around());

        static string Describe(RegionRecords records) => string.Join(" | ",
            string.Join(' ', records.Gone),
            string.Join(' ', records.Changed.Select(static one => one.Name)),
            string.Join(' ', records.Changed.Select(static one => $"{one.Lies} {System.Text.Encoding.UTF8.GetString(one.Thing.Utf8.Value.AsSpan())}")),
            string.Join(' ', records.Left.Select(static one => $"{one.At} {one.Facing} {System.Text.Encoding.UTF8.GetString(one.Thing.Utf8.Value.AsSpan())}")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASaveOnlyCopiesWhatWasKeptBefore(bool hasFactThatResets)
    {
        const string Coin = """{"definition":"coin"}""";
        if (hasFactThatResets)
        {
            _files["facts/all.json"] = """[{ "id": "alarmed", "type": "flag", "of": "actor", "resetsOnLoad": true }]""";
        }
        Start();
        const int Count = 5000;
        DefinitionId[] names = [.. Enumerable.Range(0, Count).Select(static index => new DefinitionId($"thing_{index * 7919 % Count}"))];
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        WorldRegions.GiveRecords(world, _map.States, new([.. names.Select(static name => new DefinitionId($"gone_{name}"))], [.. names.Select(name => new SavedChange(name, 0, RecordText.Of(new ThingRecord(new("coin"))), null))], [], []));
        UseWorld(world);
        Run(2);
        WriteAll(_regions.TakeRecords([], _schema.FactResets));

        long before = GC.GetAllocatedBytesForCurrentThread();
        RegionRecords records = _regions.TakeRecords([], _schema.FactResets);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual((Count, Count), (records.Gone.Count, records.Changed.Count));
        Assert.AreSequenceEqual(records.Changed.Select(static change => change.Name.Value).Order(StringComparer.Ordinal), records.Changed.Select(static change => change.Name.Value));
        long copied = Count * (Unsafe.SizeOf<DefinitionId>() + Unsafe.SizeOf<SavedChange>());
        Assert.IsLessThan(copied + 20_000, bytes);

        before = GC.GetAllocatedBytesForCurrentThread();
        WriteAll(records);
        Assert.IsLessThan(20_000, GC.GetAllocatedBytesForCurrentThread() - before);

        static void WriteAll(RegionRecords records)
        {
            foreach (SavedChange change in records.Changed)
            {
                Assert.AreEqual(Coin.Length, change.Thing.Utf8.Value.Length);
            }
        }
    }

    [TestMethod]
    public void EachSaveLeavesOutTheFactsThatResetOfWhatIsKept()
    {
        _files["facts/all.json"] = """
            [{ "id": "alarmed", "type": "flag", "of": "actor", "resetsOnLoad": true }, { "id": "met", "type": "flag", "of": "actor" }]
            """;
        Start();
        _world.SetFact(new(_facts["alarmed"], 1, Find("guard")));
        _world.SetFact(new(_facts["met"], 1, Find("guard")));
        _world.Request(_mechanisms.Move, new(Find("north_door"), "open"));
        Run(5);
        GoAway(isLoaded: false);

        byte[] first = WorldRecord.Take(_world, []).ToJson();
        Assert.AreSequenceEqual(first, WorldRecord.Take(_world, []).ToJson());
        Assert.DoesNotContain("alarmed", System.Text.Encoding.UTF8.GetString(first));

        // The world that goes on still has it.
        ComeBack();
        Assert.AreEqual((1, 1), (_world.View.GetFact(_facts["alarmed"], Find("guard")), _world.View.GetFact(_facts["met"], Find("guard"))));

        UseWorld(WorldRecord.FromJson(first).CreateWorld(_schema));
        Assert.AreSequenceEqual(first, WorldRecord.Take(_world, []).ToJson());
        ComeBack();
        Assert.AreEqual((0, 1), (_world.View.GetFact(_facts["alarmed"], Find("guard")), _world.View.GetFact(_facts["met"], Find("guard"))));
        Assert.AreEqual("open", PositionOf("north_door"));
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("full")]
    [DataRow("waypoint")]
    public void WhoBelongsToNoLevelStaysWhereTheyAreLeft(string save)
    {
        Start();
        Free("guard");
        Vector3 there = new(40, 0, 4);
        _world.PutBodies([new BodyPlacement(Find("guard"), new NavigationPlace(there), Facing: 1)]);
        Stay(there);
        Assert.IsFalse(_regions.IsLoaded("west"));
        Load(save);
        Stay(there);
        AssertThere();

        Stay(InHall);
        Assert.IsFalse(_regions.IsLoaded("east"));
        Assert.AreEqual("coin", Around());
        Load(save);
        Stay(there);
        AssertThere();

        _world.Remove(Find("guard"));
        Run(2);
        Load(save);
        Stay(InHall);
        Stay(there);
        Assert.IsFalse(_world.View.TryFind(new("guard"), out _));

        void AssertThere() => Assert.AreEqual((there, 1f, "coin"), (_world.View.GetPlace(Find("guard")).Position, _world.View.GetFacing(Find("guard")), Held("guard")));

        void Stay(Vector3 at)
        {
            _regions.SetSource("party", at);
            Run(5 * 10);
        }
    }

    [TestMethod]
    [DataRow(false, "none")]
    [DataRow(false, "waypoint")]
    [DataRow(true, "none")]
    [DataRow(true, "full")]
    [DataRow(true, "waypoint")]
    public void WhoBelongsToNoLevelDoesNotRespawn(bool dies, string save)
    {
        _files["levels/west.json"] = """[{ "id": "guard", "what": "wolf", "at": [2, 0, 2], "respawns": true }]""";
        Start();
        Free("guard");
        EntityId guard = Find("guard");
        if (dies)
        {
            _world.Request(_life.Kill, new Kill(guard));
        }
        else
        {
            _world.Remove(guard);
        }
        Run(2);

        // Twice, since the first load could have lost that they belong to none.
        for (int visit = 0; visit < 2; visit++)
        {
            GoAway(isLoaded: false);
            Load(save);
            ComeBack();
        }

        Assert.AreEqual(dies, _world.View.TryFind(new("guard"), out guard) && _life.GetCondition(_world.View, guard) == LifeCondition.Dead);
        Assert.AreEqual(dies ? "wolf" : "", Around());
    }

    [TestMethod]
    public void WhoIsInTheGroupOfASourceIsStillInItWhenSomebodyComesBack()
    {
        Start();
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(InHall)));
        EntityId party = _world.Create(_entities.Make(new DefinitionId("band")));
        _world.Attach(hero, new Member(party));
        _world.Attach(Find("guard"), new Member(party));
        _regions.AddSource(hero);
        Run(1);

        _world.PutBodies([new BodyPlacement(hero, new NavigationPlace(FarInField))]);
        GoAway(isLoaded: false);
        Assert.IsTrue(_world.View.IsAway(Find("guard")));
        ComeBack();

        Assert.IsTrue(!_world.View.IsAway(Find("guard")) && _world.View.TryGetGroup(Find("guard"), out EntityId group) && group == party);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoLeavesThePartyAndStillBelongsToTheirLevelIsWarnedOf(bool isFreed)
    {
        Start();
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(InHall)));
        EntityId party = _world.Create(_entities.Make(new DefinitionId("band")));
        _world.Attach(hero, new Member(party));
        EntityId member = _world.Attach(Find("guard"), new Member(party));
        _regions.AddSource(hero);
        if (isFreed)
        {
            Free("guard");
        }
        Run(2);

        _world.End(member);
        Run(1);

        Assert.AreEqual(isFreed ? 0 : 1, _warnings.Count(static one => one.Contains("'guard' has left the party", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALoadMakesNobodyAnewWhoBelongsToNoLevel(bool isRemoved)
    {
        _files["levels/west.json"] = """[{ "id": "guard", "what": "wolf", "at": [2, 0, 2], "resetsOnLoad": true }]""";
        Start();
        Free("guard");
        Vector3 there = new(9, 0, 5);
        if (isRemoved)
        {
            _world.Remove(Find("guard"));
        }
        else
        {
            _world.PutBodies([new BodyPlacement(Find("guard"), new NavigationPlace(there))]);
        }
        Run(2);

        Load("waypoint");
        ComeBack();

        Assert.AreEqual(isRemoved ? "" : "wolf", Around());
        if (!isRemoved)
        {
            Assert.AreEqual(there, _world.View.GetPlace(Find("guard")).Position);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatContentNamesHasAPlaceAlsoWhileItsRegionIsAway(bool isLoaded)
    {
        _files["levels/west.json"] = $$"""
            [{ "id": "guard", "what": "wolf", "at": [2, 0, 2] }, { "id": "victim", "what": "wolf", "at": [3, 0, 2] }, { "id": "coin_on_the_table", "what": "coin", "at": [1, 0, 6] },
             { "id": "old_chest", "what": "chest", "at": [6, 0, 2] }, { "id": "ghost", "what": "wolf", "at": [2, 0, 6], "rules": { "hidden": { "rule": "things:hidden" } } },
             { "id": "spy", "what": "wolf", "at": [3, 0, 6], "rules": { "hidden": { "rule": "things:hidden" } } },
             { "id": "lever", {{Box.Replace("} }", "}, \"offset\": [0, 1, 0] }")}}, "at": [7, 0, 7] }]
            """;
        Start();
        NamedPlaces places = new(_levels);
        _world.Request(_life.Kill, new Kill(Find("victim")));
        _world.PutBodies([new BodyPlacement(Find("guard"), new NavigationPlace(new(5, 0, 5)))]);
        _world.Attach(new Attach(Find("old_chest"), new Hidden()) { IsLasting = true });
        _world.Attach(Find("spy"), new Show());
        EntityId coin = Find("coin_on_the_table");
        _world.MoveItems(new MoveItems([new ItemMove(coin, default, Find("guard"))]));
        Run(1);
        Assert.AreEqual(("5 0 5", "", "", "7 1 7", "2 0 6 hidden"), (Show("guard"), Show("victim"), Show("coin_on_the_table"), Show("lever"), Show("ghost")));

        _world.Leave(Find("spy"));
        _world.Leave(Find("ghost"), staysInVolumes: true);
        Run(1);
        Assert.AreEqual(("", "2 0 6 hidden"), (Show("spy"), Show("ghost")));
        _world.Return(Find("spy"));
        _world.Return(Find("ghost"));

        _world.MoveItems(new MoveItems([new ItemMove(coin, Find("guard"), default) { Place = new(new Vector3(9, 0, 5)) }]));
        Run(1);
        GoAway(isLoaded);

        Assert.AreEqual(("2 0 2 west", "", "9 0 5 west", "7 1 7 west"), (Show("guard"), Show("victim"), Show("coin_on_the_table"), Show("lever")));
        Assert.AreEqual(("2 0 6 west hidden", "3 0 6 west", "6 0 2 west hidden"), (Show("ghost"), Show("spy"), Show("old_chest")));

        string Show(string name)
        {
            if (!places.TryFind(_world.View, new(name), out NamedPlace place))
            {
                return "";
            }
            Assert.AreEqual(place.Region is null, _world.View.Exists(place.Who));
            return $"{place.At.X} {place.At.Y} {place.At.Z} {place.Region}".Trim() + (place.IsHidden ? " hidden" : "");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoBelongsToNoLevelHasThePlaceWhereTheyWereLeft(bool isLoaded)
    {
        Start();
        Free("guard");
        _world.PutBodies([new BodyPlacement(Find("guard"), new NavigationPlace(new(9, 0, 5)))]);
        Run(1);

        GoAway(isLoaded);

        Assert.IsTrue(new NamedPlaces(_levels).TryFind(_world.View, new("guard"), out NamedPlace place));
        Assert.AreEqual(new NamedPlace(new("guard"), default, new(9, 0, 5), "west", IsHidden: false), place);
    }

    public void Dispose() => _regions?.Dispose();

    private void Free(string name)
    {
        _world.Request(_map.FreeFromLevels, new FreeFromLevels(_world.Entity, [new(name)]));
        Run(1);
    }

    private void Load(string save)
    {
        if (save == "full")
        {
            SaveAndLoad();
        }
        else if (save == "waypoint")
        {
            Assert.IsTrue(_world.TrySettle());
            UseWorld(WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema));
        }
    }

    private void Start(RegionOptions? options = null)
    {
        _options = options ?? _options;
        Build();
        ComeBack();
    }

    private void Build()
    {
        GameSetup setup = new(_files);
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddRule("test:home", 1, new HomeRule());
        setup.Rules.AddRule("test:shuts", 1, new ShutsRule());
        setup.Rules.AddRule("test:warms", 1, new WarmsRule());
        setup.Rules.AddRule("test:warm", 1, new WarmRule());
        _life = setup.Rules.AddLife(new Hundred());
        setup.Rules.AddGroups(new GroupOptions());
        setup.AddStances();
        setup.AddHiding();
        _map = setup.AddPieces();
        _mechanisms = setup.AddMechanisms();
        setup.AddClocks();
        _usables = setup.AddUsables(new UsableOptions
        {
            Mechanisms = _mechanisms,
            Movement = setup.Rules.AddMovement(new MovementOptions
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
                AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            }),
            Orders = setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
        });
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.IsItem ? [] : [_life.WithFull()] });
        setup.AddAmounts();
        _stores = setup.AddStores();
        _levels = setup.AddLevels(_entities);
        _facts = setup.Facts;
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        _schema = schema;
        UseWorld(new World(schema, ticksPerSecond: 10, seed: 1, logger: new Warnings(_warnings)));
    }

    private void UseWorld(World world)
    {
        _regions?.Dispose();
        _world = world;
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, _options);
    }

    private void ComeBack()
    {
        _regions.SetSource("party", InHall);
        Run(3);
    }

    // Until the regions have let go of all that is in the hall.
    private void GoAway(bool isLoaded)
    {
        _regions.SetSource("party", FarInField);
        Run(5 * 10);
        Assert.IsFalse(_regions.IsLoaded("west"));
        if (isLoaded)
        {
            SaveAndLoad();
        }
    }

    private void SaveAndLoad() => UseWorld(World.Load(_schema, Save()));

    private byte[] Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream save = new();
        using (Utf8JsonWriter writer = new(save))
        {
            snapshot.Write(writer);
        }
        return save.ToArray();
    }

    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            foreach (string region in _regions.WantedRegions.Concat(_regions.RegionsToBring).Where(region => !_regions.IsLoaded(region)).ToList())
            {
                _regions.MarkLoaded(region);
            }
            while (_regions.TryLetGo(static _ => false, out _))
            {
            }
            _regions.Update();
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private EntityId Find(string name) => _world.View.TryFind(new(name), out EntityId found) ? found : throw new AssertFailedException($"There is no '{name}'.");

    private string PositionOf(string name) => _mechanisms.TryGet(_world.View, Find(name), out MechanismStatus status) ? status.Position ?? "" : "none";

    private double LifeOf(string name) => _world.View.Get(Find(name), _life);

    private string Held(string name)
    {
        List<EntityId> held = [];
        _world.View.FindHeld(Find(name), held);
        return string.Join(' ', held.Select(item => _entities.TryGet(_world.View, item, out EntityDefinition? what) ? what.Id.Value : "?"));
    }

    // Whoever stands or lies in the hall, by what they are.
    private string Around()
    {
        List<EntityId> all = [];
        _world.View.FindPlaced(all);
        return string.Join(' ', all.Where(one => !_world.View.IsVolume(one)).Select(one => _entities.TryGet(_world.View, one, out EntityDefinition? what) ? what.Id.Value : "?").Order());
    }

    private string Changed()
    {
        List<string> names = [];
        foreach (ListEntry<SavedChange> change in _world.Store.Entries(_world.Entity, _map.States.Changed))
        {
            names.Add(change.Value.Name.Value);
        }
        return string.Join(' ', names);
    }
}

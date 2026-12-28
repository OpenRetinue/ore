// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Spawning;

[TestClass]
public sealed class SpawnerTests
{
    private const string Body = "\"body\": { \"radius\": 0.4, \"height\": 1.8 }";
    private const string Spot = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [2, 2, 2], \"facing\": 0 } }";

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Brief : RuleParameters;

    private sealed record Fleeting : RuleParameters;

    private sealed record Saying(DefinitionId Id, Condition When) : IDefinition;

    private sealed class BriefRule : Rule<Brief>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened) => rule.End();
    }

    private sealed class FleetingRule(Life life) : Rule<Fleeting>, IReactTo<Attached>
    {
        private readonly Life _life = life;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.Request(_life.Kill, new Kill(rule.Owner));
            rule.Remove(rule.Owner);
        }
    }

    private sealed record Doomed(bool IsRemoved) : RuleParameters;

    private sealed class DoomedRule(Life life) : Rule<Doomed>, IReactTo<WaveBegan>
    {
        private readonly Life _life = life;

        public void React(RuleContext rule, in WaveBegan happened)
        {
            if (happened.Wave == 0)
            {
                return;
            }
            if (Parameters(rule).IsRemoved)
            {
                rule.Remove(rule.Owner);
            }
            else
            {
                rule.Request(_life.Kill, new Kill(rule.Owner));
            }
        }
    }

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

    private readonly List<string> _told = [];
    private readonly List<string> _warnings = [];
    private int _deaths;
    private Life _life = null!;
    private Operation<TurnCycle, TurnCycle> _turn = null!;
    private Spawners _spawners = null!;
    private EntityDefinitions _entities = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private EntityId _nest;
    private bool _fails;

    [TestMethod]
    public void WrongSpawnerIsAProblem() =>
        WrongRecords.AssertEachIsAProblem(
            "entities/all.json",
            records => Build("\"what\": \"goblin\", \"alive\": 1", hasOptions: false, moreEntities: $"\n{records},"),
            [
                new(""" "what": "goblin" """, "'alive', 'inAll'"),
                new(""" "what": "goblin", "table": "goblins", "alive": 1 """, "either 'what'"),
                new(""" "waves": [{ "what": "goblin", "alive": 1 }, { "what": "goblin", "inAll": 1 }] """, "each but the last"),
                new(""" "what": "goblin", "alive": 1, "keepsBeat": true """, "'keepsBeat' needs 'every'"),
                new(""" "what": "goblin", "alive": 1, "every": 1, "replacesAfter": 2, "keepsBeat": true """, "'keepsBeat' needs 'every'"),
                new(""" "what": "goblin", "alive": 1, "waitsWhileNear": 6 """, "CountsAsNear"),
                new(""" "what": "goblin", "alive": 1, "firstAtOnce": true """, "'firstAtOnce' needs"),
                new(""" "what": "goblin", "alive": 1, "respawnsAfter": 6 """, "'respawnsAfter'"),
                new(""" "what": "goblin", "inAll": 1, "respawnsAfter": 0 """, "'respawnsAfter'"),
                new(""" "what": "ball", "alive": 1 """, "'ball' is shot"),
                new(""" "what": "goblin", "alive": 1, "at": ["wisp"] """, "neither a body nor a volume"),
                new(""" "waves": [{ "what": "goblin", "inAll": 1 }, { "what": "ball", "alive": 1 }] """, "'ball' is shot"),
                new(""" "table": "spoils", "alive": 1 """, "whom only 'drops' has"),
                new(""" "waves": [{ "what": "goblin", "inAll": 1 }, { "table": "spoils", "alive": 1 }] """, "whom only 'drops' has"),
                new(""" "table": "horde", "alive": 1 """, "gives several of 'goblin'"),
                new(""" "table": "mixed", "alive": 1 """, "its later pools do nothing"),
            ],
            static members => $$""" {{Body}}, "rules": { "spawner": { "rule": "entities:spawner", {{members}} } } """);

    [TestMethod]
    [DataRow("alive_from(near) < 1")]
    [DataRow("made_by(near) > 1")]
    public void AskingAThingThatSpawnsNothingIsAProblem(string when)
    {
        ContentProblem problem = Assert.ContainsSingle(Build("\"what\": \"goblin\", \"alive\": 1", when: when));

        Assert.AreEqual("sayings/all.json", problem.Path);
        Assert.Contains("'near' is no spawner", problem.Message);
    }

    [TestMethod]
    public void LimitCountsWhoeverIsLeftAndTheEndOfTheLastIsTold()
    {
        Start("\"what\": \"goblin\", \"alive\": 2, \"inAll\": 4, \"every\": 1");
        Run(40);
        Assert.HasCount(2, Alive());

        _world.Remove(Alive()[0]);
        Run(8);
        Assert.HasCount(1, Alive());
        Run(6);
        Assert.HasCount(2, Alive());
        Kill(Alive()[0]);
        Run(40);
        AssertTold("wave 0", "1", "2", "3", "4");

        Kill(Alive()[0]);
        Run(40);
        Assert.HasCount(1, Alive());
        AssertTold();
        Kill(Alive()[0]);
        Run(40);
        AssertTold("cleared");
    }

    [TestMethod]
    [DataRow("\"within\": 0")]
    [DataRow("\"waitsWhileNear\": 6")]
    public void WithoutRoomOrWithSomebodyNearNothingIsUsedUp(string setting)
    {
        Start($"\"at\": \"near\", {setting}, \"what\": \"goblin\", \"inAll\": 2, \"every\": 1", 10);
        Run(45);
        AssertTold("wave 0");

        _world.PutBodies([new BodyPlacement(_nest, new NavigationPlace(new Vector3(30, 0, 0)))]);
        Run(11);
        AssertTold("1");
        Assert.AreEqual(10, _world.View.GetPlace(Alive()[0]).Position.X);
    }

    [TestMethod]
    public void WithFirstAtOnceOnlyThoseAfterALossWaitUntilNobodyIsNear()
    {
        Start("\"at\": \"near\", \"waitsWhileNear\": 6, \"firstAtOnce\": true, \"what\": \"goblin\", \"inAll\": 2, \"respawnsAfter\": 1", 10);
        Run(5);
        AssertTold("wave 0", "1", "2");

        Kill(Alive()[0]);
        Run(45);
        AssertTold("wave 0");

        _world.PutBodies([new BodyPlacement(_nest, new NavigationPlace(new Vector3(30, 0, 0)))]);
        Run(11);
        AssertTold("3");
    }

    [TestMethod]
    public void WhoeverCannotBeAskedWhetherTheyAreNearKeepsNobodyWaiting()
    {
        _fails = true;
        Start("\"at\": \"near\", \"waitsWhileNear\": 6, \"what\": \"goblin\", \"inAll\": 2, \"every\": 1", 10);
        Run(15);
        AssertTold("wave 0", "1", "2");
    }

    [TestMethod]
    public void WhoeverIsMadeInABoxFacesAsItDoes()
    {
        Start("\"at\": [\"near\", \"far\"], \"what\": \"goblin\", \"inAll\": 4");
        Run(6);

        Assert.AreSequenceEqual([0, 1.5f, 0, 1.5f], Alive().Select(one => _world.View.GetFacing(one)));
    }

    [TestMethod]
    public void EachLossHasItsOwnClock()
    {
        Start("\"what\": \"goblin\", \"alive\": 3, \"replacesAfter\": 3");
        Run(5);
        AssertTold("wave 0", "1", "2", "3");

        Kill(Alive()[0]);
        Run(20);
        Kill(Alive()[0]);
        Run(8);
        AssertTold();
        Run(7);
        AssertTold("4");
        Run(12);
        AssertTold();
        Run(7);
        AssertTold("5");
    }

    [TestMethod]
    public void WithABeatALossWaitsForTheNextTurnAndAllWhoAreMissingComeTogether()
    {
        Start("\"what\": \"goblin\", \"alive\": 2, \"atOnce\": 2, \"every\": 4, \"keepsBeat\": true");
        RunTo(5);
        AssertTold("wave 0", "1", "2");
        Kill(Alive()[0]);
        RunTo(7.9f);
        AssertTold();
        RunTo(8.5f);
        AssertTold("3");

        RunTo(9);
        Kill(Alive()[0]);
        RunTo(11);
        Kill(Alive()[0]);
        RunTo(11.9f);
        AssertTold();
        RunTo(12.5f);
        AssertTold("4", "5");

        RunTo(18);
        Kill(Alive()[0]);
        RunTo(19.9f);
        AssertTold();
        RunTo(20.5f);
        AssertTold("6");
    }

    [TestMethod]
    public void BeatGoesOnWhileTheSpawnerIsAwayAndBeginsAnewWithEachStart()
    {
        Start("\"what\": \"goblin\", \"alive\": 1, \"every\": 4, \"keepsBeat\": true");
        RunTo(2);
        AssertTold("wave 0", "1");
        _world.Leave(_nest);
        _world.Remove(Alive()[0]);
        RunTo(14);
        _world.Return(_nest);
        RunTo(14.5f);
        AssertTold("2");
        Kill(Alive()[0]);
        RunTo(15.9f);
        AssertTold();
        RunTo(16.5f);
        AssertTold("3");

        _world.Request(_turn, new TurnCycle(_nest, false));
        RunTo(17);
        Kill(Alive()[0]);
        RunTo(22);
        AssertTold("cleared");
        _world.Request(_turn, new TurnCycle(_nest, true));
        RunTo(22.5f);
        AssertTold("4");
        Kill(Alive()[0]);
        RunTo(25.9f);
        AssertTold();
        RunTo(26.5f);
        AssertTold("5");
    }

    [TestMethod]
    public void WhoeverIsAwayCountsAndWhatWasMissedComesAsOneTurn()
    {
        Start("\"what\": \"goblin\", \"alive\": 4, \"every\": 1");
        Run(15);
        EntityId[] first = Alive();
        Assert.HasCount(2, first);
        foreach (EntityId one in (EntityId[])[_nest, .. first])
        {
            _world.Leave(one);
        }
        Run(60);
        _world.Remove(first[0]);
        Run(2);
        _world.Return(_nest);
        Run(5);
        Assert.HasCount(2, Alive());

        Run(60);
        Assert.HasCount(4, Alive());
        _world.Return(first[1]);
        Run(30);
        Assert.HasCount(4, Alive());
    }

    [TestMethod]
    public void ItIsWholeAgainSoLongAfterItsLastLoss()
    {
        Start("\"what\": \"goblin\", \"inAll\": 3, \"respawnsAfter\": 4");
        RunTo(2);
        AssertTold("wave 0", "1", "2", "3");
        Kill(Alive()[0]);
        RunTo(3);
        Kill(Alive()[0]);
        RunTo(6.8f);
        AssertTold();
        EntityId left = Assert.ContainsSingle(Alive());
        RunTo(7.5f);
        AssertTold("wave 0", "4", "5");
        Assert.Contains(left, Alive());

        RunTo(8);
        foreach (EntityId goblin in Alive())
        {
            Kill(goblin);
        }
        RunTo(11.8f);
        AssertTold("cleared");
        RunTo(12.5f);
        AssertTold("wave 0", "6", "7", "8");
        RunTo(21);
        AssertTold();
    }

    [TestMethod]
    public void WhatIsWholeAgainBeginsWithItsFirstWaveUnlessItIsDeadOrStopped()
    {
        Start("""
            "respawnsAfter": 5, "waves": [{ "what": "goblin", "inAll": 2, "nextAtLeft": 1 }, { "what": "troll", "inAll": 1 }]
            """);
        RunTo(1);
        Kill(Alive()[0]);
        RunTo(5.8f);
        AssertTold("wave 0", "1", "2", "wave 1", "3 of wave 1");
        RunTo(6.8f);
        // A goblin and the troll are left, and count for the two of the first wave.
        AssertTold("wave 0");
        _world.Request(_turn, new TurnCycle(_nest, false));
        Kill(Alive()[0]);
        RunTo(15);
        AssertTold();
        _world.Request(_turn, new TurnCycle(_nest, true));
        RunTo(15.5f);
        AssertTold("wave 0", "4");
        Kill(Alive()[0]);
        RunTo(16);
        AssertTold("wave 1", "5 of wave 1");

        Kill(_nest);
        RunTo(30);
        AssertTold();
    }

    [TestMethod]
    public void NextWaveComesWhenFewAreLeftOrAfterATime()
    {
        Start("""
            "at": ["near", "far"], "waves": [
              { "what": "goblin", "inAll": 4, "atOnce": 2, "every": 1, "nextAtLeft": 1 },
              { "what": "goblin", "inAll": 3, "every": 1, "nextAfter": 1.5 },
              { "what": "troll", "inAll": 1, "startsAfter": 2 }]
            """);
        Run(20);
        AssertTold("wave 0", "1", "2", "3", "4");
        Assert.AreSequenceEqual([10f, 10f, 20f, 20f], Alive().Select(one => MathF.Round(_world.View.GetPlace(one).Position.X / 10) * 10).Order());

        Kill(Alive()[0]);
        Kill(Alive()[0]);
        Run(5);
        AssertTold();
        Kill(Alive()[0]);
        Run(13);
        AssertTold("wave 1", "5 of wave 1", "6 of wave 1");
        Run(16);
        AssertTold("wave 2");
        Run(10);
        AssertTold("7 of wave 2");
        foreach (EntityId one in Alive())
        {
            Kill(one);
        }
        Run(3);
        AssertTold("cleared");
    }

    [TestMethod]
    public void WhatHasNoBodyIsNoLossWhileTheSpawnerHearsWhatItMissed()
    {
        Start("\"waves\": [{ \"what\": \"goblin\", \"inAll\": 2 }, { \"what\": \"gem\", \"inAll\": 1 }]");
        Run(5);
        EntityId[] goblins = Alive();
        _world.Leave(_nest);
        Run(1);
        Kill(goblins[0]);
        Kill(goblins[1]);
        _told.Clear();

        _world.Return(_nest);
        Run(5);
        AssertTold("wave 1", "3 of wave 1");
    }

    [TestMethod]
    public void RuleThatEndsAtOnceIsNoLoss()
    {
        Start("\"what\": \"goblin\", \"alive\": 2, \"replacesAfter\": 3, \"startsOff\": true, \"gives\": [{ \"rule\": \"brief\" }]");
        _world.Request(_spawners.SpawnFrom, new SpawnFrom(_nest, 1));
        Run(5);
        Assert.IsNull(_world.Check(_spawners.SpawnFrom, new SpawnFrom(_nest, 1)));
    }

    [TestMethod]
    public void LastOfAWaveIsToldBeforeTheNextWave()
    {
        Start("\"waves\": [{ \"what\": \"goblin\", \"inAll\": 1, \"nextAtLeft\": 1 }, { \"what\": \"goblin\", \"inAll\": 1 }]");
        Run(5);
        AssertTold("wave 0", "1", "wave 1", "2 of wave 1");
    }

    [TestMethod]
    public void StopDropsThoseWhoWaitAlsoIfItWasNeverStarted()
    {
        Start("\"at\": \"near\", \"waitsWhileNear\": 6, \"what\": \"goblin\", \"alive\": 2, \"startsOff\": true", 10);
        _world.Request(_spawners.SpawnFrom, new SpawnFrom(_nest, 2));
        Run(5);
        AssertTold();

        _world.Request(_turn, new TurnCycle(_nest, false));
        Run(1);
        AssertTold("cleared");
        _world.PutBodies([new BodyPlacement(_nest, new NavigationPlace(new Vector3(30, 0, 0)))]);
        Run(20);
        AssertTold();
    }

    [TestMethod]
    public void ItsOwnAreFoundInTheOrderInWhichTheyWereCreatedAlsoOnceOneIsLost()
    {
        Start("\"what\": \"goblin\", \"inAll\": 4");
        Run(6);
        EntityId[] all = Alive();
        Assert.HasCount(4, all);

        Kill(all[0]);
        _world.Step();

        Assert.AreSequenceEqual(all[1..], Alive());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeadNestMakesNoMoreAndIsClearedWithTheLast(bool childrenDie)
    {
        Start($"\"what\": \"goblin\", \"alive\": 2, \"childrenDie\": {(childrenDie ? "true" : "false")}");
        Run(5);
        AssertTold("wave 0", "1", "2");

        Kill(_nest);
        Run(20);
        if (!childrenDie)
        {
            AssertTold();
            Kill(Alive()[0]);
            Kill(Alive()[0]);
            Run(20);
        }
        AssertTold("cleared");
    }

    [TestMethod]
    [DataRow("runs")]
    [DataRow("is stopped")]
    [DataRow("is dead")]
    public void ANestThatIsMadeFromItsRecordMakesThoseAgainWhoLived(string how)
    {
        Start("""
            "waves": [{ "what": "goblin", "inAll": 2, "nextAtLeft": 1, "gives": [{ "rule": "things:cycle", "every": 4 }] },
              { "what": "troll", "inAll": 2, "gives": [{ "rule": "things:cycle", "every": 9 }] }]
            """);
        Run(10);
        Kill(Alive()[0]);
        Run(10);
        Kill(Alive()[^1]);
        if (how == "is stopped")
        {
            _world.Request(_turn, new TurnCycle(_nest, IsOn: false));
        }
        else if (how == "is dead")
        {
            Kill(_nest);
        }
        Run(5);
        Assert.AreEqual("goblin:2:4 troll:3:9", Kinds());
        _told.Clear();

        ThingRecord record = _entities.TakeRecord(_world.View, _nest);
        Take(new World(_schema, ticksPerSecond: 10, seed: 2, logger: new Warnings(_warnings)));
        _nest = _world.Create(_entities.Make(record, new NavigationPlace(Vector3.Zero)));
        Run(1);
        Assert.IsTrue(Spawners.TryGet(_world.View, _nest, out SpawnerStatus status));
        Assert.AreEqual((2, 4, 1), (status.Alive, status.Made, status.Wave));
        Run(20);

        Assert.AreEqual("goblin:2:4 troll:3:9", Kinds());
        AssertTold("2 again", "3 of wave 1 again");
        Kill(Alive()[0]);
        Run(5);
        AssertTold();
        Kill(Alive()[0]);
        Run(5);
        AssertTold("cleared");

        string Kinds() => string.Join(' ', Alive().Select(one => _entities.TryGet(_world.View, one, out EntityDefinition? what) && _spawners.TryGetMaker(_world.View, one, out SpawnMaker maker)
            ? $"{what.Id}:{maker.Number}:{string.Join('/', _world.View.FindParameters<Cycle>(one)!.Every)}" : "?").Order());
    }

    [TestMethod]
    public void ALossWaitsForTheRestOfItsTimeAfterARecord()
    {
        Start("\"what\": \"goblin\", \"alive\": 1, \"replacesAfter\": 4");
        Run(5);
        Kill(Alive()[0]);
        Run(20);

        ThingRecord record = _entities.TakeRecord(_world.View, _nest);
        Take(new World(_schema, ticksPerSecond: 10, seed: 2, logger: new Warnings(_warnings)));
        _nest = _world.Create(_entities.Make(record, new NavigationPlace(Vector3.Zero)));
        Run(15);
        Assert.IsEmpty(Alive());
        Run(10);
        Assert.HasCount(1, Alive());
    }

    [TestMethod]
    public void SpawnerThatIsRemovedTakesItsChildrenAlongOrIsInTheLog()
    {
        Start("\"what\": \"goblin\", \"alive\": 2");
        Run(5);
        EntityId child = Alive()[0];
        _world.Remove(_nest);
        Run(1);
        Assert.Contains("'hole'", Assert.ContainsSingle(_warnings));
        Assert.AreEqual(LifeCondition.Up, _life.GetCondition(_world.View, child));
        _warnings.Clear();

        Start("\"what\": \"goblin\", \"alive\": 2");
        Run(5);
        Assert.HasCount(2, Alive());
        _world.Attach(_nest, new Remove());
        Run(1);
        Assert.IsFalse(_world.View.Exists(_nest));
        Assert.IsEmpty(_warnings, "content has removed it");
        _told.Clear();

        Start("\"what\": \"goblin\", \"alive\": 2, \"childrenDie\": true");
        Run(5);
        child = Alive()[0];
        _world.Leave(Alive()[1]);
        Run(1);
        EntityId away = Alive()[1];
        _world.Remove(_nest);
        Run(1);
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(_world.View, child));
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(_world.View, away));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneThatWasAskedForBeforeTheNestWentDiesToo(bool isRemoved)
    {
        Start("""
            "waves": [{ "what": "goblin", "inAll": 1, "nextAtLeft": 1 }, { "what": "troll", "inAll": 1 }], "childrenDie": true
            """);
        _world.Attach(_nest, new Doomed(isRemoved));
        Run(10);

        List<EntityId> spawned = [];
        _world.View.FindRules<Spawned>(spawned);
        Assert.IsEmpty(spawned);
        Assert.AreEqual(!isRemoved, _world.View.Exists(_nest));
    }

    [TestMethod]
    public void OneThatIsMadeDiesAndIsRemovedInOneStepCountsAsADeath()
    {
        Start("\"what\": \"goblin\", \"inAll\": 1, \"gives\": [{ \"rule\": \"fleeting\" }]");
        Run(5);
        Assert.IsEmpty(Alive());
        Assert.AreEqual(1, _deaths);
    }

    [TestMethod]
    public void DeathCountsOnceRaisedAndAfterTheSpawnerDiedButARemovalDoesNot()
    {
        Start("\"what\": \"goblin\", \"inAll\": 3");
        Run(5);
        EntityId[] made = Alive();
        Assert.HasCount(3, made);
        Kill(made[0]);
        _world.Request(_life.Revive, new Revive(made[0], 50));
        _world.Land();
        Kill(made[0]);
        Run(1);
        Assert.AreEqual(2, _deaths);

        _world.Remove(made[1]);
        Kill(_nest);
        Run(1);
        Assert.AreEqual(2, _deaths);
        Kill(made[2]);
        Run(1);
        Assert.AreEqual(3, _deaths);
    }

    [TestMethod]
    public void CallIsRefusedOverALimitAndAStartIsRemembered()
    {
        Start("\"what\": \"goblin\", \"alive\": 2, \"startsOff\": true");
        Run(5);
        AssertTold();
        _world.Request(_spawners.SpawnFrom, new SpawnFrom(_nest, 1));
        Run(5);
        AssertTold("1");
        Assert.IsNotNull(_world.Check(_spawners.SpawnFrom, new SpawnFrom(_nest, 2)));

        _world.Request(_spawners.Start, new StartSpawner(_nest, _nest));
        Run(5);
        AssertTold("wave 0", "2");
        Assert.IsNotNull(_world.Check(_spawners.SpawnFrom, new SpawnFrom(_nest, 1)));
        Assert.IsTrue(_spawners.TryGetMaker(_world.View, Alive()[^1], out SpawnMaker maker));
        Assert.AreEqual(2, maker.Number);
        Assert.IsTrue(_world.View.TryResolve(maker.StartedBy, out EntityId starter));
        Assert.AreEqual(_nest, starter);

        _world.Request(_turn, new TurnCycle(_nest, false));
        Kill(Alive()[0]);
        Kill(Alive()[0]);
        Run(5);
        AssertTold("cleared");
    }

    [TestMethod]
    public void StartOrStopWhileItIsAwayHappensOnceItIsBack()
    {
        Start("\"what\": \"goblin\", \"alive\": 2, \"startsOff\": true");
        _world.Leave(_nest);
        Run(2);
        _world.Request(_spawners.Start, new StartSpawner(_nest, _nest));
        Run(5);
        AssertTold();
        Assert.IsNotNull(_world.Check(_spawners.SpawnFrom, new SpawnFrom(_nest, 1)));
        _world.Return(_nest);
        Run(5);
        AssertTold("wave 0", "1", "2");
        Assert.IsTrue(_spawners.TryGetMaker(_world.View, Alive()[0], out SpawnMaker maker));
        Assert.AreEqual(_nest, maker.StartedBy.Target);

        _world.Leave(_nest);
        Run(2);
        _world.Request(_turn, new TurnCycle(_nest, false));
        Run(2);
        Kill(Alive()[0]);
        Kill(Alive()[0]);
        _world.Return(_nest);
        Run(20);
        AssertTold("cleared");
    }

    private IReadOnlyList<ContentProblem> Build(string spawner, float x = 0, bool hasOptions = true, string? when = null, string moreEntities = "")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["sayings/all.json"] = $$"""[{ "id": "go", "when": "{{when ?? "1 > 0"}}" }]""",
            ["entities/all.json"] = $$"""
                [{{moreEntities}}{ "id": "goblin", {{Body}} }, { "id": "ball", "projectile": { "speed": 20, "seconds": 2, "radius": 0.2 } }, { "id": "troll", {{Body}} }, { "id": "gem", "isItem": true }, { "id": "idea" }, { "id": "nest", {{Body}}, "rules": { "spawner": { "rule": "entities:spawner", {{spawner}} } } }]
                """,
            ["facts/all.json"] = """[{ "id": "rank", "type": "number", "of": "actor" }]""",
            ["loot/all.json"] = """
                [{ "id": "goblins", "pools": [{ "entries": [{ "item": "goblin" }] }] }, { "id": "spoils", "pools": [{ "entries": [{ "item": "goblin", "weight": "1 + killer.rank" }] }] },
                { "id": "horde", "pools": [{ "entries": [{ "item": "goblin", "amount": { "least": 3 } }] }] },
                { "id": "mixed", "pools": [{ "chance": 0.1, "entries": [{ "item": "goblin" }] }, { "entries": [{ "item": "goblin" }] }, { "entries": [{ "item": "goblin" }] }] }]
                """,
            ["levels/cave.json"] = $$"""
                [{ "id": "hole", "what": "nest", "at": [{{x}}, 0, 0] }, { "id": "near", {{Spot}}, "at": [10, 0, 0] }, { "id": "far", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 1.5 } }, "at": [20, 0, 0] }, { "id": "wisp", "what": "idea", "at": [30, 0, 0] }]
                """,
        });
        setup.Content.AddDefinitions<Saying>("sayings");
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddProjectiles(new ProjectileOptions());
        setup.Rules.AddRule("brief", 1, new BriefRule());
        _life = setup.Rules.AddLife(new Hundred());
        setup.Rules.AddRule("fleeting", 1, new FleetingRule(_life));
        setup.Rules.AddRule("doomed", 1, new DoomedRule(_life));
        setup.Rules.AddRule("remove", 1, new RemoveRule());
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
        _turn = setup.AddClocks();
        EntityDefinitions entities = _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        Levels levels = setup.AddLevels(entities);
        _spawners = setup.AddSpawners(hasOptions ? new SpawnerOptions { Entities = entities, Life = _life, CountsAsNear = (world, who) => _fails ? throw new NotSupportedException() : world.TryGetName(who, out _) } : new SpawnerOptions { Entities = entities });
        if (setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems))
        {
            World world = new(_schema, ticksPerSecond: 10, seed: 1, logger: new Warnings(_warnings));
            levels.Create(world, "cave");
            Take(world);
        }
        return problems;
    }

    private void Start(string spawner, float x = 0)
    {
        IReadOnlyList<ContentProblem> problems = Build(spawner, x);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        Run(1);
        Assert.IsTrue(_world.View.TryFind(new("hole"), out _nest));
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = !_fails;
        _world.Events.Listen<WaveBegan>(told => _told.Add($"wave {told.Event.Wave}"));
        _world.Events.Listen<SpawnedOne>(told => _told.Add((told.Event.Wave == 0 ? $"{told.Event.Number}" : $"{told.Event.Number} of wave {told.Event.Wave}") + (told.Event.IsReturning ? " again" : "")));
        _world.Events.Listen<SpawnerCleared>(_ => _told.Add("cleared"));
        _world.Events.Listen<SpawnedDied>(_ => _deaths++);
    }

    private EntityId[] Alive()
    {
        List<EntityId> found = [];
        Spawners.FindAlive(_world.View, _nest, found);
        return [.. found];
    }

    private void Kill(EntityId who)
    {
        _world.Request(_life.Kill, new Kill(who));
        _world.Land();
    }

    // The spawner starts in the first step.
    private void RunTo(float seconds) => Run((int)MathF.Round(seconds * 10) + 1 - (int)_world.View.Tick);

    // Saves and loads the world after each step.
    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            Take(World.Load(_schema, json.ToArray(), logger: new Warnings(_warnings)));
            Assert.IsEmpty(_world.LoadProblems);
        }
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }
}

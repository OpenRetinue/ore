// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    // It reaches those whose middle is less than 1.9 metres away.
    private const string Burst = """
        "id": "burst", "on": "dies", "source": "killer", "targets": "self",
        "do": [{ "area": { "sphere": 1.5, "counts": "anybody", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 30 }] } }] } }]
        """;

    private EntityId MakeKeg(float x)
    {
        EntityId keg = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(0.4f, 1.8f),
            Place = new(new Vector3(x, 0, 0)),
            Rules = [new KnownAbilities([new(Find("burst"))])],
        });
        _world.Request(_life.Harm, new Harm(keg, 75));
        return keg;
    }

    [TestMethod]
    [DataRow("", 1)]
    [DataRow("\"speed\": 10, ", 3)]
    public void OneDeathLeadsToTheNextAndAllCountForWhoeverBegan(string speed, int stepsBetween)
    {
        Start(enemyAt: 6, Burst.Replace("\"counts\"", speed + "\"counts\"", StringComparison.Ordinal));
        EntityId[] kegs = [MakeKeg(1.5f), MakeKeg(3), MakeKeg(4.5f)];
        _world.Request(_life.Harm, new Harm(_enemy, 75));
        Run(1);
        Strike(kegs[0], _user, 100);
        foreach (EntityId next in (EntityId[])[.. kegs, _enemy])
        {
            _deaths.Clear();
            Run(next == kegs[0] ? 1 : stepsBetween);
            Assert.AreEqual(new Died(next, _user), Assert.ContainsSingle(_deaths));
        }
        Run(3);
        Assert.AreEqual(70, View.Get(_user, _life));
        List<EntityId> left = [];
        View.FindRules<DeathEffect>(left);
        Assert.IsEmpty(left);
    }

    // The caster and somebody who is no enemy of theirs stand in it too.
    [TestMethod]
    [DataRow("", false)]
    [DataRow("\"speed\": 10, ", false)]
    [DataRow("", true)]
    public void AMarkThatBurstsIsTheDeedOfWhoeverSetIt(string speed, bool isGone)
    {
        _moreStatuses = """{ "id": "marked", "seconds": 60, "gives": { "bursts": { "rule": "abilities:known", "abilities": ["mark_bursts"] } } }, """;
        Start(
            enemyAt: 2,
            """
            "id": "mark_bursts", "on": "dies", "source": "maker", "targets": "self",
            "do": [{ "area": { "sphere": 4, SPEED "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": "user.power + 2 * maker.power" }] } }] } }]
            """.Replace("SPEED", speed, StringComparison.Ordinal),
            """ "id": "mark", "targets": "enemy", "range": { "most": 15 }, "do": [{ "attach": { "rule": "statuses:active", "status": "marked" }, "to": "target" }] """,
            """ "id": "feast", "on": "kills", "targets": "self", "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        (EntityId other, EntityId neutral) = (Create(3), Create(1));
        _crates.Add(neutral);
        _world.Attach(_user, new KnownAbilities([new(Find("feast"))]));
        _world.Request(_life.Harm, new Harm(other, 79));
        Assert.IsNull(Use("mark", isOnce: true));
        Run(2);
        if (isGone)
        {
            _world.Remove(_user);
            Run(1);
        }
        _world.Request(_life.Kill, new Kill(_enemy));
        Run(1);
        _deaths.Clear();
        _blows.Clear();
        Run(10);
        Assert.AreSequenceEqual(isGone ? [] : new double[] { 21 }, _blows);
        Assert.AreSequenceEqual(isGone ? [] : new[] { new Died(other, _user) }, _deaths);
        Assert.IsFalse(!isGone && Has(_user, typeof(Note)));
    }

    [TestMethod]
    [DataRow("strike")]
    [DataRow("shot whose maker is gone")]
    [DataRow("maker at peace")]
    [DataRow("ability of one's own")]
    public void WhatACreatedOneDoesCanBeTheDeedOfItsMaker(string what)
    {
        const string Blow = """{ "strike": { "harm": [{ "least": "10 * maker.power" }] } }""";
        _moreEntities = """{ "id": "totem", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "known": { "rule": "abilities:known", "abilities": ["zap"] } } }, """;
        bool shoots = what.StartsWith("shot", StringComparison.Ordinal);
        Start(
            enemyAt: 8,
            $$""" "id": "zap", "source": "maker", "targets": "enemy", "range": { "most": 20 }, {{(shoots ? $$""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{{Blow}}] """ : $$""" "do": [{{Blow}}] """)}} """,
            """ "id": "raise_totem", "targets": "point", "range": { "most": 9 }, "leaves": { "create": "totem", "until": [] } """,
            """ "id": "feast", "on": "kills", "targets": "self", "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        _world.Attach(_user, new KnownAbilities([new(Find("feast"))]));
        Assert.IsNull(_abilities.Use(_world, _user, Find("raise_totem"), new(new NavigationPlace(new Vector3(3, 0, 0))), isOnce: true));
        Run(2);
        bool isOwn = what.StartsWith("ability", StringComparison.Ordinal);
        EntityId totem = isOwn ? _user : Assert.ContainsSingle(FindMade());
        if (what == "maker at peace")
        {
            _peaces.Add((_user, _enemy));
        }
        _world.Land();
        Refusal? why = _abilities.Use(_world, totem, Find("zap"), new(_enemy), isOnce: true);
        _world.Land();
        if (shoots)
        {
            Run(1);
            _world.Remove(_user);
        }
        Run(8);
        Assert.AreEqual(what == "maker at peace", why is not null);
        Assert.AreSequenceEqual(why is null ? new[] { new Died(_enemy, _user) } : [], _deaths);
        Assert.AreEqual(isOwn, View.Exists(_user) && Has(_user, typeof(Note)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "after one without a maker")]
    public void EachIsWeighedWithTheirOwnMaker(bool isAfterPlain)
    {
        EntityId totem = StartWithTotem(
            """ "targets": "enemy", "needs": [{ "if": "maker.power > 5", "reason": "weak" }], "do": [{ "strike": { "harm": [{ "least": 1 }] } }] """,
            """ "id": "plain", "targets": "enemy", "range": { "most": 20 }, "needs": [{ "if": "user.power > 0", "reason": "none" }], "do": [{ "strike": { "harm": [{ "least": 1 }] } }] """);
        if (isAfterPlain)
        {
            Assert.IsNull(_abilities.Check(View, _user, Find("plain"), new(_enemy)));
        }

        Assert.IsNull(_abilities.Check(View, totem, Find("zap"), new(_enemy)));
        Assert.AreEqual(new DefinitionId("weak"), _abilities.Check(View, _enemy, Find("zap"), new(_user))?.Kind);
    }

    private EntityId StartWithTotem(string zap, params string[] others)
    {
        _moreEntities = """{ "id": "totem", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "known": { "rule": "abilities:known", "abilities": ["zap"] } } }, """;
        Start(
            enemyAt: 8,
            [$$""" "id": "zap", "source": "maker", "range": { "most": 20 }, {{zap}} """,
            """ "id": "raise_totem", "targets": "point", "range": { "most": 9 }, "leaves": { "create": "totem", "until": [] } """,
            .. others]);
        Assert.IsNull(_abilities.Use(_world, _user, Find("raise_totem"), new(new NavigationPlace(new Vector3(3, 0, 0))), isOnce: true));
        Run(2);
        return Assert.ContainsSingle(FindMade());
    }

    [TestMethod]
    [DataRow("5")]
    [DataRow("2 + target.level")]
    public void AShotThatIsTurnedAwayKeepsTheBonusesOfItsMaker(string least)
    {
        EntityId totem = StartWithTotem($$""" "targets": "enemy", "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "least": "{{least}}" }] } }] """);
        _world.Attach(_user, new HarmBonus { Share = 1 });
        _world.Attach(_enemy, new Deflects([DeflectsTo.Shooter]));

        Assert.IsNull(_abilities.Use(_world, totem, Find("zap"), new(_enemy), isOnce: true));
        Run(20);
        Assert.AreEqual((90, 100), (View.Get(totem, _life), EnemyLife));
    }

    // The totem is at peace with the enemy, and its maker is not.
    [TestMethod]
    [DataRow(false, 90)]
    [DataRow(true, 100)]
    public void WhoseShotItIsIsAskedOfTheMaker(bool isTurned, double life)
    {
        _meets = (world, shot, who) => who == _enemy && !_peaces.Contains((Simulation.Abilities.Abilities.GetSourceOfShot(world, shot), who));
        EntityId totem = StartWithTotem(""" "targets": "enemy", "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }] """);
        _peaces.UnionWith([(totem, _enemy), (_enemy, totem)]);
        if (isTurned)
        {
            _world.Attach(_enemy, new Deflects([DeflectsTo.Nowhere]));
        }

        Assert.IsNull(_abilities.Use(_world, totem, Find("zap"), new(_enemy), isOnce: true));
        Run(10);
        Assert.AreEqual(life, EnemyLife);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatANestSpawnsActsForItself(bool isNestGone)
    {
        _spawns = true;
        _moreEntities = """
            { "id": "totem", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "known": { "rule": "abilities:known", "abilities": ["zap"] } } },
            { "id": "nest", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "spawner": { "rule": "entities:spawner", "what": "totem", "inAll": 1 } } },
            """;
        Start(enemyAt: 8, """ "id": "zap", "source": "maker", "targets": "enemy", "range": { "most": 20 }, "do": [{ "strike": { "harm": [{ "least": "100 * maker.power" }] } }] """);
        EntityId nest = _world.Create(_entities.Make(new DefinitionId("nest"), new NavigationPlace(new Vector3(3, 0, 0))));
        Run(5);
        List<EntityId> spawned = [];
        Spawners.FindAlive(View, nest, spawned);
        EntityId totem = Assert.ContainsSingle(spawned);
        if (isNestGone)
        {
            _world.Remove(nest);
            Run(1);
        }

        Assert.IsNull(_abilities.Use(_world, totem, Find("zap"), new(_enemy), isOnce: true));
        Run(3);
        Assert.AreEqual(new Died(_enemy, totem), Assert.ContainsSingle(_deaths));
    }
}

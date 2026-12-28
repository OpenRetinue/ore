// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Stances;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

/// <summary>Companions with the stances of the example of docs/content/stances.md.</summary>
public sealed partial class AbilityChoiceTests
{
    private readonly List<(string Path, string Json)> _moreFiles = [];
    private GroupStances _stances = null!;
    private EntityDefinitions _entities = null!;
    private string? _oneMore;

    [TestMethod]
    public void CompanionsDefendUntilTheirLeaderRunsAwayAndStayOutWhenTold()
    {
        (EntityId party, EntityId hero, EntityId companion) = StartParty();
        EntityId enemy = CreateEnemy(13);
        Run(2);
        Assert.IsEmpty(_used);

        _world.Request(_life.Harm, new Harm(companion, 1) { Source = enemy });
        Run(3);
        Assert.IsNotEmpty(_used);

        _world.Attach(hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(-10, 0, 0)), 5)));
        Run(10);
        Assert.IsLessThan(3, MetersBetween(_world.View, hero, companion));

        _world.Request(_stances.Set, new SetStance(party, new("stay_out")));
        Run(0.1f);
        _used.Clear();
        _world.Request(_life.Harm, new Harm(companion, 1) { Source = CreateEnemy(-7) });
        Run(3);
        Assert.IsEmpty(_used);
    }

    [TestMethod]
    public void CompanionsBreakOffABlowToCastAndWhoeverLeadsDoesNot()
    {
        _moreFiles.AddRange(HowToPageTests.Answers["A party that casts by itself, and a leader who breaks nothing off"]);
        Start(Hack.Replace("\"windUp\": 0.4", "\"windUp\": 3", StringComparison.Ordinal), Mend);
        EntityId party = _world.Create(_entities.Make(new DefinitionId("party")));
        EntityId[] members = [CreateMember(0), CreateMember(6)];
        EntityId[] enemies = [CreateEnemy(1.4f), CreateEnemy(1.4f, 6)];
        Run(0.1f);
        for (int index = 0; index < 2; index++)
        {
            Assert.IsNull(_abilities.Use(_world, members[index], _abilities.Find(new("jab"))!, new(enemies[index])));
        }
        for (int turn = 0; turn < 2; turn++)
        {
            _world.SetLeader(new(party, members[turn]));
            Run(0.5f);
            bool[] cast = [false, false];
            for (int step = 0; step < 100; step++)
            {
                Run(0.05f);
                cast[0] |= IsUsing(members[0], "mend");
                cast[1] |= IsUsing(members[1], "mend");
            }
            Assert.IsFalse(cast[turn], "Whoever leads.");
            Assert.IsTrue(cast[1 - turn], "The companion.");
        }

        EntityId CreateMember(float z)
        {
            EntityId member = Create(0, z, [.. MakeRules(new UseAbilities(), "jab", "mend")[..2]]);
            _world.Attach(member, new Member(party));
            Switch(member, "mend", isOn: true);
            return member;
        }
    }

    [TestMethod]
    public void CompanionsHoldTheirSpotStrikeOnlyWhoIsInReachAndHoldWhereAnOrderEnds()
    {
        (EntityId party, EntityId hero, EntityId companion) = StartParty();
        _world.Request(_stances.Set, new SetStance(party, new("hold")));
        Run(0.1f);
        Vector3 spot = _world.View.GetPlace(companion).Position;
        _world.Attach(hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(-10, 0, 0)), 5)));
        EntityId enemy = CreateEnemy(spot.X - 4, spot.Z);
        _world.Request(_life.Harm, new Harm(companion, 1) { Source = enemy });
        Run(3);
        AssertHolds(spot);
        Assert.IsEmpty(_used);

        _world.PutBodies([new BodyPlacement(enemy, new NavigationPlace(spot - new Vector3(1.2f, 0, 0)))]);
        Run(2);
        AssertHolds(spot);
        Assert.IsNotEmpty(_used);

        _world.Attach(companion, new MoveTo(new Walk(new NavigationPlace(Vector3.Zero), 5)));
        Run(3);
        spot = _world.View.GetPlace(companion).Position;
        Assert.IsLessThan(2, spot.Length());
        Run(1);
        AssertHolds(spot);

        spot = new(5, 0, 3);
        _world.PutBodies([new BodyPlacement(companion, new NavigationPlace(spot))]);
        Run(2);
        AssertHolds(spot);

        void AssertHolds(Vector3 where) => Assert.IsLessThan(0.2f, Vector3.Distance(where, _world.View.GetPlace(companion).Position));
    }

    [TestMethod]
    public void CompanionsMeetWhoeverChargesAndLetThemGoIfTheyGiveUpBeforeTheFirstBlow()
    {
        (_, EntityId hero, EntityId companion) = StartParty();
        EntityId enemy = Create(-1, "blow");
        _enemies.Add(enemy);
        Brain waits = new([new FollowOrdersOnly()]) { Priority = 1 };
        EntityId hold = _world.Attach(enemy, waits);
        Run(1.5f);
        Assert.AreEqual(default, _brains.FindTarget(_world.View, companion));

        _world.End(hold);
        for (int step = 0; step < 20 && _brains.FindTarget(_world.View, enemy) == default; step++)
        {
            Run(0.05f);
        }
        Run(0.1f);
        Assert.AreEqual(enemy, _brains.FindTarget(_world.View, companion));
        Run(0.7f);
        Assert.IsGreaterThan(1.5f, MetersBetween(_world.View, hero, companion));

        hold = _world.Attach(enemy, waits);
        Run(3);
        Assert.AreEqual(default, _brains.FindTarget(_world.View, companion));
        Assert.IsLessThan(3, MetersBetween(_world.View, hero, companion));
        Assert.IsEmpty(_used);

        // The first blow is that of the companion, to whom the enemy is no threat yet.
        _world.End(hold);
        for (int step = 0; step < 200 && _used.Count == 0; step++)
        {
            Run(0.05f);
        }
        Assert.AreEqual(enemy, Assert.ContainsSingle(_used).Target.Who);
        _world.Attach(enemy, waits);
        Run(3);
        // It had begun a blow, which goes on to its end.
        Assert.ContainsSingle(_used.Where(use => use.Ability == "blow"));
        Assert.IsGreaterThan(2, _used.Count(use => use.Ability == "jab"));
        Assert.IsTrue(_used.TrueForAll(use => use.Ability == "blow" || use.Target.Who == enemy));
    }

    [TestMethod]
    [DataRow(""" "do": [{ "attach": { "rule": "note" }, "to": "target" }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "arrow" } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }] """)]
    public void CompanionsStayOnAnAttackerBetweenTheirFirstSpellOrShotAndTheNext(string effect)
    {
        _moreFiles.Add(("entities/arrow.json", """[{ "id": "arrow", "projectile": { "speed": 3, "seconds": 5, "radius": 0.2 } }]"""));
        _oneMore = $$""" "id": "curse", "targets": "enemy", "range": { "most": 8 }, "windUp": 0.2, "cooldown": { "seconds": 3 }, {{effect}} """;
        (_, _, EntityId companion) = StartParty();
        EntityId enemy = Create(3, "curse");
        _enemies.Add(enemy);
        for (int step = 0; step < 40 && _brains.FindTarget(_world.View, companion) == default; step++)
        {
            Run(0.05f);
        }
        while (!_used.Exists(static use => use.Ability == "jab") && _world.Tick < 100)
        {
            Assert.AreEqual(enemy, _brains.FindTarget(_world.View, companion), $"tick {_world.Tick}");
            Run(0.05f);
        }
    }

    [TestMethod]
    public void CompanionsDefendWhomOneOfThemHasSummonedAlsoInAGroupOfItsOwn()
    {
        _oneMore = """ "id": "call", "targets": "self", "leaves": { "create": "wolf", "until": [] } """;
        (_, EntityId hero, EntityId companion) = StartParty();
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("call"))!, new(hero)));
        Run(1);
        List<EntityId> near = [];
        _world.View.FindNear(_world.View.GetPlace(hero).Position, 5, near);
        EntityId wolf = near.Single(one => one != hero && one != companion);
        _world.Attach(wolf, new Member(_world.Create(new NewEntity { IsGroup = true })));
        EntityId enemy = Create(-3, 0, [new Sight(15)]);
        _enemies.Add(enemy);
        Run(1);
        Assert.IsNull(_abilities.Use(_world, enemy, _abilities.Find(new("jab"))!, new(wolf)));
        Run(0.5f);
        Assert.AreEqual(wolf, _brains.FindTarget(_world.View, enemy));
        Assert.AreEqual(enemy, _brains.FindTarget(_world.View, companion));
    }

    // Also if the game lets a brain replace the orders of others.
    [TestMethod]
    [DataRow("ends")]
    [DataRow("a stronger one")]
    [DataRow("another")]
    [DataRow("leads")]
    [DataRow("stance")]
    public void AnAbilityThatWindsUpGoesOnWhenAnotherBrainDecides(string how)
    {
        _mayReplace = static (_, _) => true;
        (EntityId party, _, EntityId companion) = StartParty();
        EntityId enemy = CreateEnemy(4);
        _world.Request(_life.Harm, new Harm(companion, 1) { Source = enemy });
        RunUntilUsing(companion, "jab");
        _used.Clear();
        _ended.Clear();
        List<EntityId> rules = [];
        _world.View.FindRules(companion, rules);
        EntityId present = rules.Single(rule => _world.View.GetParameters(rule) is Brain && _world.View.IsAwake(rule));
        int priority = ((Brain)_world.View.GetParameters(present)).Priority;
        Vector3 before = _world.View.GetPlace(companion).Position;
        switch (how)
        {
            case "ends":
                _world.End(present);
                break;
            case "leads":
                _world.SetLeader(new(party, companion));
                break;
            case "stance":
                _world.Request(_stances.Set, new SetStance(party, new("stay_out")));
                break;
            default:
                _world.Attach(companion, new Brain([new KeepNear(1, 5)]) { Priority = how == "another" ? priority : priority + 1 });
                break;
        }
        Run(0.1f);
        SaveAndLoad();
        for (int step = 0; step < 20 && Abilities.IsUnderWay(_world.View, companion); step++)
        {
            Assert.IsLessThan(0.05f, Vector3.Distance(before, _world.View.GetPlace(companion).Position));
            Run(0.05f);
        }
        Run(2);
        Assert.AreEqual(enemy, Assert.ContainsSingle(_used).Target.Who);
        Assert.AreEqual(EndReason.Finished, Assert.ContainsSingle(_ended));
        Assert.AreEqual(default, FindOrder(companion));
    }

    [TestMethod]
    [DataRow("on the way")]
    [DataRow("too far at the effect")]
    [DataRow("an order of the player")]
    [DataRow("the game wants it so")]
    [DataRow("the game wants it so and a stronger brain comes")]
    public void AnAbilityOfTheBrainBeforeEndsWhen(string what)
    {
        bool isOff = what.StartsWith("the game", StringComparison.Ordinal);
        _finishesAbilities = !isOff;
        (EntityId party, _, EntityId companion) = StartParty();
        EntityId enemy = CreateEnemy(4);
        _world.Request(_life.Harm, new Harm(companion, 1) { Source = enemy });
        if (what == "on the way")
        {
            for (int step = 0; step < 20 && FindOrder(companion) == default; step++)
            {
                Run(0.05f);
            }
        }
        else
        {
            RunUntilUsing(companion, "jab");
        }
        if (what.EndsWith("brain comes", StringComparison.Ordinal))
        {
            _world.Attach(companion, new Brain([new FollowOrdersOnly()]) { Priority = 50 });
        }
        else
        {
            _world.SetLeader(new(party, companion));
        }
        Run(0.05f);
        Assert.AreEqual(isOff || what == "on the way", FindOrder(companion) == default);
        if (what == "too far at the effect")
        {
            _world.PutBodies([new BodyPlacement(enemy, new NavigationPlace(new Vector3(-6, 0, 0)))]);
        }
        else if (what == "an order of the player")
        {
            _world.Attach(companion, new MoveTo(new Walk(new NavigationPlace(new Vector3(8, 0, 6)), 5)));
            Run(0.05f);
            Assert.IsFalse(Abilities.IsUnderWay(_world.View, companion));
        }
        Vector3 before = _world.View.GetPlace(companion).Position;
        Run(2);
        Assert.IsEmpty(_used);
        Assert.AreEqual(default, FindOrder(companion));
        Assert.AreEqual(what == "an order of the player", Vector3.Distance(before, _world.View.GetPlace(companion).Position) > 1);
    }

    [TestMethod]
    public void AnOrderOfThePlayerGoesOnWhenTheStanceChanges()
    {
        (EntityId party, _, EntityId companion) = StartParty();
        EntityId order = _world.Attach(companion, new MoveTo(new Walk(new NavigationPlace(new Vector3(0, 0, 0)), 3)));
        Run(0.5f);

        _world.Request(_stances.Set, new SetStance(party, new("stay_out")));
        Run(0.5f);
        Assert.AreEqual("stay_out", _stances.Find(_world.View, companion)!.Id.Value);
        Assert.IsTrue(_world.View.Exists(order));
        Run(3);
        Assert.IsFalse(_world.View.Exists(order));
    }

    [TestMethod]
    public void WolvesGuardTheirAlphaScatterWhenOneFallsAndFleeWithHalfOfThemFallen()
    {
        _moreFiles.AddRange(HowToPageTests.Answers["Wolves who belong together"]);
        Start();
        EntityId[] wolves = [CreateWolf("alpha_wolf", 0), CreateWolf("grey_wolf", -1), CreateWolf("grey_wolf", -2), CreateWolf("grey_wolf", -3)];
        Run(0.5f);
        Assert.IsTrue(_world.View.TryGetGroup(wolves[0], out EntityId pack));
        Assert.AreEqual("guard", _stances.Find(_world.View, pack)!.Id.Value);
        EntityId enemy = CreateEnemy(5);
        Run(2);
        Assert.IsTrue(_used.Exists(use => use.Target.Who == enemy));

        _world.Request(_life.Kill, new Kill(wolves[3]));
        Run(2);
        Assert.AreEqual("scatter", _stances.Find(_world.View, pack)!.Id.Value);
        Assert.IsGreaterThan(4, MetersBetween(_world.View, wolves[1], enemy));
        Run(4);
        Assert.AreEqual("guard", _stances.Find(_world.View, pack)!.Id.Value);

        _world.Request(_life.Kill, new Kill(wolves[2]));
        Run(8);
        Assert.AreEqual("flee", _stances.Find(_world.View, pack)!.Id.Value);
        _used.Clear();
        Run(2);
        Assert.IsEmpty(_used);
        Assert.IsGreaterThan(8, MetersBetween(_world.View, wolves[1], enemy));
    }

    private EntityId CreateWolf(string id, float x)
    {
        NewEntity wolf = _entities.Make(new DefinitionId(id), new NavigationPlace(new Vector3(x, 0, 0)));
        BelongsTo pack = new(new("wood_pack"), new(_entities.Find(new("wolf_pack"))!));
        return _world.Create(wolf with { States = [.. wolf.States, _life.WithFull(), _mana.WithFull()], Rules = [.. wolf.Rules, pack] });
    }

    private (EntityId Party, EntityId Hero, EntityId Companion) StartParty()
    {
        _moreFiles.AddRange(HowToPageTests.Answers["Companions who defend"]);
        Start(_oneMore is null ? [Jab, Blow] : [Jab, Blow, _oneMore]);
        EntityId party = _world.Create(_entities.Make(new DefinitionId("party")));
        EntityId hero = Create(10, 0, []);
        EntityId companion = Create(9, 1, [.. MakeRules(new UseAbilities(), "jab")[..2]]);
        _world.Attach(hero, new Member(party));
        _world.Attach(companion, new Member(party));
        Run(0.5f);
        return (party, hero, companion);
    }
}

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
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABlowThatARuleRefusesIsToldOnce(bool isWarded)
    {
        Start(enemyAt: 2, Fireball, """ "id": "blow", "targets": "enemy", "range": { "most": 3 }, "do": [{ "strike": { "harm": [{ "least": 5 }] } }] """, """
            "id": "arrow", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "least": 5 }] } }]
            """);
        if (isWarded)
        {
            _world.Attach(_enemy, new Warded());
        }
        EntityId archer = _user;
        foreach (string ability in (string[])["blow", "arrow", "fireball"])
        {
            Use(ability);
            RunUntil($"used {ability}");
        }
        _world.Remove(archer);
        Run(8);

        if (!isWarded)
        {
            Assert.IsEmpty(_refusedBlows);
            Assert.IsLessThan(90, EnemyLife);
            return;
        }
        Assert.AreEqual(100, EnemyLife);
        Assert.AreSequenceEqual(["arrow", "blow", "fireball"], _refusedBlows.Select(static told => told.Ability.Value).Order(StringComparer.Ordinal));
        foreach (StrikeRefused told in _refusedBlows)
        {
            Assert.AreEqual((archer, _enemy, "game:warded", false), (told.Source, told.Target, told.Why.Kind.Value, told.IsReaction));
            Assert.AreEqual(told.Ability.Value == "blow", told.Means == default, "a shot is the means");
        }
    }

    [TestMethod]
    public void ABlowAtWhoeverHasDiedInTheSameStepIsNotTold()
    {
        Start(enemyAt: 2, """
            "id": "blow", "targets": "enemy", "range": { "most": 3 }, "do": [{ "strike": { "harm": [{ "least": 200 }] } }, { "strike": { "harm": [{ "least": 200 }] } }]
            """);
        Use("blow");
        RunUntil("used blow");
        Run(2);
        Assert.HasCount(1, _blows);
        Assert.IsEmpty(_refusedBlows);
    }

    [TestMethod]
    [DataRow("all", 2)]
    [DataRow("alternate", 1)]
    public void AfterARefusedBlowTheOtherWeaponStrikesAndTheHandIsKept(string weapons, int refused)
    {
        _isArmed = true;
        Start(enemyAt: 1, $$""" "id": "swing", "targets": "enemy", "range": { "most": 3 }, "do": [{ "strike": { "weapons": "{{weapons}}" } }] """);
        _user = MakeFighter();
        EntityId ward = _world.Attach(_enemy, new Warded());
        Run(1);
        Use("swing");
        Run(3);
        Assert.IsTrue(_hands.TryFindWeapon(View, _user, 0, out EntityId sword));
        Assert.HasCount(refused, _refusedBlows);
        Assert.AreEqual(sword, _refusedBlows[0].Means);

        _world.End(ward);
        Run(1);
        Use("swing");
        Run(3);
        Assert.AreEqual(10, _blows[0], "the first hand again");
    }

    [TestMethod]
    [DataRow(-2f, 20)]
    [DataRow(2f, 10)]
    public void AHarmBonusOnBehindCountsFromBehindAndNotFromTheFront(float z, double harm)
    {
        Start(enemyAt: 8);
        EntityId source = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(0.4f, 1.8f),
            Place = new(new Vector3(8, 0, z)),
        });
        _world.Attach(source, new HarmBonus { Share = 1, When = ParseCondition("behind") });
        _world.Step();
        double before = View.Get(_enemy, _life);
        Strike(_enemy, source, 10);
        _world.Step();
        Assert.AreEqual(harm, before - View.Get(_enemy, _life), 1e-6);
    }

    [TestMethod]
    public void HarmBelowNothingIsNothingAndTheBlowGoesOn()
    {
        Start(enemyAt: 2, """ "id": "blow", "targets": "enemy", "range": { "most": 3 }, "do": [{ "strike": { "harm": [{ "least": "0 - user.level" }] } }] """);
        Assert.IsNull(Use("blow"));
        RunUntil("harmed by blow");
        Assert.AreEqual(100, View.Get(_enemy, _life), 1e-6);
    }

    private WeaponBlow? GetWeapon(WorldView world, EntityId user, int index) =>
        _hands.TryFindWeapon(world, user, index, out EntityId weapon) && _entities.TryGet(world, weapon, out EntityDefinition? definition)
            ? new WeaponBlow(weapon, new BlowNumbers([new HarmRange(default, Harm(definition), Harm(definition))]))
            : null;

    private static double Harm(EntityDefinition weapon) => weapon.Id.Value switch { "sword" => 10, "dagger" => 3, "axe" => 20, "knife" => 5, _ => 40 };

    private EntityId MakeFighter(string definition = "fighter") => _world.Create(_entities.Make(new DefinitionId(definition), new NavigationPlace(default)));

    [TestMethod]
    [DataRow("first", "", 100, "10 10 10")]
    [DataRow("alternate", "", 100, "10 3 10")]
    [DataRow("alternate", "changes set", 100, "10 20 20")]
    [DataRow("alternate", "drops sword", 100, "10 3 3")]
    [DataRow("alternate", "", 100, "10 3 20", "spider")]
    [DataRow("all", "", 100, "10 3 10 3 10 3")]
    [DataRow("all", "", 20, "10 3 10")]
    [DataRow("all", "", 60, "10 3 20 5 10 3 20", "spider")]
    public void WeaponsStrikeAsTheAbilitySays(string weapons, string after, double life, string blows, string fighter = "fighter")
    {
        _isArmed = true;
        Start(enemyAt: 1, $$""" "id": "swing", "targets": "enemy", "range": { "most": 3 }, "do": [{ "strike": { "weapons": "{{weapons}}" } }] """);
        _user = MakeFighter(fighter);
        if (fighter == "spider")
        {
            _world.ChooseSet(new(_user, 2));
        }
        _world.Request(_life.SetLife, new SetLife(_enemy, life));
        Run(1);
        for (int swing = 0; swing < 3; swing++)
        {
            if (Use("swing") is not null)
            {
                break;
            }
            Run(2);
            if (swing == 0 && after == "changes set")
            {
                _world.ChooseSet(new(_user, 1));
            }
            else if (swing == 0 && after == "drops sword")
            {
                Assert.IsTrue(_hands.TryFindWeapon(View, _user, 0, out EntityId sword));
                _world.Remove(sword);
            }
            Run(1);
        }
        Assert.AreEqual(blows, string.Join(' ', _blows));
    }

    [TestMethod]
    public void TheStanceIsThatOfTheChosenSetAndTheRevisionTellsWhenToAskAgain()
    {
        Start(enemyAt: 8);
        (EntityId fighter, EntityId giant) = (MakeFighter(), MakeFighter("giant"));
        _world.Step();
        Assert.AreEqual("dual heavy unarmed", string.Join(' ', _hands.GetStance(View, fighter), _hands.GetStance(View, giant), _hands.GetStance(View, _enemy)));
        Assert.IsFalse(_hands.TryFindWeapon(View, giant, 1, out _));

        uint before = View.GetRevision(fighter, _schema.ChangeAspects.Wearing);
        _world.ChooseSet(new(fighter, 1));
        _world.Step();
        Assert.AreEqual("guard", _hands.GetStance(View, fighter).ToString());
        Assert.AreNotEqual(before, View.GetRevision(fighter, _schema.ChangeAspects.Wearing));
    }
}

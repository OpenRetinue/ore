// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Tests.Combat;

[TestClass]
public sealed class ProtectionTests
{
    private sealed record Ward(DefinitionId Id, RuleParameters Gives) : IDefinition;

    private readonly List<ShieldBroken> _broken = [];
    private readonly List<(EntityId Who, EntityId By)> _died = [];
    private readonly List<HarmContext> _harmed = [];
    private DefinitionCatalog<Ward> _wards = null!;
    private EntityDefinitions _entities = null!;
    private Life _life = null!;
    private GameStatuses _statuses = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string[] Load(string ward, string again = "renews")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["harm/all.json"] = """[{ "id": "steel", "resisted": "toughness" }, { "id": "fire" }, { "id": "ember", "of": "fire" }]""",
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "toughness", "is": 0 }, { "id": "power", "is": 0 }]""",
            ["statuses/all.json"] = $$"""
                [{ "id": "shielded", "seconds": 20, "again": "{{again}}", "values": { "amount": "10 + 2 * source.power" },
                   "gives": { "shield": { "rule": "ore:absorbs", "amount": "value(amount)" } } }]
                """,
            ["entities/all.json"] = """
                [{ "id": "mage", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "toughness": 0.5 } },
                 { "id": "knight", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "power": 10 } }]
                """,
            ["wards/all.json"] = $$"""[{ "id": "ward", "gives": {{ward}} }]""",
        });
        _wards = setup.Content.AddDefinitions<Ward>("wards");
        _entities = setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] });
        GameAttributes attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(
            attributes.AsValue<FullLife>("max_life", static question => question.Of),
            static (_, _) => new LifeSettings { CanGoDown = true, DeathLine = 0.2 },
            kinds: setup.AddHarmKinds());
        setup.AddLifeEffects(_life);
        _statuses = setup.AddStatuses();
        setup.Rules.AddGroups(new GroupOptions());
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => problem.Message)];
        }
        _schema = schema;
        Take(new World(schema, ticksPerSecond: 10, seed: 1));
        return [];
    }

    [TestMethod]
    public void AShieldTakesWhatResistanceLeavesUntilItIsUsedUpAndTellsSo()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:absorbs", "amount": "10 + 2 * source.power" }"""));
        (EntityId mage, EntityId knight) = (Create("mage"), Create("knight"));
        Give(mage, knight);
        Harm(mage, 40, "steel");
        Assert.AreEqual((100d, new ShieldLeft(10, 30)), (LifeOf(mage), _world.View.GetShield(mage)));
        Assert.IsEmpty(_broken);

        SaveAndLoad();
        Strike(mage, knight, 40, "steel");
        Assert.AreEqual((90d, default(ShieldLeft)), (LifeOf(mage), _world.View.GetShield(mage)));
        ShieldBroken broken = Assert.ContainsSingle(_broken);
        Assert.AreEqual((mage, knight), (broken.Who, broken.Source));

        Harm(mage, 10, "fire");
        Assert.AreEqual(80, LifeOf(mage));
    }

    [TestMethod]
    public void AShieldAgainstAKindTakesItsShareOfThatAndOfWhatBelongsToIt()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:absorbs", "amount": 100, "kind": "fire", "share": 0.75 }"""));
        EntityId knight = Create("knight");
        Give(knight, default);
        Harm(knight, 20, "steel");
        Harm(knight, 20, "ember");
        Assert.AreEqual((75d, 85d), (LifeOf(knight), _world.View.GetShield(knight).Left));
    }

    [TestMethod]
    [DataRow("renews", 30, 30)]
    [DataRow("adds", 50, 60)]
    [DataRow("restartsTime", 20, 30)]
    public void AStatusSaysWhatASecondShieldDoes(string again, double left, double whole)
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:invulnerable" }""", again));
        (EntityId mage, EntityId knight) = (Create("mage"), Create("knight"));
        ActiveStatus shielded = new(new DefinitionReference<StatusDefinition>(_statuses[new("shielded")]));
        _world.Attach(new Attach(mage, shielded) { Source = knight });
        Run(1);
        Harm(mage, 10, "fire");
        _world.Attach(new Attach(mage, shielded) { Source = knight });
        Run(1);
        Assert.AreEqual(new ShieldLeft(left, whole), _world.View.GetShield(mage));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EachResistsTheirShareAndAKillOfTheHelperIsThatOfTheAttacker(bool isBlow)
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:shares-harm", "share": 0.5 }"""));
        (EntityId mage, EntityId knight, EntityId foe) = (Create("mage"), Create("knight"), Create("knight"));
        Give(mage, knight);
        SaveAndLoad();
        if (isBlow)
        {
            Strike(mage, foe, 100, "steel");
        }
        else
        {
            Harm(mage, 100, "steel", foe);
        }
        Assert.AreEqual((75d, 50d), (LifeOf(mage), LifeOf(knight)));
        Assert.IsTrue(_harmed.Exists(told => told.IsPassedOn && told.Target == knight && told.Source == foe));

        Strike(mage, foe, 150, "fire");
        Assert.AreEqual((knight, foe), Assert.ContainsSingle(_died));
        Assert.AreEqual(0, LifeOf(mage));
        _world.Request(_life.Heal, new Heal(mage, 50));
        Harm(mage, 40, "fire", foe);
        Assert.AreEqual(10, LifeOf(mage));
    }

    // With two such rules on the mage, the first share kills the knight before the second arrives.
    [TestMethod]
    [DataRow(false, 60)]
    [DataRow(true, 20)]
    public void WhatAHelperCannotTakeAnyMoreComesBack(bool isInvulnerable, double left)
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:shares-harm", "share": 0.5 }"""));
        (EntityId mage, EntityId knight, EntityId foe) = (Create("mage"), Create("knight"), Create("knight"));
        Give(mage, knight);
        Give(mage, knight);
        Harm(knight, 90, "fire");
        if (isInvulnerable)
        {
            _world.Attach(knight, new Invulnerable());
        }
        Strike(mage, foe, 80, "fire");
        Assert.AreEqual(!isInvulnerable, _died.Contains((knight, foe)));
        Assert.AreEqual(left, LifeOf(mage));
    }

    [TestMethod]
    public void HarmIsPassedOnOnlyOnce()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:shares-harm", "share": 0.5 }"""));
        (EntityId one, EntityId other) = (Create("knight"), Create("knight"));
        Give(one, other);
        Give(other, one);
        Harm(one, 40, "fire");
        Assert.AreEqual((80d, 80d), (LifeOf(one), LifeOf(other)));
    }

    [TestMethod]
    public void OneTakesAShareForTheWholeGroupWhileTheyAreUp()
    {
        Assert.IsEmpty(Load("""{ "rule": "ore:shares-harm", "share": "source.power / 40" }"""));
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        (EntityId mage, EntityId knight, EntityId stranger) = (Create("mage"), Create("knight"), Create("mage"));
        _world.Attach(mage, new Member(group));
        _world.Attach(knight, new Member(group));
        Run(1);
        Give(group, knight);
        Harm(mage, 40, "fire");
        Harm(stranger, 40, "fire");
        Assert.AreEqual((70d, 90d, 60d), (LifeOf(mage), LifeOf(knight), LifeOf(stranger)));

        Harm(knight, 95, "fire");
        Assert.AreEqual(LifeCondition.Down, _life.GetCondition(_world.View, knight));
        Harm(mage, 40, "fire");
        Assert.AreEqual(30, LifeOf(mage));
    }

    [TestMethod]
    [DataRow("""{ "rule": "ore:absorbs", "amount": 5, "share": 0 }""", "'share' is above 0 and at most 1")]
    [DataRow("""{ "rule": "ore:absorbs", "amount": 5, "kind": "frost" }""", "frost")]
    [DataRow("""{ "rule": "ore:shares-harm", "share": 1.5 }""", "'share' is above 0 and at most 1")]
    public void AWrongProtectionIsAProblem(string ward, string fault) => Assert.Contains(fault, Assert.ContainsSingle(Load(ward)));

    private EntityId Create(string what)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));
        _world.Step();
        return made;
    }

    private void Give(EntityId to, EntityId by) => _world.Attach(new Attach(to, _wards[new("ward")].Gives) { Source = by });

    private void Harm(EntityId who, double amount, string kind, EntityId by = default)
    {
        _world.Request(_life.Harm, new Harm(who, amount, new DefinitionId(kind)) { Source = by });
        Run(1);
    }

    private static Strike Blow(EntityId who, EntityId by, double amount, string kind) => new(who, by, new BlowNumbers([new HarmRange(new DefinitionId(kind), amount, amount)]));

    private void Strike(EntityId who, EntityId by, double amount, string kind)
    {
        _world.Request(_life.Strike, Blow(who, by, amount, kind));
        Run(1);
    }

    private double LifeOf(EntityId who) => _world.View.Get(who, _life);

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<Died>(told => _died.Add((told.Event.Who, told.Event.Source)));
        _world.Events.Listen<ShieldBroken>(told => _broken.Add(told.Event));
        _world.Events.Listen<Harmed>(told => _harmed.Add(told.Event.Outcome.Context));
    }

    private void SaveAndLoad()
    {
        _world.Step();
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        Take(World.Load(_schema, json.ToArray()));
        Assert.IsEmpty(_world.LoadProblems);
    }
}

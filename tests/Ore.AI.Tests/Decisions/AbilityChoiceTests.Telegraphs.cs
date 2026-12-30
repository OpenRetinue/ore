// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

public sealed partial class AbilityChoiceTests
{
    private const string Ward = """ "id": "ward", "targets": "self", "cooldown": { "seconds": 60 }, "ai": { "if": "user.seconds_to_impact < 5" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """;

    // From 3.8 m between the bodies.
    private const string Dart = """
        "id": "dart", "targets": "enemy", "range": { "most": 4.6, "from": "middles" }, "cooldown": { "seconds": 3 }, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
        """;

    private static string Quake(string seconds) => $$"""
        "id": "quake", "targets": "point", "range": { "most": 20 }, "do": [{ "delayed": { "telegraph": { "create": "mark", "seconds": {{seconds}} },
          "do": [{ "area": { "sphere": 1.5, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }] } }] } }]
        """;

    // None of them decides by the period within the test.
    [TestMethod]
    [DataRow("1", 100, 0, DisplayName = "in time")]
    [DataRow("0.3", 99, 1, DisplayName = "too late, so they do the next thing")]
    public void WhoeverCanWalkOutOfASignDoes(string seconds, int life, int wards)
    {
        Start(Ward, Quake(seconds));
        EntityId user = CreateAvoiding(0, period: 1000, "ward");
        EntityId enemy = CreateEnemy(12);
        Run(0.5f);
        UseQuake(enemy, Vector3.Zero);
        Run(1.5f);

        Assert.AreEqual(life, _world.View.Get(user, _life));
        Assert.HasCount(wards, _used.FindAll(static use => use.Ability == "ward"));
    }

    // None of them decides by the period within the test, or because they notice the enemy, who is out of sight.
    [TestMethod]
    [DataRow(BrainWarnings.EnteredTelegraphs, true, 100, DisplayName = "warned as they come into it")]
    [DataRow(BrainWarnings.Telegraphs, true, 99, DisplayName = "not warned of that")]
    [DataRow(BrainWarnings.EnteredTelegraphs, false, 99, DisplayName = "not warned as it appears")]
    public void AGameSaysOfWhichSignsBrainsAreWarned(BrainWarnings warnings, bool comesLater, int life)
    {
        _warnings = warnings;
        Start(Ward, Quake("2"));
        EntityId user = CreateAvoiding(comesLater ? -8 : 0, period: 1000, "ward");
        EntityId enemy = CreateEnemy(18);
        Run(0.5f);
        UseQuake(enemy, Vector3.Zero);
        Run(0.5f);
        if (comesLater)
        {
            _world.PutBodies([new(user, new NavigationPlace(Vector3.Zero))]);
        }
        Run(2);

        Assert.AreEqual(life, _world.View.Get(user, _life));
    }

    [TestMethod]
    public void ASignOnTheWayOutTurnsThemElsewhere()
    {
        Start(Ward, Quake("1"));
        EntityId user = CreateAvoiding(0, period: 1000, "ward");
        EntityId enemy = CreateEnemy(12);
        Run(0.5f);
        UseQuake(enemy, Vector3.Zero);
        Run(0.2f);
        Vector3 goal = GoalOf(user);
        UseQuake(enemy, goal);
        Run(0.1f);
        Assert.AreNotEqual(goal, GoalOf(user));

        Run(1.5f);
        Assert.AreEqual(100, _world.View.Get(user, _life));
    }

    [TestMethod]
    public void WhoeverIsOutOfASignStopsBeforeTheyWalkIntoAnother()
    {
        Start(Quake("5"));
        EntityId user = Create(0, 0, [new Brain([new AvoidTelegraphs { Speed = 1 }]) { Period = 1000 }]);
        EntityId enemy = CreateEnemy(12);
        Run(0.05f);
        UseQuake(enemy, Vector3.Zero);
        while (_world.View.GetPlace(user).Position.Length() < 1.95f)
        {
            Run(0.05f);
        }
        Vector3 goal = GoalOf(user);
        UseQuake(enemy, goal + (Vector3.Normalize(goal) * 1.8f));
        RunOutsideOfSigns(user, 6);
        Assert.AreEqual(100, _world.View.Get(user, _life));
    }

    // The sign lies between them and their enemy, who stands 6 m away.
    [TestMethod]
    [DataRow(Bolt, "bolt", true, DisplayName = "from where they stand")]
    [DataRow(Blow, "blow", false, DisplayName = "only from nearby")]
    [DataRow(Dart, "dart", false, DisplayName = "only from the edge of the sign")]
    public void BesideASignTheyDoWhatTheyCanFromThere(string ability, string name, bool isUsedMeanwhile)
    {
        Start(ability, Quake("3"));
        EntityId user = CreateAvoiding(0, period: 0.2f, name);
        EntityId enemy = CreateEnemy(6);
        Run(0.05f);
        UseQuake(enemy, new(3, 0, 0));
        RunOutsideOfSigns(user, 2.9f);
        Assert.AreEqual(isUsedMeanwhile, _used.Exists(use => use.Ability == name));

        Run(3);
        Assert.IsTrue(_used.Exists(use => use.Ability == name));
        Assert.AreEqual(100, _world.View.Get(user, _life));
    }

    // Their place is 3 m behind the leader.
    [TestMethod]
    [DataRow(0f, true, DisplayName = "the sign is at the leader")]
    [DataRow(-3f, false, DisplayName = "the sign is at their place")]
    public void AFollowerGoesByTheirOwnPlaceInTheFormation(float x, bool isThereMeanwhile)
    {
        Start(Blow, Quake("3"));
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new Formation([new FormationPlace(0, 3)])] });
        Create(0, 0, [new Member(group)]);
        EntityId follower = Create(-8, 0, [new Member(group), new Brain([new AvoidTelegraphs(), new KeepNear(1, 4)]) { Period = 0.2f }]);
        EntityId enemy = CreateEnemy(15);
        Run(0.05f);
        UseQuake(enemy, new(x, 0, 0));
        RunOutsideOfSigns(follower, 2);
        Assert.AreEqual(isThereMeanwhile, IsAtPlace());

        Run(3);
        Assert.IsTrue(IsAtPlace());
        Assert.AreEqual(100, _world.View.Get(follower, _life));

        bool IsAtPlace() => Vector3.Distance(_world.View.GetPlace(follower).Position, new(-3, 0, 0)) < 0.6f;
    }

    private EntityId CreateAvoiding(float x, float period, string ability)
    {
        RuleParameters[] rules = MakeRules(new UseAbilities(), ability);
        rules[^1] = new Brain([new AvoidTelegraphs(), new UseAbilities()]) { Period = period };
        return Create(x, 0, rules);
    }

    private void RunOutsideOfSigns(EntityId who, float seconds)
    {
        List<AbilityTelegraphed> around = [];
        for (int step = 0; step < seconds * 20; step++)
        {
            Run(0.05f);
            Abilities.FindTelegraphs(_world.View, who, around);
            Assert.IsEmpty(around);
        }
    }

    private void UseQuake(EntityId who, Vector3 point) => Assert.IsNull(_abilities.Use(_world, who, _abilities.Find(new("quake"))!, new(new NavigationPlace(point))));

    private Vector3 GoalOf(EntityId who)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(who, rules);
        return rules.Select(_world.View.GetParameters).OfType<MoveTo>().Single().Walk.Goals[0].Position;
    }
}

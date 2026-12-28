// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.AI.Tests.Decisions;

public sealed partial class AbilityChoiceTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoeverFightsTheirFirstEnemyDoesNotLeapToAnotherIfOnlyTheFirstCounts(bool onlyFirst)
    {
        Start($"{Blow}, \"marks\": [\"close\"]", """
            "id": "leap", "targets": "point", "range": { "least": 4, "most": 12 }, "windUp": 0.1, "marks": ["leap"], "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """);
        Brain brain = new([new UseAbilities { Marks = [new("leap")], OnlyFirst = onlyFirst }, new UseAbilities { Marks = [new("close")] }]);
        EntityId user = Create(0, 0, [.. MakeRules(new UseAbilities(), "blow", "leap")[..^1], brain]);
        EntityId near = CreateEnemy(1.8f);
        EntityId far = CreateEnemy(8);
        Run(2);
        Assert.AreEqual(!onlyFirst, _used.Exists(static use => use.Ability == "leap"));
        if (!onlyFirst)
        {
            return;
        }
        Assert.IsTrue(_used.Count > 0 && _used.TrueForAll(use => use.Target.Who == near));

        // More of a threat than the near one, by less than the margin that protects whom the other choice attacks.
        _world.Request(_life.Harm, new Harm(user, 20) { Source = near });
        _world.Request(_life.Harm, new Harm(user, 21.5) { Source = far });
        Run(3);
        Assert.IsTrue(_used.TrueForAll(use => use.Target.Who == near));

        _world.Request(_life.Kill, new Kill(near));
        Run(2);
        Assert.Contains("leap", _used.Select(static use => use.Ability));
    }

    [TestMethod]
    public void AChangeOfTargetIsToldAndNoPauseBetweenTwoBlows()
    {
        List<TargetChanged> told = [];
        Start(Bolt);
        EntityId user = Create(0, "bolt");
        EntityId near = CreateEnemy(3);
        EntityId far = CreateEnemy(6);
        _world.Events.Listen<TargetChanged>(change => told.Add(change.Event));
        Run(2);
        Assert.HasCount(1, _used);
        Assert.AreEqual(default, _brains.FindTarget(_world.View, user));
        SaveAndLoad();
        _world.Events.Listen<TargetChanged>(change => told.Add(change.Event));
        Run(4);
        Assert.HasCount(2, _used);
        Assert.AreEqual(new TargetChanged(user, default, near), Assert.ContainsSingle(told));

        _world.Request(_life.Kill, new Kill(near));
        Run(4);
        _world.Request(_life.Kill, new Kill(far));
        Run(4);
        Assert.AreSequenceEqual([new(user, default, near), new(user, new(near), far), new(user, new(far), default)], told);
    }

    [TestMethod]
    [DataRow("ends", true)]
    [DataRow("a stronger one", true)]
    [DataRow("removed", false)]
    public void ABrainThatNoLongerDecidesHasNoTarget(string how, bool isTold)
    {
        List<TargetChanged> told = [];
        Start(Bolt);
        EntityId user = Create(0, "bolt");
        EntityId enemy = CreateEnemy(3);
        _world.Events.Listen<TargetChanged>(change => told.Add(change.Event));
        Run(2);
        Assert.AreEqual(new TargetChanged(user, default, enemy), Assert.ContainsSingle(told));
        told.Clear();

        switch (how)
        {
            case "ends":
                List<EntityId> rules = [];
                _world.View.FindRules(user, rules);
                _world.End(rules.Single(rule => _world.View.GetParameters(rule) is Brain));
                break;
            case "removed":
                _world.Remove(user);
                break;
            default:
                _world.Attach(user, new Brain([new FollowOrdersOnly()]) { Priority = 1 });
                break;
        }
        Run(1);
        Assert.AreSequenceEqual(isTold ? [new TargetChanged(user, new(enemy), default)] : [], told);
    }

    [TestMethod]
    public void WhoeverIsDeadCanBeATarget()
    {
        Start("""
            "id": "revive", "targets": ["friend", "dead"], "range": { "most": 8 }, "cooldown": { "seconds": 5 }, "ai": { "if": "target.life_share <= 0" },
            "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """);
        EntityId healer = Create(0, "revive");
        EntityId friend = Create(3);
        Join([healer, friend]);
        _world.Request(_life.Kill, new Kill(friend));
        Run(2);
        Assert.AreEqual(friend, Assert.ContainsSingle(_used).Target.Who);
    }

    [TestMethod]
    [DataRow("best", 1, 8)]
    [DataRow("first", 1, 4)]
    [DataRow("first", 2, 8)]
    public void AnAreaGoesToTheFirstForWhomItIsOfUseIfItSaysSo(string picks, int reaches, float at)
    {
        Start(Blast.Replace("\"reaches\": 2", $"\"reaches\": {reaches}, \"picks\": \"{picks}\"", StringComparison.Ordinal));
        Create(0, "blast");
        CreateEnemy(4);
        foreach (float z in (ReadOnlySpan<float>)[-1, 0, 1])
        {
            CreateEnemy(8, z);
        }
        Run(2);
        Assert.AreEqual(at, Assert.ContainsSingle(_used).Target.Point!.Value.Position.X, 0.5f);
    }

    [TestMethod]
    [DataRow("best", false)]
    [DataRow("first", true)]
    public void ABlessingIsForTheUserFirstIfItSaysSo(string picks, bool isForUser)
    {
        Start($$"""
            "id": "bless", "targets": ["self", "friend"], "range": { "most": 12 }, "cooldown": { "seconds": 60 }, "ai": { "if": "user.life_share > 0", "picks": "{{picks}}" },
            "do": [{ "area": { "sphere": 2, "counts": ["self", "friend"], "do": [{ "attach": { "rule": "note" }, "to": "target" }] } }]
            """);
        EntityId priest = Create(0, "bless");
        Join([priest, Create(6), Create(6, 1, []), Create(6, -1, [])]);
        Run(2);
        Assert.AreEqual(isForUser, Assert.ContainsSingle(_used).Target.Who == priest);
    }

    [TestMethod]
    public void AreaGoesWhereItReachesMostAndNotForOneAlone()
    {
        Start(Blast, Blast.Replace("blast", "whirl", StringComparison.Ordinal).Replace("\"point\"", "\"self\"", StringComparison.Ordinal));
        Create(0, "blast", "whirl");
        CreateEnemy(5);
        // They can be aimed at like an enemy, but nobody is hostile to them. One is beside the enemy and two beside the user.
        foreach (Vector2 place in (ReadOnlySpan<Vector2>)[new(5, 1), new(0, 1), new(0, -1)])
        {
            _breakable.Add(CreateEnemy(place.X, place.Y));
        }
        Run(2);
        Assert.IsEmpty(_used);

        foreach (float z in (ReadOnlySpan<float>)[-1.5f, 0, 1.5f])
        {
            CreateEnemy(8, z);
        }
        Run(2);
        Assert.AreEqual(new Vector3(8, 0, 0), Assert.ContainsSingle(_used).Target.Point!.Value.Position);
    }

    [TestMethod]
    public void OnlyOneOfAGroupUsesWhatIsToBeApart()
    {
        Start(Bolt.Replace("\"harmEnds\": true", "\"ai\": { \"apart\": 2 }", StringComparison.Ordinal));
        EntityId[] users = [Create(0, "bolt"), Create(-1, "bolt")];
        Join(users);
        CreateEnemy(5);
        CreateEnemy(6, 1);
        EntityId far = CreateEnemy(5, 5);
        Run(0.9f);
        Assert.HasCount(2, _used);
        Assert.ContainsSingle(_used.Where(use => use.Target.Who == far));
    }

    [TestMethod]
    public void WhoeverIsOnTheirWayToSomebodyElseDoesNotTakeTheTargetOfAnother()
    {
        Start(Blow.Replace("\"repeats\"", "\"ai\": { \"apart\": 0, \"weight\": \"2 - target.life_share\" }, \"repeats\"", StringComparison.Ordinal));
        EntityId[] users = [Create(-9, "blow"), Create(-9, 2, MakeRules(new UseAbilities(), "blow"))];
        Join(users);
        CreateEnemy(5, -2);
        CreateEnemy(5, 3);
        Run(1);
        EntityId[] before = [.. users.Select(TargetOf)];
        Assert.AreNotEqual(before[0], before[1]);

        _world.Request(_life.SetLife, new SetLife(before[1], 20));
        Run(1);

        Assert.AreSequenceEqual(before, users.Select(TargetOf));
        Assert.IsEmpty(_used);
    }

    [TestMethod]
    public void WhoeverIsHiddenAndNoTargetIsLostFromSightAndAnotherIsTaken()
    {
        Start(Bolt.Replace("\"seconds\": 3", "\"seconds\": 0.5", StringComparison.Ordinal));
        EntityId user = Create(0, "bolt");
        EntityId near = CreateEnemy(3);
        EntityId far = CreateEnemy(6);
        Create(4, 3, [new Sight(15)]);
        List<(string What, EntityId Who)> told = [];
        _world.Events.Listen<Noticed>(noticed => told.Add(("noticed", noticed.Event.Other)));
        _world.Events.Listen<LostSightOf>(lost => told.Add(("lost", lost.Event.Other)));
        _world.Events.Listen<Forgotten>(forgotten => told.Add(("forgotten", forgotten.Event.Other)));
        Run(1);
        Assert.AreEqual(near, _used[^1].Target.Who);

        told.Clear();
        _world.Attach(near, new Hidden { Targetable = false });
        Run(1);
        _used.Clear();
        Run(4);
        // They still act, and nobody notices them by it.
        _world.Request(_life.Strike, new Strike(user, near, new BlowNumbers([new HarmRange(new("steel"), 1, 1)])));
        Run(0.5f);
        Assert.IsNotEmpty(_used);
        Assert.IsTrue(_used.TrueForAll(use => use.Target.Who == far));
        Assert.AreSequenceEqual([("lost", near), ("lost", near), ("forgotten", near), ("forgotten", near)], told);

        _world.Attach(near, new Show());
        Run(2);
        Assert.AreEqual(near, _used[^1].Target.Who);
        Assert.AreEqual(2, told.Count(one => one == ("noticed", near)));
    }

    private EntityId TargetOf(EntityId user)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(user, rules);
        return rules.Select(_world.View.GetParameters).OfType<UseAbility>().Single().Target.Who;
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void GroupGoesForTheSameEnemyIfItShall(double sameTarget)
    {
        // Longer than the time by which their first decisions can lie apart, so that one sees whom the other goes for.
        Start(Bolt.Replace("\"windUp\": 0.3", "\"windUp\": 1.5", StringComparison.Ordinal));
        UseAbilities choice = new() { SameTarget = sameTarget };
        EntityId[] users = [Create(-4, 0, MakeRules(choice, "bolt")), Create(4, 0, MakeRules(choice, "bolt"))];
        Join(users);
        CreateEnemy(-5, 3);
        CreateEnemy(5, 3);
        Run(8);
        IEnumerable<EntityId> last = _used.TakeLast(2).Select(static use => use.Target.Who);
        Assert.HasCount(sameTarget > 1 ? 1 : 2, last.Distinct());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AKeptTargetIsStruckAgainAfterAnotherBecameTheGreaterThreat(bool keeps)
    {
        Start(Bolt);
        EntityId user = Create(0, 0, MakeRules(new UseAbilities { KeepsTarget = keeps }, "bolt"));
        EntityId near = CreateEnemy(4);
        EntityId strong = CreateEnemy(-6);
        Run(2);
        Assert.AreEqual(near, Assert.ContainsSingle(_used).Target.Who);
        _world.Request(_life.Harm, new Harm(user, 20) { Source = strong });
        Run(4);
        Assert.HasCount(2, _used);
        Assert.AreEqual(keeps ? near : strong, _used[1].Target.Who);
        _world.Request(_life.Kill, new Kill(near));
        Run(4);
        Assert.AreEqual(strong, _used[^1].Target.Who);
    }

    [TestMethod]
    public void ARefusedOrderAgainstAnotherLeavesTheKeptTarget()
    {
        Start(Bolt);
        EntityId user = Create(0, 0, MakeRules(new UseAbilities { KeepsTarget = true }, "bolt"));
        EntityId near = CreateEnemy(4);
        EntityId spared = CreateEnemy(-6);
        Run(2);
        _world.Attach(user, new Spares(spared));
        EntityId forced = Force(user, spared);
        Run(3);
        _world.End(forced);
        Run(7);
        Assert.IsGreaterThan(2, _used.Count);
        Assert.IsTrue(_used.TrueForAll(use => use.Target.Who == near));
    }
}

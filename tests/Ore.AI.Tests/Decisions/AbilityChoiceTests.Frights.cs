// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.AI.Tests.Decisions;

/// <summary>Raiders with a status that gives a brain.</summary>
public sealed partial class AbilityChoiceTests
{
    private readonly List<EntityId> _frightened = [];

    [TestMethod]
    public void WhoeverIsBadlyHurtRunsForAWhileSoOftenAsTheirNerveLastsAndThenStands()
    {
        StartRaiders();
        EntityId player = CreateEnemy(0);
        EntityId raider = CreateRaider(2);
        Run(1);
        List<int> flights = [];
        for (int blow = 0; blow < 3; blow++)
        {
            HurtBadly(raider);
            Run(3);
            flights.Add(_frightened.Count);
            Assert.AreEqual(blow < 2, MetersBetween(_world.View, raider, player) > 6, $"after blow {blow + 1}");
            _used.Clear();
            Run(7);
            Assert.IsTrue(_used.Exists(use => use.Target.Who == player), $"after blow {blow + 1}");
        }
        Assert.AreSequenceEqual([1, 2, 2], flights);
    }

    [TestMethod]
    public void SomeOfThoseNearRunWhenOneOfThemFallsAndFightOnAfterwards()
    {
        StartRaiders();
        EntityId player = CreateEnemy(0);
        EntityId[] raiders = [.. Enumerable.Range(0, 5).Select(index => CreateRaider(3 + index))];
        Run(1);
        _world.Request(_life.Kill, new Kill(raiders[0]));
        Run(2);
        Assert.IsInRange(1, 3, _frightened.Count);
        _used.Clear();
        Run(8);
        Assert.IsTrue(_used.Exists(use => use.Target.Who == player));
    }

    // The bystander is nearer than the killer.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverSeesTheKillerOfAFriendRunsFromThemAloneUntilTheStatusEnds(bool isSeen)
    {
        StartWith("Fear of a killer");
        EntityId killer = CreateEnemy(-6);
        EntityId bystander = CreateEnemy(3);
        EntityId bandit = CreateRaider("bandit", 0);
        EntityId friend = CreateRaider("bandit", 0, 3);
        Run(1);
        if (!isSeen)
        {
            // Still known.
            _world.PutBodies([new BodyPlacement(killer, new NavigationPlace(new Vector3(-19, 0, 0)))]);
            Run(0.5f);
        }
        _world.Request(_life.Kill, new Kill(friend) { Source = killer });
        Run(1);
        _used.Clear();
        Run(1.5f);
        Assert.AreEqual(!isSeen, _used.Count > 0);
        Assert.AreEqual(isSeen, MetersBetween(_world.View, bandit, bystander) > 2);
        Run(6);
        Assert.IsTrue(_used.Count > 0);
    }

    private void HurtBadly(EntityId who)
    {
        _world.Request(_life.SetLife, new SetLife(who, 29));
        _world.Land();
        _world.Request(_life.Harm, new Harm(who, 1));
    }

    private void StartRaiders()
    {
        StartWith("A fright that passes");
        _world.Events.Listen<StatusBegan>(told => _frightened.Add(told.Target));
    }

    private void StartWith(string example)
    {
        _moreFiles.AddRange(HowToPageTests.Answers[example]);
        Start();
    }

    private EntityId CreateRaider(float x) => CreateRaider("raider", x);

    private EntityId CreateRaider(string definition, float x, float z = 0)
    {
        NewEntity raider = _entities.Make(new DefinitionId(definition), new NavigationPlace(new Vector3(x, 0, z)));
        return _world.Create(raider with { States = [.. raider.States, _life.WithFull(), _mana.WithFull()] });
    }
}

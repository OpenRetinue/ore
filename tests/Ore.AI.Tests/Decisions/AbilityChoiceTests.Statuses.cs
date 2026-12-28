// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.AI.Tests.Decisions;

/// <summary>Brains with the abilities of the example of docs/content/statuses.md, which ask for what their targets have.</summary>
public sealed partial class AbilityChoiceTests
{
    private GameStatuses _statuses = null!;

    [TestMethod]
    public void TwoHealersCureEachPoisonedFriendOnceAndTheWeakestFirst()
    {
        StartWithStatuses();
        EntityId[] healers = [Create(0, "cure"), Create(1, "cure")];
        EntityId[] friends = [Create(3), Create(4), Create(5)];
        Join([.. healers, .. friends]);
        Run(1);
        Assert.IsEmpty(_used);

        _world.Request(_life.Harm, new Harm(friends[0], 60));
        _world.Request(_life.Harm, new Harm(friends[2], 30));
        Give("slow_venom", friends[1]);
        Give("slow_venom", friends[2]);
        Run(1.2f);
        Assert.AreSequenceEqual([friends[2], friends[1]], _used.Select(static use => use.Target.Who));
        Run(3);
        Assert.HasCount(2, _used);
    }

    [TestMethod]
    public void TwoPriestsBlessEachOfTheGroupOnceAndNotForTheLastEnemy()
    {
        StartWithStatuses();
        EntityId[] group = [Create(0, "bless"), Create(1, "bless"), Create(3), Create(4)];
        Join(group);
        CreateEnemy(8);
        EntityId fallen = CreateEnemy(9);
        _world.Request(_life.Kill, new Kill(fallen));
        Run(3);
        Assert.IsEmpty(_used);

        CreateEnemy(8, 2);
        Run(15);
        CollectionAssert.AreEquivalent(group, _used.ConvertAll(static use => use.Target.Who));
    }

    [TestMethod]
    public void AVenomIsGivenToEachEnemyAndRenewedShortlyBeforeItsEnd()
    {
        StartWithStatuses();
        Create(0, "venomous_bite");
        EntityId[] enemies = [CreateEnemy(1.8f), CreateEnemy(-1.8f)];
        Run(4);
        CollectionAssert.AreEquivalent(enemies, _used.ConvertAll(static use => use.Target.Who));
        for (int part = 0; part < 60; part++)
        {
            Run(0.25f);
            Assert.IsTrue(Array.TrueForAll(enemies, enemy => GameStatuses.Has(_world.View, enemy, new("slow_venom"))));
        }
        Assert.HasCount(6, _used);
    }

    [TestMethod]
    public void NobodyIsStunnedWhoIsStunnedAlready()
    {
        StartWithStatuses();
        Join([Create(0, "stunning_blow"), Create(3.6f, "stunning_blow")]);
        CreateEnemy(1.8f);
        Run(8);
        Assert.IsTrue(_used.Count is 3 or 4, $"{_used.Count} blows");
    }

    private void StartWithStatuses()
    {
        _moreFiles.AddRange(HowToPageTests.Answers["Abilities that a brain does not waste"]);
        Start();
    }

    private void Give(string status, EntityId to) =>
        _world.Attach(to, new ActiveStatus(new DefinitionReference<StatusDefinition>(_statuses[new(status)])));
}

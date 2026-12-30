// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.AI.Targets;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    [TestMethod]
    public void TheGreatestThreatIsAttackedUnlessTheirTargetIsForced()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat { OnlyAttackers = true }]));
        EntityId weak = CreateEnemy(0, 4);
        EntityId strong = CreateEnemy(4, 0);
        EntityId calm = CreateEnemy(-4, 0);
        Run(1, actor);
        AssertOrders();
        _world.Request(_life.Harm, new Harm(actor, 2) { Source = weak });
        _world.Request(_life.Harm, new Harm(actor, 20) { Source = strong });
        Run(0.1f, actor);
        AssertOrders("Fight 2");
        // Of several the last one counts, also if they have not struck.
        EntityId first = Force(actor, weak);
        EntityId second = Force(actor, calm);
        Run(0.9f, actor);
        AssertOrders("Fight 3");
        _world.End(second);
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.End(first);
        Run(1, actor);
        AssertOrders("Fight 2");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AForcedTargetOutOfSightTurnsAtOnceOrWithNeedsSightAsSoonAsTheyAreSeen(bool needsSight)
    {
        _standsStill = true;
        // The next decision by itself would come too late.
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]) { Period = 30 });
        EntityId seen = CreateEnemy(4, 0);
        EntityId hidden = CreateEnemy(0, 6);
        _wall.Z = 3;
        _world.Request(_life.Harm, new Harm(actor, 1) { Source = hidden });
        _world.Request(_life.Harm, new Harm(actor, 10) { Source = seen });
        Run(1, actor);
        Assert.AreEqual("Fight 1", _orders[^1]);
        _orders.Clear();
        _last = "Fight 1";
        Force(actor, hidden, needsSight);
        Run(1, actor);
        AssertOrders(needsSight ? [] : ["Fight 2"]);
        _wall.Z = null;
        Run(1, actor);
        AssertOrders(needsSight ? ["Fight 2"] : []);
    }

    [TestMethod]
    public void NobodyGoesOnToAnEarlierAttackerWithoutANewBlowButToAForcedTarget()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), ReadBrain("""{ "choice": "ai:attack-threat", "only": "seconds_since_threat < 2" }"""));
        EntityId one = CreateEnemy(0, 4);
        EntityId two = CreateEnemy(4, 0);
        EntityId three = CreateEnemy(-4, 0);
        Run(1, actor);
        AssertOrders();
        _world.Request(_life.Harm, new Harm(actor, 10) { Source = one });
        _world.Request(_life.Harm, new Harm(actor, 5) { Source = two });
        // The order goes on although its target has not struck again.
        Run(3, actor);
        AssertOrders("Fight 1");
        _world.Remove(one);
        Run(1, actor);
        AssertOrders("none");
        _world.Request(_life.Harm, new Harm(actor, 5) { Source = two });
        Run(1, actor);
        AssertOrders("Fight 2");
        Force(actor, three);
        Run(0.5f, actor);
        AssertOrders("Fight 3");
    }

    // Only the leader sees the giver, and only the actor sees the one who is near.
    [TestMethod]
    public void AForcedTargetWhomOnlyTheLeaderKnowsGoesFirst()
    {
        _standsStill = true;
        EntityId leader = CreateAt(0, 8, new Sight(3.8f), new Brain([new AttackThreat()]));
        EntityId actor = CreateAt(0, 0, new Sight(6), new Guard(leader), new Brain([new AttackThreat()]));
        _ = CreateEnemy(0, 3.5f);
        EntityId far = CreateEnemy(0, 12);
        Run(1, leader);
        Assert.AreEqual("Fight 3", _orders[^1]);
        _orders.Clear();
        Run(0.5f, actor);
        Assert.AreEqual("Fight 2", _orders[^1]);
        Force(actor, far);
        Run(1, actor);
        Assert.AreEqual("Fight 3", _orders[^1]);
    }

    // Nobody has seen the giver who dies.
    [TestMethod]
    public void AForcedTargetWhoDiesUnseenLeavesTheirPlaceToTheOneBefore()
    {
        _standsStill = true;
        EntityId actor = CreateAt(0, 0, new Sight(10), new Brain([new AttackThreat()]));
        _ = CreateEnemy(0, 3);
        EntityId forced = CreateEnemy(6, 0);
        EntityId unseen = CreateEnemy(0, 18);
        Run(1, actor);
        Force(actor, forced);
        Force(actor, unseen);
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.Request(_life.Kill, new Kill(unseen));
        Run(1, actor);
        AssertOrders("Fight 2");
        // Also one that comes from them only now.
        Force(actor, unseen);
        Run(1, actor);
        AssertOrders();
    }

    private EntityId Force(EntityId actor, EntityId target, bool needsSight = false) => _world.Attach(new Attach(actor, new ForcedTarget { NeedsSight = needsSight }) { Source = target });
}

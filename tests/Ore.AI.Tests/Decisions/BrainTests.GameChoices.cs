// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

// What a game can add with nothing but the public parts of the engine.
public sealed partial class BrainTests
{
    [TestMethod]
    public void AChoiceOfAGameGoesByItsScoreAndStillHeedsAForcedTargetAndTheLeash()
    {
        EntityId leader = CreateAt(0, 0);
        EntityId actor = CreateAt(0, 1, new Sight(30), new Brain([new StrikeWeakest()]), new Guard(leader));
        EntityId near = CreateEnemy(0, 4);
        EntityId weak = CreateEnemy(5, 0);
        EntityId weakest = CreateEnemy(0, 18);
        Hurt(weak, 60);
        Hurt(weakest, 90);
        Run(1, actor);
        AssertOrders("Fight 3");

        EntityId forced = Force(actor, near);
        Run(0.9f, actor);
        AssertOrders("Fight 2");
        _world.End(forced);
        Run(1, actor);
        AssertOrders("Fight 3");
    }

    [TestMethod]
    public void AnEventOfAGameLetsABrainDecideAgainBeforeItsPeriodIsOver()
    {
        Brain brain = new([new StrikeWeakest()]) { Period = 100, ReactionSeconds = 0.25f };
        EntityId actor = CreateAt(0, 0, new Sight(30), brain);
        CreateEnemy(0, 4);
        EntityId other = CreateEnemy(5, 0);
        Run(1, actor);
        AssertOrders("Fight 1");
        Hurt(other, 60);
        Run(1, actor);
        AssertOrders();

        _world.Request(_brains.Rethink, new Rethink(actor, other));
        Run(0.2f, actor);
        AssertOrders();
        Run(0.2f, actor);
        AssertOrders("Fight 2");
    }

    [TestMethod]
    public void AWrongNumberInAChoiceOfAGameIsRefusedLikeOneOfTheEngine()
    {
        EntityId actor = CreateAt(0, 0);

        Assert.Contains("'belowShare'", _world.Check(new Attach(actor, new Brain([new StrikeWeakest(BelowShare: 2)])))!.Reason);
        Assert.Contains("'within'", _world.Check(new Attach(actor, new Brain([new StrikeWeakest { Within = 0 }])))!.Reason);
        Assert.IsNull(_world.Check(new Attach(actor, new Brain([new StrikeWeakest()]))));
    }

    private void Hurt(EntityId who, double harm)
    {
        _world.Request(_life.Harm, new Harm(who, harm));
        _world.Land();
    }
}

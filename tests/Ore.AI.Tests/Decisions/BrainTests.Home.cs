// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content.Formulas;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    [TestMethod]
    [TestCategory("Slow")]
    [DataRow("stands", 12f, true)]
    [DataRow("walks up", 19f, true)]
    [DataRow("walks off", 5f, false)]
    [DataRow("is steered off", 5f, false)]
    public void ALeashCanCountOnlyForWhoeverWalksAway(string what, float from, bool isFollowed)
    {
        _followsWhoStays = true;
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat(), new KeepNear(2, 4)]), new Home(At(0, 0)));
        EntityId enemy = CreateEnemy(0, from);
        RuleParameters? moves = what switch
        {
            "walks up" => new MoveTo(new Walk(At(0, 10), 1)),
            "walks off" => new MoveTo(new Walk(At(0, 19), 4.5f)),
            "is steered off" => new Steer(0, 4.5f),
            _ => null,
        };
        if (moves is not null)
        {
            _world.Attach(enemy, moves);
        }
        Run(3.5f, actor);
        AssertOrders(isFollowed ? ["Fight 1"] : ["Fight 1", "MoveTo"]);
        Assert.AreEqual(isFollowed, PositionOf(actor).Z > Leash);
    }

    [TestMethod]
    [DataRow("home", "2 > 1", true)]
    [DataRow("home", "1 > 2", false)]
    [DataRow("guard", "2 > 1", true)]
    [DataRow("guard", "1 > 2", false)]
    public void WhoeverBelongsSomewhereDoesSoOnlyWhileTheConditionHolds(string rule, string condition, bool goes)
    {
        Condition holds = Condition.Parse(condition, new FormulaVariables());
        EntityId friend = CreateAt(8, 0);
        EntityId actor = CreateAt(0, 0, new Brain([new KeepNear(2, 4)]), rule == "home" ? new Home(At(8, 0)) { While = holds } : new Guard(friend) { While = holds });
        Run(2, actor);
        Assert.AreEqual(goes, PositionOf(actor).X > 1);
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void WhoeverIsPutIntoTheWorldLaterIsAtHomeWhereTheyFirstStand()
    {
        EntityId actor = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Rules = [Companion, new Home()] });
        _world.Step();
        _world.PutBodies([new(actor, At(0, 0))]);
        _world.Step();
        _world.PutBodies([new(actor, At(10, 0))]);
        Run(6, actor);
        Assert.IsLessThan(2.6f, Vector3.Distance(default, PositionOf(actor)));
    }

    [TestMethod]
    [TestCategory("Slow")]
    [DataRow(HomeMoves.Fight, false, false, 10f)]
    [DataRow(HomeMoves.Fight, false, true, 10f, DisplayName = "Struck between two orders")]
    [DataRow(HomeMoves.Fight, true, false, 0f)]
    [DataRow(HomeMoves.Never, false, false, 0f)]
    public void WhoeverIsLeftAloneGoesBackToWhereTheFightFoundThem(HomeMoves moves, bool isHidden, bool isBetweenOrders, float expected)
    {
        RuleParameters[] rules = [new Sight(20), Companion, new Home { Moves = moves }];
        EntityId actor = CreateAt(0, 0, rules);
        _world.Step();
        _world.PutBodies([new(actor, At(10, 0))]);
        EntityId enemy = CreateEnemy(10, 7);
        _wall.Z = isHidden ? 4 : null;
        void Strike()
        {
            _world.Request(_life.Strike, new Strike(actor, enemy, new BlowNumbers([new HarmRange(default, 1, 1)])));
            _world.Step();
        }
        Strike();
        Run(1.8f, actor);
        // Struck again in the middle of the fight, away from where it began.
        _wall.Z = null;
        if (expected > 0)
        {
            Assert.AreEqual(enemy, _brains.FindTarget(_world.View, actor));
            Assert.IsGreaterThan(4, PositionOf(actor).Z);
        }
        if (isBetweenOrders)
        {
            List<EntityId> attached = [];
            _world.View.FindRules(actor, attached);
            _world.End(attached.Single(rule => _world.View.GetParameters(rule) is Fight));
        }
        Strike();
        _world.Request(_life.Kill, new Kill(enemy));
        AssertGoesBack(6);

        // They leave the world, and come back somewhere else.
        NewEntity asNew = new() { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = At(expected - 6, -6), Rules = rules };
        EntityRecord? record = _world.View.TakeRecord(actor, asNew);
        _world.Remove(actor);
        actor = _world.Create(asNew with { Record = record });
        _world.Land();
        AssertGoesBack(5);

        void AssertGoesBack(int seconds)
        {
            for (int step = 0; step < seconds * TicksPerSecond && !IsBack(); step++)
            {
                Run(1f / TicksPerSecond, actor);
            }
            Run(1, actor);
            Assert.IsTrue(IsBack(), $"{PositionOf(actor)}");
        }

        bool IsBack() => Vector3.Distance(new(expected, 0, 0), PositionOf(actor)) < 2.6f;
    }

    [TestMethod]
    public void WhoeverIsAttackedInTheAirGoesBackToTheGroundBelow()
    {
        EntityId actor = CreateAt(0, 0, new Sight(20), Companion, new Home { Moves = HomeMoves.Fight });
        EntityId lift = _world.Attach(actor, new Lift { Height = 8 });
        Run(1, actor);
        EntityId enemy = CreateEnemy(0, 7);
        _world.Request(_life.Strike, new Strike(actor, enemy, new BlowNumbers([new HarmRange(default, 1, 1)])));
        _world.Step();
        _world.End(lift);
        _world.Request(_life.Kill, new Kill(enemy));
        Run(2, actor);
        _world.PutBodies([new(actor, At(10, 0))]);

        Run(6, actor);

        Assert.IsLessThan(2.6f, PositionOf(actor).Length());
    }

    [TestMethod]
    public void AHomeOnADeckRidesAlongAndIsAPlaceInTheWorldForWhoeverLeavesOnTheWay()
    {
        RuleParameters[] rules = [new Brain([new KeepNear(1, 4)]), new Home()];
        EntityId actor = CreateAt(0, 0, rules);
        EntityId platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new(7, 2.2f, 7)), new Vector3(0, 1, 0)) });
        _world.Step();
        NewEntity asNew = new() { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = At(6, -8), Rules = rules };
        EntityRecord? record = null;
        for (int step = 1; step <= 20; step++)
        {
            _world.MovePlatform(new(platform, new(12 * step / 20f, 1, 0)) { HasArrived = step == 20 });
            Run(1f / TicksPerSecond, actor);
            record = step == 10 ? _world.View.TakeRecord(actor, asNew) : record;
        }
        _world.PutBodies([new(actor, At(12, 8))]);
        EntityId other = _world.Create(asNew with { Record = record });

        Run(3, actor);

        Assert.AreEqual(0, Vector3.Distance(new(12, 0, 0), PositionOf(actor)), 1.6f);
        Assert.AreEqual(0, Vector3.Distance(new(6, 0, 0), PositionOf(other)), 1.6f);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "The owner comes back from a record")]
    public void AHomeOnAPlatformAtItsStopLeavesWithItAlsoWithoutItsOwner(bool isRecorded)
    {
        EntityId platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new(7, 2.2f, 7)), new Vector3(0, 1, 0)) });
        _world.MovePlatform(new(platform, new(0, 1, 0)) { HasArrived = true });
        _world.Step();
        RuleParameters[] rules = [new Brain([new KeepNear(1, 4)]), new Home()];
        EntityId actor = CreateAt(0, 0, rules);
        _world.Step();
        if (isRecorded)
        {
            NewEntity asNew = new() { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = At(0, 8), Rules = rules };
            EntityRecord? record = _world.View.TakeRecord(actor, asNew);
            _world.Remove(actor);
            actor = _world.Create(asNew with { Record = record });
        }
        else
        {
            _world.PutBodies([new(actor, At(0, 8))]);
        }
        _world.Step();
        for (int step = 1; step <= 20; step++)
        {
            _world.MovePlatform(new(platform, new(12 * step / 20f, 1, 0)) { HasArrived = step == 20 });
            Run(1f / TicksPerSecond, actor);
            Assert.IsFalse(_world.View.TryGetPlatform(actor, out _));
        }

        Run(8, actor);

        Assert.AreEqual(0, Vector3.Distance(new(12, 0, 0), PositionOf(actor)), 1.6f);
    }

    [TestMethod]
    public void AHomeThatMovesToADeckOnTheWayRidesAlongFromThere()
    {
        EntityId actor = CreateAt(2, 0, new Brain([new KeepNear(1, 4)]), new Home { Moves = HomeMoves.Order });
        EntityId platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new(7, 2.2f, 7)), new Vector3(0, 1, 0)) });
        _world.Step();
        EntityId order = _world.Attach(actor, new MoveTo(new Walk(At(-8, 0), 4)));
        for (int step = 1; step <= 20; step++)
        {
            _world.MovePlatform(new(platform, new(12 * step / 20f, 1, 0)) { HasArrived = step == 20 });
            Run(1f / TicksPerSecond, actor);
            if (step == 5)
            {
                _world.End(order);
            }
        }

        Run(2, actor);

        Assert.AreEqual(0, Vector3.Distance(new(14, 0, 0), PositionOf(actor)), 0.01f);
    }
}

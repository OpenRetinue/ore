// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    private const string LooksForThem = """
        { "choice": "ai:attack-threat", "only": "in_sight" },
        { "choice": "ai:investigate", "speed": 4, "waitSeconds": 1 },
        { "choice": "ai:keep-near", "distance": 1, "speed": 4, "within": 0.5 }
        """;

    [TestMethod]
    public void OnlyWhoeverIsStruckFromOutOfSightWaitsAndGoesToLookAndAttacksWhomTheySee()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(1)] });
        EntityId struck = CreateAt(0, 0, new Sight(30), new Home(At(0, 0)), new Member(group), ReadBrain(LooksForThem));
        EntityId told = CreateAt(3, 0, new Sight(30), new Home(At(3, 0)) { BeforeLeader = true }, new Member(group), ReadBrain(LooksForThem));
        EntityId archer = CreateEnemy(0, 6);
        _wall.Z = 3;
        Run(1, struck);
        AssertOrders();
        StrikeFrom(archer, struck, harm: 0);
        Run(0.9f, struck);
        AssertOrders();
        Assert.IsTrue(_awareness.TryGetKnown(_world.View, told, archer, out _));
        Run(0.9f, struck);
        AssertOrders("MoveTo");
        Assert.AreEqual(3, PositionOf(told).X, 0.1f);
        Assert.AreEqual(0, PositionOf(told).Z, 0.1f);
        Run(2, struck);
        AssertOrders("Fight 2");
    }

    [TestMethod]
    public void ABlowOnTheWayTurnsThemWithoutAnotherWaitAndWhoeverFindsNobodyGoesHome()
    {
        EntityId guard = CreateAt(0, 0, new Sight(3), new Home(At(0, 0)), ReadBrain(LooksForThem));
        EntityId archer = CreateEnemy(0, 7);
        Run(1, guard);
        StrikeFrom(archer, guard, harm: 1);
        Run(1.8f, guard);
        AssertOrders("MoveTo");
        Assert.IsGreaterThan(0.5f, PositionOf(guard).Z);
        _world.PutBodies([new(archer, At(7, 0))]);
        StrikeFrom(archer, guard, harm: 1);
        Run(0.5f, guard);
        AssertOrders();
        Assert.IsGreaterThan(0.5f, PositionOf(guard).X);
        _world.PutBodies([new(archer, At(-18, 18))]);
        float farthest = 0;
        for (int step = 0; step < 6 * TicksPerSecond; step++)
        {
            Run(1f / TicksPerSecond, guard);
            farthest = Math.Max(farthest, PositionOf(guard).X);
        }
        Assert.IsGreaterThan(5, farthest);
        Assert.IsLessThan(1, Vector3.Distance(PositionOf(guard), At(0, 0).Position));
        Assert.IsFalse(Has<Investigates>(guard));
    }

    [TestMethod]
    [DataRow(Leash + 1, true)]
    [DataRow(6, false)]
    public void NobodyGoesToLookBeyondTheirLeashOrForAFriend(float distance, bool isEnemy)
    {
        EntityId guard = CreateAt(0, 0, new Sight(3), new Home(At(0, 0)), ReadBrain(LooksForThem));
        EntityId archer = isEnemy ? CreateEnemy(0, distance) : CreateAt(0, distance);
        Run(1, guard);
        StrikeFrom(archer, guard, harm: 1);
        Run(3, guard);
        AssertOrders();
        Assert.IsFalse(Has<Investigates>(guard));
    }

    private void StrikeFrom(EntityId attacker, EntityId target, float harm) =>
        _world.Request(_life.Strike, new Strike(target, attacker, new BlowNumbers([new HarmRange(default, harm, harm)])));
}

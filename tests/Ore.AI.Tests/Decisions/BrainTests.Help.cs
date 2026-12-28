// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Physics;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    [TestMethod]
    public void ACallForHelpReachesFriendsInSightWhoKnowTheAttacker()
    {
        EntityId struck = CreateAt(0, 0, new CallsForHelp(6) { Share = 0.5 });
        EntityId friend = CreateAt(2, 0, new Sight(15), new CallsForHelp(20));
        // Near to the friend, who does not pass it on, and too far from the one who is struck.
        EntityId far = CreateAt(9, 0, new Sight(15));
        EntityId unaware = CreateAt(1, 0);
        EntityId hidden = CreateAt(0, -3, new Sight(15));
        // They fight both.
        EntityId wolf = CreateAt(-2, 0, new Sight(15));
        _wolves.Add(wolf);
        EntityId attacker = CreateEnemy(0, 4);
        Run(1, friend);
        _wall.Z = -1.5f;
        double[] Threats() => [.. new[] { friend, far, hidden, wolf }.Select(who => _awareness.TryGetKnown(_world.View, who, attacker, out KnownOther known) ? known.Threat : -1)];
        Assert.AreSequenceEqual([0d, 0d, 0d, 0d], Threats());

        _world.Request(_life.Strike, new Strike(struck, attacker, new BlowNumbers([new HarmRange(default, 40, 40)])));
        _world.Step();

        Assert.AreSequenceEqual([20d, 0d, 0d, 0d], Threats());
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, unaware, attacker, out _));
        Assert.AreSequenceEqual([(friend, NoticedBy.Harm)], _provoked);

        // Also of the blow that kills.
        _world.Request(_life.Strike, new Strike(struck, attacker, new BlowNumbers([new HarmRange(default, 100, 100)])));
        _world.Step();
        Assert.AreSequenceEqual([(friend, NoticedBy.Harm), (friend, NoticedBy.Harm)], _provoked);
    }

    [TestMethod]
    public void SeveralWhoCallForHelpAtOnceAreHeardOnceByEachFriendWhoSeesThem()
    {
        EntityId[] struck = [CreateAt(0, 0, new CallsForHelp(6)), CreateAt(1, 0, new CallsForHelp(6) { Share = 0.5 }), CreateAt(0, -3, new CallsForHelp(6))];
        EntityId friend = CreateAt(2, 0, new Sight(15));
        EntityId attacker = CreateEnemy(0, 4);
        Run(1, friend);
        _wall.Z = -1.5f;
        foreach (EntityId who in struck)
        {
            _world.Request(_life.Strike, new Strike(who, attacker, new BlowNumbers([new HarmRange(default, 20, 20)])));
        }
        _world.Step();

        Assert.IsTrue(_awareness.TryGetKnown(_world.View, friend, attacker, out KnownOther known));
        Assert.AreEqual(30, known.Threat, 1e-6, "The third is behind the wall.");
        Assert.AreSequenceEqual([NoticedBy.Harm], _provoked.Where(told => told.Observer == friend).Select(static told => told.Kind));
    }

    [TestMethod]
    public void AListenerWhoseSideCannotBeToldKeepsNobodyElseFromHearing()
    {
        EntityId[] struck = [CreateAt(0, 0, new CallsForHelp(3)), CreateAt(8, 0, new CallsForHelp(3))];
        EntityId failing = CreateAt(1, 0, new Sight(5));
        EntityId[] friends = [CreateAt(2, 0, new Sight(5)), CreateAt(9, 0, new Sight(5))];
        EntityId[] attackers = [CreateEnemy(0, 2), CreateEnemy(8, 2)];
        Run(1, failing);
        _provoked.Clear();
        _world.ThrowsOnRuleError = false;
        _failing = failing;
        for (int step = 1; step <= 3; step++)
        {
            for (int fight = 0; fight < struck.Length; fight++)
            {
                _world.Request(_life.Strike, new Strike(struck[fight], attackers[fight], new BlowNumbers([new HarmRange(default, 5, 5)])));
            }
            _world.Step();
            Assert.IsNotEmpty(_world.Errors);
            foreach (EntityId friend in friends)
            {
                Assert.AreEqual(step, _provoked.Count(told => told.Observer == friend));
            }
        }

        // What they did not hear is gone.
        _failing = default;
        _world.Step();
        Assert.IsEmpty(_world.Errors);
        Assert.DoesNotContain(failing, _provoked.Select(static told => told.Observer));
    }

    // Hides everything on its other side.
    private sealed class Wall : ISolidGround
    {
        public float? Z { get; set; }

        public bool IsClear(Vector3 start, Vector3 target) => Z is not { } z || (start.Z < z) == (target.Z < z);

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            hit = default;
            return false;
        }
    }
}

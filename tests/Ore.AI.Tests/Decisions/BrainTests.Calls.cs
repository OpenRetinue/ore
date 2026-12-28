// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.AI.Packs;
using Ore.AI.Threats;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    private const int FailingWorlds = 8;

    private readonly HashSet<string> _failed = [];
    private Random? _calls;

    // Any single call of a function of the game may fail, with the next one answering.
    private T Call<T>(string what, T answer, double share = 0.03)
    {
        if (_calls is null || _calls.NextDouble() >= share)
        {
            return answer;
        }
        _failed.Add(what);
        throw new NotSupportedException($"'{what}' fails on purpose.");
    }

    [TestMethod]
    public void WhicheverCallOfTheGameFailsTheStepEnds()
    {
        for (int run = 0; run < FailingWorlds; run++)
        {
            Random random = new(run);
            _calls = new Random(run);
            _bodies.Clear();
            _enemies.Clear();
            Build(delay: null);
            _world.ThrowsOnRuleError = false;
            EntityId group = CreateGroup(new SharedAwareness(0.5) { Range = 20 }, new FacesEnemy());
            EntityId leader = CreateAt(0, 0, new Sight(12), new Member(group));
            for (int pair = 0; pair < 4; pair++)
            {
                CreateAt(pair - 2, 2, new Sight(12), Companion, new Guard(leader), new CallsForHelp(10), new Member(group));
                _enemies.Add(CreateAt((random.NextSingle() * 16) - 8, 6 + (random.NextSingle() * 8), new Sight(15), new CallsForHelp(10), new Brain([new AttackThreat()])));
            }
            _unreachable.Clear();
            _unreachable.Add(_enemies.First());
            for (int step = 0; step < 200; step++)
            {
                AskSomething(random);
                try
                {
                    _world.Step();
                }
                catch (Exception error)
                {
                    Assert.Fail($"World {run}, step {step}: {error}");
                }
            }
        }
        string[] all = ["alarms", "attack", "attack limit", "avoidance mask", "facing", "harm kind", "hostile", "ignore", "memory", "notice", "replace", "retry", "target", "threat"];
        Assert.IsEmpty(all.Except(_failed), "These never failed: " + string.Join(", ", all.Except(_failed)));
    }

    private void AskSomething(Random random)
    {
        (EntityId one, EntityId other) = (_bodies[random.Next(_bodies.Count)], _bodies[random.Next(_bodies.Count)]);
        try
        {
            switch (random.Next(12))
            {
                case 0:
                    _world.Request(_life.Strike, new Strike(one, other, new BlowNumbers([new HarmRange(default, 5, 5)])));
                    break;
                case 1:
                    _world.Request(_life.Harm, new Harm(one, 4) { Source = other });
                    break;
                case 2:
                    _world.Request(_life.Heal, new Heal(one, 6) { Source = other });
                    break;
                case 3:
                    _world.Attach(one, new MoveTo(new Walk(At((random.NextSingle() * 20) - 10, (random.NextSingle() * 20) - 5), 4)));
                    break;
                case 4 when _world.View.IsAway(one):
                    _world.Return(one);
                    break;
                case 5:
                    _world.Leave(one);
                    break;
                case 6 or 7:
                    _world.Attach(one, new Fight(other));
                    break;
            }
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // Whoever asks from outside hears of it at once.
        }
    }
}

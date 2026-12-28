// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const int FailingWorlds = 8;

    private static readonly string[] OfEveryKind =
    [
        Fireball,
        """ "id": "cut", "targets": "enemy", "range": { "most": 12 }, "takesPlace": true, "windUp": 0.2, "do": [{ "strike": {} }] """,
        """ "id": "bolt", "targets": "enemy", "range": { "least": 1, "most": "8 + 2 * user.level" }, "costs": { "mana": "5 * user.level" }, "cooldown": { "seconds": "user.level / 4" }, "windUp": 0.2, "needs": [{ "if": "not target.is_wet", "reason": "wet" }], "do": [{ "strike": { "harm": [{ "least": "5 * target.level" }] } }, { "gives": { "mana": "user.level" }, "to": "target" }] """,
        """ "id": "volley", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball", "count": "2 * user.level", "spread": 30, "every": "user.level / 10" } }], "onHit": [{ "strike": { "harm": [{ "least": "user.level" }] } }, { "shoot": { "what": "ball", "to": "nearest", "within": "2 * user.level", "onHit": [{ "strike": { "harm": [{ "least": 2 }] } }] } }] """,
        """ "id": "zap", "targets": "enemy", "range": { "most": 8 }, "do": [{ "chain": { "most": "user.level + 1", "within": 4, "counts": "enemy", "speed": 10, "do": [{ "strike": { "harm": [{ "least": "user.level" }] } }] } }] """,
        """ "id": "later", "targets": "enemy", "range": { "most": 15 }, "do": [{ "delayed": { "after": 0.3, "every": 0.2, "times": 3, "do": [{ "area": { "sphere": "user.level", "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": "user.level * turn" }] } }] } }] } }] """,
        """ "id": "call", "targets": "point", "range": { "most": 8 }, "leaves": { "create": "aura", "seconds": "user.level", "limit": 2 } """,
        """ "id": "bless", "targets": "enemy", "range": { "most": 8 }, "do": [{ "attach": { "rule": "statuses:active", "status": "blessing" }, "to": "target" }, { "harms": { "amount": "user.level" }, "to": "target", "over": 2 }] """,
        """ "id": "ward", "targets": "self", "do": [{ "shoot": { "what": "ball", "count": 2, "orbits": { "radius": 1.5 } } }], "onHit": [{ "strike": { "harm": [{ "least": 3 }] } }] """,
        """ "id": "charge", "targets": "enemy", "range": { "least": 2, "most": 10 }, "runsIn": { "speed": 10, "to": 1 }, "do": [{ "strike": { "harm": [{ "least": 3 }] } }] """,
        """ "id": "answer", "on": "struck", "targets": "enemy", "range": { "most": 15 }, "cooldown": { "seconds": 1 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "least": "user.level" }] } }] """,
    ];

    private static readonly string[] Names = ["fireball", "cut", "bolt", "volley", "zap", "later", "call", "bless", "ward", "charge"];

    private readonly HashSet<string> _failed = [];
    private Random? _calls;

    private T Call<T>(string what, T answer, double share = 0.02)
    {
        if (_calls is null || _calls.NextDouble() >= share)
        {
            return answer;
        }
        _failed.Add(what);
        throw new NotSupportedException($"'{what}' fails on purpose.");
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void WhicheverCallOfTheGameFailsTheStepEnds()
    {
        HashSet<string> used = [];
        for (int run = 0; run < FailingWorlds; run++)
        {
            Random random = new(run);
            _isArmed = true;
            _calls = new Random(run);
            IReadOnlyList<ContentProblem> problems = Build(OfEveryKind);
            Assert.IsEmpty(problems, string.Join('\n', problems));
            _world = new World(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor));
            using IDisposable listens = _world.Events.Listen<AbilityUsed>(told => used.Add(told.Event.Ability.Value));
            List<EntityId> all = [];
            for (int step = 0; step < 200; step++)
            {
                AskSomething(random, all);
                try
                {
                    _world.Step();
                }
                catch (Exception error)
                {
                    Assert.Fail($"World {run}, step {step}: {error}");
                }
                _world.Events.Deliver();
            }
        }
        string[] functions = ["attack limit", "created", "enemy", "full life", "full mana", "level", "meets", "power", "shot start", "speed", "switch", "target level", "weapon", "wet"];
        Assert.IsEmpty(functions.Except(_failed), "These never failed: " + string.Join(", ", functions.Except(_failed)));
        string[] abilities = [.. Names, "answer"];
        Assert.IsEmpty(abilities.Except(used), "These were never used: " + string.Join(", ", abilities.Except(used)));
    }

    private void AskSomething(Random random, List<EntityId> all)
    {
        all.RemoveAll(who => !_world.Exists(who) || _life.GetCondition(_world.View, who) == LifeCondition.Dead);
        try
        {
            if (all.Count < 6)
            {
                NavigationPlace place = new(new Vector3(random.Next(10), 0, random.Next(10)));
                EntityId made = _world.Create(_entities.Make(new DefinitionId("fighter"), place) with { States = [_life.WithValue(100), _mana.WithValue(50)] });
                all.Add(made);
                _world.Attach(made, new KnownAbilities([new(Find("answer"))]));
                return;
            }
            (EntityId one, EntityId other) = (all[random.Next(all.Count)], all[random.Next(all.Count)]);
            switch (random.Next(30))
            {
                case 0:
                    _world.Attach(one, new MoveTo(new Walk(new NavigationPlace(new Vector3(random.Next(10), 0, random.Next(10))), 3)));
                    break;
                case 1:
                    _world.ChooseSet(new(one, 1 - _world.View.GetChosenSet(one)));
                    break;
                case 2:
                    _world.Request(_life.Kill, new Kill(one));
                    break;
                case 3:
                    _world.Remove(one);
                    break;
                case < 16:
                    AbilityDefinition ability = Find(Names[random.Next(Names.Length)]);
                    _abilities.Use(_world, one, ability, ability.Id.Value == "ward" ? new(one) : ability.Id.Value == "call" ? new(_world.View.GetPlace(other)) : new(other), isOnce: true);
                    break;
            }
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // Whoever asks from outside hears of it at once.
        }
    }
}

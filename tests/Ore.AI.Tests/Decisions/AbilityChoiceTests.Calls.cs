// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

public sealed partial class AbilityChoiceTests
{
    private const int FailingWorlds = 8;

    // An order of the game's own.
    private sealed record Digs : RuleParameters;

    private sealed class DigsRule : Rule<Digs>
    {
        protected override Lifetime? GetLifetime(Digs parameters) => Lifetime.UntilDown;

        protected override StackId? GetStack(Digs parameters) => new StackId("orders") { IsLine = true };
    }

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
        _mayReplace = (_, _) => Call("replace", false);
        _mayWait = (_, _) => Call("wait", true);
        _getPriority = (_, _, ability) => Call("priority", (double)ability.Id.Value.Length);
        for (int run = 0; run < FailingWorlds; run++)
        {
            Random random = new(run);
            _calls = new Random(run);
            _enemies.Clear();
            Start(
                Jab,
                Shoot,
                Mend.Replace("\"seconds\": 2", "\"seconds\": 0.5", StringComparison.Ordinal),
                """ "id": "cheer", "targets": "friend", "range": { "most": 12 }, "cooldown": { "seconds": 1 }, "do": [{ "attach": { "rule": "note" }, "to": "target" }] """);
            _world.ThrowsOnRuleError = false;
            List<EntityId> all = [];
            UseAbilities between = ByThemselves with { Autocast = AutocastDefault.On, OnlyAttackers = false };
            for (int pair = 0; pair < 3; pair++)
            {
                all.Add(Create(pair, 0, MakeRules(new UseAbilities { Every = 1 }, "jab", "shoot", "mend", "cheer")));
                all.Add(Create(pair, 1, MakeRules(between, "jab", "shoot", "mend")));
                EntityId enemy = Create(pair + 4, random.Next(4), MakeRules(new UseAbilities(), "jab", "shoot", "cheer"));
                _enemies.Add(enemy);
                all.Add(enemy);
            }
            for (int step = 0; step < 200; step++)
            {
                AskSomething(random, all[random.Next(all.Count)], all[random.Next(all.Count)]);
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
        string[] functions = ["enemy", "friend", "hostile", "meters", "notice", "priority", "replace", "speed", "wait"];
        Assert.IsEmpty(functions.Except(_failed), "These never failed: " + string.Join(", ", functions.Except(_failed)));
    }

    private void AskSomething(Random random, EntityId one, EntityId other)
    {
        try
        {
            switch (random.Next(12))
            {
                case 0 or 1:
                    _world.Attach(one, new Digs());
                    break;
                case 2:
                    _world.Attach(one, new MoveTo(new Walk(new NavigationPlace(new Vector3(random.Next(10), 0, random.Next(10))), 4)));
                    break;
                case 3:
                    _abilities.Use(_world, one, _abilities.Find(new("jab"))!, new(other));
                    break;
                case 4:
                    _world.Request(_life.Harm, new Harm(one, 5) { Source = other });
                    break;
            }
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // Whoever asks from outside hears of it at once.
        }
    }
}

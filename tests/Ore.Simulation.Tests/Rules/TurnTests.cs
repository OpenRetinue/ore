// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class TurnTests
{
    private sealed record Works : RuleParameters;

    private sealed class WorksRule(TurnKind turns, List<(EntityId Who, long Tick)> done) : Rule<Works>, IRunEachStep
    {
        private readonly TurnKind _turns = turns;
        private readonly List<(EntityId Who, long Tick)> _done = done;

        public StepPhase Phase => StepPhase.Decisions;

        public void Run(RuleContext rule)
        {
            if (rule.TryTakeTurn(_turns))
            {
                _done.Add((rule.Owner, rule.Tick));
                rule.End();
            }
        }
    }

    [TestMethod]
    public void WhoeverHasWaitedLongestGoesFirstAlsoAfterALoadAndNobodyWaitsTooLong()
    {
        List<(EntityId Who, long Tick)> done = [];
        RuleSchemaBuilder rules = new() { Turns = new TurnOptions { Least = 3, MostSeconds = 0.4f } };
        rules.AddRule("works", 1, new WorksRule(rules.AddTurns("waits-to-work"), done));
        RuleSchema schema = rules.Build(new ContentReader());
        World world = new(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        EntityId late = world.Create(new NewEntity());
        EntityId[] all = [.. Enumerable.Range(0, 17).Select(_ => world.Create(new NewEntity { Rules = [new Works()] }))];
        world.Step();
        world.Step();
        world = SaveAndLoad(schema, world);
        world.Attach(late, new Works());
        for (int step = 0; step < 6; step++)
        {
            world.Step();
        }

        Assert.AreSequenceEqual([.. all, late], done.Select(static one => one.Who));
        Assert.AreSequenceEqual([3, 4, 4, 3, 3, 1], done.GroupBy(static one => one.Tick).Select(static step => step.Count()));
    }

    private static World SaveAndLoad(RuleSchema schema, World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream saved = new();
        using (Utf8JsonWriter writer = new(saved))
        {
            snapshot.Write(writer);
        }
        World loaded = World.Load(schema, saved.ToArray());
        loaded.ThrowsOnRuleError = true;
        return loaded;
    }
}

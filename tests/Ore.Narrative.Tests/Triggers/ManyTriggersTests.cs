// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.Triggers;

/// <summary>What the triggers of a large level cost, counted in looks.</summary>
[TestClass]
public sealed class ManyTriggersTests
{
    private const int StepsBetweenLooks = 10;

    private readonly record struct Said(EntityId World, string Text);

    private readonly List<string> _told = [];
    private readonly HashSet<EntityId> _party = [];
    private float _hour = 8;
    private LevelTriggers _triggers = null!;
    private World _world = null!;
    private EntityId _actor;

    [TestMethod]
    public void NoneOfThousandsHasALookUntilItsVolumeWakes()
    {
        Start(2000, static index => $$"""{ "id": "t{{index}}", "on": [{ "inside": "place_{{index}}" }], "do": [{ "command": "say", "text": "{{index}}" }] }""");
        _world.Step();
        for (int index = 0; index < 2000; index++)
        {
            _world.Leave(Find($"place_{index}"));
        }
        _world.PutBodies([new BodyPlacement(_actor, new NavigationPlace(At(1234)))]);
        _world.Step();
        for (int step = 0; step < 2 * StepsBetweenLooks; step++)
        {
            _world.Step();
            Assert.AreEqual(new TriggerLooks(0, 0), _triggers.CountLooks(_world.View));
        }
        Assert.IsEmpty(_told);

        _world.Return(Find("place_1234"));
        Run(2);
        Assert.AreSequenceEqual(["1234"], _told);
    }

    [TestMethod]
    public void SignalAsksOnlyTheOneThatWaitsForIt()
    {
        Start(50, static index => $$"""{ "id": "t{{index}}", "on": [{ "signal": "place_{{index}}" }], "when": "hour >= 0", "do": [{ "command": "say", "text": "{{index}}" }] }""");
        Run(2);
        _world.Request(_triggers.Signals, new Signal(Find("place_7"), _actor));
        _world.Step();

        Assert.AreEqual(new TriggerLooks(0, 1), _triggers.CountLooks(_world.View));
        Run(1);
        Assert.AreSequenceEqual(["7"], _told);
    }

    [TestMethod]
    public void LooksAreSpreadOverTheStepsBetweenThem()
    {
        Start(100, static index => $$"""{ "id": "t{{index}}", "when": "hour >= 20", "do": [{ "command": "say", "text": "{{index}}" }] }""");
        Run(2);
        int looks = 0;
        for (int step = 0; step < StepsBetweenLooks; step++)
        {
            _world.Step();
            TriggerLooks now = _triggers.CountLooks(_world.View);
            Assert.AreEqual(100, now.Repeated);
            Assert.IsLessThanOrEqualTo(10, now.InLastStep);
            looks += now.InLastStep;
        }
        Assert.AreEqual(100, looks);

        _hour = 21;
        Run(StepsBetweenLooks);
        Assert.HasCount(100, _told.Distinct());
    }

    [TestMethod]
    public void OneThatIsOffOrUsedUpOrWaitsForSomethingElseHasNoLook()
    {
        Start(4, static index => index switch
        {
            0 => """{ "id": "off", "when": "hour >= 20", "startsOff": true, "do": [{ "command": "say", "text": "off" }] }""",
            1 => """{ "id": "once", "when": "hour >= 8", "times": 1, "do": [{ "command": "say", "text": "once" }] }""",
            2 => """{ "id": "waits", "on": [{ "signal": "place_2" }], "when": "hour >= 8", "do": [{ "command": "say", "text": "waits" }] }""",
            _ => """{ "id": "met", "on": [{ "empty": "place_3" }], "when": "hour >= 20", "do": [{ "command": "say", "text": "met" }] }""",
        });
        Run(12);
        Assert.AreSequenceEqual(["once"], _told);
        Assert.AreEqual(1, _triggers.CountLooks(_world.View).Repeated);

        // Nothing is looked at for a place that is away, and what is true by then is found once it is back.
        _world.Leave(Find("place_3"));
        _hour = 21;
        Run(12);
        Assert.AreSequenceEqual(["once"], _told);
        Assert.AreEqual(0, _triggers.CountLooks(_world.View).Repeated);
        _world.Return(Find("place_3"));
        Run(12);
        Assert.AreSequenceEqual(["once", "met"], _told);
        Assert.AreEqual(0, _triggers.CountLooks(_world.View).Repeated);
    }

    [TestMethod]
    public void WhoeverJoinsOrLeavesTheKindWhileTheyAreInsideIsNoticed()
    {
        Start(2, static index => index == 0
            ? """{ "id": "in", "on": [{ "inside": "place_0", "who": "party" }], "do": [{ "command": "say", "text": "in" }] }"""
            : """{ "id": "out", "on": [{ "empty": "place_0", "who": "party" }], "do": [{ "command": "say", "text": "out" }] }""");
        Run(12);
        Assert.AreSequenceEqual(["out"], _told);
        Assert.AreEqual(0, _triggers.CountLooks(_world.View).Repeated);

        _world.PutBodies([new BodyPlacement(_actor, new NavigationPlace(At(0)))]);
        Run(12);
        _party.Add(_actor);
        Run(12);
        _party.Clear();
        Run(12);
        Assert.AreSequenceEqual(["out", "in", "out"], _told);
        Assert.AreEqual(2, _triggers.CountLooks(_world.View).Repeated);
    }

    [TestMethod]
    public void ASaveCostsTheSameWithTenTimesTheTriggers()
    {
        (long few, long many) = (CountBytes(200), CountBytes(2000));

        Assert.IsLessThan(few + 1_000, many);

        long CountBytes(int count)
        {
            Start(count, static index => $$"""{ "id": "t{{index}}", "on": [{ "signal": "place_{{index}}" }], "times": 1, "do": [{ "command": "say", "text": "{{index}}" }] }""");
            Run(2);
            WorldRecord.Take(_world, []);
            Pull(7);

            long before = GC.GetAllocatedBytesForCurrentThread();
            WorldRecord.Take(_world, []);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [TestMethod]
    public void ASaveHasTheSameWhateverWasSavedBeforeAndStaysAsItWasTaken()
    {
        const int Steps = 60;
        WorldRecord[] saves = new WorldRecord[Steps];
        Play(Steps, step => saves[step] = WorldRecord.Take(_world, [_actor]));

        for (int last = 0; last < Steps; last += 7)
        {
            Play(last + 1, static _ => { });
            Assert.AreSequenceEqual(WorldRecord.Take(_world, [_actor]).ToJson(), saves[last].ToJson());
        }

        void Play(int steps, Action<int> save)
        {
            Start(5, static index => index switch
            {
                0 => """{ "id": "acts", "on": [{ "signal": "place_0" }], "delay": 0.5, "do": [{ "command": "say", "text": "acts" }] }""",
                1 => """{ "id": "cools", "on": [{ "signal": "place_1" }], "cooldown": 0.8, "do": [{ "command": "say", "text": "cools" }] }""",
                2 => """{ "id": "holds", "on": [{ "inside": "place_2" }, { "signal": "place_0" }], "do": [{ "command": "say", "text": "holds" }] }""",
                3 => """{ "id": "turns", "on": [{ "signal": "place_3" }], "times": 1, "do": [{ "command": "say", "text": "turns" }] }""",
                _ => """{ "id": "once", "on": [{ "signal": "place_4" }], "times": 1, "do": [{ "command": "say", "text": "once" }] }""",
            });
            for (int step = 0; step < steps; step++)
            {
                if (step % 10 == 5)
                {
                    Pull(step / 10 % 5);
                }
                if (step is 20 or 40)
                {
                    _world.PutBodies([new BodyPlacement(_actor, new NavigationPlace(At(step == 20 ? 2 : 90)))]);
                    _world.Request(_triggers.Turn, new TriggerTurned(_world.Entity, new("turns"), IsOff: step == 20));
                }
                Run(1);
                save(step);
            }
        }
    }

    private void Pull(int index)
    {
        _world.Request(_triggers.Signals, new Signal(Find($"place_{index}"), _actor));
        Run(1);
    }

    private void Start(int count, Func<int, string> getTrigger)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """[{ "id": "lever" }]""",
            ["levels/wide.json"] = Join(count, static index => string.Create(CultureInfo.InvariantCulture, $$"""
                { "id": "place_{{index}}", "volume": { "shape": { "kind": "box", "size": [2, 4, 2], "facing": 0 } }, "at": [{{At(index).X}}, 0, {{At(index).Z}}] }
                """)),
            ["triggers/all.json"] = Join(count, getTrigger),
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        setup.Facts.AddName(new GameName("hour", FormulaType.Number, _ => _hour));
        TellOperation<Said> say = new(static said => said.World);
        rules.AddOperation("say", say);
        setup.Commands.Add("say", [CommandParameter.Text("text")], say, static call => new Said(call.World.Entity, call.GetText("text")));
        Levels levels = setup.AddLevels(setup.AddEntities(new EntityOptions()));
        _triggers = setup.AddTriggers(new TriggerOptions
        {
            Levels = levels,
            Kinds = new Dictionary<string, Func<WorldView, EntityId, bool>> { ["party"] = (_, who) => _party.Contains(who) },
        });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _world = new World(schema!, ticksPerSecond: 2 * StepsBetweenLooks, seed: 1) { ThrowsOnRuleError = true };
        _world.Events.Listen<Said>(told => _told.Add(told.Event.Text));
        _actor = _world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(new Vector3(-50, 0, 0)) });
        levels.Create(_world, "wide");
        _triggers.Begin(_world);
    }

    private static string Join(int count, Func<int, string> getOne) => $"[{string.Join(',', Enumerable.Range(0, count).Select(getOne))}]";

    private static Vector3 At(int index) => new(index % 100 * 4, 0, index / 100 * 4);

    private EntityId Find(string name)
    {
        Assert.IsTrue(_world.View.TryFind(new DefinitionId(name), out EntityId found), name);
        return found;
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }
}

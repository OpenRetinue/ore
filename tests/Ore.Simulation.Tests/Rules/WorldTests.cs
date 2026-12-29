// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class WorldTests
{
    private sealed record Sound(DefinitionId Id) : IDefinition;

    private sealed record PulseParameters(int Pulses, float Every, DefinitionReference<Sound>? Sound = null) : RuleParameters;

    private sealed class Pulse(List<string> told) : Rule<PulseParameters, WildState>,
        IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<WildTimer>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Attached happened) =>
            rule.StartTimer(WildTimer.Slow, Parameters(rule).Every, repeat: true);

        public void React(RuleContext rule, in Ended happened) => _told.Add($"{rule.Tick} {happened.Reason}");

        public void ReactToTimer(RuleContext rule, WildTimer timer, int times)
        {
            int pulses = State(rule).Calls + times;
            SetState(rule, new WildState(pulses));
            if (Parameters(rule).Sound is { } sound)
            {
                _told.Add($"{rule.Tick} {sound.Definition.Id}");
            }
            if (pulses == Parameters(rule).Pulses)
            {
                rule.End();
            }
        }
    }

    private sealed record SpreadParameters(string Name, params SpreadParameters[] Next) : RuleParameters;

    private sealed class Spread(List<string> told) : Rule<SpreadParameters>,
        IReactTo<Attached>, IReactTo<Ended>, IRunEachStep
    {
        private readonly List<string> _told = told;

        public StepPhase Phase => StepPhase.Decisions;

        public void React(RuleContext rule, in Attached happened)
        {
            _told.Add($"+{Parameters(rule).Name}");
            foreach (SpreadParameters next in Parameters(rule).Next)
            {
                rule.Attach(rule.Owner, next, Lasts.ByItself);
            }
        }

        public void React(RuleContext rule, in Ended happened) => _told.Add($"-{Parameters(rule).Name}");

        public void Run(RuleContext rule) => _told.Add(Parameters(rule).Name);
    }

    private sealed class Counter : Rule<WalkerParameters>, IReactTo<Attached>
    {
        private int _count;

        public void React(RuleContext rule, in Attached happened) => _count++;
    }

    private sealed class Meddler(Func<World> world) : Rule<WalkerParameters>, IRunEachStep
    {
        private readonly Func<World> _world = world;

        public StepPhase Phase => StepPhase.Orders;

        public void Run(RuleContext rule) => _world().Remove(rule.Owner);
    }

    private sealed record Pair(EntityId? First, WeakId Second);

    private sealed record KnowsParameters(EntityId Whom, Pair Two, EntityId[] Others, Dictionary<EntityId, int> Ranks) : RuleParameters;

    private sealed record PlacesParameters(IReadOnlyList<Vector3> Places) : RuleParameters;

    private sealed record HarmParameters(HarmList<HarmRange>? Harm) : RuleParameters;

    private sealed record ListParameters(int Most) : RuleParameters
    {
        public int Half { get; } = Most / 2;

        public List<int> Filled { get; } = [];
    }

    private sealed record CallParameters(Action Call) : RuleParameters;

    private abstract record Shape;

    private sealed record ShapeParameters(Shape Shape) : RuleParameters;

    private sealed record NamedParameters(int Most) : RuleParameters
    {
        public DefinitionId Kind { get; init; } = new("blood");
    }

    private sealed record UnnamedParameters : RuleParameters
    {
        public DefinitionId Kind { get; init; }
    }

    private sealed class Idle<T> : Rule<T>
        where T : RuleParameters;

    private sealed class Named : Rule<CallParameters, DefinitionId>;

    private readonly List<string> _told = [];

    private RuleSchemaBuilder PulseRules(int version = 1)
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("pulse", version, new Pulse(_told), WildForms.Default.WildState);
        return rules;
    }

    private static ContentReader ReaderFor(RuleSchemaBuilder rules) =>
        new(new Dictionary<Type, JsonPolymorphismOptions> { [typeof(RuleParameters)] = rules.CreateVariants() });

    private static string Save(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return Encoding.UTF8.GetString(json.ToArray());
    }

    private static World Load(RuleSchema schema, string json, ContentCatalog? content = null) =>
        World.Load(schema, Encoding.UTF8.GetBytes(json), content);

    [TestMethod]
    public void WhoeverUsesTheWorldIsAnnouncedBefore()
    {
        World world = new(new RuleSchemaBuilder().Build(new ContentReader()), ticksPerSecond: 60, seed: 1);
        int used = 0;
        world.BeforeUse = () => used++;
        void Uses(string what, Action use)
        {
            int before = used;
            use();
            Assert.IsGreaterThan(before, used, what);
        }

        // What does not change while the world lives, and what a host sets itself.
        string[] silent = [nameof(World.BeforeUse), nameof(World.BeforeViewRead), nameof(World.Entity), nameof(World.TicksPerSecond)];
        foreach (PropertyInfo property in typeof(World).GetProperties().Where(property => !silent.Contains(property.Name)))
        {
            Uses(property.Name, () => property.GetValue(world));
        }
        EntityId made = default;
        Uses(nameof(World.Create), () => made = world.Create(new NewEntity()));
        Uses(nameof(World.Exists), () => world.Exists(made));
        Uses(nameof(World.Remove), () => world.Remove(made));
        Uses(nameof(World.Step), world.Step);
        Uses(nameof(World.CopyTo), () => world.CopyTo(world.CreateSnapshot()));
    }

    [TestMethod]
    public void IdentifiersInParametersAreSaved()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("knows", 1, new Idle<KnowsParameters>());
        RuleSchema schema = rules.Build(ReaderFor(rules));
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        EntityId gone = world.Create(new NewEntity());
        EntityId here = world.Create(new NewEntity());
        EntityId use = world.Attach(
            here, new KnowsParameters(here, new Pair(here, new WeakId(gone)), [gone, here], new() { [here] = 3 }));
        world.Remove(gone);
        world.StepPaused();

        World loaded = Load(schema, Save(world));
        var read = (KnowsParameters)loaded.Store.Get(use, schema.Rule).Parameters;
        Assert.AreEqual((here, here, 3), (read.Whom, read.Two.First, read.Ranks[here]));
        Assert.AreSequenceEqual([gone, here], read.Others);
        Assert.AreEqual(new WeakId(gone), read.Two.Second);
    }

    [TestMethod]
    public void RememberedEntityIsFoundWhileItIsThere()
    {
        World world = new(new RuleSchemaBuilder().Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        WeakId remembered = new(world.Create(new NewEntity()));
        Assert.IsFalse(world.View.TryResolve(remembered, out _));
        world.StepPaused();
        Assert.IsTrue(world.View.TryResolve(remembered, out EntityId found));
        Assert.AreEqual(remembered, new WeakId(found));
        world.Remove(found);
        world.StepPaused();
        Assert.IsFalse(world.View.TryResolve(remembered, out _));
    }

    [TestMethod]
    public void ContentCannotNameAnEntity()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("knows", 1, new Idle<KnowsParameters>());
        ContentCatalog content = new(
            new MemoryContentFiles { ["knows.json"] = """{ "rule": "knows", "two": { "second": 4294967296 } }""" }, ReaderFor(rules));
        content.AddRecord<RuleParameters>("knows.json");
        Assert.AreEqual("$.two.second", content.Load().Single().JsonPath);
    }

    [TestMethod]
    public void AMemberWithANameOfItsOwnCanBeLeftOut()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("idle", 1, new Idle<NamedParameters>());
        rules.Build(ReaderFor(rules));
    }

    [TestMethod]
    public void ParametersThatWouldBeLostInASaveAreRefused()
    {
        AssertRefused(new Idle<PlacesParameters>(), "Vector3");
        AssertRefused(new Idle<HarmParameters>(), "HarmParameters.Harm._places ");
        AssertRefused(new Idle<ListParameters>(), "ListParameters.Filled ");
        AssertRefused(new Idle<CallParameters>(), "CallParameters.Call ");
        AssertRefused(new Idle<ShapeParameters>(), "ShapeParameters.Shape ");
        AssertRefused(new Idle<UnnamedParameters>(), "UnnamedParameters.Kind can be left out");

        static void AssertRefused<T>(Rule<T> rule, string place)
            where T : RuleParameters
        {
            RuleSchemaBuilder rules = new();
            rules.AddRule("idle", 1, rule);
            Assert.Contains(place, Assert.ThrowsExactly<ArgumentException>(() => rules.Build(ReaderFor(rules))).Message);
        }
    }

    [TestMethod]
    public void RuleFromContentPulsesAndEndsAcrossASave()
    {
        RuleSchemaBuilder rules = PulseRules();
        ContentReader reader = ReaderFor(rules);
        RuleSchema schema = rules.Build(reader);
        MemoryContentFiles files = new()
        {
            ["sounds/a.json"] = """[ { "id": "thud" } ]""",
            ["pulse.json"] = """{ "rule": "pulse", "pulses": 3, "every": 0.25, "sound": "thud" }""",
        };
        ContentCatalog content = new(files, reader);
        content.AddDefinitions<Sound>("sounds");
        ContentRecord<RuleParameters> parameters = content.AddRecord<RuleParameters>("pulse.json");
        Assert.IsEmpty(content.Load());
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        world.Create(new NewEntity { Rules = [parameters.Value] });
        world.StepPaused();

        for (int step = 0; step < 4; step++)
        {
            world.Step();
        }
        string save = Save(world);
        Assert.Contains("'pulse'", Assert.ThrowsExactly<InvalidDataException>(() => Load(schema, save)).Message);
        Assert.Contains("'bang'", Assert.ThrowsExactly<InvalidDataException>(() => Load(schema, save.Replace("\"thud\"", "\"bang\"", StringComparison.Ordinal), content)).Message);
        world = Load(schema, save, content);
        for (int step = 0; step < 10; step++)
        {
            world.Step();
        }

        // Every 2.5 ticks, rounded from the start each time.
        Assert.AreEqual("3 thud, 5 thud, 8 thud, 8 Finished", string.Join(", ", _told));
    }

    [TestMethod]
    public void WhatARuleAsksForLandsBeforeWhatWaitedAlready()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("spread", 1, new Spread(_told));
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId first = world.Create(new NewEntity());
        EntityId second = world.Create(new NewEntity());
        world.Attach(second, new SpreadParameters("x"));

        world.Attach(first, new SpreadParameters("a", new("b", new("c"), new("d")), new("e")));
        world.Step();
        world.Remove(first);
        world.StepPaused();

        // Identifiers are given when something is asked for, and the order of attachment is theirs.
        Assert.AreEqual("+x +a +b +c +d +e a b e c d x -a -b -e -c -d", string.Join(' ', _told));
    }

    [TestMethod]
    public void AnEntityGetsANameOnceAndNobodyGetsItAgain()
    {
        RuleSchemaBuilder rules = new();
        World world = new(rules.Build(ReaderFor(rules)), ticksPerSecond: 10, seed: 1);
        EntityId first = world.Create(new NewEntity());
        EntityId second = world.Create(new NewEntity());
        world.GiveName(new GiveName(first, new("wolf_1")));
        world.GiveName(new GiveName(first, new("wolf_2")));
        world.GiveName(new GiveName(second, new("wolf_1")));
        world.StepPaused();
        Assert.IsTrue(world.View.TryFind(new("wolf_1"), out EntityId found) && found == first);
        Assert.IsFalse(world.View.TryFind(new("wolf_2"), out _));

        world.Remove(first);
        world.StepPaused();
        world.GiveName(new GiveName(second, new("wolf_1")));
        world.StepPaused();
        Assert.IsFalse(world.View.TryGetName(second, out _));
    }

    [TestMethod]
    public void RequestWaitsForTheNextStep()
    {
        RuleSchemaBuilder rules = PulseRules();
        World world = new(rules.Build(ReaderFor(rules)), ticksPerSecond: 10, seed: 1);
        List<RuleParameters> given = [new PulseParameters(1, 0.1f)];

        EntityId owner = world.Create(new NewEntity { Rules = given });
        given.Clear();
        EntityId kept = world.Attach(owner, new PulseParameters(2, 0.1f));
        Assert.IsFalse(world.Exists(owner));
        Assert.ThrowsExactly<InvalidOperationException>(() => Save(world));
        world.StepPaused();
        Assert.IsTrue(world.Exists(owner) && world.Exists(kept));

        world.Remove(owner);
        EntityId refused = world.Attach(owner, new PulseParameters(3, 0.1f));
        world.StepPaused();
        Assert.IsFalse(world.Exists(refused));
        Save(world);

        // It lands at the tick of the step, so its timer is due one tick later.
        world.Attach(world.Entity, new PulseParameters(1, 0.1f));
        world.Step();
        world.Step();
        Assert.AreEqual("0 OwnerRemoved, 0 OwnerRemoved, 2 Finished", string.Join(", ", _told));
    }

    [TestMethod]
    public void RuleThatCannotBeSharedOrSavedIsRefused()
    {
        RuleSchemaBuilder rules = PulseRules();

        Assert.Contains("_count", Assert.ThrowsExactly<ArgumentException>(() => rules.AddRule("counter", 1, new Counter())).Message);
        Assert.Contains("WildState", Assert.ThrowsExactly<ArgumentException>(() =>
            rules.AddRule<PulseParameters>("stateful", 1, new Pulse(_told))).Message);
        Assert.Contains("begins", Assert.ThrowsExactly<ArgumentException>(() => rules.AddRule("named", 1, new Named(), RuleForms.Default.DefinitionId)).Message);
    }

    [TestMethod]
    public void RuleOfAnOlderVersionIsRefused()
    {
        RuleSchemaBuilder old = PulseRules();
        World world = new(old.Build(ReaderFor(old)), ticksPerSecond: 10, seed: 1);
        world.Create(new NewEntity { Rules = [new PulseParameters(5, 0.1f)] });
        world.StepPaused();
        string save = Save(world);
        RuleSchemaBuilder raised = PulseRules(version: 2);

        Assert.ThrowsExactly<InvalidDataException>(() => Load(raised.Build(ReaderFor(raised)), save));
    }

    [TestMethod]
    [DataRow("ore:world")]
    [DataRow("ore:rule")]
    [DataRow("ore:owner")]
    [DataRow("pulse")]
    public void SaveThatLacksAPartOfTheRulesIsRefused(string kind)
    {
        RuleSchemaBuilder rules = PulseRules();
        RuleSchema schema = rules.Build(ReaderFor(rules));
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        world.Create(new NewEntity { Rules = [new PulseParameters(5, 0.1f)] });
        world.StepPaused();
        JsonNode save = JsonNode.Parse(Save(world))!;
        Assert.IsTrue(save[SavedState.StatesName]!.AsObject().Remove(kind));

        Assert.ThrowsExactly<InvalidDataException>(() => Load(schema, save.ToJsonString()));
    }

    [TestMethod]
    public void RuleThatCallsTheWorldFailsAndCanStopTheStep()
    {
        World world = null!;
        RuleSchemaBuilder rules = new();
        rules.AddRule("meddler", 1, new Meddler(() => world));
        world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        world.Create(new NewEntity { Rules = [new WalkerParameters()] });

        world.Step();
        RuleError error = Assert.ContainsSingle(world.Errors);
        Assert.AreEqual("meddler", error.Name);
        Assert.IsInstanceOfType<InvalidOperationException>(error.Exception);

        world.ThrowsOnRuleError = true;
        Assert.ThrowsExactly<InvalidOperationException>(world.Step);
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Create(new NewEntity()));
    }

    [TestMethod]
    public void TimeStandsStillWhilePaused()
    {
        RuleSchemaBuilder rules = PulseRules();
        World world = new(rules.Build(ReaderFor(rules)), ticksPerSecond: 60, seed: 1);
        // 18.6 ticks.
        world.Create(new NewEntity { Rules = [new PulseParameters(10, 0.31f)] });
        world.StepPaused();
        for (int step = 0; step < 30; step++)
        {
            world.Step();
        }
        for (int step = 0; step < 1000; step++)
        {
            world.StepPaused();
        }
        Assert.AreEqual(30, world.Tick);
        Assert.AreEqual(1031, world.Revision);
        for (int step = 0; step < 170; step++)
        {
            world.Step();
        }

        Assert.AreEqual("186 Finished", string.Join(", ", _told));
    }

    [TestMethod]
    public void AnAspectOfTheGameCountsTheChangesOfItsRulesInEachWorld()
    {
        RuleSchemaBuilder rules = PulseRules();
        ChangeAspect pulses = rules.ChangeAspects.Add("test:pulses");
        rules.CountChanges("pulse", pulses);
        RuleSchema schema = rules.Build(ReaderFor(rules));
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        EntityId owner = world.Create(new NewEntity());
        EntityId other = world.Create(new NewEntity());
        world.Step();

        world.Attach(owner, new PulseParameters(1, 0.1f));
        world.Step();

        Assert.AreNotEqual(0u, world.View.GetRevision(owner, pulses));
        Assert.AreEqual(0u, world.View.GetRevision(other, pulses));
        Assert.Throws<InvalidOperationException>(() => schema.ChangeAspects.Add("test:late"));
        Assert.AreNotEqual(world.View.Generation, Load(schema, Save(world)).View.Generation);
    }

    [TestMethod]
    public void WhatEndedCanBeReadUntilTheNextStepBegins()
    {
        RuleSchemaBuilder rules = PulseRules();
        RuleSchema schema = rules.Build(ReaderFor(rules));
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        EntityId owner = world.Create(new NewEntity());
        EntityId use = world.Attach(owner, new PulseParameters(1, 0.1f));
        EntityId other = world.Attach(owner, new PulseParameters(5, 0.5f));
        world.StepPaused();

        world.Step();
        Assert.IsFalse(world.Exists(use));
        Assert.AreEqual(1, world.Store.Get(use, (StateKind<WildState>)world.Store.Get(use, schema.Rule).Declaration.State!).Calls);

        World loaded = Load(schema, Save(world));
        Assert.IsFalse(loaded.Store.Exists(use));
        world.StepPaused();
        Assert.IsFalse(world.Store.Exists(use));

        // A command ends the other one in a paused step, which the game has yet to show.
        world.End(other);
        world.StepPaused();
        Assert.IsFalse(world.Exists(other));
        Assert.IsTrue(world.Store.Has(other, schema.Rule));
        Assert.AreEqual("1 Finished, 1 Cancelled", string.Join(", ", _told));
    }

    [TestMethod]
    public void WhatIsMadeBeforeTheFirstStepAfterALoadHasTheIdentifierItWouldHaveHad()
    {
        RuleSchemaBuilder rules = PulseRules();
        RuleSchema schema = rules.Build(ReaderFor(rules));
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        EntityId owner = world.Create(new NewEntity());
        world.Attach(owner, new PulseParameters(1, 0.1f));
        world.StepPaused();
        world.Step();

        World loaded = Load(schema, Save(world));

        Assert.AreEqual(world.Create(new NewEntity()), loaded.Create(new NewEntity()));
    }

    [TestMethod]
    public void RepeatFasterThanTheTicksIsAnError()
    {
        RuleSchemaBuilder rules = PulseRules();
        World world = new(rules.Build(ReaderFor(rules)), ticksPerSecond: 60, seed: 1);

        world.Create(new NewEntity { Rules = [new PulseParameters(5, 1 / 60f)] });
        world.StepPaused();
        Assert.IsEmpty(world.Errors);
        world.Create(new NewEntity { Rules = [new PulseParameters(5, 0.01f)] });
        world.StepPaused();
        Assert.IsInstanceOfType<ArgumentOutOfRangeException>(Assert.ContainsSingle(world.Errors).Exception);
    }

    [TestMethod]
    public void TimerThatWasNotHeardSaysHowOftenItWasDue()
    {
        RuleTimer timer = RuleTimer.Start("slow", tick: 100, interval: 2.5, isRepeating: true, countsOn: false);

        timer = timer.Next(108, out int times);

        Assert.AreEqual(3, times);
        Assert.AreEqual(110, timer.NextTick);
    }

    [TestMethod]
    [DoNotParallelize]
    public void SteadyStepAllocatesNothing()
    {
        RuleSchemaBuilder rules = PulseRules();
        World world = new(rules.Build(ReaderFor(rules)), ticksPerSecond: 10, seed: 1);
        for (int i = 0; i < 1000; i++)
        {
            world.Create(new NewEntity { Rules = [new PulseParameters(int.MaxValue, 0.1f + (i % 7 / 10f))] });
        }
        for (int step = 0; step < 200; step++)
        {
            world.Step();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 200; step++)
        {
            world.Step();
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsEmpty(world.Errors);
    }

    // Past 4096 entities a table by slot that doubled took 200,000 bytes in one step.
    [TestMethod]
    [DoNotParallelize]
    public void AWorldThatGrowsPaysForOnePageAtATime()
    {
        RuleSchemaBuilder rules = PulseRules();
        World world = new(rules.Build(ReaderFor(rules)), ticksPerSecond: 10, seed: 1);
        long most = 0;
        for (int step = 0; step < 5000; step++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            world.Create(new NewEntity());
            world.Step();
            most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.IsLessThan(20_000, most);
    }

    // Past 1931 people all tables with an entry for each of them doubled in one step, which took 785,000 bytes.
    [TestMethod]
    [DoNotParallelize]
    public void TablesOfEverybodyGrowInStepsOfTheirOwn()
    {
        RuleSchemaBuilder rules = PulseRules();
        World world = new(rules.Build(ReaderFor(rules)), ticksPerSecond: 10, seed: 1);
        long most = 0;
        for (int step = 0; step < 210; step++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int count = 0; count < 10; count++)
            {
                world.Create(new NewEntity
                {
                    Body = new CylinderShape(0.3f, 1.8f),
                    Place = new(new Vector3(step * 2, 0, count * 2)),
                    Rules = [new PulseParameters(int.MaxValue, 1000)],
                });
            }
            world.Step();
            most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.IsLessThan(500_000, most);
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.Metrics;
using Ore.Content;
using Ore.Simulation.Profiling;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Tests.Profiling;

[TestClass]
public sealed class StepProfilerTests
{
    private sealed record IdleParameters : RuleParameters;

    private sealed class Idle : Rule<IdleParameters>, IRunEachStep
    {
        public StepPhase Phase => StepPhase.Decisions;

        public void Run(RuleContext rule)
        {
        }
    }

    private readonly World _world;

    public StepProfilerTests()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("idle", 1, new Idle());
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        _world.Attach(_world.Entity, new IdleParameters());
    }

    [TestMethod]
    public void RecordsNothingUntilEnabled()
    {
        _world.Step();

        Assert.IsEmpty(_world.Profiler.Report().Parts);
    }

    [TestMethod]
    public void CountsPhasesAndRuleCallsWithSelfTimeWithinTheTotal()
    {
        _world.Step();
        _world.Profiler.Enabled = true;
        for (int step = 0; step < 10; step++)
        {
            _world.Step();
        }

        StepReport report = _world.Profiler.Report();

        Assert.AreEqual(10, report.Steps);
        Assert.AreEqual(10, report.Parts.Single(part => part is { Group: PartGroup.Phase, Name: "Timers" }).Calls);
        PartReading idle = report.Parts.Single(part => part is { Group: PartGroup.RuleStep, Name: "idle" });
        Assert.AreEqual(10, idle.Calls);
        Assert.IsLessThanOrEqualTo(idle.Elapsed, idle.SelfElapsed);
        PartReading decisions = report.Parts.Single(part => part.Name == "Rules Decisions");
        Assert.IsLessThanOrEqualTo(decisions.Elapsed, decisions.SelfElapsed + idle.Elapsed);
    }

    [TestMethod]
    public void CountsTheLandingOfAnOperation()
    {
        _world.Step();
        _world.Profiler.Enabled = true;
        _world.Attach(_world.Entity, new IdleParameters());
        _world.Step();

        PartReading attach = _world.Profiler.Report().Parts.Single(part => part is { Group: PartGroup.Operation, Name: "ore:attach" });

        Assert.AreEqual(1, attach.Calls);
        PartReading refuse = _world.Profiler.Report().Parts.Single(part => part is { Group: PartGroup.Question, Name: "Refuse" });
        Assert.IsGreaterThan(0, refuse.Calls);
        Assert.IsLessThanOrEqualTo(refuse.Examined, refuse.Matched);
    }

    [TestMethod]
    [DoNotParallelize]
    public void AddsNoGarbageToAStepOnceWarm()
    {
        _world.Profiler.Enabled = true;
        for (int step = 0; step < 20; step++)
        {
            _world.Step();
        }
        long on = Allocations.During(_world.Step);
        _world.Profiler.Enabled = false;
        _world.Step();
        long off = Allocations.During(_world.Step);

        Assert.AreEqual(off, on);
    }

    [TestMethod]
    public void RegistersAPartOnceAlsoWhileEnabled()
    {
        StepProfiler profiler = _world.Profiler;
        profiler.Enabled = true;
        int before = profiler.Parts;

        profiler.Register(PartGroup.Query, "late");
        profiler.Register(PartGroup.Query, "late");

        Assert.AreEqual(before + 1, profiler.Parts);
    }

    [TestMethod]
    public void CountsAtTheOuterPartWhenNestedTooDeep()
    {
        World world = new(new RuleSchemaBuilder().Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        StepProfiler profiler = world.Profiler;
        ProfilerMarker marker = profiler.Register(PartGroup.Query, "deep");
        profiler.Enabled = true;

        Nest(marker, StepProfiler.MostNesting + 4);

        StepReport report = profiler.Report();
        Assert.IsTrue(report.NestingExceeded);
        Assert.AreEqual(StepProfiler.MostNesting, report.Parts.Single(part => part.Name == "deep").Calls);
    }

    [TestMethod]
    public void MetersCanReadWhatWasRecorded()
    {
        _world.Profiler.Enabled = true;
        for (int step = 0; step < 3; step++)
        {
            _world.Step();
        }
        long calls = 0;
        object world = _world.Profiler.Id;
        using MeterListener listener = new();
        listener.InstrumentPublished = (instrument, subscribe) =>
        {
            if (instrument.Meter.Name == "Ore.Simulation" && instrument.Name == "ore.step.part.calls")
            {
                subscribe.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            KeyValuePair<string, object?>[] found = tags.ToArray();
            if (found.Any(tag => tag is { Key: "part", Value: "idle" }) && found.Any(tag => tag is { Key: "group", Value: "RuleStep" }) && found.Any(tag => tag is { Key: "world" } && Equals(tag.Value, world)))
            {
                calls = value;
            }
        });
        listener.Start();
        listener.RecordObservableInstruments();

        Assert.AreEqual(3, calls);
    }

    private static void Nest(ProfilerMarker marker, int levels)
    {
        if (levels == 0)
        {
            return;
        }
        using ProfilerScope scope = marker.Begin();
        Nest(marker, levels - 1);
    }
}

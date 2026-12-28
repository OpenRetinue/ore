// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Godot.Tests;

public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public void HitchReporterReportsOnlyFramesOverTheThresholdWithTheTicksOfThatFrameAndAllocatesNothingOtherwise()
    {
        CreateAt(5);
        Show(_world);
        HitchReporter reporter = new(_host, TimeSpan.FromMilliseconds(30), TimeSpan.Zero);
        List<HitchReport> reports = [];
        reporter.Hitched += reports.Add;
        _tree.Root.AddChild(reporter);
        Frame(reporter, ticks: 2);
        for (int frame = 0; frame < 50; frame++)
        {
            Frame(reporter, ticks: 1);
        }
        Assert.IsEmpty(reports);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 100; frame++)
        {
            Frame(reporter, ticks: 1);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);

        for (int tick = 0; tick < 2; tick++)
        {
            Tick();
            reporter._PhysicsProcess(0);
        }
        OS.DelayMsec(40);
        reporter._Process(0);

        Assert.HasCount(1, reports);
        HitchReport report = reports[0];
        Assert.IsGreaterThanOrEqualTo(40.0, report.Frame.TotalMilliseconds);
        Assert.AreEqual(2, report.Ticks);
        Assert.IsGreaterThan(0.0, report.Phases.Step.TotalMilliseconds);
        Assert.IsGreaterThan(20.0, report.Outside.TotalMilliseconds);
        StringAssert.StartsWith(report.ToString(), "Hitch ");

        // A reporter that stood still in a pause would take the whole pause for a frame.
        _tree.Paused = true;
        Assert.IsTrue(reporter.CanProcess());
        _tree.Paused = false;

        _tree.Root.RemoveChild(reporter);
        reporter.Free();
    }

    [GodotTestMethod]
    public void TheTimeOfAHandlerThatShowsAnotherWorldIsInTheLastTick()
    {
        EntityId body = CreateAt(0);
        Show(_world);
        Tick();
        World other = Load();
        _world.Events.Listen<Ended>(happened =>
        {
            OS.DelayMsec(5);
            Show(other);
        });
        EntityId steer = _world.Attach(body, new Steer(0, speed: 1));
        _world.Land();
        _world.End(steer);
        _world.Land();

        Tick();

        Assert.AreEqual(other, _host.World);
        Assert.IsGreaterThanOrEqualTo(5.0, _host.LastTick.Events.TotalMilliseconds);
    }

    private void Frame(HitchReporter reporter, int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            Tick();
            reporter._PhysicsProcess(0);
        }
        reporter._Process(0);
    }
}

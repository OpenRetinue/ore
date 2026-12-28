// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Simulation;
using Ore.Simulation.Profiling;

namespace Ore.Godot.Tests;

public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public void StepMonitorsShowTheProfilerOfTheShownWorldOnlyWhileTheyAreInTheTree()
    {
        CreateAt(5);
        Show(_world);
        Tick();
        StepMonitors monitors = new(_host, top: 3);
        Assert.IsFalse(_world.Profiler.Enabled);
        Assert.IsFalse(Performance.HasCustomMonitor(StepMonitors.TotalId));

        _tree.Root.AddChild(monitors);
        Assert.IsTrue(_world.Profiler.Enabled);
        foreach (StringName id in monitors.Ids)
        {
            Assert.IsTrue(Performance.HasCustomMonitor(id));
        }
        Assert.HasCount(2 + (2 * Enum.GetValues<PartGroup>().Length) + 3, monitors.Ids);
        for (int tick = 0; tick < 200; tick++)
        {
            Tick();
        }

        Assert.IsGreaterThan(0.0, (double)Performance.GetCustomMonitor(StepMonitors.TotalId));
        Assert.IsGreaterThan(0.0, (double)Performance.GetCustomMonitor(StepMonitors.IdOf(PartGroup.Phase)));
        Assert.IsGreaterThan(0.0, (double)Performance.GetCustomMonitor(StepMonitors.TopId(1)));
        Assert.AreNotEqual("", monitors.TopName(1));
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 100; tick++)
        {
            Tick();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);

        allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int read = 0; read < 100; read++)
        {
            Performance.GetCustomMonitor(StepMonitors.TotalId);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);

        World other = new(_schema, StepsPerSecond, seed: 2);
        Show(other);
        Assert.IsFalse(_world.Profiler.Enabled);
        Assert.IsTrue(other.Profiler.Enabled);

        _tree.Root.RemoveChild(monitors);
        Assert.IsFalse(other.Profiler.Enabled);
        Assert.IsFalse(Performance.HasCustomMonitor(StepMonitors.TotalId));
        Assert.IsEmpty(monitors.Ids);
        monitors.Free();
    }
}

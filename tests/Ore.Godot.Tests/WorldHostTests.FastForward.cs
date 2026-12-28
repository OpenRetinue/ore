// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Presentation.Cues;
using Ore.Presentation.Scenes;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Godot.Tests;

public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public async Task AFastForwardStopsInTheVeryStepAndIsOverForTheGameOnceEveryBodyHasItsNode()
    {
        List<string> told = [];
        Holding holding = new();
        EntityId body = CreateAt(0);
        using CuePlayer player = new(
            _host,
            new Cues([new CueDefinition { Id = new DefinitionId("glow"), While = "held", Effect = new CueChannel("glow") }]),
            [holding],
            effects: new Writing(told));
        Show(_world);
        _host.SetPhysicsProcess(false);
        Tick();
        _host.FastForwardEnded += () => told.Add("ended");
        long began = _world.Tick;
        _host.FastForward(
            world =>
            {
                holding.Who = body;
                player.Play(new CueMoment("hit", body, null), new CueChoice(null, null, new CueChannel("sparks")));
                // One more than get their node in the last step.
                for (int more = 0; world.Tick == began + 49 && more <= _host.MostBodiesMadePerStep; more++)
                {
                    CreateAt(more);
                }
                return world.Tick < began + 50 ? FastForwardPace.Fast : FastForwardPace.Stop;
            },
            TimeSpan.FromHours(1));
        Assert.IsTrue(_host.IsFastForwarding);

        Tick();
        Assert.AreEqual(began + 50, _world.Tick);
        Assert.IsFalse(_host.IsFastForwarding);
        Assert.IsEmpty(told);
        Tick();
        Assert.AreEqual(began + 50, _world.Tick, "The rest of the frame passes without a step.");
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        Tick();

        Assert.AreEqual(began + 51, _world.Tick);
        Assert.AreSequenceEqual(["begin glow True", "ended"], told);
    }

    [GodotTestMethod]
    [DataRow(0)]
    [DataRow(60)]
    public void AFastForwardTakesAsManyStepsInAFrameAsAreSetWhateverItsBudget(int minutes)
    {
        Show(_world);
        _host.SetPhysicsProcess(false);
        _host.FastForwardStepsPerFrame = 3;
        long began = _world.Tick;
        _host.FastForward(static _ => FastForwardPace.Fast, TimeSpan.FromMinutes(minutes));
        Tick();
        Assert.AreEqual(began + 3, _world.Tick);
    }

    [GodotTestMethod]
    public void AFastForwardTakesOneStepATickWithoutTimeWhilePausedAndAtTheSpeedOfTheWorld()
    {
        Show(_world);
        _host.SetPhysicsProcess(false);
        FastForwardPace pace = FastForwardPace.Fast;
        int steps = 0;
        _host.FastForward(
            _ =>
            {
                steps++;
                return pace;
            },
            TimeSpan.Zero);
        Tick();
        Assert.AreEqual(1, steps, "There is no time for another.");

        _host.FastForward(
            _ =>
            {
                steps++;
                return pace;
            },
            TimeSpan.FromHours(1));
        pace = FastForwardPace.Normal;
        Tick();
        Assert.AreEqual(2, steps);
        pace = FastForwardPace.Fast;
        _tree.Paused = true;
        Tick();
        Assert.AreEqual(3, steps);

        _host.Show(new Simulation.World(_schema, StepsPerSecond, seed: 2), _ => new Node3D());
        Assert.IsFalse(_host.IsFastForwarding);
    }
}

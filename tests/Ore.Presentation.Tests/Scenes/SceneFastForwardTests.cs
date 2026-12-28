// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Dialogue;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Presentation.Scenes;
using Ore.Presentation.Talking;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Tests.Scenes;

[TestClass]
public sealed class SceneFastForwardTests : IDisposable
{
    private const int TicksPerSecond = 10;
    private const int MostSteps = 3000;

    private readonly List<string> _warnings = [];
    private readonly MeetingGame _game = new();
    private bool _isReady = true;

    public void Dispose() => _game.Dispose();

    [TestMethod]
    public void ItStopsAtAQuestionAndInTheStepInWhichThePlayerHasTheControlAgain()
    {
        SceneFastForward fast = Make();
        Assert.IsFalse(fast.TryBegin(_game.World), "No scene holds the party.");
        Play("meeting");

        Run(fast);
        Assert.HasCount(2, _game.Talks.Page!.Answers);
        Assert.IsFalse(fast.TryBegin(_game.World), "The player has to answer.");
        Assert.IsTrue(_game.Talks.Answer(1));
        _game.Step();
        Run(fast);

        Assert.IsFalse(_game.View.HasNoControl(_game.World.View, [_game.Hero]));
        Assert.IsTrue(LevelScenes.IsOn(_game.World.View, new("meeting")), "The scene goes on without the party.");
        Assert.AreEqual((1f, 0f), (_game.World.View.GetFact(_game.Facts["met"]), _game.World.View.GetFact(_game.Facts["left"])));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void ASceneThatIsFastForwardedEndsAsOneThatIsPlayed()
    {
        Play("meeting");
        for (int steps = 1; LevelScenes.IsOn(_game.World.View, new("meeting")); steps++)
        {
            Assert.IsLessThan(MostSteps, steps);
            if (steps % 20 == 0 && !_game.Talks.GoOn())
            {
                _game.Talks.Answer(1);
            }
            _game.Step();
        }
        string played = _game.Describe();

        using SceneFastForwardTests other = new();
        SceneFastForward fast = other.Make();
        other.Play("meeting");
        other.Run(fast);
        other._game.Talks.Answer(1);
        other._game.Step();
        other.Run(fast);
        while (LevelScenes.IsOn(other._game.World.View, new("meeting")))
        {
            other._game.Step();
        }

        Assert.AreEqual(played, other._game.Describe());
        Assert.IsLessThan(_game.World.Tick, other._game.World.Tick);
    }

    [TestMethod]
    public void ItKeepsTheSpeedOfTheWorldUntilAllIsReadyAndEndsWithAWarningIfTheControlNeverReturns()
    {
        SceneFastForward fast = Make();
        Play("endless");
        Assert.IsTrue(fast.TryBegin(_game.World));
        _isReady = false;
        Assert.AreEqual(FastForwardPace.Normal, fast.Follow(_game.World));
        _isReady = true;
        Assert.AreEqual(FastForwardPace.Fast, fast.Follow(_game.World));
        long began = _game.World.Tick;

        Run(fast);

        Assert.AreEqual(120 * TicksPerSecond, _game.World.Tick - began);
        Assert.Contains("endless", Assert.ContainsSingle(_warnings));
        Assert.AreEqual(FastForwardPace.Stop, fast.Follow(_game.World));
    }

    private SceneFastForward Make() => new(_game.View, _ => [_game.Hero], _warnings.Add, _game.Talks, _ => _isReady);

    private void Play(string scene)
    {
        _game.World.Attach(_game.World.Entity, new PlayScene(new(scene)) { Activator = _game.Hero });
        _game.Step();
    }

    private void Run(SceneFastForward fast)
    {
        Assert.IsTrue(fast.TryBegin(_game.World));
        int steps = 0;
        do
        {
            Assert.IsLessThan(MostSteps, steps++);
            _game.Step();
        }
        while (fast.Follow(_game.World) != FastForwardPace.Stop);
    }
}

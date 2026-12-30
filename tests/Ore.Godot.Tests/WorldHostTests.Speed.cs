// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Godot.Tests;

public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public async Task TheSlowestHoldCountsAsAShareOfTheSpeedOfThePlayerAndOneThatIsAloneCountsBeforeAll()
    {
        GameSpeed speed = new(_host) { PassageSeconds = 0 };
        IDisposable half = speed.Hold(0.5);
        Show(_world);
        Assert.AreEqual(0.5, Engine.TimeScale);

        IDisposable quarter = speed.Hold(0.25);
        half.Dispose();
        half.Dispose();
        Assert.AreEqual(0.25, Engine.TimeScale);
        speed.SpeedByPlayer = 2;
        Assert.AreEqual(0.5, Engine.TimeScale);
        speed.SlowMotionByPlayer = 0.1;
        Assert.AreEqual(0.2, Engine.TimeScale);

        IDisposable alone = speed.HoldAlone(10);
        speed.SlowMotionByPlayer = 1;
        Assert.AreEqual(10, Engine.TimeScale);
        alone.Dispose();
        Assert.AreEqual(0.5, Engine.TimeScale);

        Show(Load());
        Assert.AreEqual(0.5, Engine.TimeScale);
        _host.FastForward(static _ => FastForwardPace.Fast);
        await WaitForFramesAsync(2);
        Assert.AreEqual(2, Engine.TimeScale);
        _host.StopFastForward();
        await WaitForFramesAsync(2);
        Assert.AreEqual(0.5, Engine.TimeScale);

        speed.Clear();
        quarter.Dispose();
        Assert.AreEqual((1.0, StepsPerSecond), (Engine.TimeScale, Engine.PhysicsTicksPerSecond));
    }

    [GodotTestMethod]
    public void ARuleOfTheWorldSlowsTheGameAsAHoldDoesUntilTheGameIsLeft()
    {
        GameSpeed speed = new(_host) { PassageSeconds = 0 };
        Show(_world);
        EntityId body = CreateAt(0);
        EntityId slows = _world.Attach(body, new Slows(0.25f));
        Tick();
        _host._Process(0.01);
        Assert.AreEqual(0.25, Engine.TimeScale);
        using (speed.Hold(0.2))
        {
            Assert.AreEqual(0.2, Engine.TimeScale);
        }

        World loaded = Load();
        _world.End(slows);
        Tick();
        _host._Process(0.01);
        Assert.AreEqual(1, Engine.TimeScale);
        Show(loaded);
        Assert.AreEqual(0.25, Engine.TimeScale);

        speed.Clear();
        _host._Process(0.01);
        Assert.AreEqual(1, Engine.TimeScale);
    }

    [GodotTestMethod]
    public async Task ThePassageToAnotherSpeedGoesOnInAPauseAndTurnsBackWhereItIs()
    {
        GameSpeed speed = new(_host) { PassageSeconds = 0.2 };
        int changes = 0;
        speed.Changed += () => changes++;
        Show(_world);
        _tree.Paused = true;

        speed.SlowMotionByPlayer = 0.25;
        Assert.AreEqual((0.25, 1.0), (speed.Speed, Engine.TimeScale));
        _host._Process(0.1);
        Assert.AreEqual(0.5, Engine.TimeScale);
        speed.SlowMotionByPlayer = 1;
        _host._Process(0.05);
        Assert.AreEqual(Math.Sqrt(0.5), Engine.TimeScale, 0.02);
        await WaitForFramesAsync(100_000, () => Engine.TimeScale == 1);

        Assert.AreEqual(1, Engine.TimeScale);
        Assert.AreEqual(2, changes);
    }

    // Godot has worked out the seconds of a picture before its steps and its scripts, and after the input.
    [GodotTestMethod]
    [DataRow("step", 1)]
    [DataRow("picture", 1)]
    [DataRow("input", 1)]
    [DataRow("step", 0.5)]
    [DataRow("input", 0.5)]
    [DataRow("picture", 1, true)]
    public async Task ThePictureInWhichTheSpeedChangesLastsForThePlayerAsLongAsTheOthers(string when, double watchedShare, bool anotherHostHasLeft = false)
    {
        GameSpeed speed = new(_host);
        Show(_world);
        if (anotherHostHasLeft)
        {
            WorldHost other = new();
            _host.GetParent().AddChild(other);
            other.Free();
        }
        _host.WatchedShare = watchedShare;
        Asking asking = new() { ProcessPriority = 1 };
        _host.AddChild(asking);
        await WaitForFramesAsync(3);
        ulong changedIn = 0;
        if (when == "step")
        {
            _host.Stepped += Change;
        }
        else if (when == "picture")
        {
            _host.FramePassed += Change;
        }
        else
        {
            asking.Heard = Change;
            Input.ParseInputEvent(new InputEventAction { Action = "ui_accept", Pressed = true });
        }
        await WaitForFramesAsync(100, () => asking.Pictures.Any(picture => changedIn > 0 && picture.Frame > changedIn + 1));

        Assert.AreNotEqual(0UL, changedIn);
        foreach ((ulong frame, double delta, double seconds) in asking.Pictures)
        {
            double scale = frame < changedIn || (frame == changedIn && when != "input") ? 1 : 0.1;
            Assert.AreEqual(delta / scale, seconds, 1e-9, $"picture {frame}, changed in {changedIn}");
        }
        Assert.AreEqual(0.1 * watchedShare, Engine.TimeScale, 1e-9);

        void Change<T>(T _)
        {
            if (changedIn == 0)
            {
                changedIn = Engine.GetProcessFrames();
                speed.HoldAlone(0.1);
            }
        }
    }

    // With a limit of one tick Godot takes the time of the others from the picture.
    [GodotTestMethod]
    public async Task NoPictureLastsLessThanNothingWhenAWorldOfOneStepPerFrameGetsFaster()
    {
        Show(_world);
        _host.HasOneStepPerFrame = true;
        Asking asking = new() { ProcessPriority = 1 };
        _host.AddChild(asking);
        int most = 0, steps = 0;
        _host.Stepped += _ => steps++;
        _host.FramePassed += _ => (most, steps) = (Math.Max(most, steps), 0);
        for (int time = 0; time < 10; time++)
        {
            _host.SetSpeed(0.1);
            int from = asking.Pictures.Count;
            double seconds = 0.09 + (time * 0.001);
            await WaitForFramesAsync(100_000, () => asking.Pictures.Skip(from).Sum(static picture => picture.Seconds) > seconds);
            _host.SetSpeed(1);
            await WaitForFramesAsync(3);
        }
        Assert.IsGreaterThanOrEqualTo(0, asking.Pictures.Min(static picture => picture.Delta));
        Assert.AreEqual(1, most);
    }

    private sealed partial class Asking : Node
    {
        public List<(ulong Frame, double Delta, double Seconds)> Pictures { get; } = [];

        public Action<InputEvent>? Heard { get; set; }

        public override void _Input(InputEvent @event) => Heard?.Invoke(@event);

        public override void _Process(double delta) => Pictures.Add((Engine.GetProcessFrames(), delta, GameSpeed.ToSecondsOfPlayer(delta)));
    }

    private async Task WaitForFramesAsync(int most, Func<bool>? isDone = null)
    {
        for (int frame = 0; frame < most && isDone?.Invoke() != true; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
    }
}

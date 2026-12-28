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
    public void StepsWhileDrawingMoveEverybodyAsStepsInTheTickDo()
    {
        List<Vector3> Play(bool whileDrawing)
        {
            _world = new World(_schema, StepsPerSecond, seed: 1);
            _host.StepsWhileDrawing = whileDrawing;
            EntityId walker = CreateAt(0);
            EntityId jumper = CreateAt(4);
            Show(_world);
            List<Vector3> places = [];
            for (int tick = 0; tick < 90; tick++)
            {
                if (tick == 5)
                {
                    _world.Attach(walker, new Steer(MathF.PI / 2, speed: 6));
                }
                if (tick % 30 == 10)
                {
                    _world.Attach(jumper, new Jump(At(4 + tick), seconds: 0.4f, height: 2));
                }
                if (whileDrawing)
                {
                    Draw();
                    Assert.IsTrue(places.Count == 0 || places[^1] == _made[jumper].Position, "Only a tick shows a step.");
                }
                Tick();
                Assert.AreEqual(whileDrawing, _host.LastDrawnStep.Taken > TimeSpan.Zero);
                places.AddRange([_made[walker].Position, _made[jumper].Position]);
            }
            Assert.AreEqual(90, _world.Tick);
            return places;
        }

        Assert.AreSequenceEqual(Play(whileDrawing: false), Play(whileDrawing: true));
    }

    [GodotTestMethod]
    public void WhoeverUsesTheWorldWhileAStepRunsFindsItBetweenTwoSteps()
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, new Slow(Milliseconds: 40));
        Show(_world);
        _host.StepsWhileDrawing = true;
        Tick();
        List<EntityId> attached = [];
        using IDisposable listener = _world.Events.Listen<Attached>(happened => attached.Add(happened.Rule));

        Draw();
        EntityId steer = _world.Attach(body, new Steer(0, speed: 1));

        Assert.AreEqual(2, _world.Tick);
        Assert.IsFalse(_world.Exists(steer));
        Tick();
        Assert.IsGreaterThan(20.0, _host.LastDrawnStep.Taken.TotalMilliseconds);
        Assert.IsGreaterThan(20.0, _host.LastDrawnStep.Waited.TotalMilliseconds);
        Assert.IsLessThan(20.0, _host.LastTick.Step.TotalMilliseconds);
        Assert.IsEmpty(attached);
        Draw();
        Tick();
        Assert.AreEqual(3, _world.Tick);
        Assert.AreSequenceEqual([steer], attached);
    }

#if DEBUG
    [GodotTestMethod]
    public void AKeptViewThatIsReadWhileAStepRunsIsRefused()
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, new Slow(Milliseconds: 40));
        Show(_world);
        _host.StepsWhileDrawing = true;
        Tick();
        WorldView kept = _world.View;

        Draw();

        Assert.Contains(nameof(WorldHost.StepsWhileDrawing), Assert.ThrowsExactly<InvalidOperationException>(() => kept.TryGetPlace(body, out _)).Message);
        Assert.IsTrue(_world.View.TryGetPlace(body, out _));
        Assert.IsTrue(kept.TryGetPlace(body, out _));
    }
#endif

    [GodotTestMethod]
    public void StepThatThrowsWhileDrawingIsToldInTheTick()
    {
        EntityId body = CreateAt(0);
        Show(_world);
        _host.StepsWhileDrawing = true;
        Tick();
        _world.ThrowsOnRuleError = true;
        _world.Attach(body, new Slow(Milliseconds: -1));
        List<Exception> faults = [];
        _host.WorldFaulted += (_, error) => faults.Add(error);

        Draw();
        Assert.IsTrue(_world.HasFaulted);
        Assert.IsEmpty(faults);
        Assert.Throws<Exception>(Tick);

        Assert.HasCount(1, faults);
        Draw();
        World other = new(_schema, StepsPerSecond, seed: 1);
        Show(other);
        Tick();
        Assert.AreEqual(1, other.Tick);
    }

    [GodotTestMethod]
    public void StepWhileDrawingIsLeftOutInAPauseAndForgottenWithItsWorld()
    {
        CreateAt(0);
        Show(_world);
        _host.StepsWhileDrawing = true;
        Tick();
        _tree.Paused = true;
        Draw();
        Assert.AreEqual(1, _world.Tick);
        _tree.Paused = false;
        Draw();
        Draw();
        Assert.AreEqual(2, _world.Tick);

        World before = _world;
        _world = new World(_schema, StepsPerSecond, seed: 1);
        Show(_world);
        Assert.IsNull(before.BeforeUse);
        Tick();
        Assert.AreEqual(1, _world.Tick);

        Draw();
        _tree.Root.RemoveChild(_host);
        Assert.AreEqual(2, _world.Tick);
        _tree.Root.AddChild(_host);
        Tick();
        Assert.AreEqual(2, _world.Tick);
        Draw();
        Tick();
        Assert.AreEqual(3, _world.Tick);
    }

    // The end of a frame of one tick.
    private void Draw()
    {
        _host._Process(1.0 / StepsPerSecond);
        RenderingServer.ForceDraw(swapBuffers: false);
    }

    private sealed record Slow(int Milliseconds) : RuleParameters;

    private sealed class SlowRule : Rule<Slow>, IRunEachStep
    {
        protected override Lifetime? GetLifetime(Slow parameters) => Lifetime.UntilRemoved;

        public StepPhase Phase => StepPhase.Orders;

        public void Run(RuleContext rule)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(Parameters(rule).Milliseconds);
            Thread.Sleep(Parameters(rule).Milliseconds);
        }
    }
}

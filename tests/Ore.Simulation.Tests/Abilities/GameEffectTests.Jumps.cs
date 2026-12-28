// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

/// <content>Jumps before and after which somebody stands.</content>
public sealed partial class GameEffectTests
{
    private const string Wounds = """ "targets": "self", "do": [{ "command": "wound", "who": "user", "amount": 10 }] """;

    private static readonly JumpTo Leap = new(new Jump(new(new Vector3(4, 0, 0)), seconds: 0.4f, height: 1)) { WindUpSeconds = 0.3f, RecoverySeconds = 0.5f };

    [TestMethod]
    public void WhoeverJumpsStandsBeforeAndAfterItAndTheNextStepWaits()
    {
        Start(Wounds);
        _world.Attach(_user, Leap);
        _world.Attach(new Attach(_user, new Animate("wave", 5)) { Placing = Placing.AsStep });

        List<string> seen = [];
        for (int step = 0; step < 14; step++)
        {
            Run(1);
            seen.Add(_world.View.TryGetJumpProgress(_user, out JumpProgress jump) ? jump.Stage.ToString() : _world.View.TryGetClip(_user, out _) ? "waves" : "nothing");
        }

        Assert.AreEqual("WindUp 3, InTheAir 3, Recovery 5, waves 3", string.Join(", ", seen.GroupBy(static one => one).Select(static one => $"{one.Key} {one.Count()}")));
        Assert.AreEqual(4, PlaceOf(_user).X, 0.1f);
    }

    [TestMethod]
    [DataRow("nothing", 0.1f, true)]
    [DataRow("replaced", 0.1f, false)]
    [DataRow("pushed", 0.1f, false)]
    [DataRow("pushed and over", 0.1f, true)]
    [DataRow("nowhere to land", 0, false)]
    public void WhatHappensInTheWindUpDecidesWhetherTheyJump(string what, float orderLasts, bool jumps)
    {
        Start(Wounds);
        EntityId order = _world.Attach(_user, what == "nowhere to land" ? Leap with { Jump = new(new(new Vector3(40, 0, 0)), 0.4f, 1) } : Leap);
        Run(1);
        Assert.AreEqual(orderLasts > 0, _world.Exists(order));
        switch (what)
        {
            case "replaced":
                _world.Attach(_user, new Animate("wave", 5));
                break;
            case "pushed":
                _world.Attach(_user, new Fling(0, 1, 0.6f));
                break;
            case "pushed and over":
                _world.Attach(_user, new Fling(0, 1, 0.1f));
                break;
        }

        Run(8);

        Assert.AreEqual(jumps, PlaceOf(_user).X > 3);
        Assert.AreEqual(jumps, _world.Exists(order));
    }

    [TestMethod]
    [DataRow(4, null, 5, false, MathF.PI / 2)]
    [DataRow(4, null, 5, true, MathF.PI / 2)]
    [DataRow(4, -1f, 5, false, -1)]
    [DataRow(4, null, 1, false, 0.5f)]
    [DataRow(0, null, 5, false, 0)]
    public void TheyTurnToTheWayOfTheJumpBeforeTheTakeoff(float to, float? facing, float turnRate, bool isStunned, float turned)
    {
        _turnRate = turnRate;
        Start(Wounds);
        EntityId order = _world.Attach(_user, Leap with { Jump = new(new(new Vector3(to, 0, 0)), 0.4f, 1) { Facing = facing }, WindUpSeconds = 0.5f });
        if (isStunned)
        {
            Run(2);
            _world.Attach(new Attach(_user, new Animate("wave", 0.4f)) { Placing = Placing.InFront });
            Run(1);
            Assert.IsNull(_world.View.FindParameters<Face>(_user));
            Run(3);
        }
        Run(5);
        Assert.IsTrue(_world.View.TryGetJumpProgress(_user, out JumpProgress jump) && jump.Stage == JumpStage.WindUp, jump.ToString());
        Assert.AreEqual(turned, _world.View.GetFacing(_user), 0.01f);

        Run(1);
        Assert.IsTrue(_world.View.TryGetJumpProgress(_user, out jump) && jump.Stage == JumpStage.InTheAir, jump.ToString());
        Assert.IsNull(_world.View.FindParameters<Face>(_user));
        Run(4);
        Assert.IsTrue(_world.Exists(order));
        Assert.AreEqual(to, PlaceOf(_user).X, 0.1f);
    }

    [TestMethod]
    [DataRow(2, 4, 3)]
    [DataRow(9, 0, 0)]
    public void AfterABreakTheWindUpBeginsAnewAndARecoveryIsOver(int stepsBefore, int stepsInTheAirLater, int stepsStanding)
    {
        Start(Wounds);
        _world.Attach(_user, Leap with { Jump = new(Leap.Jump.To, 0.5f, 1) });
        Run(stepsBefore);
        _world.Attach(new Attach(_user, new Animate("wave", 0.4f)) { Placing = Placing.InFront });
        List<JumpStage> seen = [];
        for (int step = 0; step < 13; step++)
        {
            Run(1);
            if (_world.View.TryGetJumpProgress(_user, out JumpProgress jump))
            {
                seen.Add(jump.Stage);
            }
        }

        Assert.AreEqual((stepsStanding, stepsInTheAirLater), (seen.Count(static one => one == JumpStage.WindUp), seen.Count(static one => one == JumpStage.InTheAir)));
    }

    [TestMethod]
    public void AJumpThatComesInFrontOfAnotherIsTheOneThatIsTold()
    {
        Start(Wounds);
        _world.Attach(_user, Leap with { WindUpSeconds = 5 });
        Run(2);
        _world.Attach(new Attach(_user, Leap) { Placing = Placing.InFront });
        Run(1);

        Assert.IsTrue(_world.View.TryGetJumpProgress(_user, out JumpProgress jump));
        Assert.AreEqual(Leap.WindUpSeconds, jump.StageSeconds);
    }

    [TestMethod]
    public void AWalkBeginsAtTheLandingAndTheNextAbilityWaitsForTheRecovery()
    {
        Start(Wounds);
        _world.Attach(_user, Leap);
        Run(8);
        Assert.IsTrue(_world.View.TryGetJumpProgress(_user, out JumpProgress landed) && landed.Stage == JumpStage.Recovery);

        _world.Attach(_user, new MoveTo(new Walk(new NavigationPlace(new Vector3(10, 0, 0)), 3)));
        Run(2);
        Assert.IsGreaterThan(4.3f, PlaceOf(_user).X);
        Use(new(_user));
        Run(1);
        Assert.AreEqual(100, LifeOf(_user));
        Run(3);
        Assert.AreEqual(90, LifeOf(_user));
    }
}

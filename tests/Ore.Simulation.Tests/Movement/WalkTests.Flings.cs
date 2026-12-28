// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

/// <content>Bodies that are thrown or jump.</content>
public sealed partial class WalkTests
{
    [TestMethod]
    [DataRow(10, false)]
    [DataRow(10, true)]
    [DataRow(60, false)]
    public void ThrownBodySlowsDownAndComesEquallyFarAtEveryRate(int stepsPerSecond, bool isEven)
    {
        _world = new World(_schema, stepsPerSecond, seed: 1, navigator: _ground, avoidance: _avoidance) { ThrowsOnRuleError = true };
        EntityId body = CreateAt(0);
        CreateAt(2);
        EntityId fling = _world.Attach(body, new Fling(ToPlusX, distance: 4, seconds: 1) { IsEven = isEven });

        Run(stepsPerSecond / 2, isLoaded: true);
        AssertStands(new(isEven ? 2 : 3, 0, 0), body);
        Assert.IsTrue(_world.Exists(fling));
        Run(stepsPerSecond / 2, isLoaded: true);

        AssertStands(new(4, 0, 0), body);
        Assert.AreEqual(0, _world.View.GetFacing(body), "It goes sideways.");
        Assert.IsFalse(_world.Exists(fling));
    }

    [TestMethod]
    [DataRow("nothing", 4)]
    [DataRow("hold", 4)]
    [DataRow("kill", 4)]
    [DataRow("leave", 4)]
    [DataRow("wall", 3.5f)]
    [DataRow("put", 20)]
    [DataRow("take", 3)]
    public void FlingGoesOnWhateverItsBodyWantsUntilSomethingElseMovesIt(string what, float end)
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, new Walk(At(-9), speed: 1));
        EntityId fling = _world.Attach(body, new Fling(ToPlusX, distance: 4, seconds: 1));
        EntityId second = _world.Attach(body, new Fling(0, distance: 4, seconds: 1));
        Run(5);
        Assert.IsFalse(_world.Exists(second));
        Assert.StartsWith("0 Taken", _told.Single());
        switch (what)
        {
            case "hold":
                _world.Attach(body, new ClaimerParameters(_stunned.Name));
                break;
            case "kill":
                _world.Request(_life.Kill, new Kill(body));
                break;
            case "leave":
                _world.Leave(body);
                Run(5);
                _world.Return(body);
                break;
            case "wall":
                _ground.Walls = new(3.5f, 0, 9);
                break;
            case "put":
                _world.PutBodies([new(body, At(20))]);
                break;
            case "take":
                _world.Attach(body, new ClaimerParameters(_movement.Moves.Name, Priority: 101));
                break;
        }

        Run(4, isLoaded: true);
        Assert.AreEqual(what is not ("put" or "take"), _world.Exists(fling));
        Run(1, isLoaded: true);

        Assert.IsFalse(_world.Exists(fling));
        AssertStands(new(end, 0, 0), body);
    }

    [TestMethod]
    public void ThoseWhoLandInEachOtherPart()
    {
        EntityId standing = CreateAt(0);
        EntityId aside = CreateAt(new NavigationPlace(new(0, 0, 0.3f)));
        _world.Attach(aside, new BlockerParameters(BodyBlocking.MayBeMoved));
        EntityId[] thrown = [CreateAt(-4), CreateAt(4), CreateAt(-4)];
        _world.Attach(thrown[0], new Fling(ToPlusX, distance: 4, seconds: 0.5f));
        _world.Attach(thrown[1], new Fling(-ToPlusX, distance: 4, seconds: 0.5f));
        _world.Attach(thrown[2], new Jump(At(0), seconds: 0.5f, height: 1));

        Run(20, isLoaded: true);

        Assert.AreEqual(Vector3.Zero, Position(standing));
        for (int one = 0; one < _bodies.Count; one++)
        {
            Assert.IsFalse(_world.View.Has(_bodies[one], _movement.Moves));
            for (int other = 0; other < one; other++)
            {
                float distance = Vector3.Distance(Position(_bodies[one]), Position(_bodies[other]));
                Assert.IsGreaterThan(0.78f, distance, $"{other} and {one}");
            }
        }
    }

    [TestMethod]
    public void BodyTurnsInTheStepInWhichItsFlingIsEnded()
    {
        EntityId thrown = CreateAt(2);
        EntityId fling = _world.Attach(thrown, new Fling(0, distance: 0.1f, seconds: 1) { Facing = -1 });
        _world.Attach(thrown, new Face(facing: 1));
        Run(2);
        Assert.AreEqual(-1, _world.View.GetFacing(thrown), 1e-3f);
        _world.End(fling);
        Run(1);
        Assert.AreEqual(1, _world.View.GetFacing(thrown), 1e-3f);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Fling(0, 1, 1) { Facing = float.NaN });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Jump(At(0), 1, 1) { Facing = float.PositiveInfinity });
    }

    [TestMethod]
    public void NobodyNoticesWhoeverIsThrownBeforeTheLanding()
    {
        EntityId thrown = CreateAt(2);
        _world.Attach(thrown, new Face(facing: 1));
        _world.Attach(thrown, new Fling(0, distance: 0.1f, seconds: 1) { Facing = -1 });
        _world.Attach(CreateAt(0), new Walk(At(9), speed: 0.1f));

        Run(10);
        Assert.IsEmpty(_avoidance.Seen);
        Assert.AreEqual(-1, _world.View.GetFacing(thrown), 1e-4f);
        Run(1);

        Assert.HasCount(1, _avoidance.Seen);
        Assert.AreEqual(1, _world.View.GetFacing(thrown), 1e-4f);
    }

    [TestMethod]
    public void WhoeverLandsExactlyOnSomebodyWhoMayBeMovedPartsFromThem()
    {
        EntityId body = CreateAt(0);
        EntityId aside = CreateAt(4);
        _world.Attach(aside, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(body, new Jump(At(4), seconds: 0.5f, height: 1));

        Run(15);

        Assert.IsGreaterThan(0.78f, Vector3.Distance(Position(body), Position(aside)));
    }

    [TestMethod]
    public void LeadingOutEndsWhereThereIsNoWayOut()
    {
        EntityId body = CreateAt(0);
        CreateAt(2);
        EntityId fling = _world.Attach(body, new Fling(ToPlusX, distance: 2, seconds: 0.5f));
        Run(5);
        Assert.IsTrue(_world.Exists(fling));
        _ground.IsBlocked = true;

        Run(11);

        Assert.IsFalse(_world.Exists(fling));
        AssertStands(new(2, 0, 0), body);
    }

    [TestMethod]
    public void HostReadsWhoIsThrown()
    {
        EntityId body = CreateAt(0);
        Run(1);
        _world.Attach(body, new Fling(ToPlusX, distance: 2, seconds: 0.2f) { IsEven = true });

        AssertChanges("Thrown: 0 > 1, 0 m/s");
        AssertChanges("Thrown: 1 > 2, 0 m/s");
        AssertChanges("None: 2 > 2, 0 m/s");
        AssertChanges();
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(60)]
    public void JumpLeadsOverAnArcToTheLandingAtEveryRate(int stepsPerSecond)
    {
        _world = new World(_schema, stepsPerSecond, seed: 1, navigator: _ground, avoidance: _avoidance) { ThrowsOnRuleError = true };
        NavigationPlace to = new(new(4, 1, 0));
        EntityId body = CreateAt(0);
        _ground.Walls = new(1, 0, 9);
        EntityId jump = _world.Attach(body, new Jump(to, seconds: 1, height: 2));

        Run(stepsPerSecond / 2, isLoaded: true);

        AssertStands(new(2, 2.5f, 0), body);
        Assert.IsTrue(_world.View.TryGetJump(body, out CurrentJump current));
        Assert.AreEqual(new CurrentJump(jump, to, 0.5f, 1), current);
        Assert.AreEqual(to, _world.View.GetPlaceOnGround(body));
        Assert.AreEqual(BodyChangeCauses.Put, _world.BodyChanges.Single().Causes, "It was loaded.");
        Run(stepsPerSecond / 2);

        Assert.AreEqual(to, _world.View.GetPlace(body));
        Assert.AreEqual(to, _world.View.GetPlaceOnGround(body));
        Assert.AreEqual(ToPlusX, _world.View.GetFacing(body), 1e-4f);
        Assert.IsFalse(_world.Exists(jump) || _world.View.TryGetJump(body, out _));
        Assert.AreEqual(BodyChangeCauses.InTheAir, _world.BodyChanges.Single().Causes);
    }

    [TestMethod]
    [DataRow("hold", 2.4f, 4)]
    [DataRow("kill", 2.4f, 4)]
    [DataRow("leave", 2.4f, 4)]
    [DataRow("end", 4, 4)]
    [DataRow("walk", 3.9f, 3.5f)]
    [DataRow("take", 4, 4)]
    [DataRow("put", 20, 20)]
    public void NobodyHangsInTheAir(string what, float next, float end)
    {
        EntityId body = CreateAt(0);
        EntityId jump = _world.Attach(body, new Jump(At(4), seconds: 1, height: 2));
        Run(5);
        switch (what)
        {
            case "hold":
                _world.Attach(body, new ClaimerParameters(_stunned.Name));
                break;
            case "kill":
                _world.Request(_life.Kill, new Kill(body));
                break;
            case "leave":
                _world.Leave(body);
                Run(5, isLoaded: true);
                _world.Return(body);
                break;
            case "end":
                _world.End(jump);
                break;
            case "walk":
                _world.End(jump);
                _world.Attach(body, new Walk(At(3.5f), speed: 1));
                break;
            case "take":
                _world.Attach(body, new ClaimerParameters(_movement.Moves.Name, Priority: 101));
                break;
            case "put":
                _world.PutBodies([new(body, At(20))]);
                break;
        }

        Run(1, isLoaded: true);
        Assert.AreEqual(next, Position(body).X, 1e-4f);
        Assert.AreEqual(what is "hold" or "kill" or "leave", Position(body).Y > 1);
        Run(8, isLoaded: true);

        AssertStands(new(end, 0, 0), body);
    }

    [TestMethod]
    [DataRow(0, 4)]
    [DataRow(4.9f, 4.924f)]
    [DataRow(7, 7)]
    [DataRow(20, 4)]
    public void JumperComesDownBesideALandingThatIsClosedMeanwhileOrGoesBack(float standsFrom, float end)
    {
        EntityId body = CreateAt(7);
        _world.Attach(body, new Jump(At(4), seconds: 1, height: 2));
        Run(5);
        _ground.StandsFrom = standsFrom;

        Run(5, isLoaded: true);

        Assert.AreEqual(end, Position(body).X, 1e-3f);
        Assert.AreEqual(0, Position(body).Y);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void JumpThatTakesOverIsFoundAtOnceAndEndsLikeAnyOther(bool isFromAnotherJump, bool isPut)
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, isFromAnotherJump
            ? new Jump(At(2), seconds: 1, height: 2)
            : new Fling(ToPlusX, distance: 2, seconds: 1));
        Run(5);
        EntityId jump = _world.Attach(body, new Jump(At(8), seconds: 1, height: 2) { Priority = 200 });

        Run(1);
        Assert.IsTrue(_world.View.TryGetJump(body, out CurrentJump current));
        Assert.AreEqual(jump, current.Jump);
        Assert.AreEqual(At(8), _world.View.GetPlaceOnGround(body));
        if (isPut)
        {
            _world.PutBodies([new(body, At(20))]);
        }
        else
        {
            _world.End(jump);
        }
        Run(1);

        AssertStands(new(isPut ? 20 : 8, 0, 0), body);
    }

    [TestMethod]
    public void JumpIsRefusedWithoutALandingAndWhereItWouldEndWithAnother()
    {
        EntityId body = CreateAt(0);
        Run(1);
        Attach jump = new(body, new Jump(At(4), seconds: 1, height: 2));
        Assert.IsNull(_world.View.Check(jump));

        _ground.StandsFrom = 5;
        Assert.IsNotNull(_world.View.Check(jump));
        _ground.StandsFrom = 0;
        _world.Attach(body, new JumperParameters());
        Run(1);

        Assert.IsFalse(_world.View.TryGetJump(body, out _));
    }

    private sealed record JumperParameters : RuleParameters;

    private sealed class Jumper : Rule<JumperParameters>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened) =>
            rule.Attach(rule.Owner, new Jump(At(4), seconds: 1, height: 2), Lasts.WithRule);
    }
}

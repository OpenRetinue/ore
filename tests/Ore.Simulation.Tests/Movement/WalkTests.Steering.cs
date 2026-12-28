// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

/// <content>Bodies that are steered.</content>
public sealed partial class WalkTests
{
    private const float ToPlusX = MathF.PI / 2;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void SteeredBodyGoesOnUntilTheNewestOfSteeringAndWalkingTakesItsPlace(bool isLoaded)
    {
        EntityId body = CreateAt(0);
        EntityId walk = _world.Attach(body, new Walk(At(9), speed: 1));
        Run(1, isLoaded);
        EntityId steer = _world.Attach(body, new Steer(-ToPlusX, speed: 2));
        Run(5, isLoaded);
        AssertStands(new(-0.9f, 0, 0), body);
        Assert.AreEqual(-ToPlusX, _world.View.GetFacing(body), 1e-3f);

        _world.Attach(body, new Steer(0, speed: 2));
        Run(5, isLoaded);
        EntityId stun = _world.Attach(body, new ClaimerParameters(_stunned.Name));
        Run(5, isLoaded);
        AssertStands(new(-0.9f, 0, 1), body);
        _world.End(stun);
        Run(10, isLoaded);
        Assert.IsTrue(_world.Exists(steer), "It goes on in another direction.");
        AssertStands(new(-0.9f, 0, 3), body);
        _world.Attach(body, new Walk(new NavigationPlace(new(-0.9f, 0, 0)), speed: 1));
        Run(40, isLoaded);

        Assert.IsFalse(_world.Exists(walk) || _world.Exists(steer));
        AssertStands(new(-0.9f, 0, 0), body);
        Assert.HasCount(2, _told);
        Assert.StartsWith("0 Taken: ", _told[0]);
        Assert.StartsWith("0 Arrived: ", _told[1]);
    }

    [TestMethod]
    public void SteeredBodyComesUpAgainstThoseWhoKeepTheirPlaceAndPushesTheOthers()
    {
        EntityId body = CreateAt(0);
        EntityId standing = CreateAt(3);
        EntityId aside = CreateAt(1);
        _world.Attach(aside, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(aside, new SlowedParameters());
        _world.Attach(body, new Steer(ToPlusX, speed: 2) { Precedence = 1 });

        for (int step = 0; step < 40; step++)
        {
            Run(1);
            Assert.IsGreaterThan(Touching - 1e-3f, Vector3.Distance(Position(body), Position(standing)));
        }

        Assert.AreEqual(3, Position(standing).X);
        Assert.IsGreaterThan(1.1f, Position(aside).X);
    }

    [TestMethod]
    public void SteeredBodyComesToRestBetweenTwoWhoLeaveNoWayThrough()
    {
        EntityId body = CreateAt(new NavigationPlace(new(0.1f, 0, -2)));
        CreateAt(-0.5f);
        CreateAt(0.5f);
        _world.Attach(body, new Steer(0, speed: 4));
        Run(30);
        Vector3 before = Position(body);

        // It could go to and fro in two steps.
        Run(1);

        Assert.AreEqual(before, Position(body));
        Assert.IsGreaterThan(-0.8f, before.Z);
    }

    [TestMethod]
    public void SteeredBodySlidesAlongAWallAndStopsInACorner()
    {
        EntityId body = CreateAt(0);
        _ground.Walls = new(1, 0, 3);
        EntityId steer = _world.Attach(body, new Steer(MathF.PI / 4, speed: MathF.Sqrt(2)));

        Run(20);
        AssertStands(new(1, 0, 2), body);
        Run(20);

        AssertStands(new(1, 0, 3), body);
        Assert.IsTrue(_world.Exists(steer));
    }

    [TestMethod]
    public void SteeredBodyGoesOneWayAndLooksAnother()
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, new Steer(ToPlusX, speed: 1));
        _world.Attach(body, new Face(facing: 0) { TurnsWalkers = true });

        Run(10);

        AssertStands(new(1, 0, 0), body);
        Assert.AreEqual(0, _world.View.GetFacing(body), 1e-3f);
    }

    [TestMethod]
    public void BodyIsSteeredWithoutANavigator()
    {
        _world = new World(_schema, TicksPerSecond, seed: 1, avoidance: _avoidance) { ThrowsOnRuleError = true };
        EntityId body = CreateAt(new NavigationPlace(new(0, 5, 0)));
        EntityId aside = CreateAt(new NavigationPlace(new(0.5f, 5, 0)));
        _world.Attach(aside, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(body, new Steer(-ToPlusX, speed: 1) { Precedence = 1 });

        Run(10);

        AssertStands(new(-1, 5, 0), body);
        AssertStands(new(0.5f, 5, 0), aside);
    }

    private Vector3 Position(EntityId body) => _world.View.GetPlace(body).Position;

    private void AssertStands(Vector3 expected, EntityId body) =>
        Assert.AreEqual(0, Vector3.Distance(expected, Position(body)), 1e-3f, $"{Position(body)}");
}

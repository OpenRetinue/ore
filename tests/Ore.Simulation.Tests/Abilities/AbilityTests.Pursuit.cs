// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    // The user goes at 3 m/s and the target at 2.5 m/s, along an edge at z = 1 that has floor beyond it only up to x = 10 and from x = 14 on.
    [TestMethod]
    [DataRow(-6, 10, DisplayName = "On open floor")]
    [DataRow(0.5f, 1.5f, DisplayName = "Beside an edge")]
    public void WhoeverIsALittleFasterCatchesUpWithATargetThatWalksOn(float userAt, float z)
    {
        const int Rate = 30;
        NavigationMesh floor = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices =
                [
                    new(-20, 0, 1), new(-20, 0, 20), new(60, 0, 20), new(60, 0, 1),
                    new(-20, 0, -20), new(-20, 0, 1), new(10, 0, 1), new(10, 0, -20),
                    new(14, 0, -20), new(14, 0, 1), new(60, 0, 1), new(60, 0, -20),
                ],
                Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 8, 9, 10, 8, 10, 11],
                TriangleLayers = [1, 1, 1, 1, 1, 1],
            },
            new NavigationMeshSettings());
        Assert.IsEmpty(Build(Blow));
        Take(new World(_schema, ticksPerSecond: Rate, seed: 1, navigator: new DotRecastNavigator(floor)));
        (_user, _enemy) = (Create(userAt, z: z == 10 ? z : -3), Create(z == 10 ? -2 : 2, z: z));
        _world.Step();
        Use("blow");
        _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(55, 0, z)), 2.5f)));
        for (int step = 0; step < 15 * Rate; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }

        Assert.IsGreaterThan(3, _told.Count(static told => told == "used blow"));
        Assert.IsFalse(_told.Exists(static told => told.StartsWith("refused", StringComparison.Ordinal)));
    }

    // They meet in front of the user, who goes at 3 m/s, after 2 seconds. Whoever goes after the target is behind it by then.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverCutsOffAFasterTargetMeetsItOnItsWalk(bool cutsOff)
    {
        Start(enemyAt: -8, Blow);
        _enemy = Create(-8, z: 6);
        _world.Attach(_user, new ApproachStyle { CutsOff = cutsOff });
        _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(18, 0, 6)), 4)));
        Run(1);
        Use("blow");
        Run(50);

        Assert.AreEqual(cutsOff, _told.Contains("used blow"), string.Join(", ", _told));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverShootsCutsOffAFasterTargetToo(bool cutsOff)
    {
        Start(enemyAt: -8, Bolt.Replace("\"least\": 2, \"most\": \"8 + 2 * user.level\"", "\"most\": 2", StringComparison.Ordinal));
        _enemy = Create(-10, z: 8);
        _world.Attach(_user, new ApproachStyle { ClaimDistance = 100, CutsOff = cutsOff });
        _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(18, 0, 8)), 4)));
        Run(1);
        Use("bolt");
        Run(50);

        Assert.AreEqual(cutsOff, _told.Contains("started bolt"), string.Join(", ", _told));
    }

    // The target can be within reach after 1.2 seconds. The user could be at the target itself only much later.
    [TestMethod]
    public void WhoeverShootsCutsOffWhereTheTargetComesWithinReach()
    {
        Start(enemyAt: -8, Bolt);
        _enemy = Create(-10, z: 15);
        _world.Attach(_user, new ApproachStyle { CutsOff = true });
        _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(18, 0, 15)), 4.5f)));
        Run(1);
        Use("bolt");
        Run(15);

        Assert.Contains("started bolt", _told);
    }

    // They begin farther away than the claim distance, and nobody can stand where the target is.
    [TestMethod]
    [DataRow("bolt", 0, DisplayName = "A shot at one who stands")]
    [DataRow("blow", 0, DisplayName = "A blow at one who stands")]
    [DataRow("bolt", 20, DisplayName = "A shot at one who comes to stand")]
    [DataRow("blow", 20, DisplayName = "A blow at one who comes to stand")]
    [DataRow("bolt", 90, DisplayName = "A shot at one who moves on")]
    [DataRow("blow", 90, DisplayName = "A blow at one who moves on")]
    public void WhoeverCutsOffComesUpToATargetThatClosesItsGround(string ability, int stepsOnTheMove)
    {
        _hasMechanisms = true;
        Start(enemyAt: 16, Blow, Bolt);
        _world.Attach(_user, new ApproachStyle { CutsOff = true });
        _world.Attach(_enemy, new Blocks());
        Run(1);
        EntityId steer = _world.Attach(_enemy, new Steer(0, 1));
        Use(ability);
        Run(stepsOnTheMove);
        _world.End(steer);
        Run(90 - stepsOnTheMove);

        Assert.Contains($"used {ability}", _told);
    }
}

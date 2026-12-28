// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Godot.Tests;

/// <content>Orders that a player gives.</content>
public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public void StickSteersAsSeenFromTheCameraUntilItIsLetGo()
    {
        EntityId body = CreateAt(0);
        Show(_world);
        Tick();
        // Looks along +X, and down.
        Basis camera = Basis.FromEuler(new Vector3(-1, -MathF.PI / 2, 0));
        using PlayerOrders given = new();
        given.Begin(_world);
        void Hold(Vector2 stick, OrderPress press, int ticks)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                StickDirection.TryGet(stick, camera, out float direction, out float share);
                given.Give(_orders.Steer, body, new SteerOrder(direction, 6 * share), new OrderGiving(new("stick"), press));
                Tick();
                press = press == OrderPress.Pressed ? OrderPress.Held : press;
            }
        }

        Hold(new Vector2(0, -1), OrderPress.Pressed, ticks: 10);
        Assert.IsLessThan(1e-3f, _made[body].Position.DistanceTo(new Vector3(1, 0, 0)));
        Hold(new Vector2(0.5f, 0), OrderPress.Held, ticks: 10);
        Assert.IsLessThan(1e-3f, _made[body].Position.DistanceTo(new Vector3(1, 0, 0.5f)));
        Assert.IsFalse(StickDirection.TryGet(Vector2.Zero, camera, out _, out _));
        Hold(Vector2.Zero, OrderPress.LetGo, ticks: 5);
        Assert.IsLessThan(1e-3f, _made[body].Position.DistanceTo(new Vector3(1, 0, 0.5f)));
    }

    [GodotTestMethod]
    public void PointUnderTheMouseIsOnWhatIsSolidOrElseOnLevelGround()
    {
        Camera3D camera = new()
        {
            Position = new Vector3(3, 10, 0),
            Rotation = new Vector3(-MathF.PI / 4, 0, 0),
            PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off,
        };
        _tree.Root.AddChild(camera);
        camera.MakeCurrent();
        try
        {
            Vector2 middle = camera.GetViewport().GetVisibleRect().Size / 2;

            Assert.IsTrue(GroundPicker.TryPick(camera, middle, null, height: 2, out NavigationPlace level));
            Assert.IsLessThan(0.05f, (level.Position - new System.Numerics.Vector3(3, 2, -8)).Length());
            Assert.IsTrue(GroundPicker.TryPick(camera, middle, new Wall(), height: 2, out NavigationPlace solid));
            Assert.IsLessThan(0.05f, (solid.Position - new System.Numerics.Vector3(3, 5, -5)).Length());
            camera.Rotation = new Vector3(0.1f, 0, 0);
            Assert.IsFalse(GroundPicker.TryPick(camera, middle, null, height: 2, out _));
        }
        finally
        {
            camera.Free();
        }
    }

    // Stands across the way at Z = -5.
    private sealed class Wall : ISolidGround
    {
        public bool SweepSphere(
            System.Numerics.Vector3 start, System.Numerics.Vector3 displacement, float radius, out SolidHit hit)
        {
            hit = new(0, (-5 - start.Z) / displacement.Z, System.Numerics.Vector3.UnitZ);
            return hit.Fraction is >= 0 and <= 1;
        }

        public bool TryFindGround(System.Numerics.Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool IsClear(System.Numerics.Vector3 start, System.Numerics.Vector3 target) => throw new NotSupportedException();
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Presentation.Cameras;
using Ore.Simulation.Things;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class OrbitCamera3DTests : IDisposable
{
    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();
    private readonly Node3D _member = new() { Position = new(3, 0, 0) };
    private readonly OrbitCamera3D _camera = new()
    {
        Offset = new(0, 1.5f, 0),
        View = new(new() { MinDistance = 2, MaxDistance = 20, MinTilt = 0, MaxTilt = 1.5f, FocusLag = 0.1f }, facing: 1, tilt: 0.7f, distance: 10),
    };

    public OrbitCamera3DTests()
    {
        _tree.Root.AddChild(_member);
        _tree.Root.AddChild(_camera);
        _camera.Follow(_member);
    }

    public void Dispose()
    {
        _tree.Paused = false;
        Engine.TimeScale = 1;
        _camera.Free();
        if (GodotObject.IsInstanceValid(_member))
        {
            _member.Free();
        }
    }

    [GodotTestMethod]
    public async Task ItLooksAtWhomItFollowsThenAtAPointAlsoInAPause()
    {
        await DrawAsync();
        AssertLooksAt(new(3, 1.5f, 0));

        _tree.Paused = true;
        _camera.StayAt(new(-5, 0, 2));
        await DrawAsync();
        Assert.IsGreaterThan(0.1f, _camera.View!.Pose.Focus.X + 5);

        await SettleAsync(new(-5, 0, 2));
        AssertLooksAt(new(-5, 0, 2));
    }

    [GodotTestMethod]
    [DataRow(false, 0.25f)]
    [DataRow(true, 1)]
    public void InSlowMotionTheViewMovesSlowerUnlessItIgnoresTheTimeScale(bool ignores, float share)
    {
        float FocusAfter(float seconds)
        {
            OrbitCamera view = new(new() { MinDistance = 2, MaxDistance = 20, MinTilt = 0, MaxTilt = 1.5f, FocusLag = 0.1f }, facing: 1, tilt: 0.7f, distance: 10);
            view.Update(new(0, 0, 0), seconds);
            view.Update(new(10, 0, 0), seconds);
            return view.Pose.Focus.X;
        }

        _camera.IgnoreTimeScale = ignores;
        _camera.StayAt(Vector3.Zero);
        _camera._Process(0.01);
        Engine.TimeScale = 0.25;
        _camera.StayAt(new(10, 0, 0));
        _camera._Process(0.01 * 0.25);
        Engine.TimeScale = 1;

        Assert.AreEqual(FocusAfter(0.01f * share), _camera.View!.Pose.Focus.X, 0.001f);
    }

    [GodotTestMethod]
    public async Task WhenTheOneItFollowsIsGoneItStaysThere()
    {
        await DrawAsync();

        _member.Free();
        await SettleAsync(new(3, 1.5f, 0));

        AssertLooksAt(new(3, 1.5f, 0));
    }

    [GodotTestMethod]
    public async Task AShotHasThePictureUntilItIsTakenAway()
    {
        await DrawAsync();
        float across = _camera.FieldOfViewAcross;
        (Camera3D.KeepAspectEnum, float) before = (_camera.KeepAspect, _camera.Fov);

        _camera.Shot = new(new(1, 2, 3), System.Numerics.Quaternion.Identity, 40);
        await DrawAsync();
        Assert.AreEqual((new Vector3(1, 2, 3), 40f, across), (_camera.GlobalPosition, _camera.Fov, _camera.FieldOfViewAcross));

        _camera.Shot = null;
        await DrawAsync();
        AssertLooksAt(new(3, 1.5f, 0));
        Assert.AreEqual(before, (_camera.KeepAspect, _camera.Fov));
    }

    [GodotTestMethod]
    public async Task OnlyAShotThatBlursHasAttributesAndTheyKeepTheExposureOfTheGame()
    {
        CameraAttributesPractical own = new() { ExposureMultiplier = 2 };
        _camera.Attributes = own;
        _camera.Shot = new(new(1, 2, 3), System.Numerics.Quaternion.Identity, 40);
        await DrawAsync();
        Assert.AreSame(own, _camera.Attributes);

        _camera.Shot = _camera.Shot.Value with { FocusDistance = 4, Blur = 0.5f };
        await DrawAsync();
        CameraAttributesPractical lens = (CameraAttributesPractical)_camera.Attributes;
        Assert.AreEqual((2f, true, 4f, true, 4f), (lens.ExposureMultiplier, lens.DofBlurNearEnabled, lens.DofBlurNearDistance, lens.DofBlurFarEnabled, lens.DofBlurFarDistance));
        Assert.IsGreaterThan(0, lens.DofBlurAmount);

        _camera.Shot = null;
        await DrawAsync();
        Assert.AreSame(own, _camera.Attributes);
        Assert.IsFalse(own.DofBlurFarEnabled);
    }

    [GodotTestMethod]
    public async Task AShakeTurnsTheCameraOfThePlayerAndAShotAndLeavesNothingBehind()
    {
        await DrawAsync();
        Vector3 place = _camera.GlobalPosition;
        _camera.Shakes = new();
        _camera.Shakes.Add(new(default, null, Strength: 5, Seconds: 1000));
        await DrawAsync();
        Assert.IsGreaterThan(0.02f, _camera.ToLocal(new(3, 1.5f, 0)).DistanceTo(new(0, 0, -10)));
        Assert.AreEqual(0, place.DistanceTo(_camera.GlobalPosition), 0.001f);

        _camera.Shot = new(new(1, 2, 3), System.Numerics.Quaternion.Identity, 40);
        await DrawAsync();
        Assert.IsGreaterThan(0.001f, _camera.GlobalTransform.Basis.GetRotationQuaternion().AngleTo(Quaternion.Identity));

        _camera.Shakes.Dispose();
        _camera.Shakes.Add(new(default, new(3, 1.5f, 0), Strength: 0, Seconds: 1000, Reach: 1) { Move = new(0.3f, 0.3f, 0.3f), MeasuredFrom = ShakeDistance.Focus });
        await DrawAsync();
        Assert.IsGreaterThan(0.001f, _camera.GlobalPosition.DistanceTo(new(1, 2, 3)));

        _camera.Shakes.Dispose();
        _camera.Shot = null;
        await DrawAsync();
        AssertLooksAt(new(3, 1.5f, 0));
    }

    private async Task DrawAsync()
    {
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
    }

    private async Task SettleAsync(Vector3 point)
    {
        for (int frame = 0; frame < 300 && _camera.ToLocal(point).DistanceTo(new(0, 0, -10)) > 0.02f; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    private void AssertLooksAt(Vector3 point)
    {
        Vector3 seen = _camera.ToLocal(point);
        Assert.AreEqual(0, seen.DistanceTo(new(0, 0, -10)), 0.02f, $"{seen}");
    }
}

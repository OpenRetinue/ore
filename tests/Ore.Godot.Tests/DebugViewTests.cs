// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Presentation.Debugging;
using Ore.Simulation;
using Ore.Simulation.Rules;
using N = System.Numerics;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class DebugViewTests : IDisposable
{
    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();
    private readonly WorldHost _host = new();
    private readonly CrossLayer _layer = new();
    private readonly DebugView _view;

    public DebugViewTests()
    {
        _view = new DebugView(_host, _layer);
        _tree.Root.AddChild(_host);
        _host.Show(new World(new RuleSchemaBuilder().Build(new ContentReader()), ticksPerSecond: 60, seed: 1), static _ => null);
    }

    public void Dispose()
    {
        _view.Free();
        _host.Free();
    }

    [GodotTestMethod]
    public void ItDrawsWhatItsLayersSayAfterEachStepAndNothingWhileTheyAreOff()
    {
        _tree.Root.AddChild(_view);
        var mesh = (ImmediateMesh)((MeshInstance3D)_view.GetChild(0)).Mesh;
        Step();
        Assert.AreEqual(0, _layer.Asked);
        Assert.AreEqual(0, mesh.GetSurfaceCount());

        _layer.IsOn = true;
        _view.Around = new(3, 0, 0);
        Step();
        Assert.AreEqual(1, _layer.Asked);
        // Godot gives what is flat a hair of thickness.
        Assert.AreEqual(0, (mesh.GetAabb().Position - new Vector3(2, 1, 0)).Length() + (mesh.GetAabb().Size - new Vector3(2, 0, 0)).Length(), 1e-3f);
        Label3D label = Assert.ContainsSingle(_view.GetChildren().OfType<Label3D>());
        Assert.AreEqual(("cross 1", new Vector3(3, 1, 0), true), (label.Text, label.Position, label.Visible));
        Step();
        Assert.AreEqual("cross 2", Assert.ContainsSingle(_view.GetChildren().OfType<Label3D>()).Text);

        _layer.IsOn = false;
        _view.Refresh();
        Assert.AreEqual(0, mesh.GetSurfaceCount());
        Assert.IsFalse(label.Visible);

        _layer.IsOn = true;
        _tree.Root.RemoveChild(_view);
        Step();
        Assert.AreEqual(2, _layer.Asked, "it is out of the tree");
    }

    private void Step() => _host._PhysicsProcess(1.0 / 60);

    private sealed class CrossLayer() : DebugLayer("cross")
    {
        public int Asked { get; private set; }

        public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
        {
            Asked++;
            N.Vector3 middle = focus.Around + N.Vector3.UnitY;
            drawing.Line(middle - N.Vector3.UnitX, middle + N.Vector3.UnitX, new(1, 0, 0));
            drawing.Text(middle, $"cross {Asked}", new(1, 0, 0));
        }
    }
}

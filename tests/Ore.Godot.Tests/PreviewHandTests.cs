// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Godot.Tests;

[TestClass]
public sealed partial class PreviewHandTests : IDisposable
{
    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();
    private readonly TypedOrders _orders = new();
    private readonly List<string> _answers = [];
    private readonly List<double> _factsCame = [];
    private readonly string _folder = Directory.CreateTempSubdirectory("ore-hand-").FullName;
    private readonly Listener _game = new();
    private readonly Camera3D _cameraOfGame = new() { Position = new Vector3(1, 2, 3) };
    private RuleSchema _schema = null!;
    private FactNames _facts = null!;
    private Stage _stage = null!;
    private ScenePreview _preview = null!;
    private WorldHost _host = null!;

    [TestInitialize]
    public void Begin()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "met", "type": "flag" }]""",
            ["entities/all.json"] = "[]",
            ["levels/cave.json"] = "[]",
            ["scenes/all.json"] = """[{ "id": "meeting", "roles": { "activator": {} }, "steps": [{ "wait": 0.5 }, { "sets": [{ "fact": "met", "to": true }] }, { "wait": 5 }] }]""",
        });
        EntityDefinitions entities = setup.AddEntities();
        LevelScenes scenes = setup.AddScenes(new SceneOptions { Levels = setup.AddLevels(entities) });
        _facts = setup.Facts;
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        (World world, EntityId hero) = Make();
        _stage = new(world, hero, entities, new ScenesView(scenes, static (_, _) => null), talks: null, isLoading: static () => false)
        {
            Arguments = ["--play", "meeting", "--orders", "--lead", "0.1"],
            Folders = [_folder],
            Orders = _orders,
            Take = _ => Make(),
        };
        _tree.Root.AddChild(_stage);
        _stage.AddChild(_cameraOfGame);
        _cameraOfGame.MakeCurrent();
        _stage.AddChild(_game);
        _preview = _stage.Preview!;
        _preview.Answered += _answers.Add;
        _host = _stage.GetChildren().OfType<WorldHost>().Single();
        _host.Stepped += world =>
        {
            // A scene that stands still is told of too, also the one before while an order waits to begin.
            if (!_tree.Paused && _factsCame.Count == 0 && world.View.GetFact(_facts["met"]) > 0)
            {
                _factsCame.Add(_preview.SecondShown!.Value);
            }
        };
    }

    public void Dispose()
    {
        _tree.Paused = false;
        _orders.Lines.CompleteAdding();
        _preview.Free();
        _stage.Free();
        _orders.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [GodotTestMethod]
    public async Task ASlowedSceneTakesTheSameStepsAndAKeyOne()
    {
        await WaitUntilAsync(() => _answers.Count == 0 && _preview.IsDone);
        Press("{");
        Press("{");
        Press(Key.Space);
        await WaitUntilAsync(() => _preview.SecondShown > 0.1);
        Assert.AreEqual(0.25, Engine.TimeScale);
        await WaitUntilAsync(() => _preview.SecondShown > 0.6);
        Press(Key.Space);
        await WaitUntilAsync(() => _preview.IsDone);
        double slowed = Assert.ContainsSingle(_factsCame);

        for (int step = 1; step <= 3; step++)
        {
            double before = _preview.SecondShown!.Value;
            Press(".");
            await WaitUntilAsync(() => _preview.IsDone);
            Assert.AreEqual(before + (1.0 / Engine.PhysicsTicksPerSecond), _preview.SecondShown!.Value, 1e-9);
        }
        Assert.AreEqual(1, Engine.TimeScale);
        Assert.IsTrue(_tree.Paused);

        _factsCame.Clear();
        await OrderAsync("play 0 0.6");
        Assert.AreEqual(slowed, Assert.ContainsSingle(_factsCame));
        Assert.AreEqual(0, _game.Keys, "The game has heard a key.");
    }

    [GodotTestMethod]
    public async Task AnOrderIsPlayedAsIfNobodyWereThere()
    {
        await OrderAsync("play 0.2 0.3");
        Press("{");
        Press("f");
        Assert.AreNotSame(_cameraOfGame, _cameraOfGame.GetViewport().GetCamera3D());
        Assert.AreEqual(_cameraOfGame.Position, _preview.Hand!.Camera.Position);

        List<(double Speed, Camera3D Camera)> steps = [];
        _host.Stepped += _ =>
        {
            if (!_tree.Paused)
            {
                steps.Add((Engine.TimeScale, _cameraOfGame.GetViewport().GetCamera3D()));
            }
        };
        Assert.AreEqual("""{"order":"play 0.5 0.7","ok":true,"from":0.5,"to":0.7,"faults":[]}""", await OrderAsync("play 0.5 0.7"));
        Assert.IsNotEmpty(steps);
        Assert.IsTrue(steps.TrueForAll(step => step == (1, _cameraOfGame)));
        Assert.AreEqual((0.5, true), (_preview.WatchedSpeed, _preview.IsDone));
    }

    [GodotTestMethod]
    public async Task AChangeOfAFileComesBackToWhatWasLookedAt()
    {
        await OrderAsync("play 0.2 0.8");
        Press("L");
        Press("{");
        Press(Key.Space);
        World looped = _host.World!;
        await WaitUntilAsync(() => _host.World != looped);
        looped = _host.World!;
        await WaitUntilAsync(() => _host.World != looped && _preview.SecondShown > 0.4);
        Press(Key.Space);
        await WaitUntilAsync(() => _preview.IsDone);
        Press("f");
        _preview.Hand!.Camera.Position = new Vector3(7, 8, 9);
        double second = _preview.SecondShown!.Value;
        World before = _host.World!;

        await File.WriteAllTextAsync(Path.Combine(_folder, "road.json"), "[]");
        await WaitUntilAsync(() => _host.World != before && _preview.IsDone);

        Assert.AreEqual(second, _preview.SecondShown!.Value, 1e-9);
        Assert.IsTrue(_tree.Paused);
        Assert.AreEqual((0.5, (0.2, 0.8)), (_preview.WatchedSpeed, _preview.Hand.Transport.Loop));
        Assert.AreSame(_preview.Hand.Camera, _cameraOfGame.GetViewport().GetCamera3D());
        Assert.AreEqual(new Vector3(7, 8, 9), _preview.Hand.Camera.Position);
        Assert.IsFalse(_preview.Cover!.IsShown);
    }

    private (World, EntityId) Make()
    {
        World world = new(_schema, Engine.PhysicsTicksPerSecond, seed: 1);
        return (world, world.Create(new NewEntity()));
    }

    private void Press(string character) => Press(Key.None, character[0]);

    private void Press(Key key, long character = 0)
    {
        foreach (bool isPressed in (bool[])[true, false])
        {
            using InputEventKey input = new() { Keycode = key, PhysicalKeycode = key == Key.None ? Key.X : key, Unicode = isPressed ? character : 0, Pressed = isPressed };
            _tree.Root.PushInput(input);
        }
    }

    private async Task<string> OrderAsync(string order)
    {
        int before = _answers.Count;
        _orders.Lines.Add(order);
        await WaitUntilAsync(() => _answers.Count > before);
        return _answers[^1];
    }

    private async Task WaitUntilAsync(Func<bool> isSo)
    {
        for (int frames = 0; !isSo(); frames++)
        {
            Assert.IsLessThan(3000, frames, _preview.DescribeState());
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    private sealed partial class Listener : Node
    {
        public int Keys { get; private set; }

        public override void _Input(InputEvent @event) => Keys += @event is InputEventKey ? 1 : 0;
    }
}

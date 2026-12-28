// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Presentation.Cues;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Tests.Cues;

/// <summary>Effects and sounds that a level places, by what the host is told as somebody comes and goes.</summary>
[TestClass]
public sealed class PlacedCueTests : IPlacedCueListener
{
    private const string Spot = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [0.2, 0.2, 0.2], \"facing\": 0 } }";

    private readonly List<string> _told = [];
    private FactNames _facts = null!;
    private Ore.Presentation.Cues.Cues _cues = null!;
    private PlacedCues _placed = null!;
    private Vector3? _middle = new(100, 0, 0);
    private string _what = "place";

    void IPlacedCueListener.Began(in ShownPlacedCue shown) => _told.Add($"began {shown.Cue.Id}");

    void IPlacedCueListener.Ended(in ShownPlacedCue shown, bool atOnce) => _told.Add($"ended {shown.Cue.Id}{(atOnce ? " at once" : "")}");

    void IPlacedCueListener.Played(in ShownPlacedCue shown) => _told.Add($"played {shown.Cue.Id}{(shown.To is { } to ? $" to {to.X}" : "")}");

    [TestMethod]
    public void WhatLastsBeginsNearGoesOnALittleFartherAndIsSwitchedByAFact()
    {
        World world = Start("""{ "rule": "things:cue", "what": "torch", "within": 10, "while": "not is_out" }""");
        Run(world, 5);
        Assert.AreEqual("", Told());

        _middle = new(9, 50, 0);
        Run(world, 5);
        Assert.AreEqual("began torch", Told());
        _middle = new(12, 0, 0);
        Run(world, 5);
        Assert.AreEqual("", Told());
        _middle = new(14, 0, 0);
        Run(world, 5);
        Assert.AreEqual("ended torch at once", Told());
        _middle = new(12, 0, 0);
        Run(world, 5);
        Assert.AreEqual("", Told());

        _middle = Vector3.Zero;
        Run(world, 5);
        world.SetFact(new(_facts["is_out"], 1));
        Run(world, 5);
        world.SetFact(new(_facts["is_out"], 0));
        Run(world, 5);
        Assert.AreEqual("began torch, ended torch, began torch", Told());
        Assert.IsTrue(world.View.TryFind(new("spot"), out EntityId spot));
        world.Remove(spot);
        Run(world, 5);
        Assert.AreEqual("ended torch at once", Told());
    }

    [TestMethod]
    [DataRow("bursts")]
    [DataRow("owner.own_bursts")]
    public void WhatPlaysForEachRiseIsSeenOnlyByWhoeverIsNearThen(string fact)
    {
        World world = Start($$"""{ "rule": "things:cue", "what": "torch", "within": 10, "each": "{{fact}}", "to": [7, 0, 0] }""");
        void Rise()
        {
            Assert.IsTrue(world.View.TryFind(new("spot"), out EntityId spot));
            world.SetFact(fact == "bursts" ? new(_facts[fact], 1) { Adds = true } : new(_facts["own_bursts"], 1, spot) { Adds = true });
            Run(world, 5);
        }
        Run(world, 5);
        Rise();
        _middle = Vector3.Zero;
        Run(world, 5);
        Assert.AreEqual("", Told());

        Rise();
        Rise();
        Assert.AreEqual("played torch to 7, played torch to 7", Told());
        _placed.Reset();
        Run(world, 5);
        Assert.AreEqual("", Told());
        _placed.Update(world.View);
        world.SetFact(new(_facts["bursts"], 1) { Adds = true });
        world.Step();
        for (int step = 0; step < 5; step++)
        {
            world.Step();
            _placed.Update(world.View, isSeen: false);
        }
        Run(world, 5);
        Assert.AreEqual("", Told());
    }

    [TestMethod]
    public void AnItemShowsItWhereItLiesAndNotWhileSomebodyHoldsIt()
    {
        _what = "stick";
        _middle = Vector3.Zero;
        World world = Start("""{ "rule": "things:cue", "what": "torch", "within": 10 }""");
        EntityId holder = world.Create(new NewEntity { Volume = new Volume(new(VolumeShapeKind.Box, Vector3.One, 0), Vector3.Zero) });
        Run(world, 5);
        Assert.IsTrue(world.View.TryFind(new("spot"), out EntityId stick));

        world.MoveItems(new MoveItems([new ItemMove(stick, default, holder)]));
        Run(world, 5);

        Assert.AreEqual("began torch, ended torch at once", Told());
    }

    [TestMethod]
    public void WhatPlaysAgainWaitsAnewEachTimeAndSinceSomebodyCameNear()
    {
        World world = Start("""{ "rule": "things:cue", "what": "torch", "within": 10, "again": { "least": 2, "most": 4 } }""");
        Run(world, 100);
        _middle = Vector3.Zero;
        Run(world, 19);
        Assert.AreEqual("", Told());

        Run(world, 600);

        int plays = Told().Split(", ").Length;
        Assert.IsTrue(plays is >= 14 and <= 30, $"{plays} plays in a minute");
    }

    [TestMethod]
    [DataRow("\"what\": \"torhc\", \"within\": 10", "\"placed:torhc\"")]
    [DataRow("\"what\": \"torch\", \"within\": 0", "'within'")]
    [DataRow("\"what\": \"torch\", \"within\": 10, \"again\": { \"least\": 3, \"most\": 2 }", "'again'")]
    [DataRow("\"what\": \"torch\", \"within\": 10, \"again\": { \"least\": 3, \"most\": 4 }, \"each\": \"bursts\"", "either 'again' or 'each'")]
    [DataRow("\"what\": \"torch\", \"within\": 10, \"each\": \"is_out\"", "'is_out' is no number")]
    [DataRow("\"what\": \"torch\", \"within\": 10, \"to\": \"nowhere\"", "'nowhere'")]
    [DataRow("\"what\": \"torch\", \"within\": 10, \"values\": { \"color\": [1, 2] }", "'color'")]
    public void MistakeIsAProblemOfTheLevel(string rule, string message)
    {
        Assert.IsFalse(Build($$"""{ "rule": "things:cue", {{rule}} }""", out _, out _, out IReadOnlyList<ContentProblem> problems));

        ContentProblem problem = Assert.ContainsSingle(problems);
        Assert.AreEqual("levels/hall.json", problem.Path);
        Assert.Contains(message, problem.Message);
    }

    private string Told()
    {
        string told = string.Join(", ", _told);
        _told.Clear();
        return told;
    }

    private void Run(World world, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            world.Step();
            _placed.Update(world.View);
        }
    }

    private World Start(string rule)
    {
        Assert.IsTrue(Build(rule, out RuleSchema? schema, out Levels levels, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        World world = new(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        levels.Create(world, "hall");
        _placed = new PlacedCues(_cues, this, _ => _middle, new Random(1));
        return world;
    }

    private bool Build(string rule, out RuleSchema? schema, out Levels levels, out IReadOnlyList<ContentProblem> problems)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "is_out", "type": "flag" }, { "id": "bursts", "type": "number" }, { "id": "own_bursts", "type": "number", "of": "actor" }]""",
            ["entities/all.json"] = $$"""[{ "id": "place", {{Spot}} }, { "id": "stick", "isItem": true }]""",
            ["levels/hall.json"] = $$"""[{ "id": "spot", "what": "{{_what}}", "at": [0, 2, 0], "rules": { "cue": {{rule}} } }]""",
            ["cues/all.json"] = """[{ "id": "torch", "while": "placed:torch", "effect": { "what": "flames", "stops": "fades" }, "sound": "crackle" }]""",
        });
        _facts = setup.Facts;
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddItems(new ItemOptions());
        setup.AddPlacedCues();
        levels = setup.AddLevels(setup.AddEntities());
        DefinitionCatalog<CueDefinition> cues = setup.AddCues(lasting: new HashSet<string>());
        bool isBuilt = setup.TryBuild(out schema, out problems);
        _cues = isBuilt ? new(cues.All) : null!;
        return isBuilt;
    }
}

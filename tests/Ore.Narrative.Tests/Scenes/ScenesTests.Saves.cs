// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Scenes in a save.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    public void ASceneOfASaveBeginsAgainInANewWorldOnceItsPeopleAreThere()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": { "held": false } }, "steps": [
                { "command": "say", "text": "goes" }, { "wait": 0.5 }, { "command": "say", "text": "done" }] }
            """);
        Play("a", Find("guard"));
        Run(2);
        AssertTold("goes");
        Assert.IsNull(WorldRecord.Check(_world, [_hero, _friend]));
        byte[] save = WorldRecord.Take(_world, [_hero, _friend]).ToJson();

        Take(WorldRecord.FromJson(save).CreateWorld(_schema, navigator: FlatGround.CreateNavigator(), logger: new Warnings(_warnings)));
        Run(20);
        AssertTold();
        save = WorldRecord.Take(_world, []).ToJson();
        Take(WorldRecord.FromJson(save).CreateWorld(_schema, navigator: FlatGround.CreateNavigator(), logger: new Warnings(_warnings)));
        _levels.Create(_world, "cave");
        Run(30);

        AssertTold("goes", "done", "a Finished");
        Assert.IsEmpty(_warnings);
        Assert.AreEqual(1, _scenes.CountOf(_world.View, new("a")));
    }

    [TestMethod]
    [DataRow(true, "waits for 'stranger', and nobody has this name", 10)]
    [DataRow(false, "has waited 60 s for its people", 610)]
    public void ASceneOfASaveWhosePeopleDoNotComeIsReportedOnce(bool isUnknown, string expected, int steps)
    {
        Start("""{ "id": "a", "roles": { "captain": {}, "activator": { "held": false } }, "steps": [{ "wait": 5 }] }""");
        Play("a", isUnknown ? _world.Create(new NewEntity { Name = new("stranger") }) : Find("guard"));
        Run(2);
        byte[] save = WorldRecord.Take(_world, []).ToJson();
        _world = WorldRecord.FromJson(save).CreateWorld(_schema, navigator: FlatGround.CreateNavigator(), logger: new Warnings(_warnings));

        for (int step = 0; step < steps; step++)
        {
            _world.Step();
        }
        Assert.EndsWith($": The scene 'a' of a save {expected}.", Assert.ContainsSingle(_warnings));
        for (int step = 0; step < 1300; step++)
        {
            _world.Step();
        }
        Assert.ContainsSingle(_warnings);
    }

    // Once they are let go, nobody could find the hero again for it, who has no name.
    [TestMethod]
    public void NoSaveIsTakenWhileAnybodyOfThePartyIsInAScene()
    {
        Start("""{ "id": "a", "roles": { "activator": {} }, "steps": [{ "wait": 0.6 }, { "release": "activator" }, { "wait": 0.6 }] }""");
        Play("a");
        for (int steps = 0; steps < 2; steps++)
        {
            Run(4);
            Refusal why = WorldRecord.Check(_world, [_friend, _hero])!;
            Assert.AreEqual(("scenes:has-party", "somebody of the party is in the scene 'a'"), (why.Kind.Value, why.Reason));
        }

        RunUntil(() => !LevelScenes.IsOn(_world.View, new("a")));
        Assert.IsNull(WorldRecord.Check(_world, [_friend, _hero]));
    }

    [TestMethod]
    public void TheCountOfASceneInARecordComesBackUnderItsIdOfToday()
    {
        Start("""{ "id": "gate_opens", "formerIds": ["gate"], "steps": [{ "wait": 0.3 }] }""");
        JsonElement saved = JsonElement.Parse("""[{ "Scene": "gate", "Times": 2 }]""");

        EntityId keeper = _world.Create(new NewEntity { Record = new EntityRecord { States = new Dictionary<string, RecordedValue> { ["narrative:scene-counts"] = new(saved) } } });
        _world.Step();

        JsonElement now = _world.View.TakeRecord(keeper, new NewEntity())!.States["narrative:scene-counts"].Value;
        Assert.AreEqual("gate_opens 2", $"{now[0].GetProperty("Scene")} {now[0].GetProperty("Times")}");
    }

    [TestMethod]
    public void SceneThatWaitsForAnotherSignalThanAtTheSaveIsBrokenOff()
    {
        const string Scene = """{ "id": "a", "steps": [{ "signal": "lever" }, { "command": "say", "text": "x" }] }""";
        Start(Scene);
        Play("a");
        Run(2);
        byte[] save = Save();
        Assert.IsEmpty(Declare(Scene.Replace("lever", "left", StringComparison.Ordinal)));
        Take(Load(save));
        Run(1);
        AssertTold("a BrokenOff");
    }
}

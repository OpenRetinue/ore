// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Narrative.Scenes;
using Ore.Presentation.Bodies;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Staging;
using Ore.Simulation.State;

namespace Ore.Godot.Tests;

/// <content>The scripts of a game in scenes.</content>
public sealed partial class WorldHostTests
{
    // The skeleton is the game's own, and has a modifier of the game before the script and one after it.
    [GodotTestMethod]
    public async Task AScriptInGDScriptMovesABoneByAParameterAndGetsASecondStepWithoutANewStart()
    {
        LevelScenes scenes = null!;
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {} }, "steps": [
               { "script": { "who": "archer", "name": "sink", "parameters": { "depth": 0.25 } } }, { "wait": 2.5 }, { "script": { "who": "archer", "name": "sink", "parameters": { "depth": 1 } } }, { "wait": 9 }] }]
            """,
            static setup => setup.AddStaging(), take: made => scenes = made);
        Skeleton3D skeleton = new();
        skeleton.AddBone("hips");
        Moving before = new((_, bones) => bones.SetBonePosePosition(0, new(0, 8, 0)));
        float height = 0;
        skeleton.AddChild(before);
        skeleton.AddChild(new Moving((_, bones) => height = bones.GetBonePosePosition(0).Y));
        _host.Show(world, who => who == default ? null : new Node3D());
        _host.AddChild(skeleton);
        _tree.Root.AddChild(_host);
        bool isDrawn = true;
        ScriptedBody told = null!;
        int made = 0;
        _host.AddChild(new SceneScripts(_host, new ScenesView(scenes, static (_, _) => null), static target => target.Point, _ => isDrawn ? before : null, (name, body) =>
        {
            GodotObject script = GD.Load<GDScript>($"res://TestContent/scripts/{name}.gd").New().AsGodotObject();
            script.Set("body", body);
            (told, made) = (body, made + 1);
            return (SkeletonModifier3D)script;
        }));
        world.Attach(world.Entity, new PlayScene(new("duel")));
        await WaitForPictureAsync(75);
        Assert.AreEqual(7.75f, height, 1e-4f);
        isDrawn = false;
        await WaitForPictureAsync(5);
        Assert.AreEqual(8, height, 1e-4f);
        isDrawn = true;
        await WaitForPictureAsync(80);

        Assert.AreEqual(7, height, 1e-4f);
        Assert.AreEqual(1, made);
        Assert.AreSequenceEqual([Variant.Type.Float, Variant.Type.Float], told.Steps.Select(static step => step.Parameters["depth"].VariantType));
    }

    [GodotTestMethod]
    public async Task TheScriptOfThePageSinksABody()
    {
        LevelScenes scenes = null!;
        World world = MakeScene(
            """[{ "id": "duel", "roles": { "archer": {} }, "steps": [{ "script": { "who": "archer", "name": "sink", "parameters": { "depth": 0.5 } } }, { "wait": 60 }] }]""",
            static setup => setup.AddStaging(), take: made => scenes = made);
        using PackedScene clips = MakeClips("idle", "walk");
        using BodyModels models = new(DefinePerson("""{ "gaze": { "head": "hips" } }""", static bones => bones.SetBoneRest(bones.AddBone("hips"), new Transform3D(Basis.Identity, Vector3.Up))), [clips], _host, new Reader());
        BodyModel archer = null!;
        _host.Show(world, id =>
        {
            BodyModel model = models.Create(new("person"), "unarmed", id)!;
            model.IsSeen = true;
            archer ??= model;
            return model;
        });
        _host.AddChild(new Film(_host, new ScenesView(scenes, static (_, _) => null), models));
        _tree.Root.AddChild(_host);
        world.Attach(world.Entity, new PlayScene(new("duel")));
        await WaitForPictureAsync(80);

        Assert.AreEqual(0.5f, archer.FindBone("hips")!.Value.Y, 1e-3f);
    }

    [GodotTestMethod]
    public async Task HandsAndWhatHangsOnABoneFollowThePoseThatAScriptLeaves()
    {
        StagedProps props = null!;
        LevelScenes scenes = null!;
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "victim": {}, "ball": { "what": "dart", "on": { "of": "archer", "bone": "hand_r" } } }, "steps": [
               { "script": { "who": "archer", "name": "sway", "places": { "ball": "ball" } } }, { "wait": 1 },
               { "command": "bring", "who": "ball", "to": { "of": "victim", "bone": "hand_r" }, "seconds": 0.5 }, { "wait": 9 }] }]
            """,
            setup => props = setup.AddStaging(), take: made => scenes = made);
        System.Numerics.Vector3 held = new(0.5f, 1.5f, 0.3f);
        using PackedScene clips = MakeClips("idle", "walk");
        BodyModel archer = null!;
        SceneProps shown = new(_host, props, _ => new Node3D(), (who, bone) => _host.TryGetNode(who, out Node3D? node) ? ((BodyModel)node).FindDrawnBone(bone) : null);
        using BodyModels models = new(DefinePerson(Armed, AddArms), [clips], _host, new Reader { LeftReach = new(new BodyTarget(held)) }) { Props = shown };
        _host.Show(world, id =>
        {
            BodyModel model = models.Create(new("person"), "unarmed", id)!;
            model.IsSeen = true;
            archer ??= model;
            return model;
        });
        _tree.Root.AddChild(_host);
        List<float> toBall = [];
        List<Variant.Type> unnamed = [];
        _host.AddChild(shown);
        _host.AddChild(new SceneScripts(_host, new ScenesView(scenes, static (_, _) => null), models, (_, body) => new Moving((_, bones) =>
        {
            Vector3 up = Vector3.Up * 0.02f * (Engine.GetProcessFrames() % 10);
            foreach (string arm in (ReadOnlySpan<string>)["upper_l", "upper_r"])
            {
                bones.SetBonePosePosition(bones.FindBone(arm), bones.GetBonePosePosition(bones.FindBone(arm)) + up);
            }
            toBall.Add(body.FindPlace("ball").AsVector3().DistanceTo(shown.GetChild<Node3D>(0).GlobalPosition));
            unnamed.Add(body.FindPlace("spring").VariantType);
        })));
        world.Attach(world.Entity, new PlayScene(new("duel")));
        await WaitForPictureAsync(40);
        Skeleton3D skeleton = archer.Skeleton!;
        BoneAttachment3D left = new() { BoneName = "hand_l" };
        BoneAttachment3D right = new() { BoneName = "hand_r" };
        skeleton.AddChild(left);
        skeleton.AddChild(right);
        await WaitForPictureAsync(20);
        List<float> reaching = [];
        List<float> hanging = [];
        List<float> apart = [];
        for (int frame = 0; frame < 20; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            reaching.Add(left.GlobalPosition.Y);
            hanging.Add(right.GlobalPosition.Y);
            apart.Add(right.GlobalPosition.DistanceTo(archer.FindBone("hand_r")!.Value.ToGodot()));
        }
        await WaitForPictureAsync(80);

        Assert.IsGreaterThan(0.1f, hanging.Max() - hanging.Min());
        Assert.IsLessThan(0.05f, reaching.Max() - reaching.Min());
        Assert.IsLessThan(1e-3f, apart.Max());
        Assert.IsLessThan(1e-3f, toBall.Max());
        Assert.IsTrue(unnamed.TrueForAll(static type => type == Variant.Type.Nil), "A place that no step names is null.");
    }

    [GodotTestMethod]
    public async Task ANodeOfAScriptIsFreedOnceHoweverItsScriptOrItsBodyEnds()
    {
        LevelScenes scenes = null!;
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "victim": {} }, "steps": [
               { "script": { "who": "archer", "name": "a" } }, { "script": { "who": "victim", "name": "b" } }, { "wait": 0.5 }, { "script": { "who": "archer", "name": "a", "weight": 0, "seconds": 0.2 } }, { "wait": 2 }] },
             { "id": "next", "roles": { "archer": {}, "victim": {} }, "steps": [{ "script": { "who": "archer", "name": "c" } }, { "script": { "who": "victim", "name": "d" } }, { "wait": 60 }] }]
            """,
            static setup => setup.AddStaging(), take: made => scenes = made);
        using PackedScene clips = MakeClips("idle", "walk");
        using BodyModels models = new(DefinePerson(Armed, AddArms), [clips], _host, new Reader());
        Dictionary<string, List<Moving>> made = [];
        List<EntityId> who = [];
        SceneScripts scripts = new(_host, new ScenesView(scenes, static (_, _) => null), models, (name, _) =>
        {
            Moving node = new(static (_, _) => { });
            made.TryAdd(name, []);
            made[name].Add(node);
            return node;
        });
        Show();
        _host.AddChild(scripts);
        _tree.Root.AddChild(_host);
        double before = Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
        world.Attach(world.Entity, new PlayScene(new("duel")));
        await WaitForPictureAsync(10);
        Assert.IsTrue(Lives("a") && Lives("b"));
        Skeleton3D archer = made["a"][0].GetSkeleton();
        await WaitForPictureAsync(50);
        Assert.IsFalse(Lives("a"));
        Assert.IsFalse(archer.GetChildren().Any(static child => child is SkeletonModifier3D), "Nothing of it stays behind.");

        // The bodies are made anew in the middle of the scene.
        Show();
        await WaitForPictureAsync(5);
        Assert.HasCount(2, made["b"]);
        Assert.IsFalse(GodotObject.IsInstanceValid(made["b"][0]));
        Assert.IsTrue(Lives("b"));

        // The scene ends, and another begins on the same people while the weight of the first still goes.
        while (LevelScenes.IsOn(world.View, new("duel")))
        {
            await WaitForTicksAsync(1);
        }
        world.Attach(world.Entity, new PlayScene(new("next")));
        await WaitUntilAsync(() => made.ContainsKey("c"));
        Assert.IsTrue(Lives("b") && Lives("c") && Lives("d"));
        Skeleton3D victim = made["d"][0].GetSkeleton();
        await WaitUntilAsync(() => !Lives("b"));
        Assert.IsFalse(Lives("b"));
        Assert.AreSequenceEqual([typeof(BoneLayers), typeof(Moving), typeof(BoneLayersAfterScript)], victim.GetChildren().OfType<SkeletonModifier3D>().Select(static child => child.GetType()));

        // One body goes, and then all else while the weight of the other still goes.
        world.Remove(who[0]);
        world.Request(scenes.Stop, new StopScene(world.Entity, new("next")));
        await WaitForPictureAsync(1);
        Assert.IsTrue(Lives("d"));
        _host.Free();
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        Assert.IsFalse(Lives("c") || Lives("d"));
        Assert.AreEqual(before, Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount));

        void Show() => _host.Show(world, id =>
        {
            who.Add(id);
            BodyModel model = models.Create(new("person"), "unarmed", id)!;
            model.IsSeen = true;
            return model;
        });

        bool Lives(string name) => GodotObject.IsInstanceValid(made[name][^1]);
    }

    // After a long step Godot takes several before the next picture. The second signal comes once a whole picture is made.
    private async Task WaitForPictureAsync(int ticks)
    {
        await WaitForTicksAsync(ticks);
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
    }

    // The assertion after it says what is wrong if it never comes.
    private async Task WaitUntilAsync(Func<bool> isSo)
    {
        for (int picture = 0; picture < 600 && !isSo(); picture++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    private sealed partial class Moving(Action<float, Skeleton3D> move) : SkeletonModifier3D
    {
        public override void _ProcessModificationWithDelta(double delta) => move((float)delta, GetSkeleton());
    }
}

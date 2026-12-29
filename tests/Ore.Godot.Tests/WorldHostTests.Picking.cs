// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Generic;
using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Ragdolls;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Godot.Tests;

/// <content>Finding bodies on the screen.</content>
public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public void PointerIsOnTheNearestBodyThatCountsAndIsNotHidden() => WithCamera(camera =>
    {
        EntityId near = CreateAt(0);
        EntityId far = CreateAt(5);
        Show(_world);
        Tick();
        BodyPicker picker = new(_host);
        Vector2 middle = camera.UnprojectPosition(new Vector3(0, 1, 0));

        Assert.IsTrue(picker.TryPick(camera, middle, null, out EntityId found));
        Assert.AreEqual(near, found);
        Assert.IsTrue(picker.TryPick(camera, middle, body => body != near, out found));
        Assert.AreEqual(far, found);
        _made[near].Visible = false;
        Assert.IsTrue(picker.TryPick(camera, middle, null, out found));
        Assert.AreEqual(far, found);

        picker.Ground = new WallAcross(3);
        Assert.IsFalse(picker.TryPick(camera, middle, null, out _));
        _made[near].Visible = true;
        Assert.IsTrue(picker.TryPick(camera, middle, null, out found));
        Assert.AreEqual(near, found);
        picker.RangeMeters = 5;
        Assert.IsFalse(picker.TryPick(camera, middle, null, out _));
    });

    [GodotTestMethod]
    public void PointerBesideABodyFindsItWithinTheMarginUnlessItIsOnAnother() => WithCamera(camera =>
    {
        EntityId near = CreateAt(0);
        EntityId far = CreateAt(5);
        Show(_world);
        Tick();
        BodyPicker picker = new(_host);
        // On its front, at the height of the camera.
        Vector2 side = camera.UnprojectPosition(new Vector3(-0.4f, 1, 0.4f));
        Vector2 beside = side + new Vector2(6, 0);
        MoveNode(far, camera.ProjectPosition(beside, zDepth: 13) with { Y = 0 });

        Assert.IsTrue(picker.TryPick(camera, beside, body => body == far, out _));
        picker.MarginPixels = 10;
        Assert.IsTrue(picker.TryPick(camera, beside, null, out EntityId found));
        Assert.AreEqual(far, found);
        Assert.IsTrue(picker.TryPick(camera, beside, body => body == near, out found));
        Assert.AreEqual(near, found);
        Assert.IsFalse(picker.TryPick(camera, side + new Vector2(12, 0), body => body == near, out _));

        picker.Ground = new WallAcross(-2);
        Assert.IsFalse(picker.TryPick(camera, beside, body => body == near, out _));
        (picker.Ground, picker.MarginPixels) = (null, 0);
        Assert.IsFalse(picker.TryPick(camera, beside, body => body == near, out _));
    });

    [GodotTestMethod]
    public void BoxFindsAllThatItTouchesInAnyDirectionButNobodyBehindTheCamera() => WithCamera(camera =>
    {
        EntityId near = CreateAt(0);
        EntityId far = CreateAt(5);
        CreateAt(-20);
        Show(_world);
        Tick();
        MoveNode(far, new Vector3(5, 0, 3));
        BodyPicker picker = new(_host) { Ground = new WallAcross(3) };
        List<EntityId> found = [near];
        Vector2 onNear = camera.UnprojectPosition(new Vector3(0, 1, 0));
        Vector2 onFar = camera.UnprojectPosition(new Vector3(5, 1, 3));

        picker.FindInBox(camera, onFar, onNear - new Vector2(0, 20), null, found);
        CollectionAssert.AreEqual(new[] { near, far }, found);
        picker.FindInBox(camera, onFar, onNear, body => body == far, found);
        CollectionAssert.AreEqual(new[] { far }, found);
        picker.FindInBox(camera, Vector2.Zero, new Vector2(2, 2), null, found);
        Assert.IsEmpty(found);
    });

    // They look away from the camera, so that their hitbox is on the right of it. Its middle is 1.5 m up, and the node turns it to the other side.
    [GodotTestMethod]
    public void WhoeverHasAHitboxThatStandsApartIsFoundThereAsTheirNodeIsTurned() => WithCamera(camera =>
    {
        EntityId arm = _world.Create(new NewEntity
        {
            Body = new CylinderShape(0.4f, 1.8f),
            Hitbox = new Hitbox(0.4f, 1) { Offset = new BodyOffset { Right = 3, Up = 1 } },
            Place = At(0),
            Facing = MathF.PI / 2,
        });
        Show(_world);
        Tick();
        BodyPicker picker = new(_host);
        List<EntityId> found = [];
        Vector2 onBody = camera.UnprojectPosition(new Vector3(0, 1, 0));

        foreach (float side in (float[])[3, -3])
        {
            Vector2 onHitbox = camera.UnprojectPosition(new Vector3(0, 1.5f, side));
            Assert.IsTrue(picker.TryPick(camera, onHitbox, null, out EntityId picked));
            Assert.AreEqual(arm, picked);
            Assert.IsFalse(picker.TryPick(camera, onBody, null, out _));
            picker.FindInBox(camera, onHitbox - new Vector2(2, 2), onHitbox + new Vector2(2, 2), null, found);
            CollectionAssert.AreEqual(new[] { arm }, found);
            Assert.IsTrue(_host.TryGetTop(arm, out Vector3 top));
            Assert.IsTrue(top.IsEqualApprox(new Vector3(0, 2, side)), $"{top}");
            _made[arm].Rotation = new Vector3(0, -MathF.PI / 2, 0);
            _made[arm].ResetPhysicsInterpolation();
        }
    });

    // The box is 0.5 m wide and 4 m deep, and the node turns its depth away from the camera.
    [GodotTestMethod]
    public void AHitboxThatIsABoxIsFoundAsTheirNodeIsTurned() => WithCamera(camera =>
    {
        EntityId beast = _world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Hitbox = new Hitbox(new System.Numerics.Vector3(0.5f, 1, 4)), Place = At(0) });
        Show(_world);
        Tick();
        BodyPicker picker = new(_host);
        List<EntityId> found = [];
        Vector2 onEnd = camera.UnprojectPosition(new Vector3(0, 0.5f, 1.7f));

        Assert.IsTrue(picker.TryPick(camera, onEnd, null, out EntityId picked));
        Assert.AreEqual(beast, picked);
        picker.FindInBox(camera, onEnd - new Vector2(2, 2), onEnd + new Vector2(2, 2), null, found);
        CollectionAssert.AreEqual(new[] { beast }, found);
        Assert.IsTrue(_host.TryGetTop(beast, out Vector3 top));
        Assert.IsTrue(top.IsEqualApprox(new Vector3(0, 1, 0)), $"{top}");

        _made[beast].Rotation = new Vector3(0, MathF.PI / 2, 0);
        _made[beast].ResetPhysicsInterpolation();
        Assert.IsFalse(picker.TryPick(camera, onEnd, null, out _));
        picker.FindInBox(camera, onEnd - new Vector2(2, 2), onEnd + new Vector2(2, 2), null, found);
        Assert.IsEmpty(found);
    });

    [GodotTestMethod]
    public void TopIsThatOfTheDrawnBodyOrOfADoorWithLife()
    {
        EntityId body = CreateAt(0);
        Volume box = new(VolumeShape.Box(new(1, 2, 0.2f)), new System.Numerics.Vector3(3, 1.5f, 0));
        EntityId door = _world.Create(new NewEntity { Volume = box, States = [_life.WithFull()] });
        EntityId zone = _world.Create(new NewEntity { Volume = box });
        Show(_world);
        Tick();
        MoveNode(body, new Vector3(0, 1, 0));

        Assert.IsTrue(_host.TryGetTop(body, out Vector3 top));
        Assert.AreEqual(2.8f, top.Y, 1e-3f);
        Assert.IsTrue(_host.TryGetTop(door, out top));
        Assert.IsTrue(top.IsEqualApprox(new Vector3(3, 2.5f, 0)));
        Assert.IsFalse(_host.TryGetTop(zone, out _));
        _made[body].Visible = false;
        Assert.IsFalse(_host.TryGetTop(body, out _));
    }

    // It lies along X and Z at once, 2 m long, so that a box that is not turned would be as wide as long.
    [GodotTestMethod]
    public void ARagdollIsSeenInABoxThatLiesAsItDoes()
    {
        float half = MathF.Sqrt(0.5f);
        BonePose[] bones = [Bone(3, 0.2f, 1), Bone(3 + half, 0.2f, 1 + half), Bone(3 - half, 0.2f, 1 - half)];

        TargetShape shape = RagdollShape.Around(bones);

        Assert.IsTrue((shape.Middle - bones[0].Position).Length() < 1e-3f, $"{shape.Middle}");
        Assert.IsTrue((shape.Box.Size - new System.Numerics.Vector3(0.3f, 0.3f, 2.3f)).Length() < 1e-3f, $"{shape.Box.Size}");
        Assert.IsTrue(shape.Sweep(bones[1].Position + new System.Numerics.Vector3(0, 5, 0), new(0, -10, 0), radius: 0, out _));
        Assert.IsFalse(shape.Sweep(new(3 + half, 5, 1 - half), new(0, -10, 0), radius: 0, out _));

        static BonePose Bone(float x, float y, float z) => new(new(x, y, z), System.Numerics.Quaternion.Identity);
    }

    [GodotTestMethod]
    public void WhoeverLivesAndLiesLimpIsFoundWhereTheirBonesAre() => WithCamera(camera =>
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """[{ "id": "man", "body": { "radius": 0.3, "height": 1.8 }, "death": { "skeleton": "man" } }]""",
            ["skeletons/all.json"] = """
                [{ "id": "man", "massKilograms": 70, "bones": [
                  { "name": "hips", "radiusMeters": 0.12, "lengthMeters": 0.2, "restPosition": [0, 1, 0] },
                  { "name": "head", "parent": "hips", "radiusMeters": 0.1, "lengthMeters": 0.1, "restPosition": [0, 0.7, 0], "swingRadians": 0.6 } ] }]
                """,
        });
        Life life = setup.Rules.AddLife(new Full());
        setup.Rules.AddMovement(Movement);
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => [life.WithFull()] });
        setup.AddRagdolls();
        setup.Rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        using BepuSolidGround ground = new();
        ground.Add(1, [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)], [0, 1, 2, 0, 2, 3], default, System.Numerics.Quaternion.Identity);
        using IRagdollWorld ragdolls = new BepuRagdollProvider().Create(ground);
        World world = new(schema!, StepsPerSecond, seed: 1, physics: new WorldPhysics(ground, Ragdolls: ragdolls));
        EntityId man = world.Create(entities.Make(new DefinitionId("man"), At(0)));
        world.Step();
        Show(world);
        world.Attach(man, new Fling(0, 2, 0.5f));
        world.Attach(man, new Ragdoll { Condition = "stunned" });
        BonePose[] bones = new BonePose[RagdollMotion.MostBones];
        for (int tick = 0; tick < 200 && !(world.View.TryReadBones(man, bones, out _) && bones[0].Position.Y < 0.3f); tick++)
        {
            Tick();
        }
        BodyPicker picker = new(_host);
        System.Numerics.Vector3 root = bones[0].Position;
        System.Numerics.Vector3 place = world.View.GetPlace(man).Position;

        Assert.IsTrue(world.View.TryGetRagdoll(man, out CurrentRagdoll limp) && !limp.IsHeld);
        Assert.IsTrue(picker.TryPick(camera, camera.UnprojectPosition(new Vector3(root.X, root.Y, root.Z)), null, out EntityId found));
        Assert.AreEqual(man, found);
        Assert.IsFalse(picker.TryPick(camera, camera.UnprojectPosition(new Vector3(place.X, 1.5f, place.Z)), null, out _));
        ScenePicker scene = new(_host);
        Vector3 onRoot = new(root.X, root.Y, root.Z);
        Assert.IsTrue(scene.TryPick(camera, camera.UnprojectPosition(onRoot), [], null, out ScenePick pick));
        Assert.AreEqual(camera.Position.DistanceTo(onRoot), pick.DistanceMeters, 0.5f);
        Assert.IsTrue(_host.TryGetTop(man, out Vector3 top));
        Assert.IsTrue(top.IsEqualApprox(new Vector3(root.X, root.Y + 0.9f, root.Z)), $"{top} over {root}");

        for (int tick = 0; tick < 300 && world.View.IsRagdoll(man); tick++)
        {
            Tick();
        }
        place = world.View.GetPlace(man).Position;
        _made[man].ResetPhysicsInterpolation();
        Assert.IsTrue(picker.TryPick(camera, camera.UnprojectPosition(new Vector3(place.X, 1.5f, place.Z)), null, out _));
    });

    [GodotTestMethod]
    public async Task PointerIsOnAThingWhereItIsDrawnBetweenTwoSteps()
    {
        const float MetersPerTick = 4;
        Camera3D camera = new() { Position = new(0, 0, 100), Far = 1000, PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off };
        _tree.Root.AddChild(camera);
        camera.MakeCurrent();
        EntityId thing = CreateAt(0);
        Node3D rides = Box(new Vector3(0, 0, 0), Vector3.One);
        void Ride() => rides.Position += new Vector3(MetersPerTick, 0, 0);
        _tree.PhysicsFrame += Ride;
        DrawnPicker picker = new();
        List<bool> found = [];
        try
        {
            for (int frame = 0; frame < 200 && found.Count < 5; frame++)
            {
                await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
                Vector3 drawn = rides.GetChild<Node3D>(0).GetGlobalTransformInterpolated().Origin;
                if (drawn.DistanceTo(rides.Position) > MetersPerTick / 4)
                {
                    camera.Position = drawn with { Z = 100 };
                    found.Add(picker.TryPick(camera, camera.UnprojectPosition(drawn), [(thing, rides)], 1000, out _, out _, out _));
                }
            }
        }
        finally
        {
            _tree.PhysicsFrame -= Ride;
            camera.Free();
            rides.Free();
            _boxes.Clear();
        }

        Assert.AreSequenceEqual([true, true, true, true, true], found);
    }

    private void MoveNode(EntityId body, Vector3 position)
    {
        _made[body].Position = position;
        _made[body].ResetPhysicsInterpolation();
    }

    [GodotTestMethod]
    public void PointerIsOnTheNearestBoxThatIsDrawnAsItIsTurnedAndBesideOnlyForSmallOnesAndLosesToWhatItIsOn() => WithCamera(camera =>
    {
        EntityId near = CreateAt(0);
        EntityId far = CreateAt(5);
        EntityId small = CreateAt(9);
        Node3D wide = Box(new Vector3(0, 1, 0), new Vector3(0.2f, 2, 4), yaw: MathF.PI / 4);
        Node3D behind = Box(new Vector3(3, 1, 0), new Vector3(0.2f, 2, 4));
        Node3D tiny = Box(new Vector3(0, 1, 3), new Vector3(0.2f, 0.2f, 0.2f));
        DrawnPicker picker = new();
        Vector2 middle = camera.UnprojectPosition(new Vector3(0, 1, 0));
        (EntityId, Node3D)[] both = [(far, behind), (near, wide)];

        Assert.IsTrue(picker.TryPick(camera, middle, both, 100, out EntityId found, out float away, out bool isBeside));
        Assert.AreEqual(near, found);
        Assert.IsFalse(isBeside);
        Assert.AreEqual(8, away, 0.3f);
        Assert.IsFalse(picker.TryPick(camera, middle, both, 7, out _, out _, out _));
        // Turned by an eighth of a turn, it is entered a metre nearer or farther where it leans to the side.
        Assert.IsTrue(picker.TryPick(camera, camera.UnprojectPosition(new Vector3(0, 1, 1.2f)), [(near, wide)], 100, out _, out away, out _));
        Assert.IsGreaterThan(1, MathF.Abs(away - 8));

        Vector2 beside = camera.UnprojectPosition(new Vector3(0, 1, 3)) + new Vector2(6, 0);
        Assert.IsFalse(picker.TryPick(camera, beside, [(small, tiny)], 100, out _, out _, out _));
        picker.MarginPixels = 12;
        Assert.IsTrue(picker.TryPick(camera, beside, [(small, tiny)], 100, out found, out _, out isBeside));
        Assert.AreEqual(small, found);
        Assert.IsTrue(isBeside);
        Assert.IsFalse(picker.TryPick(camera, beside, [(near, wide)], 100, out _, out _, out _));
        picker.SmallMeters = 0.1f;
        Assert.IsFalse(picker.TryPick(camera, beside, [(small, tiny)], 100, out _, out _, out _));

        // What counts is how large it is drawn, not how large its mesh is.
        picker.SmallMeters = 1.5f;
        MeshInstance3D drawn = tiny.GetChild<MeshInstance3D>(0);
        (drawn.Mesh, drawn.Scale) = (new BoxMesh { Size = Vector3.One * 10 }, Vector3.One * 0.02f);
        Assert.IsTrue(picker.TryPick(camera, beside, [(small, tiny)], 100, out _, out _, out _));
        drawn.Visible = false;
        Assert.IsFalse(picker.TryPick(camera, beside - new Vector2(6, 0), [(small, tiny)], 100, out _, out _, out _));

        for (int pick = 0; pick < 200; pick++)
        {
            picker.TryPick(camera, middle, both, 100, out _, out _, out _);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        picker.TryPick(camera, middle, both, 100, out _, out _, out _);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
    });

    [GodotTestMethod]
    public void AMeshThatComesOrGoesIsNoticedAtOnceAndADeeperOneAfterItsNodeIsForgotten() => WithCamera(camera =>
    {
        EntityId door = CreateAt(0);
        Node3D node = Box(new Vector3(0, 1, 0), Vector3.One);
        Vector2 point = camera.UnprojectPosition(new Vector3(0, 1, 0));
        DrawnPicker picker = new();
        Assert.IsTrue(IsPicked());

        node.GetChild(0).Free();
        Assert.IsFalse(IsPicked());
        Node3D hinge = new();
        node.AddChild(hinge);
        Assert.IsFalse(IsPicked());

        hinge.AddChild(new MeshInstance3D { Mesh = new BoxMesh() });
        picker.Forget(node);
        Assert.IsTrue(IsPicked());

        bool IsPicked() => picker.TryPick(camera, point, [(door, node)], 100, out _, out _, out _);
    });

    [GodotTestMethod]
    public void WhatThePointerIsOnGoesBeforeWhatItIsBesideAndThenTheNearestWithTheGroundBehindIt() => WithCamera(camera =>
    {
        EntityId man = CreateAt(0);
        EntityId door = CreateAt(-30);
        Show(_world);
        Tick();
        Node3D node = Box(new Vector3(3, 1, 0), new Vector3(0.2f, 1, 0.4f));
        (EntityId, Node3D)[] drawn = [(door, node)];
        ScenePicker picker = new(_host);
        Vector2 point = camera.UnprojectPosition(new Vector3(0, 0.9f, 0));

        AssertIs(ScenePickKind.Body, man, 7.6f);
        node.Position = new Vector3(-3, 1, 0);
        AssertIs(ScenePickKind.Drawn, door, 4.9f);

        // Beside the door, which is nearer, and on the body.
        (picker.Bodies.MarginPixels, picker.Drawn.MarginPixels) = (40, 40);
        node.Position = new Vector3(-3, 1, 0.3f);
        AssertIs(ScenePickKind.Body, man, 7.6f);
        // On the door, which is farther, and beside the body.
        MoveNode(man, new Vector3(0, 0, 0.5f));
        node.Position = new Vector3(3, 1, 0);
        AssertIs(ScenePickKind.Drawn, door, 10.9f);
        // Beside both.
        node.Position = new Vector3(-3, 1, 0.3f);
        Assert.IsTrue(picker.TryPick(camera, point, drawn, null, out ScenePick pick));
        Assert.AreEqual((ScenePickKind.Body, true), (pick.Kind, pick.IsBeside));

        AssertIs(ScenePickKind.Ground, default, 80, mayPick: _ => false, things: []);
        picker.Ground = new WallAcross(-5);
        AssertIs(ScenePickKind.Ground, default, 3);
        // In the wall, as a door is.
        node.Position = new Vector3(-4.7f, 1, 0);
        AssertIs(ScenePickKind.Drawn, door, 3.2f);
        Assert.AreEqual(-5, pick.Ground!.Value.Position.X, 0.01f);

        for (int round = 0; round < 200; round++)
        {
            picker.TryPick(camera, point, drawn, null, out _);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        picker.TryPick(camera, point, drawn, null, out _);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);

        void AssertIs(ScenePickKind kind, EntityId who, float meters, Predicate<EntityId>? mayPick = null, (EntityId, Node3D)[]? things = null)
        {
            Assert.IsTrue(picker.TryPick(camera, point, things ?? drawn, mayPick, out pick));
            Assert.AreEqual((kind, who, false), (pick.Kind, pick.Who, pick.IsBeside));
            Assert.AreEqual(meters, pick.DistanceMeters, 0.5f);
            Assert.IsNotNull(pick.Ground);
        }
    });

    [GodotTestMethod]
    public void HowFarABodyIsIsMeasuredToWhereItIsDrawn() => WithCamera(camera =>
    {
        EntityId giant = _world.Create(new NewEntity { Body = new CylinderShape(2, 4), Place = At(0) });
        Show(_world);
        Tick();
        ScenePicker picker = new(_host);
        Vector2 middle = camera.UnprojectPosition(new Vector3(0, 1, 0));

        Assert.IsTrue(picker.TryPick(camera, middle, [], null, out ScenePick pick));
        Assert.AreEqual(6, pick.DistanceMeters, 0.01f);

        // Between two steps the node is not where the world has the body.
        MoveNode(giant, new Vector3(3, 0, 0));
        Assert.IsTrue(picker.TryPick(camera, middle, [], null, out pick));
        Assert.AreEqual(9, pick.DistanceMeters, 0.01f);
    });

    private Node3D Box(Vector3 at, Vector3 size, float yaw = 0)
    {
        Node3D node = new() { Position = at, Rotation = new Vector3(0, yaw, 0) };
        node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size } });
        _tree.Root.AddChild(node);
        _boxes.Add(node);
        return node;
    }

    private readonly List<Node3D> _boxes = [];

    // It stands at X = -8 and looks along +X, so that +Z is on the right.
    private void WithCamera(Action<Camera3D> test)
    {
        Camera3D camera = new()
        {
            Position = new Vector3(-8, 1, 0),
            Rotation = new Vector3(0, -MathF.PI / 2, 0),
            PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off,
        };
        _tree.Root.AddChild(camera);
        camera.MakeCurrent();
        try
        {
            test(camera);
        }
        finally
        {
            foreach (Node3D box in _boxes)
            {
                box.Free();
            }
            _boxes.Clear();
            camera.Free();
        }
    }

    // Stands across the way along X.
    private sealed class WallAcross(float x) : ISolidGround
    {
        public bool SweepSphere(
            System.Numerics.Vector3 start, System.Numerics.Vector3 displacement, float radius, out SolidHit hit)
        {
            hit = new(0, (x - start.X) / displacement.X, -System.Numerics.Vector3.UnitX);
            return hit.Fraction is >= 0 and <= 1;
        }

        public bool TryFindGround(System.Numerics.Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool IsClear(System.Numerics.Vector3 start, System.Numerics.Vector3 target) =>
            !SweepSphere(start, target - start, radius: 0, out _);
    }
}

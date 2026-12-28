// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Presentation.Bodies;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Staging;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Godot.Tests;

public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public void ProjectileIsDrawnOnTheLineOfItsStepAndPointsTheWayItFlies()
    {
        Dictionary<EntityId, Node3D> arrows = [];
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(100)));
        EntityId arrow = world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(30, 0, 60), seconds: 5) });
        _host.Show(world, _ => null, createProjectile: id => arrows[id] = new Node3D { Scale = Vector3.One * 2 });
        _tree.Root.AddChild(_host);
        Tick();
        Tick();

        _host._Process(0);

        Node3D node = arrows[arrow];
        ProjectileChange change = Assert.ContainsSingle(world.ProjectileChanges);
        float share = (node.Position.X - change.PositionBefore.X) / (change.Position.X - change.PositionBefore.X);
        Assert.IsInRange(0f, 1f, share);
        Assert.AreEqual(change.PositionBefore.Z + (share * (change.Position.Z - change.PositionBefore.Z)), node.Position.Z, 1e-4f);
        Assert.IsLessThan(1e-4f, (node.Basis.Z - (2 * new Vector3(30, 0, 60).Normalized())).Length());
    }

    [GodotTestMethod]
    public async Task ProjectileOnACircleTurnsEvenlyBetweenSteps()
    {
        // The clock says how much of the step is drawn in a frame, and near its end there is nothing to see.
        while (Engine.GetPhysicsInterpolationFraction() > 0.9)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(100)));
        _world = world;
        ProjectileCircle circle = new(CreateAt(0), Radius: 2, Height: 1, RadiansPerSecond: 30, Angle: 0);
        world.Create(new NewEntity { Projectile = new Projectile(circle.GetPoint(default), default, seconds: 5) { Circle = circle } });
        Node3D node = new();
        _host.Show(world, _ => null, createProjectile: _ => node);
        _tree.Root.AddChild(_host);
        Tick();
        Tick();
        System.Numerics.Vector3 before = Assert.ContainsSingle(world.ProjectileChanges).Velocity;
        Tick();

        _host._Process(0);

        ProjectileChange change = Assert.ContainsSingle(world.ProjectileChanges);
        float share = System.Numerics.Vector3.Distance(change.PositionBefore, new(node.Position.X, node.Position.Y, node.Position.Z)) / System.Numerics.Vector3.Distance(change.PositionBefore, change.Position);
        Assert.IsLessThan(0.99f, share);
        Vector3 from = new(before.X, before.Y, before.Z), to = new(change.Velocity.X, change.Velocity.Y, change.Velocity.Z);
        Assert.AreEqual(share * from.AngleTo(to), from.AngleTo(node.Basis.Z), 1e-2f);
    }

    [GodotTestMethod]
    public void DrawingAFlyingProjectileAllocatesNothing()
    {
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(100)));
        world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(6, 0, 0), seconds: 5) });
        _host.Show(world, _ => null, createProjectile: _ => new Node3D());
        _tree.Root.AddChild(_host);
        Tick();
        for (int frame = 0; frame < 200; frame++)
        {
            _host._Process(0);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int frame = 0; frame < 100; frame++)
        {
            _host._Process(0);
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [GodotTestMethod]
    public void ProjectileThatHitsInTheStepItWasMadeIsSeenAndEndsAtTheHit()
    {
        Dictionary<EntityId, Node3D> arrows = [];
        List<(ProjectileChange Change, Vector3 Where)> hits = [];
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(3)));
        // It flies 2 m in a step, and the wall is 0.5 m ahead.
        EntityId arrow = world.Create(new NewEntity { Projectile = new Projectile(new(2.5f, 1, 0), new(120, 0, 0), seconds: 5) });
        _host.Show(
            world,
            _ => null,
            createProjectile: id => arrows[id] = new Node3D(),
            onProjectileHit: (change, node) => hits.Add((change, node.Position)));
        _tree.Root.AddChild(_host);
        Tick();

        Assert.HasCount(1, arrows);
        Assert.IsTrue(world.ProjectileChanges[0].Causes.HasFlag(ProjectileChangeCauses.New | ProjectileChangeCauses.Hit | ProjectileChangeCauses.Gone));
        for (int frame = 0; frame < 5; frame++)
        {
            _host._Process(0);
            Assert.IsLessThanOrEqualTo(3 + 1e-4f, arrows[arrow].Position.X);
        }
        Tick();

        (ProjectileChange change, Vector3 where) = Assert.ContainsSingle(hits);
        Assert.AreEqual(3, where.X, 1e-3f);
        Assert.AreEqual(3, change.Position.X, 1e-3f);
        Assert.IsTrue(arrows[arrow].IsQueuedForDeletion());
    }

    [GodotTestMethod]
    public void ProjectileIsInPlaceWhenItAppearsAndOneThatWasNotShownIsNotMadeWhenItIsGone()
    {
        List<Vector3> appeared = [];
        int asked = 0;
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(3)));
        world.Create(new NewEntity { Projectile = new Projectile(new(0.5f, 1, 0), new(60, 0, 0), seconds: 5) });
        EntityId unseen = world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 2), new(120, 0, 0), seconds: 5) });
        _host.ProjectileAppeared += (_, node) => appeared.Add(node.Position);
        _host.Show(world, _ => null, createProjectile: id => id == unseen && asked++ == 0 ? null : new Node3D());
        _tree.Root.AddChild(_host);
        Tick();
        Tick();

        Assert.AreEqual(1, asked);
        Assert.IsTrue(world.ProjectileChanges.Any(change => change.Projectile == unseen && change.Causes.HasFlag(ProjectileChangeCauses.Gone)));
        Assert.AreEqual(0.5f, Assert.ContainsSingle(appeared).X, 1e-3f);
    }

    [GodotTestMethod]
    public void AShotThatTheGameDoesNotShowIsAskedForOnce()
    {
        int asked = 0;
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(100)));
        world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(60, 0, 0), seconds: 5) });
        _host.Show(world, _ => null, createProjectile: _ =>
        {
            asked++;
            return null;
        });
        _tree.Root.AddChild(_host);

        for (int step = 0; step < 5; step++)
        {
            Tick();
        }

        Assert.AreEqual(1, asked);
    }

    [GodotTestMethod]
    public void TheNodeOfAShotThatTheGameFreesIsNotMadeAgain()
    {
        List<Node3D> made = [];
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(100)));
        world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(6, 0, 0), seconds: 5) });
        _host.Show(world, _ => null, createProjectile: _ =>
        {
            made.Add(new Node3D());
            return made[^1];
        });
        _tree.Root.AddChild(_host);
        Tick();
        made[0].Free();
        Tick();
        Tick();

        Assert.ContainsSingle(made);
    }

    [GodotTestMethod]
    public void TheNodeOfAShotThatTheGameTakesIsNotMovedAnyMoreWhileTheShotFliesOn()
    {
        Node3D node = new(), target = new() { Position = new Vector3(50, 0, 0) };
        _tree.Root.AddChild(target);
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(3)));
        EntityId shot = world.Create(new NewEntity { Projectile = new Projectile(new(2, 1, 0), new(60, 0, 0), seconds: 5) { Bounces = new ProjectileBounces(3) } });
        _host.Show(world, _ => null, createProjectile: _ => node, onProjectileHit: (_, hit) =>
        {
            hit.Reparent(target);
            hit.Position = Vector3.Zero;
        });
        _tree.Root.AddChild(_host);
        for (int step = 0; step < 8; step++)
        {
            Tick();
            _host._Process(0);
        }

        Assert.IsTrue(world.Exists(shot));
        Assert.AreSame(target, node.GetParent());
        Assert.AreEqual(Vector3.Zero, node.Position);
        target.Free();
    }

    [GodotTestMethod]
    public void AStepThatThrowsIsToldOnceAndTheGameMayShowAnotherWorldThen()
    {
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new Terrace()));
        world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(6, 0, 0), seconds: 5) });
        List<(World World, Exception Error)> told = [];
        _host.WorldFaulted += (faulted, error) =>
        {
            told.Add((faulted, error));
            Show(_world);
        };
        _host.Show(world, _ => null);
        _tree.Root.AddChild(_host);

        Exception thrown = Assert.Throws<NotSupportedException>(Tick);
        Assert.AreEqual(default, _host.LastTick);
        Tick();

        Assert.AreEqual((world, thrown), Assert.ContainsSingle(told));
        Assert.AreEqual(1, _world.Tick);
        Assert.IsTrue(_host.IsPhysicsProcessing());
    }

    [GodotTestMethod]
    public void ProjectileOfALoadedWorldAppearsWhereItIsAndFliesOnFromThere()
    {
        Dictionary<EntityId, Node3D> arrows = [];
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(100)));
        EntityId arrow = world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(60, 0, 0), seconds: 5) });
        _world = world;
        for (int step = 0; step < 30; step++)
        {
            world.Step();
        }
        World loaded = Load();

        _host.Show(loaded, _ => null, createProjectile: id => arrows[id] = new Node3D());
        _tree.Root.AddChild(_host);

        Node3D node = Assert.ContainsSingle(arrows.Values);
        Assert.AreEqual(30, node.Position.X, 1e-3f);
        Tick();
        _host._Process(0);
        Assert.IsInRange(30f, 31.01f, node.Position.X);
    }

    [GodotTestMethod]
    public void HitHandlerMayShowAnotherWorld()
    {
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(3)));
        world.Create(new NewEntity { Projectile = new Projectile(new(2.5f, 1, 0), new(120, 0, 0), seconds: 5) });
        world.Create(new NewEntity { Projectile = new Projectile(new(2.5f, 1, 1), new(120, 0, 0), seconds: 5) });
        World other = new(_schema, StepsPerSecond, seed: 2);
        int hits = 0;
        _host.Show(
            world,
            _ => null,
            createProjectile: _ => new Node3D(),
            onProjectileHit: (_, _) =>
            {
                hits++;
                _host.Show(other, _ => null, onProjectileHit: (_, _) => hits++);
            });
        _tree.Root.AddChild(_host);
        Tick();
        Tick();

        Assert.AreEqual(1, hits);
        Assert.AreSame(other, _host.World);
    }

    [GodotTestMethod]
    public void ProjectilesOfTheWorldThatAHitHandlerLeavesAreNotToldGoneWhileTheNewOneIsShown()
    {
        World world = new(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(3)));
        world.Create(new NewEntity { Projectile = new Projectile(new(2.5f, 1, 0), new(120, 0, 0), seconds: 5) });
        world.Create(new NewEntity { Projectile = new Projectile(new(2.5f, 1, 1), new(120, 0, 0), seconds: 5) });
        World other = new(_schema, StepsPerSecond, seed: 2);
        int gone = 0;
        _host.ProjectileGone += (_, _) => gone++;
        _host.Show(world, _ => null, createProjectile: _ => new Node3D(), onProjectileHit: (_, _) => _host.Show(other, _ => null));
        _tree.Root.AddChild(_host);

        Tick();
        Tick();

        Assert.AreSame(other, _host.World);
        Assert.AreEqual(0, gone);
    }

    [GodotTestMethod]
    public void BodiesOfTheWorldThatAHitHandlerLeavesAreNotTakenIntoTheNewOne()
    {
        _world = new World(_schema, StepsPerSecond, seed: 1, physics: new(new WallAtX(3)));
        EntityId body = CreateAt(0);
        _world.Step();
        World other = Load();
        _world.Create(new NewEntity { Projectile = new Projectile(new(2.5f, 1, 0), new(120, 0, 0), seconds: 5) });
        Dictionary<EntityId, Node3D> shown = [];
        _host.Show(
            _world,
            _ => null,
            createProjectile: _ => new Node3D(),
            onProjectileHit: (_, _) => _host.Show(other, id => shown[id] = new Node3D()));
        _tree.Root.AddChild(_host);
        Tick();
        _world.PutBodies([new(body, At(7))]);

        Tick();

        Assert.AreSame(other, _host.World);
        Assert.AreEqual(0, shown[body].Position.X, 1e-4f);
    }

    [GodotTestMethod]
    public void AStagedShotIsDrawnFromWhoeverLoosesItToItsTarget()
    {
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "victim": {} }, "steps": [
               { "command": "use", "who": "archer", "ability": "throw", "target": "victim", "outcome": "hit" }, { "wait": 5 }] }]
            """,
            static setup => setup.AddStaging());
        _host.Show(world, _ => null);
        _tree.Root.AddChild(_host);
        StagedProjectiles shots = new(_host, _ => new Node3D());
        _host.AddChild(shots);
        world.Attach(world.Entity, new PlayScene(new("duel")));

        List<Vector3> drawn = [];
        for (int tick = 0; tick < 90; tick++)
        {
            Tick();
            shots._Process(0);
            if (shots.GetChildCount() > 0 && shots.GetChild<Node3D>(0) is { } node && !node.IsQueuedForDeletion())
            {
                drawn.Add(node.Position);
                Assert.IsGreaterThan(0.95f, node.Basis.Z.Z);
            }
        }

        // The clock says how much of the step is drawn, the same all through this frame.
        float left = 1 - (float)Engine.GetPhysicsInterpolationFraction();
        Assert.IsLessThan(1f, drawn[0].Z);
        Assert.AreEqual(7.7f, drawn[^1].Z + (left * (drawn[^1].Z - drawn[^2].Z)), 0.2f);
        Assert.IsInRange(40, 50, drawn.Count);
        Assert.AreEqual(0, drawn.Zip(drawn.Skip(1)).Count(static pair => pair.Second.Z < pair.First.Z));
    }

    // The simulation has the hand elsewhere than the picture.
    [GodotTestMethod]
    public void APropIsDrawnAtTheBoneAndPassesToAnotherWithoutAJump()
    {
        StagedProps props = null!;
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "victim": {}, "ball": { "what": "dart", "on": { "of": "archer", "bone": "hand" } } }, "steps": [
               { "wait": 1 }, { "command": "bring", "who": "ball", "to": { "of": "victim", "bone": "hand" }, "seconds": 0.5, "height": 1 }, { "wait": 1 },
               { "command": "drop", "who": "ball" }, { "wait": 5 }] }]
            """,
            setup => props = setup.AddStaging());
        _host.Show(world, _ => new Node3D());
        _tree.Root.AddChild(_host);
        Transform3D inHand = new(new Basis(Vector3.Up, 1), new Vector3(0.5f, 1.2f, 0));
        SceneProps shown = new(_host, props, _ => new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.1f, 0.1f, 1) } },
            (who, _) => _host.TryGetNode(who, out Node3D? node) ? new Transform3D(Basis.Identity, node.Position) * inHand : null);
        _host.AddChild(shown);
        world.Attach(world.Entity, new PlayScene(new("duel")));

        List<Transform3D> drawn = [];
        for (int tick = 0; tick < 240; tick++)
        {
            Tick();
            shown._Process(0);
            if (shown.GetChildCount() > 0 && shown.GetChild<Node3D>(0) is { Visible: true } node)
            {
                drawn.Add(node.Transform);
                List<StagedPropInWorld> found = [];
                props.Find(world.View, found);
                Assert.IsTrue(found.All(prop => shown.FindDrawnPosition(prop.Id) == node.Position.ToNumerics()));
            }
        }

        Assert.IsLessThan(1e-3f, drawn[10].Origin.DistanceTo(inHand.Origin));
        Assert.IsLessThan(1e-3f, drawn[10].Basis.GetRotationQuaternion().AngleTo(inHand.Basis.GetRotationQuaternion()));
        Assert.IsTrue(drawn.Any(static one => one.Origin.Y > 2.1f));
        Assert.IsTrue(drawn.Any(one => one.Origin.DistanceTo(inHand.Origin + new Vector3(0, 0, 8)) < 1e-3f));
        Assert.IsLessThan(0.5f, drawn.Zip(drawn.Skip(1), static (one, next) => one.Origin.DistanceTo(next.Origin)).Max());
        Assert.AreEqual(0, drawn[^1].Origin.Y, 0.01f);
        Assert.AreEqual(0, drawn[^1].Basis.Z.Y, 0.01f);
    }

    [GodotTestMethod]
    public void APropIsKnownToHangOnAnArmAlsoOnItsWay()
    {
        StagedProps props = null!;
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "victim": {}, "ball": { "what": "dart", "on": { "of": "archer", "bone": "hand_l" } } }, "steps": [
               { "wait": 0.5 }, { "command": "bring", "who": "ball", "to": { "of": "victim", "bone": "hand_r" }, "seconds": 0.5 }, { "wait": 5 }] }]
            """,
            setup => props = setup.AddStaging());
        _host.Show(world, _ => new Node3D());
        _tree.Root.AddChild(_host);
        SceneProps shown = new(_host, props, _ => new Node3D());
        _host.AddChild(shown);
        using PackedScene clips = MakeClips("idle", "walk");
        using BodyModels models = new(DefinePerson(Armed, AddArms), [clips]);
        BodyModel model = models.Create(new("person"), "unarmed")!;
        _host.AddChild(model);
        world.Attach(world.Entity, new PlayScene(new("duel")));

        List<(bool OfArcher, bool OtherOfArcher, bool OfVictim)> hangs = [];
        List<StagedPropInWorld> all = [];
        EntityId archer = default;
        for (int tick = 0; tick < 120; tick++)
        {
            Tick();
            shown._Process(0);
            props.Find(world.View, all);
            if (all is [{ To: { } to } ball])
            {
                archer = archer == default ? to.First.Of : archer;
                EntityId victim = to.First.Of == archer ? default : to.First.Of;
                (bool, bool, bool) now = (shown.HangsOn(ball.Id, archer, model, BodySide.Left), shown.HangsOn(ball.Id, archer, model, BodySide.Right), shown.HangsOn(ball.Id, victim, model, BodySide.Right));
                if (hangs.Count == 0 || hangs[^1] != now)
                {
                    hangs.Add(now);
                }
            }
        }

        Assert.AreSequenceEqual([(true, false, false), (true, false, true), (false, false, true)], hangs);
    }

    [GodotTestMethod]
    public async Task APropIsLookedAtWhereItIsDrawn()
    {
        StagedProps props = null!;
        World world = MakeScene(
            """[{ "id": "duel", "roles": { "archer": {}, "victim": {}, "ball": { "what": "dart", "on": "victim" } }, "steps": [{ "wait": 60 }] }]""",
            setup => props = setup.AddStaging());
        world.Attach(world.Entity, new PlayScene(new("duel")));
        world.Step();
        Assert.IsTrue(world.View.TryFind(new("archer"), out EntityId archer));
        List<StagedPropInWorld> all = [];
        props.Find(world.View, all);
        using PackedScene clips = MakeClips("idle", "walk");
        using BodyModels models = new(DefinePerson("""{ "gaze": { "head": "head" } }""", static bones => bones.SetBoneRest(bones.AddBone("head"), new Transform3D(Basis.Identity, new Vector3(0, 1.6f, 0)))),
            [clips], _host, new Reader { Gaze = new(new BodyTarget(all.Single().Id)) });
        _host.Show(world, id =>
        {
            BodyModel model = models.Create(new("person"), "unarmed", id)!;
            model.IsSeen = true;
            return model;
        });
        _tree.Root.AddChild(_host);
        SceneProps shown = new(_host, props, _ => new Node3D());
        _host.AddChild(shown);
        await WaitForTicksAsync(20);
        Assert.IsTrue(_host.TryGetNode(archer, out Node3D? node));
        Assert.IsFalse(IsTurned());

        models.Props = shown;
        await WaitForTicksAsync(20);
        Assert.IsTrue(IsTurned());

        bool IsTurned() => ((BodyModel)node).Skeleton!.GetChildren().Any(static child => child is BoneLayers);
    }

    [GodotTestMethod]
    public async Task ALampOfASceneIsLitWhereThePropIsDrawnAndTheFirstOneIsPrepared()
    {
        StagedProps props = null!;
        LevelScenes scenes = null!;
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "victim": {}, "ball": { "what": "dart", "on": "victim" } }, "steps": [
               { "lamp": { "name": "glow", "at": "ball", "color": "#ff0000", "strength": 3, "range": 7, "castsShadows": true } }, { "wait": 60 }] }]
            """,
            setup => props = setup.AddStaging(), take: made => scenes = made);
        _host.Show(world, _ => new Node3D());
        _tree.Root.AddChild(_host);
        using PackedScene clips = MakeClips("idle", "walk");
        SceneProps shown = new(_host, props, _ => new Node3D());
        using BodyModels models = new(DefinePerson(Armed, AddArms), [clips], _host) { Props = shown };
        SceneLamps lamps = new(_host, new ScenesView(scenes, static (_, _) => null), models);
        Camera3D camera = new() { Position = new(0, 50, 0) };
        _host.AddChild(camera);
        _host.AddChild(shown);
        _host.AddChild(lamps);
        camera.MakeCurrent();
        lamps._Process(0);
        Assert.AreSequenceEqual([false, true], Lit().Select(static one => one.ShadowEnabled));

        world.Attach(world.Entity, new PlayScene(new("duel")));
        await WaitForTicksAsync(20);

        OmniLight3D light = Lit().Single();
        Assert.AreEqual((3f, 7f, true, Colors.Red), (light.LightEnergy, light.OmniRange, light.ShadowEnabled, light.LightColor));
        Assert.IsLessThan(1e-3f, light.GlobalPosition.DistanceTo(shown.GetChild<Node3D>(0).GlobalPosition));

        IEnumerable<OmniLight3D> Lit() => lamps.GetChildren().Cast<OmniLight3D>().Where(static one => one.Visible);
    }

    // Let go 0.3 m above the ground, from a hand that holds it otherwise than the simulation knows.
    [GodotTestMethod]
    public void APropThatFallsAsABodyLeavesTheHandWithoutAJumpAndLiesFlat()
    {
        StagedProps props = null!;
        using BepuSolidGround ground = new();
        ground.Add(1, [new(-50, 0, -50), new(50, 0, -50), new(50, 0, 50), new(-50, 0, 50)], [0, 2, 1, 0, 3, 2], System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity);
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "blade": { "what": "blade", "at": [0, 0.3, 0] } }, "steps": [
               { "command": "bring", "who": "blade", "to": { "of": "archer", "bone": "hand" } }, { "wait": 0.5 }, { "command": "bring", "who": "blade", "to": [0, 0.3, 0] },
               { "command": "drop", "who": "blade" }, { "wait": 9 }] }]
            """,
            setup => props = setup.AddStaging(),
            ground);
        _host.Show(world, _ => new Node3D());
        _tree.Root.AddChild(_host);
        Transform3D inHand = new(new Basis(Vector3.Up, 1) * new Basis(Vector3.Right, -0.5f), new Vector3(0, 0.3f, 0.1f));
        SceneProps shown = new(_host, props, _ => new Node3D(), (who, _) => _host.TryGetNode(who, out Node3D? node) ? new Transform3D(Basis.Identity, node.Position) * inHand : null);
        _host.AddChild(shown);
        world.Attach(world.Entity, new PlayScene(new("duel")));

        List<Transform3D> drawn = [];
        List<StagedPropInWorld> found = [];
        long? struck = null;
        world.Events.Listen<PropBounced>(_ => struck ??= world.Tick);
        float apartAtStrike = float.NaN;
        for (int tick = 0; tick < 480; tick++)
        {
            Tick();
            shown._Process(0);
            if (shown.GetChildCount() > 0 && shown.GetChild<Node3D>(0) is { Visible: true } node)
            {
                drawn.Add(node.Transform);
                props.Find(world.View, found);
                if (struck is not null && float.IsNaN(apartAtStrike) && Assert.ContainsSingle(found).Tumble is { } tumble)
                {
                    apartAtStrike = Math.Min(node.Quaternion.AngleTo(tumble.Orientation.ToGodot()), node.Quaternion.AngleTo(tumble.OrientationBefore.ToGodot()));
                }
            }
        }

        Assert.IsLessThan(0.15f, drawn.Zip(drawn.Skip(1), static (one, next) => one.Origin.DistanceTo(next.Origin)).Max());
        Assert.IsLessThan(0.25f, drawn.Zip(drawn.Skip(1), static (one, next) => one.Basis.GetRotationQuaternion().AngleTo(next.Basis.GetRotationQuaternion())).Max());
        Assert.IsLessThan(0.1f, apartAtStrike);
        Assert.AreEqual(0.02f, drawn[^1].Origin.Y, 0.02f);
        Assert.AreEqual(0, drawn[^1].Basis.Z.Y, 0.03f);
    }

    // It hangs in the air as it came there, also once whoever let it fly has gone elsewhere.
    [GodotTestMethod]
    public void AShotThatIsDroppedInTheAirFallsAsItWasDrawnThere()
    {
        StagedProps props = null!;
        using BepuSolidGround ground = new();
        ground.Add(1, [new(-50, 0, -50), new(50, 0, -50), new(50, 0, 50), new(-50, 0, 50)], [0, 2, 1, 0, 3, 2], System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity);
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "bolt": { "what": "bolt", "on": "archer" } }, "steps": [
               { "wait": 0.2 }, { "command": "bring", "who": "bolt", "to": [4, 2, 0], "seconds": 0.5, "height": 0.5 }, { "wait": 2 }, { "command": "drop", "who": "bolt", "turnRate": 0 }, { "wait": 3 }] }]
            """,
            setup => props = setup.AddStaging(),
            ground);
        _host.Show(world, _ => new Node3D());
        _tree.Root.AddChild(_host);
        SceneProps shown = new(_host, props, _ => new Node3D());
        _host.AddChild(shown);
        world.Attach(world.Entity, new PlayScene(new("duel")));

        List<StagedPropInWorld> found = [];
        List<Quaternion> drawn = [];
        for (int tick = 0; tick < 240 && (found.Count == 0 || found[0].Tumble is null); tick++)
        {
            if (tick == 80 && world.View.TryFind(new("archer"), out EntityId archer))
            {
                world.PutBodies([new(archer, new(new System.Numerics.Vector3(0, 0, 6)))]);
            }
            Tick();
            shown._Process(0);
            props.Find(world.View, found);
            if (found.Count > 0)
            {
                drawn.Add(shown.GetChild<Node3D>(0).Quaternion);
            }
        }

        Assert.IsGreaterThan(0.9f, (drawn[^1] * Vector3.Back).X);
        Assert.IsLessThan(0.01f, drawn[^30..].Max(turn => turn.AngleTo(found[0].Tumble!.Value.OrientationBefore.ToGodot())));
    }

    // The archer holds it in a bone of a model that is drawn at twice its size.
    [GodotTestMethod]
    public void AWeaponLeavesTheHandAsItWasHeldThereAndComesBackToIt()
    {
        StagedProps props = null!;
        World world = MakeScene(
            """
            [{ "id": "duel", "roles": { "archer": {}, "victim": {}, "sword": { "standsFor": "main", "of": "archer" } }, "steps": [
               { "wait": 0.5 }, { "command": "bring", "who": "sword", "to": { "of": "victim", "bone": "hand" }, "seconds": 0.5 }, { "wait": 1 },
               { "command": "bring", "who": "sword", "to": "archer", "seconds": 0.5 }, { "wait": 5 }] }]
            """,
            setup => props = setup.AddStaging());
        _host.Show(world, _ => new Node3D());
        _tree.Root.AddChild(_host);
        Transform3D inHand = new(new Basis(Vector3.Up, 1).Scaled(Vector3.One * 2), new Vector3(0.5f, 1.2f, 0));
        SceneProps shown = new(_host, props, what => what.Value == "sword" ? new Node3D() : null,
            (who, bone) => bone is "hand" or "grip" && _host.TryGetNode(who, out Node3D? node) ? new Transform3D(Basis.Identity, node.Position) * inHand : null,
            static (_, marks) => marks.Any(static mark => mark.Value == "blade") ? "grip" : null);
        _host.AddChild(shown);
        world.Attach(world.Entity, new PlayScene(new("duel")));

        List<Transform3D> drawn = [];
        for (int tick = 0; tick < 240; tick++)
        {
            Tick();
            shown._Process(0);
            if (shown.GetChildCount() > 0 && shown.GetChild<Node3D>(0) is { Visible: true } node)
            {
                drawn.Add(node.Transform);
            }
        }

        Assert.IsLessThan(0.3f, drawn[0].Origin.DistanceTo(inHand.Origin));
        Assert.IsLessThan(1e-3f, drawn[0].Basis.GetRotationQuaternion().AngleTo(inHand.Basis.GetRotationQuaternion()));
        Assert.IsTrue(drawn.All(static one => Mathf.IsEqualApprox(one.Basis.Scale.X, 2)));
        Assert.IsTrue(drawn.Any(one => one.Origin.DistanceTo(inHand.Origin + new Vector3(0, 0, 8)) < 1e-3f));
        Assert.IsLessThan(0.3f, drawn[^1].Origin.DistanceTo(inHand.Origin));
        Assert.AreEqual(0, shown.GetChildren().Count(static one => !one.IsQueuedForDeletion()));
    }

    // An archer and somebody 8 m ahead of them.
    private static World MakeScene(string scenes, Action<GameSetup> addStaging, ISolidGround? ground = null, Action<LevelScenes>? take = null)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """
                [{ "id": "man", "body": { "radius": 0.3, "height": 1.8 } }, { "id": "dart", "projectile": { "speed": 10, "seconds": 3 } }, { "id": "bolt", "projectile": { "speed": 10, "seconds": 3 }, "falls": { "size": [0.1, 0.04, 1] } }, { "id": "blade", "falls": { "size": [0.16, 0.04, 1.1], "center": [0, 0, 0.35] } },
                { "id": "sword", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 } },
                { "id": "bowman", "body": { "radius": 0.3, "height": 1.8 }, "equipment": "hands", "holds": [{ "item": "sword", "worn": true }] }]
                """,
            ["equipment/all.json"] = """[{ "id": "hands", "slots": { "main": "hand" } }]""",
            ["levels/cave.json"] = """[{ "id": "archer", "what": "bowman", "at": [0, 0, 0] }, { "id": "victim", "what": "man", "at": [0, 0, 8] }]""",
            ["abilities/all.json"] = """[{ "id": "throw", "targets": "self", "do": [{ "shoot": { "what": "dart" } }], "onHit": [{ "strike": { "harm": [{ "least": 1 }] } }] }]""",
            ["scenes/all.json"] = scenes,
        });
        Life life = setup.Rules.AddLife(new Full());
        setup.Rules.AddMovement(Movement);
        ActorOrders orders = setup.Rules.AddOrders(new OrderOptions { Line = Line });
        setup.Rules.AddProjectiles(new ProjectileOptions());
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = definition => definition.Body is null ? [] : [life.WithFull()] });
        setup.Rules.AddItems(new ItemOptions());
        setup.AddEquipment(entities);
        Levels levels = setup.AddLevels(entities);
        setup.AddAbilities(new AbilityOptions { Life = life, Orders = orders, Entities = entities, Actions = new StackId("actions") { IsLine = true }, GetSpeed = static (_, _) => 3 });
        addStaging(setup);
        LevelScenes made = setup.AddScenes(new SceneOptions { Levels = levels });
        take?.Invoke(made);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        World world = new(schema, StepsPerSecond, seed: 1, physics: new(ground));
        levels.Create(world, "cave");
        return world;
    }

    // Stops what crosses it at the given X.
    private sealed class WallAtX(float x) : ISolidGround
    {
        public bool SweepSphere(
            System.Numerics.Vector3 start, System.Numerics.Vector3 displacement, float radius, out SolidHit hit)
        {
            float fraction = (x - start.X) / displacement.X;
            hit = new(0, fraction, -System.Numerics.Vector3.UnitX);
            return displacement.X > 0 && fraction is >= 0 and <= 1;
        }

        public bool TryFindGround(System.Numerics.Vector3 point, float reach, out GroundHit ground)
        {
            ground = default;
            return false;
        }

        public bool IsClear(System.Numerics.Vector3 start, System.Numerics.Vector3 target) => true;
    }
}

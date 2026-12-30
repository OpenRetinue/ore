// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Ragdolls;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Tests.Ragdolls;

// The living who are limp.
public sealed partial class RagdollFallTests
{
    private static readonly Ragdoll Limply = new() { Condition = "stunned" };
    private static readonly Ragdoll Fighting = Limply with { Bone = "neck", Strength = Formula.FromNumber(1) };

    [TestMethod]
    [DataRow("man", null, 1)]
    [DataRow("clerk", "neck", 1.8f)]
    public void WhoeverIsHeldHangsFromABoneAndIsMovedAsIfTheyWereStiff(string kind, string? bone, float height)
    {
        World world = CreateHeld(kind, Limply with { Bone = bone }, out EntityId body);
        World stiff = CreateHeld(kind, null, out _);
        int held = bone is null ? 0 : 2;
        float farthest = 0;
        for (int step = 0; step < 3 * TicksPerSecond; step++)
        {
            if (step == 2 * TicksPerSecond)
            {
                world.Request(_schema.Movement!.MoveLifted, new MoveLifted(body, new NavigationPlace(new Vector3(0, 0, 8))));
                stiff.Request(_schema.Movement!.MoveLifted, new MoveLifted(body, new NavigationPlace(new Vector3(0, 0, 8))));
            }
            world.Step();
            stiff.Step();
            Assert.AreEqual(stiff.View.GetPlace(body), world.View.GetPlace(body));
            Vector3 place = world.View.GetPlace(body).Position;
            BonePose[] bones = BonesOf(world, body);
            Assert.AreEqual(0, Vector3.Distance(place + new Vector3(0, height, 0), bones[held].Position), 0.1f, $"step {step}");
            farthest = MathF.Max(farthest, bones[held].Position.Z - EndOf(bones[3]).Z);
        }

        Assert.IsTrue(world.View.TryGetRagdoll(body, out CurrentRagdoll ragdoll) && ragdoll is { IsHeld: true, HasBones: true });
        Assert.IsGreaterThan(0.2f, farthest, "the leg trails behind");
    }

    [TestMethod]
    public void WhoeverIsThrownComesDownAsIfTheyWereStiffFallsOnAndStandsUpAlsoOverASave()
    {
        World world = CreateHeld("man", Limply, out EntityId body);
        World stiff = CreateHeld("man", null, out _);
        List<object> told = [];
        world.Events.Listen<RagdollEnded>(ended => told.Add(ended.Event));
        Run(world, TicksPerSecond);
        Run(stiff, TicksPerSecond);
        world.Attach(body, new Walk(new NavigationPlace(new Vector3(-8, 0, 0)), speed: 3));
        Push push = new(new NavigationPlace(new Vector3(0, 0, -1)), 5, 5, 0.5f);
        world.Attach(body, push);
        stiff.Attach(body, push);
        world.Step();
        stiff.Step();
        while (stiff.View.TryGetJump(body, out _))
        {
            Assert.AreEqual(stiff.View.GetPlace(body), world.View.GetPlace(body));
            world.Step();
            stiff.Step();
        }
        Assert.IsTrue(world.View.TryGetRagdoll(body, out CurrentRagdoll ragdoll) && !ragdoll.IsHeld);
        Vector3 landed = stiff.View.GetPlace(body).Position;
        Run(world, 2);
        World loaded = World.Load(_schema, Save(world), navigator: new DotRecastNavigator(Floor), physics: Physics());
        int steps = 0;
        for (; world.View.TryGetRagdoll(body, out _); steps++)
        {
            Assert.IsLessThan(3 * TicksPerSecond, steps);
            Assert.AreEqual(world.View.GetPlace(body), loaded.View.GetPlace(body));
            Assert.AreSequenceEqual(BonesOf(world, body), BonesOf(loaded, body));
            world.Step();
            loaded.Step();
        }

        CollectionAssert.AreEqual(Save(world), Save(loaded), "in the step in which they stand up");
        Assert.IsGreaterThan(TicksPerSecond / 2, steps);
        Assert.IsFalse(world.View.IsRagdoll(body) || loaded.View.IsRagdoll(body));
        Vector3 stands = world.View.GetPlace(body).Position;
        Assert.AreEqual(0, stands.Y, 0.06f);
        Assert.IsGreaterThan(landed.Z + 0.3f, stands.Z, "the throw went on");
        world.Events.Deliver();
        Assert.AreSequenceEqual([new RagdollEnded(body)], told);
        Run(world, TicksPerSecond);
        Assert.IsLessThan(stands.X - 1, world.View.GetPlace(body).Position.X, "they walk again");
    }

    [TestMethod]
    [DataRow("man", true)]
    [DataRow("man", false)]
    [DataRow("clerk", true)]
    public void WhoeverDiesMeanwhileFallsOnWithTheSameBonesIfTheirKindFalls(string kind, bool isHeld)
    {
        World world = CreateHeld(kind, Limply, out EntityId body);
        Run(world, TicksPerSecond);
        if (!isHeld)
        {
            world.Attach(body, new LetFall());
            while (!(world.View.TryGetRagdoll(body, out CurrentRagdoll ragdoll) && !ragdoll.IsHeld))
            {
                world.Step();
            }
        }
        BonePose[] before = BonesOf(world, body);
        world.Request(_life.Kill, new Kill(body));
        world.Step();

        Assert.IsFalse(world.View.TryGetRagdoll(body, out _));
        Assert.AreEqual(kind == "man", world.View.IsRagdoll(body));
        if (kind == "man")
        {
            BonePose[] after = BonesOf(world, body);
            for (int bone = 0; bone < before.Length; bone++)
            {
                Assert.AreEqual(0, Vector3.Distance(before[bone].Position, after[bone].Position), 0.5f);
            }
        }
        Run(world, 6 * TicksPerSecond);
        Assert.AreEqual(kind == "man", world.View.Has(body, _falls.Fallen));
        Assert.AreEqual(0, world.View.GetPlace(body).Position.Y, 0.06f);
    }

    [TestMethod]
    public void WhoeverIsKnockedDownStandsUpAfterTheMostTimeOrOnceSomethingEndsIt()
    {
        World world = Create();
        EntityId[] bodies = [.. Enumerable.Range(0, 3).Select(index => world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(4 * index, 0, 0)))))];
        world.Step();
        foreach (EntityId body in bodies)
        {
            world.Attach(body, new Fling(0, 2, 0.5f));
            world.End(world.Attach(body, Limply with { SettleSeconds = 0.4f }));
        }
        Run(world, (TicksPerSecond / 2) + 5);
        Assert.IsTrue(bodies.All(world.View.IsRagdoll));

        Assert.IsTrue(world.View.TryGetRagdoll(bodies[1], out CurrentRagdoll second));
        world.End(second.Rule);
        world.Leave(bodies[2]);
        Run(world, 2);
        Assert.AreSequenceEqual([true, false, false], bodies.Select(world.View.IsRagdoll));
        Run(world, TicksPerSecond / 2);
        Assert.IsFalse(world.View.IsRagdoll(bodies[0]));
    }

    // They look along +Z. Whoever has no bones is stiff, and gets up after the same time.
    [TestMethod]
    [DataRow("man", true, 1)]
    [DataRow("man", false, 1)]
    [DataRow("man", true, 3)]
    [DataRow("man", false, 3)]
    [DataRow("ghost", true, 3)]
    public void WhoeverIsKnockedDownLiesAsTheBlowCameAndGetsUpOnTime(string kind, bool isFromTheFront, float meters)
    {
        World world = Create();
        EntityId body = world.Create(_entities.Make(new DefinitionId(kind), new NavigationPlace(Vector3.Zero)));
        world.Step();
        float direction = isFromTheFront ? MathF.PI : 0;
        world.Attach(body, new Fling(direction, meters, 0.4f));
        world.Attach(body, new Limp("stunned", null, 3) { Away = new(direction, meters, 0.4f), EndsAfterSeconds = 2 });
        Run(world, 10);
        world = World.Load(_schema, Save(world), physics: Physics());
        Run(world, (2 * TicksPerSecond) - 11);
        if (kind == "man")
        {
            Vector3 ahead = Vector3.Transform(Vector3.UnitZ, BonesOf(world, body)[1].Orientation);
            Assert.AreEqual(isFromTheFront ? 1 : -1, ahead.Y, 0.3f);
        }
        Assert.IsTrue(world.View.TryGetRagdoll(body, out _));
        Run(world, 2);

        Assert.IsFalse(world.View.TryGetRagdoll(body, out _));
        Assert.AreEqual(isFromTheFront ? -meters : meters, world.View.GetPlace(body).Position.Z, 1);
    }

    [TestMethod]
    [DataRow(2, 0.4f)]
    [DataRow(2, 0.8f)]
    [DataRow(3.5f, 0.4f)]
    public void WhoeverIsKnockedDownIsOffTheirFeetAtOnceAndOnTheGroundOnTime(float meters, float seconds)
    {
        World world = Create();
        EntityId body = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(Vector3.Zero)));
        world.Step();
        world.Attach(body, new Fling(MathF.PI, meters, seconds));
        world.Attach(body, new Limp("stunned", null, 3) { Away = new(MathF.PI, meters, seconds), EndsAfterSeconds = 3 });
        world.Step();
        Assert.IsLessThan(0.02f, MathF.Abs(world.View.GetPlace(body).Position.Z), "nothing moves them before the bones do");
        int steps = 0;
        for (; BonesOf(world, body)[0].Position.Y > 0.25f; steps++)
        {
            Assert.IsLessThan(2 * TicksPerSecond, steps);
            world.Step();
        }

        Assert.AreEqual(seconds, steps / (float)TicksPerSecond, 0.1f);
    }

    [TestMethod]
    public void OneForWhomThereIsNoRoomIsHeldStiffAndTheDeadTakeNoPlaceOfTheLiving()
    {
        World world = Create();
        List<EntityId> men = [];
        for (int one = 0; one < 34; one++)
        {
            men.Add(world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(((one % 8) * 2) - 8, 0, ((one / 8) * 2) - 5)))));
        }
        world.Step();
        foreach (EntityId man in men.Take(33))
        {
            world.Attach(man, new Lift { Height = 2, Seconds = 1 });
            world.Attach(man, Limply);
        }
        world.Request(_life.Kill, new Kill(men[33]));
        Run(world, 5);

        Assert.AreEqual(32, men.Take(33).Count(world.View.IsRagdoll));
        Assert.IsFalse(world.View.IsRagdoll(men[33]));
        EntityId stiff = men.Take(33).Single(man => !world.View.IsRagdoll(man));
        Assert.IsTrue(world.View.TryGetRagdoll(stiff, out CurrentRagdoll ragdoll) && ragdoll is { IsHeld: true, HasBones: false });
        Run(world, 2 * TicksPerSecond);
        Assert.IsFalse(world.View.TryGetRagdoll(stiff, out _));
    }

    [TestMethod]
    public void AWorldWithoutRagdollsWarnsAlsoIfNobodyFallsWhoDies()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """[{ "id": "clerk", "death": { "skeleton": "man" } }]""",
            ["skeletons/all.json"] = $$"""[{ "id": "man", "massKilograms": 70, "bones": {{Bones}} }]""",
        });
        setup.AddEntities(new EntityOptions());
        setup.AddRagdolls();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out var problems), string.Join('\n', problems));
        List<string> warnings = [];
        World world = new(schema, TicksPerSecond, seed: 1, new Warnings(warnings));
        world.Step();

        Assert.Contains("nobody hangs limp", Assert.ContainsSingle(warnings));
    }

    [TestMethod]
    public void WhoeverFightsALiftMovesUntilItEndsAndIsMovedAsIfTheyWereLimpAlsoOverASave()
    {
        World world = CreateHeld("man", Fighting, out EntityId body);
        World limp = CreateHeld("man", Limply with { Bone = "neck" }, out _);
        EntityId other = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(6, 0, 0))));
        world.Attach(other, Fighting);
        world.Attach(other, new Lift { Height = 2 });
        Run(world, TicksPerSecond);
        Run(limp, TicksPerSecond);
        float apart = 0;
        for (int step = 0; step < 3 * TicksPerSecond; step++)
        {
            world.Step();
            limp.Step();
            Assert.AreEqual(limp.View.GetPlace(body), world.View.GetPlace(body));
            BonePose[] bones = BonesOf(world, body);
            Assert.AreEqual(0, Vector3.Distance(BonesOf(limp, body)[2].Position, bones[2].Position), 0.1f, $"step {step}");
            apart = MathF.Max(apart, Quaternion.Dot(bones[3].Orientation, BonesOf(world, other)[3].Orientation) is var alike ? 1 - MathF.Abs(alike) : 0);
        }
        Assert.IsGreaterThan(3 * SwingOf(limp, body), SwingOf(world, body));
        Assert.IsGreaterThan(0.02f, apart, "no two fight alike");

        World loaded = World.Load(_schema, Save(world), navigator: new DotRecastNavigator(Floor), physics: Physics());
        for (int step = 0; step < 6 * TicksPerSecond; step++)
        {
            if (step == TicksPerSecond)
            {
                Push push = new(new NavigationPlace(new Vector3(0, 0, -1)), 5, 5, 0.5f);
                world.Attach(body, push);
                loaded.Attach(body, push);
            }
            world.Step();
            loaded.Step();
            Assert.AreSequenceEqual(BonesOf(world, other), BonesOf(loaded, other), $"step {step}");
        }
        CollectionAssert.AreEqual(Save(world), Save(loaded));
        Assert.IsFalse(world.View.IsRagdoll(body), "they lay still and stood up");
    }

    // Arms and legs that hang down at rest, each with a joint that bends one way in the middle. The neck is held.
    [TestMethod]
    public void WhoeverFightsBendsKneesAndElbowsTheirOwnWayAndReachesTheGripWithTheHands()
    {
        Quaternion down = new(0, 0, 1, 0);
        List<RagdollBone> bones =
        [
            new(-1, 0.12f, 0.5f, new(0, 1, 0), Quaternion.Identity, 5, 0, 0, 0),
            new(0, 0.05f, 0.1f, new(0, 0.5f, 0), Quaternion.Identity, 1, 0.5f, -0.4f, 0.4f),
        ];
        foreach (float side in (float[])[1, -1])
        {
            bones.Add(new(0, 0.045f, 0.28f, new(side * 0.18f, 0.45f, 0), down, 0.5f, 1.8f, -1, 1));
            bones.Add(new(bones.Count - 1, 0.04f, 0.3f, new(0, 0.28f, 0), Quaternion.Identity, 0.3f, 0.3f, 0, 0, Vector3.UnitX, 0, 2.3f));
            bones.Add(new(0, 0.08f, 0.45f, new(side * 0.1f, 0, 0), down, 1.5f, 1.5f, -0.6f, 0.6f));
            bones.Add(new(bones.Count - 1, 0.06f, 0.45f, new(0, 0.45f, 0), Quaternion.Identity, 1, 0.1f, 0, 0, -Vector3.UnitX, 0, 2.3f));
        }
        RagdollSkeleton skeleton = new([.. bones], 75);
        Struggle struggle = new(skeleton);
        BonePose[] poses = new BonePose[bones.Count];
        skeleton.ReadRest(poses);
        JointDrive[] drives = new JointDrive[RagdollMotion.MostBones];
        float farthest = 0;
        float most = 0;
        for (int step = 0; step < 5 * TicksPerSecond; step++)
        {
            struggle.Read(1, step / (double)TicksPerSecond, 1, poses, 1, drives);
            foreach (int joint in (int[])[3, 5, 7, 9])
            {
                Vector3 along = Vector3.Transform(Vector3.UnitY, drives[joint].Turn);
                float bend = MathF.Atan2(along.Z * bones[joint].BendAxis!.Value.X, along.Y);
                Assert.IsTrue(bend is > -0.01f and < 2.3f && MathF.Abs(along.X) < 0.31f, $"joint {joint}, step {step}: {along}");
                most = MathF.Max(most, bend);
            }
            // Each limb goes where it wants to, while the trunk keeps still.
            foreach (int upper in (int[])[2, 6])
            {
                Quaternion turn = drives[upper].Turn;
                poses[upper] = poses[upper] with { Orientation = turn };
                Vector3 elbow = poses[upper].Position + Vector3.Transform(new Vector3(0, 0.28f, 0), turn);
                poses[upper + 1] = new(elbow, turn * drives[upper + 1].Turn);
                // One hand beats about for the first half second.
                if (step is >= 17 and < 20)
                {
                    farthest = MathF.Max(farthest, Vector3.Distance(poses[1].Position, elbow + Vector3.Transform(new Vector3(0, 0.3f, 0), poses[upper + 1].Orientation)));
                }
            }
        }

        Assert.IsGreaterThan(1, most);
        Assert.IsLessThan(0.3f, farthest);
    }

    [TestMethod]
    public void WhoeverDiesWhileTheyFightLiesStill()
    {
        World world = CreateHeld("man", Fighting, out EntityId body);
        Run(world, 2 * TicksPerSecond);
        world.Request(_life.Kill, new Kill(body));
        Run(world, 6 * TicksPerSecond);

        Assert.IsTrue(world.View.Has(body, _falls.Fallen));
        Assert.AreEqual(0, world.View.GetPlace(body).Position.Y, 0.06f);
    }

    // The first is the status of docs/content/movement.md. The second has no strength left for its last two seconds.
    [TestMethod]
    [DataRow("choked")]
    [DataRow("spent")]
    public void WhoeverIsHeldByTheThroatTiresAsTheStatusEndsAlsoOverASave(string status)
    {
        World world = Create();
        EntityId[] bodies = [.. Enumerable.Range(0, 4).Select(index => world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(4 * index, 0, 0)))))];
        world.Step();
        foreach (EntityId body in bodies)
        {
            world.Attach(body, new ActiveStatus(new(_statuses[new DefinitionId(status)])));
        }
        Run(world, TicksPerSecond / 2);
        float first = SwingOf(world, bodies);
        Assert.IsGreaterThan(4, first, "nobody begins with a pause");
        Run(world, 25);
        World loaded = World.Load(_schema, Save(world), physics: Physics());
        for (int step = 0; step < 15; step++)
        {
            world.Step();
            loaded.Step();
            foreach (EntityId body in bodies)
            {
                Assert.AreSequenceEqual(BonesOf(world, body), BonesOf(loaded, body), $"step {step}");
            }
        }

        float last = SwingOf(world, bodies);
        Assert.IsGreaterThan(2 * last, first);
        Run(world, 6 * TicksPerSecond);
        Assert.IsFalse(bodies.Any(world.View.IsRagdoll));
    }

    [TestMethod]
    [DataRow("1.5", "from 0 to 1")]
    [DataRow("user.status_seconds(choked)", "without a role")]
    public void AStrengthThatCannotBeReadIsAFault(string strength, string message)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """[{ "id": "man" }]""",
            ["statuses/all.json"] = $$"""[{ "id": "choked", "gives": { "limp": { "rule": "ore:ragdoll", "condition": "stunned", "strength": "{{strength}}" } } }]""",
        });
        setup.Facts.AddRole("user");
        setup.AddEntities(new EntityOptions());
        setup.AddRagdolls();
        setup.Rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        setup.AddStatuses();

        Assert.IsFalse(setup.TryBuild(out _, out var problems));
        Assert.Contains(message, Assert.ContainsSingle(problems).ToString());
    }

    [TestMethod]
    public void WhoeverLiesOnTheGroundAlreadyIsKnockedDownWithoutAHeight()
    {
        World world = Create();
        EntityId snake = world.Create(_entities.Make(new DefinitionId("snake"), new NavigationPlace(Vector3.Zero)));
        world.Step();
        world.Attach(snake, new Limp("stunned", null, SettleSeconds: 5) { Away = new(Direction: 0, Meters: 1, Seconds: 0.01f) { Height = 0 }, EndsAfterSeconds = 2 });

        Run(world, TicksPerSecond);

        Assert.IsTrue(world.View.TryGetRagdoll(snake, out CurrentRagdoll ragdoll) && ragdoll.HasBones);
        Assert.IsLessThan(3, Vector3.Distance(Vector3.Zero, BonesOf(world, snake)[0].Position));
    }

    // How far a leg of each turns within a second, in radians.
    private static float SwingOf(World world, params EntityId[] bodies)
    {
        float swing = 0;
        Quaternion[] before = [.. bodies.Select(body => BonesOf(world, body)[3].Orientation)];
        for (int step = 0; step < TicksPerSecond; step++)
        {
            world.Step();
            for (int index = 0; index < bodies.Length; index++)
            {
                Quaternion now = BonesOf(world, bodies[index])[3].Orientation;
                swing += 2 * MathF.Acos(MathF.Min(1, MathF.Abs(Quaternion.Dot(before[index], now))));
                before[index] = now;
            }
        }
        return swing;
    }

    private World CreateHeld(string kind, Ragdoll? ragdoll, out EntityId body)
    {
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Floor), physics: Physics());
        body = world.Create(_entities.Make(new DefinitionId(kind), new NavigationPlace(Vector3.Zero)));
        world.Step();
        if (ragdoll is not null)
        {
            world.Attach(body, ragdoll);
        }
        world.Attach(body, new Lift { Height = 2, MoveSpeed = 6 });
        world.Step();
        return world;
    }

    private static Vector3 EndOf(in BonePose leg) => leg.Position + Vector3.Transform(new Vector3(0, 0.7f, 0), leg.Orientation);
}

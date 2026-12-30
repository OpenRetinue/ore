// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Physics.Ragdolls;
using Ore.Presentation.Bodies;
using Ore.Presentation.Cues;
using Ore.Simulation.Orders;
using Ore.Simulation.Ragdolls;

namespace Ore.Godot.Tests;

[TestClass]
public sealed partial class BodyModelTests : IDisposable
{
    private const double Tick = 1.0 / 60;

    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();
    private readonly Node3D _parent = new();
    private readonly AnimationLibrary _clips = new();
    private readonly List<string> _skeletonPaths = [];
    private readonly HashSet<int> _threadsThatAsk = [];

    public BodyModelTests()
    {
        foreach (string name in new[] { "idle", "walk", "run", "blow", "fall", "rise", "fly", "hit", "enter", "hold", "aim", "wave", "sprint", "leap", "land", "sidestep" })
        {
            Animation clip = new() { Length = name switch { "fall" => 2, "hit" => 0.5f, "enter" => 0.1f, _ => 1 } };
            int track = clip.AddTrack(Animation.TrackType.Position3D);
            clip.TrackSetPath(track, new NodePath("Armature/Skeleton3D:root"));
            clip.PositionTrackInsertKey(track, 0, Vector3.Zero);
            _clips.AddAnimation(name, clip);
        }
        _tree.Root.AddChild(_parent);
    }

    public void Dispose()
    {
        _parent.Free();
    }

    [GodotTestMethod]
    public void ABodyIsScaledToItsHeightAndItsClipsAreAskedForWithTheSkeletonWhereverItIs()
    {
        BodyModel body = Make(height: 1.8f);

        Assert.AreEqual(0.9f, body.Model!.Scale.X, 1e-3f);
        Assert.AreEqual("Rig/Skeleton3D", _skeletonPaths.Distinct().Single());
        Assert.IsTrue(_skeletonPaths.Count >= 3);
    }

    [GodotTestMethod]
    public void ClipsMoveTheHipsOfAShortLeggedBodyAsHighAsItsLegsAre()
    {
        Skeleton3D made = new();
        made.AddBone("root");
        made.AddBone("hips");
        made.SetBoneParent(1, 0);
        made.SetBoneRest(1, new Transform3D(Basis.Identity, new Vector3(0, 1, 0)));

        Assert.AreEqual(0.4f, Make(height: 2, hips: 0.4f, clipSkeleton: made).Model!.GetNode<Skeleton3D>("Rig/Skeleton3D").MotionScale, 1e-4f);
        made.Free();
    }

    [GodotTestMethod]
    public void ABoneIsFoundWhereTheScaledModelHasIt()
    {
        BodyModel body = Make(height: 1.8f, hips: 1);
        body.GlobalPosition = new Vector3(3, 0, 0);
        body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D").SetBonePosePosition(1, new Vector3(0, 1, 0));

        Assert.AreEqual(0, System.Numerics.Vector3.Distance(new(3, 0.9f, 0), body.FindBone("hips")!.Value), 1e-3f);
        Assert.IsNull(body.FindBone("tail"));
    }

    [GodotTestMethod]
    public void ABodyStandsWalksAndRunsByTheSpeedThatItsNodeIsDrawnToMoveAndStandsAgainWhenItStops()
    {
        BodyModel body = Make(height: 2);
        Assert.AreEqual(0, body.Walking);
        var gait = (AnimationNodeBlendSpace1D)((AnimationNodeBlendTree)body.Model!.GetNode<AnimationTree>("Tree").TreeRoot).GetNode("Gait");
        Assert.AreEqual("walk", ((AnimationNodeAnimation)gait.GetBlendPointNode(0)).Animation.ToString());
        Assert.AreEqual("run", ((AnimationNodeAnimation)gait.GetBlendPointNode(1)).Animation.ToString());

        for (int tick = 0; tick < 120; tick++)
        {
            _parent.Position += new Vector3(1 * (float)Tick, 0, 0);
            body._PhysicsProcess(Tick);
        }
        Assert.AreEqual(1, body.Speed, 0.05f);
        Assert.AreEqual(1, body.Walking);
        Assert.AreEqual(new GaitPace(0, 0, 0, 1), new GaitPace(body.Pace.Slower, body.Pace.Faster, body.Pace.Share, MathF.Round(body.Pace.CyclesPerSecond, 1)));

        for (int tick = 0; tick < 120; tick++)
        {
            _parent.Position += new Vector3(8 * (float)Tick, 0, 0);
            body._PhysicsProcess(Tick);
        }
        Assert.AreEqual(1, body.Pace.Faster);
        Assert.AreEqual(8f / 5, body.Pace.CyclesPerSecond, 0.02f);

        for (int tick = 0; tick < 120; tick++)
        {
            body._PhysicsProcess(Tick);
        }
        Assert.AreEqual(0, body.Walking, 1e-3f);
    }

    [GodotTestMethod]
    public void ABodyWithASprintBlendsItWithTheRun()
    {
        BodyModel body = Make(height: 2, sprint: 10);
        var gait = (AnimationNodeBlendSpace1D)((AnimationNodeBlendTree)body.Model!.GetNode<AnimationTree>("Tree").TreeRoot).GetNode("Gait");
        Assert.AreEqual("sprint", ((AnimationNodeAnimation)gait.GetBlendPointNode(2)).Animation.ToString());

        Walk(body, 120, metersPerSecond: 7.5f);

        Assert.AreEqual((1, 2), (body.Pace.Slower, body.Pace.Faster));
        Assert.AreEqual(1.5f, body.Model!.GetNode<AnimationTree>("Tree").Get("parameters/Gait/blend_position").AsSingle(), 0.02f);
    }

    [GodotTestMethod]
    public void ABodyWithoutARunWalksFaster()
    {
        BodyModel body = Make(height: 2, run: null);

        Walk(body, 120, metersPerSecond: 4);

        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        Assert.AreEqual(1, ((AnimationNodeBlendSpace1D)((AnimationNodeBlendTree)tree.TreeRoot).GetNode("Gait")).GetBlendPointCount());
        Assert.AreEqual(4, tree.Get("parameters/Rate/scale").AsSingle(), 0.05f);
    }

    [GodotTestMethod]
    public void ABodyThatBacksAwayWalksInReverseAndItsStepsAreCounted()
    {
        LetClipsRun();
        BodyModel body = Make(height: 2);
        body.Apply(new BodyReading(BodyCondition.Up) { WayAngle = MathF.PI });
        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        body.SetPhysicsProcess(false);
        Walk(body, 60, metersPerSecond: 1);
        Assert.AreEqual(-1, tree.Get("parameters/Rate/scale").AsSingle(), 0.05f);
        // The first call only starts the tree, whatever its time.
        tree.Advance(0);
        tree.Advance(0.1);
        float now = tree.Get("parameters/Gait/current_position").AsSingle();
        Assert.AreEqual(0.9f, now, 0.01f);
        tree.Advance(0.95);
        Assert.AreEqual(0.95f, Mathf.PosMod(now - tree.Get("parameters/Gait/current_position").AsSingle(), 1), 0.05f, "It begins again at the end of the clip.");
        int steps = body.TakeSteps();
        for (int tenth = 0; tenth < 20; tenth++)
        {
            tree.Advance(0.1);
            steps += body.TakeSteps();
        }
        Assert.AreEqual(2, steps);

        body.Apply(new BodyReading(BodyCondition.Up));
        Walk(body, 60, metersPerSecond: 1);
        Assert.AreEqual(1, tree.Get("parameters/Rate/scale").AsSingle(), 0.05f);
    }

    [GodotTestMethod]
    public void AClipToTheLeftIsPlayedInReverseForTheRightAndGoesOnWithTheGait()
    {
        LetClipsRun();
        BodyModel body = Make(height: 2, walkLeft: 0.5f);
        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        body.SetPhysicsProcess(false);
        Walk(body, 60, metersPerSecond: 1);
        tree.Advance(0);
        tree.Advance(0.3);
        body.Apply(new BodyReading(BodyCondition.Up) { WayAngle = -MathF.PI / 2 });
        Walk(body, 60, metersPerSecond: 1);
        tree.Advance(0.1);

        Assert.AreEqual(-2, tree.Get("parameters/Rate/scale").AsSingle(), 0.1f);
        Assert.AreEqual(1, tree.Get("parameters/Way Left/blend_amount").AsSingle());
        Assert.AreEqual(0.1f, tree.Get("parameters/Gait/current_position").AsSingle(), 0.02f, "the gait");
        Assert.AreEqual(0.1f, tree.Get("parameters/Way Left clip/current_position").AsSingle(), 0.02f, "the clip to the left");
    }

    [GodotTestMethod]
    public async Task ABodyThatGoesSidewaysTurnsItsLegsToTheWayAndItsChestStays()
    {
        LetClipsRun();
        BodyModel body = Make(height: 2, hips: 1, strafe: new() { Hips = "hips", Spine = ["low", "high"] }, build: static made =>
        {
            foreach ((string name, string parent) in new[] { ("low", "hips"), ("high", "low"), ("thigh", "hips") })
            {
                made.SetBoneParent(made.AddBone(name), made.FindBone(parent));
                made.SetBoneRest(made.FindBone(name), new Transform3D(new Basis(Vector3.Right, 0.4f), new Vector3(0, 0.1f, 0)));
            }
        });
        Skeleton3D skeleton = body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
        BoneAttachment3D chest = new() { BoneName = "high" };
        BoneAttachment3D thigh = new() { BoneName = "thigh" };
        skeleton.AddChild(chest);
        skeleton.AddChild(thigh);
        body.SetPhysicsProcess(false);
        await Frames(3);
        (Basis chestBefore, Basis thighBefore) = (chest.GlobalBasis, thigh.GlobalBasis);
        body.Apply(new BodyReading(BodyCondition.Up) { WayAngle = 0.8f });
        for (int frame = 0; frame < 90; frame++)
        {
            Walk(body, 1, metersPerSecond: 1);
            await Frames(1);
        }

        Assert.AreEqual(0, chestBefore.GetRotationQuaternion().AngleTo(chest.GlobalBasis.GetRotationQuaternion()), 0.02f);
        Quaternion turn = (thigh.GlobalBasis.Orthonormalized() * thighBefore.Orthonormalized().Inverse()).GetRotationQuaternion();
        Assert.AreEqual(0, turn.AngleTo(new Quaternion(Vector3.Up, 0.8f)), 0.03f, "to the left");
        Transform3D found = body.FindDrawnBone("thigh")!.Value;
        Assert.AreEqual(0, found.Origin.DistanceTo(thigh.GlobalPosition), 1e-3f, "found where it is drawn");
        Assert.AreEqual(0, found.Basis.GetRotationQuaternion().AngleTo(thigh.GlobalBasis.GetRotationQuaternion()), 0.01f, "and turned as it is drawn");
    }

    // Such as a snail, whose whole walk is about as slow as what counts as standing for others.
    [GodotTestMethod]
    public void ASlowBodyStandsWhenItStandsAndWalksWhenItWalks()
    {
        BodyModel body = Make(height: 2, walk: 0.08f);
        body._PhysicsProcess(Tick);
        Assert.AreEqual(0, body.Walking);

        for (int tick = 0; tick < 120; tick++)
        {
            _parent.Position += new Vector3(0.08f * (float)Tick, 0, 0);
            body._PhysicsProcess(Tick);
        }
        Assert.AreEqual(1, body.Walking);
    }

    [GodotTestMethod]
    public void ABodyThatChangesItsStanceInAnActionStandsAtOnce()
    {
        BodyModel body = Make(height: 2);
        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        tree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(new DefinitionId("blow"), 0.25f, 0.5f, 0.5f, 0.1f)));
        Assert.AreNotEqual("moving", tree.Get("parameters/State/current_state").AsString());

        body.Apply(new BodyReading(BodyCondition.Up, Held: [new(new DefinitionId("steel_sword"), [new DefinitionId("sword")])]));
        tree.Advance(Tick);

        Assert.AreEqual(("armed", "moving"), (body.StanceName, tree.Get("parameters/State/current_state").AsString()));
    }

    // Each node of a tree costs time when the body appears, and there are bodies with dozens of clips.
    [GodotTestMethod]
    public void TheTreeOfABodyDoesNotGrowWithItsClips()
    {
        var tree = (AnimationNodeBlendTree)Make(height: 2).Model!.GetNode<AnimationTree>("Tree").TreeRoot;

        Assert.IsLessThanOrEqualTo(15, tree.GetNodeList().Count);
    }

    [GodotTestMethod]
    public void AClipIsNeverPutWhereAnotherIsStillSeen()
    {
        BodyModel body = Make(height: 2);
        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        tree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        body.Apply(new BodyReading(BodyCondition.Up));
        body._PhysicsProcess(Tick);
        tree.Advance(0);
        body.Apply(Performing("wave", 1));
        tree.Advance(0.05);
        body.Apply(Performing("blow", 1));
        tree.Advance(0.05);
        Assert.AreEqual(("blow", "wave"), (ClipAt("current_index"), ClipAt("prev_index")));

        for (int more = 2; more < 9; more++)
        {
            body.Apply(Performing(more % 2 == 0 ? "aim" : "hit", more));
            Assert.AreEqual(("blow", "wave"), (ClipAt("current_index"), ClipAt("prev_index")));
        }
        tree.Advance(0.05);
        Assert.AreEqual(("aim", "blow"), (ClipAt("current_index"), ClipAt("prev_index")));

        static BodyReading Performing(string clip, float seconds) => new(BodyCondition.Up) { Clip = new CurrentClip(clip, seconds, 0) };

        string ClipAt(string input) =>
            ((AnimationNodeAnimation)((AnimationNodeBlendTree)tree.TreeRoot).GetNode($"Clip {tree.Get($"parameters/State/{input}").AsInt32()}")).Animation.ToString();
    }

    [GodotTestMethod]
    public void ABoneThatPointsAwayFromItsTipIsTurnedToIt()
    {
        Skeleton3D skeleton = new();
        skeleton.AddBone("thigh");
        skeleton.AddBone("calf");
        skeleton.SetBoneParent(1, 0);
        skeleton.SetBoneRest(0, new Transform3D(Basis.Identity, new Vector3(0, 1, 0)));
        skeleton.SetBoneRest(1, new Transform3D(Basis.Identity, new Vector3(0, -0.5f, 0)));

        SkeletonDefinition made = SkeletonWriter.Make(new("leg"), skeleton, Transform3D.Identity, 1.8f, 80, [new("thigh", null, "calf", 0.1f, 1, 0, 0)]);

        System.Numerics.Vector3 toTip = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY, made.Bones[0].RestOrientation);
        Assert.AreEqual(-1, toTip.Y, 1e-4f);
        skeleton.Free();
    }

    // Arms held out to the sides, with the elbows bent a little to the front, on a rig whose bones are rolled differently on both sides.
    [GodotTestMethod]
    public void AnElbowBendsToTheFrontFromStraightOnBothSidesOfAnyRig()
    {
        Skeleton3D skeleton = new();
        List<BoneTemplate> template = [new("chest", null, null, 0.1f, 1, 0, 0, 0.2f)];
        skeleton.AddBone("chest");
        skeleton.SetBoneRest(0, new Transform3D(Basis.Identity, new Vector3(0, 1.4f, 0)));
        foreach ((string side, float outwards, float roll) in new[] { ("l", 1, 0.4f), ("r", -1f, 2.5f) })
        {
            string parent = "chest";
            Transform3D before = skeleton.GetBoneGlobalRest(0);
            foreach ((string name, Vector3 at) in new[] { ("upper", new Vector3(0.2f, 1.4f, 0)), ("lower", new Vector3(0.5f, 1.4f, 0)), ("hand", new Vector3(0.8f, 1.4f, 0.1f)) })
            {
                int bone = skeleton.AddBone($"{name}_{side}");
                skeleton.SetBoneParent(bone, skeleton.FindBone(parent));
                Transform3D rest = new(new Basis(new Vector3(1, 2, 3).Normalized(), roll), at with { X = at.X * outwards });
                skeleton.SetBoneRest(bone, before.AffineInverse() * rest);
                (parent, before) = ($"{name}_{side}", rest);
            }
            template.Add(new($"upper_{side}", "chest", $"lower_{side}", 0.05f, 1, 1, 0));
            template.Add(new($"lower_{side}", $"upper_{side}", $"hand_{side}", 0.05f, 1, 0.3f, 0, BendsTowards: Vector3.ModelFront, BendRadians: 2));
        }

        SkeletonDefinition made = SkeletonWriter.Make(new("arms"), skeleton, Transform3D.Identity, 1.8f, 80, template);

        foreach ((int upper, float outwards) in new[] { (1, 1f), (3, -1f) })
        {
            SkeletonBone elbow = made.Bones[upper + 1];
            Assert.AreEqual(2, elbow.BendMostRadians - elbow.BendLeastRadians, 1e-4f);
            AssertAlong(new(outwards, 0, 0), elbow.BendLeastRadians);
            AssertAlong(new(outwards * MathF.Cos(2), 0, MathF.Sin(2)), elbow.BendMostRadians);

            void AssertAlong(Vector3 expected, float bend)
            {
                System.Numerics.Quaternion turn = made.Bones[upper].RestOrientation * elbow.RestOrientation * System.Numerics.Quaternion.CreateFromAxisAngle(elbow.BendAxis!.Value, bend);
                Vector3 along = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY, turn).ToGodot();
                Assert.AreEqual(0, along.DistanceTo(expected), 1e-3f, $"{elbow.Name} at {bend}: {along}");
            }
        }
        skeleton.Free();
    }

    [GodotTestMethod]
    public void ABodyThatWalksOrActsAllocatesNothingInATick()
    {
        BodyModel body = Make(height: 2);
        BodyReading acting = new(BodyCondition.Up, new BodyAction(new DefinitionId("blow"), 0.25f, 0.5f, 0.5f, 0.1f));
        Walk(body, ticks: 200);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Walk(body, ticks: 60);
        long walking = GC.GetAllocatedBytesForCurrentThread() - before;
        for (int tick = 0; tick < 200; tick++)
        {
            body.Apply(acting);
            body._PhysicsProcess(Tick);
        }
        before = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 60; tick++)
        {
            body.Apply(acting);
            body._PhysicsProcess(Tick);
        }

        Assert.AreEqual((0L, 0L), (walking, GC.GetAllocatedBytesForCurrentThread() - before));
    }

    [GodotTestMethod]
    public void ABodyThatIsPutSomewhereDoesNotRun()
    {
        BodyModel body = Make(height: 2);
        body._PhysicsProcess(Tick);

        _parent.Position += new Vector3(40, 0, 0);
        body._PhysicsProcess(Tick);

        Assert.AreEqual(0, body.Speed);
    }

    [GodotTestMethod]
    public void ABodyThatIsFoundDeadLiesAtTheEndOfTheFallAndGetsUpWhenItIsUpAgain()
    {
        BodyModel body = Make(height: 2);
        body.Model!.GetNode<AnimationTree>("Tree").Active = false;

        body.Apply(new BodyReading(BodyCondition.Dead));

        Assert.AreEqual(BodyMode.Lying, body.Mode);
        Assert.AreEqual("fall", body.Playing);
        Assert.AreEqual(2f, SeekOf(body));

        body.Apply(new BodyReading(BodyCondition.Up));

        Assert.AreEqual(BodyMode.GettingUp, body.Mode);
        Assert.AreEqual("rise", body.Playing);
        Run(body, 1.1f);
        Assert.AreEqual(BodyMode.Moving, body.Mode);
        Assert.IsNull(body.Playing);
    }

    [GodotTestMethod]
    public async Task ABodyThatIsFoundDeadIsNeverDrawnFalling()
    {
        foreach (string name in new[] { "idle", "walk", "run", "fall" })
        {
            Animation clip = _clips.GetAnimation(name);
            int track = clip.AddTrack(Animation.TrackType.Position3D);
            clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:hips"));
            clip.PositionTrackInsertKey(track, 0, new Vector3(0, 0.9f, 0));
            clip.PositionTrackInsertKey(track, clip.Length, new Vector3(0, name == "fall" ? 0.1f : 0.9f, 0));
        }
        BodyModel body = Make(height: 2, hips: 0.9f);
        Skeleton3D skeleton = body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
        int hips = skeleton.FindBone("hips");
        List<float> heights = [];
        skeleton.SkeletonUpdated += () => heights.Add(skeleton.GetBonePosePosition(hips).Y);

        body.Apply(new BodyReading(BodyCondition.Dead));
        Assert.AreEqual(0.1f, skeleton.GetBonePosePosition(hips).Y, 1e-3f);
        for (int frame = 0; frame < 5; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }

        Assert.IsNotEmpty(heights);
        Assert.AreEqual(0.1f, heights.Max(), 1e-3f);
    }

    [GodotTestMethod]
    public void AFadeEndsInItsClipAndNotBeyondItHoweverSlowTheFramesAre()
    {
        foreach (string name in new[] { "idle", "walk", "run", "fly" })
        {
            Animation clip = _clips.GetAnimation(name);
            int track = clip.AddTrack(Animation.TrackType.Position3D);
            clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:hips"));
            clip.PositionTrackInsertKey(track, 0, new Vector3(0, name == "fly" ? 0.1f : 0.9f, 0));
        }
        BodyModel body = Make(height: 2, hips: 0.9f);
        Skeleton3D skeleton = body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
        int hips = skeleton.FindBone("hips");
        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        tree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        body.Apply(new BodyReading(BodyCondition.Up));
        body._PhysicsProcess(Tick);
        tree.Advance(Tick);
        List<float> heights = [];

        body.Apply(new BodyReading(BodyCondition.Up, Flight: 0.5f));
        for (int frame = 0; frame < 5; frame++)
        {
            tree.Advance(0.04);
            heights.Add(skeleton.GetBonePosePosition(hips).Y);
        }

        Assert.AreEqual(0.1f, heights[^1], 1e-3f);
        Assert.IsTrue(heights.TrueForAll(static height => height is > 0.099f and < 0.901f), string.Join(", ", heights));
    }

    [GodotTestMethod]
    public void ABodyThatIsReadBeforeItIsReadyLiesAtTheEndOfTheFallOnceItIs()
    {
        BodyModel body = Make(height: 2, isAdded: false);
        body.Apply(new BodyReading(BodyCondition.Dead));
        _parent.AddChild(body);
        body.Model!.GetNode<AnimationTree>("Tree").Active = false;

        body.Apply(new BodyReading(BodyCondition.Dead));

        Assert.AreEqual(2f, SeekOf(body));
    }

    [GodotTestMethod]
    public void ABodyThatDiesWhileItIsShownFallsFromTheStart()
    {
        BodyModel body = Make(height: 2);
        body.Apply(new BodyReading(BodyCondition.Up));

        body.Apply(new BodyReading(BodyCondition.Dead));

        Assert.AreEqual(BodyMode.Lying, body.Mode);
        Assert.AreEqual(0f, SeekOf(body));
    }

    [GodotTestMethod]
    public void ABodyThatHasNoClipForFallingStaysAsItIs()
    {
        BodyModel body = Make(height: 2, dead: "missing");

        body.Apply(new BodyReading(BodyCondition.Dead));

        Assert.AreEqual(BodyMode.Moving, body.Mode);
    }

    [GodotTestMethod]
    public void AnActionPlaysItsClipSoThatTheMarkFallsOnTheEffectAndWaitsThereWhileItLastsAndTheSameActionAgainStartsAgain()
    {
        BodyModel body = Make(height: 2);
        DefinitionId blow = new("blow");

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(blow, 0.25f, 0.5f, 0.5f, 0)));

        Assert.AreEqual(BodyMode.Acting, body.Mode);
        Assert.AreEqual("blow", body.Playing);
        Assert.AreEqual(2f, RateOf(body));
        string place = PlaceOf(body);

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(blow, 0.25f, 0.5f, 0.5f, 0.4f)));
        Assert.AreEqual(0f, RateOf(body));

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(blow, 0.25f, 0.5f, 0.5f, 0)));
        Assert.AreEqual(2f, RateOf(body));
        Assert.AreNotEqual(place, PlaceOf(body));

        body.Apply(new BodyReading(BodyCondition.Up));
        Assert.AreEqual(BodyMode.Moving, body.Mode);
    }

    [GodotTestMethod]
    public void TheClipThatRecoversFollowsTheOneOfTheBlowAndBothFillTheRecovery()
    {
        BodyModel body = Make(height: 2);
        body.Model!.GetNode<AnimationTree>("Tree").Active = false;
        DefinitionId hook = new("hook");

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(hook, 0.5f, 0, 1, 0.75f, [hook])));
        Assert.AreEqual("blow", body.Playing);
        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(hook, 0.5f, 0, 1, 1, [hook])));

        Assert.AreEqual("rise", body.Playing);
        Assert.AreEqual((0.25f, 1.5f), (SeekOf(body), RateOf(body)));
    }

    [GodotTestMethod]
    public void AClipOfAFlightIsSoughtByHowFarTheFlightHasComeAndWhoeverWasThrownGetsUpAfterIt()
    {
        BodyModel body = Make(height: 2);

        body.Apply(new BodyReading(BodyCondition.Up, Flight: 0.25f));
        Assert.AreEqual(BodyMode.Thrown, body.Mode);
        Assert.AreEqual(0.25f, SeekOf(body));
        Assert.AreEqual(0f, RateOf(body));

        body.Apply(new BodyReading(BodyCondition.Up, Flight: 0.75f));
        Assert.AreEqual(0.75f, SeekOf(body));

        body.Apply(new BodyReading(BodyCondition.Up));
        Assert.AreEqual((BodyMode.GettingUp, "rise"), (body.Mode, body.Playing));
    }

    [GodotTestMethod]
    public void WhoeverIsHeldInTheAirRepeatsTheClipForItAndIsThrownOrStandsAfterIt()
    {
        BodyModel body = Make(height: 2);
        BodyReading held = new(BodyCondition.Up, Flight: 0.5f) { IsAloft = true };

        body.Apply(held);
        Assert.AreEqual((BodyMode.Thrown, "wave", 1f), (body.Mode, body.Playing, RateOf(body)));
        body.Apply(new BodyReading(BodyCondition.Up, Flight: 0.1f));
        Assert.AreEqual((BodyMode.Thrown, "fly"), (body.Mode, body.Playing));

        body.Apply(held);
        body.Apply(new BodyReading(BodyCondition.Up));
        Assert.AreEqual(BodyMode.Moving, body.Mode);
    }

    [GodotTestMethod]
    public void WhoeverJumpsLandsAndTheLandingEndsWhenTheyWalkOff()
    {
        BodyModel body = Make(height: 2);

        body.Apply(new BodyReading(BodyCondition.Up, Flight: 0.25f) { IsJump = true });
        Assert.AreEqual((BodyMode.Thrown, "leap"), (body.Mode, body.Playing));
        body.Apply(new BodyReading(BodyCondition.Up));
        Assert.AreEqual((BodyMode.Reacting, "land"), (body.Mode, body.Playing));
        Run(body, 0.2f);
        Assert.AreEqual(BodyMode.Reacting, body.Mode);

        Walk(body, 20);
        Assert.AreEqual(BodyMode.Moving, body.Mode);
        Assert.IsFalse(body.React("long"));
        Assert.IsTrue(body.React("hit"));
    }

    [GodotTestMethod]
    public void OneClipIsFittedOverAWholeJumpAndNoLandingFollowsIt()
    {
        BodyModel body = Make(height: 2, jump: new() { Clip = "leap", TakeoffAt = 0.25f, LandingAt = 0.75f });
        BodyAction blow = new(new DefinitionId("blow"), 0.25f, 0.5f, 0.5f, 0);

        body.Apply(new BodyReading(BodyCondition.Up, blow) { JumpStand = new(JumpStage.WindUp, 1, 2) });
        Assert.AreEqual((BodyMode.Thrown, "leap", 0.125f), (body.Mode, body.Playing, SeekOf(body)));
        body.Apply(new BodyReading(BodyCondition.Up, Flight: 0.5f) { IsJump = true });
        Assert.AreEqual(0.5f, SeekOf(body));
        body.Apply(new BodyReading(BodyCondition.Up) { JumpStand = new(JumpStage.Recovery, 1, 2) });
        Assert.AreEqual(("leap", 0.875f), (body.Playing, SeekOf(body)));
        body.Apply(new BodyReading(BodyCondition.Up));
        Assert.AreEqual(BodyMode.Moving, body.Mode);

        BodyModel plain = Make(height: 2);
        plain.Apply(new BodyReading(BodyCondition.Up) { JumpStand = new(JumpStage.WindUp, 1, 2) });
        Assert.AreEqual(BodyMode.Moving, plain.Mode);
        plain.Apply(new BodyReading(BodyCondition.Up, Flight: 0.5f) { IsJump = true });
        plain.Apply(new BodyReading(BodyCondition.Up) { JumpStand = new(JumpStage.Recovery, 0, 2) });
        Assert.AreEqual((BodyMode.Reacting, "land"), (plain.Mode, plain.Playing));
    }

    [GodotTestMethod]
    public void WhoeverWasDownAndActsWithoutAClipForItGetsUp()
    {
        BodyModel body = Make(height: 2, attacks: false);
        body.Apply(new BodyReading(BodyCondition.Down));

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(new DefinitionId("blow"), 0.25f, 0.5f, 0.5f, 0)));

        Assert.AreEqual(BodyMode.GettingUp, body.Mode);
    }

    [GodotTestMethod]
    public void ABodyThatIsMadeInAPauseStandsAsItsClipDoes()
    {
        Animation idle = _clips.GetAnimation("idle");
        idle.TrackSetPath(0, new NodePath("Rig/Skeleton3D:root"));
        idle.TrackSetKeyValue(0, 0, new Vector3(0, 0.3f, 0));
        _parent.ProcessMode = Node.ProcessModeEnum.Pausable;
        _tree.Paused = true;
        try
        {
            BodyModel body = Make(height: 2);

            Assert.AreEqual(0.3f, body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D").GetBonePosePosition(0).Y, 1e-3f);
        }
        finally
        {
            _tree.Paused = false;
        }
    }

    [GodotTestMethod]
    public void ABodyBeginsToStandAtItsOwnPartOfTheClipAlsoWhenItComesBackToIt()
    {
        Animation clip = _clips.GetAnimation("idle");
        int track = clip.AddTrack(Animation.TrackType.Position3D);
        clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:hips"));
        clip.PositionTrackInsertKey(track, 0, Vector3.Zero);
        clip.PositionTrackInsertKey(track, 1, Vector3.Up);
        BodyModel body = Make(height: 2, hips: 0.9f, standsFrom: 0.6f);
        Skeleton3D skeleton = body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        tree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        tree.Advance(0);
        tree.Advance(0.1);
        float first = skeleton.GetBonePosePosition(1).Y;
        tree.Advance(0.5);
        float round = skeleton.GetBonePosePosition(1).Y;
        body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("aim", 1, 0) });
        tree.Advance(0.3);
        body.Apply(new BodyReading(BodyCondition.Up));
        tree.Advance(0);
        tree.Advance(0.1);
        tree.Advance(0.1);

        Assert.AreEqual(0.7f, first, 1e-3f);
        Assert.AreEqual(0.2f, round, 1e-3f);
        Assert.AreEqual(0.8f, skeleton.GetBonePosePosition(1).Y, 1e-3f);
    }

    [GodotTestMethod]
    public void AClipThatLastsIsShownInPlaceOfStandingUntilItIsOver()
    {
        BodyModel body = Make(height: 2);
        DefinitionId talk = new("talk");

        body.Begin(talk, "wave");
        Run(body, 0.1f);
        Assert.AreEqual((BodyMode.Lasting, "wave"), (body.Mode, body.Playing));

        Assert.IsTrue(body.React("hit"));
        Run(body, 0.6f);
        Assert.AreEqual((BodyMode.Lasting, "wave"), (body.Mode, body.Playing));

        Walk(body, 20);
        Assert.AreEqual(BodyMode.Moving, body.Mode);
        Run(body, 1);
        Assert.AreEqual(BodyMode.Lasting, body.Mode);

        DefinitionId older = new("older");
        body.Begin(older, "wave");
        body.Begin(talk, "wave");
        Run(body, 0.1f);
        body.Finish(older);
        Assert.AreEqual(BodyMode.Lasting, body.Mode);

        body.Finish(talk);
        Run(body, 0.1f);
        Assert.AreEqual(BodyMode.Moving, body.Mode);
    }

    [GodotTestMethod]
    public void ABodyThatComesIntoViewShowsAtOnceWhatLastsAndBlendsWhatBeginsLater()
    {
        BodyModel body = Make(height: 2);
        Run(body, 0.1f);
        var state = (AnimationNodeTransition)((AnimationNodeBlendTree)body.Model!.GetNode<AnimationTree>("Tree").TreeRoot).GetNode("State");
        DefinitionId rest = new("rest");
        body.Apply(new BodyReading(BodyCondition.Up));

        body.Begin(rest, "wave");
        Assert.AreEqual((BodyMode.Lasting, "wave", 0.0), (body.Mode, body.Playing, state.XfadeTime));

        body.Finish(rest);
        Run(body, 0.5f);
        body.Begin(rest, "wave");
        Run(body, 0.1f);
        Assert.AreEqual((BodyMode.Lasting, "wave"), (body.Mode, body.Playing));
        Assert.IsTrue(state.XfadeTime > 0);
    }

    [GodotTestMethod]
    public void ABlowThatLandsOnAMovingBodyIsShownOnceAndNotOverAnAction()
    {
        BodyModel body = Make(height: 2);
        body.Apply(new BodyReading(BodyCondition.Up));

        Assert.IsTrue(body.React("long"));
        Assert.IsFalse(body.React("long"));
        Assert.IsTrue(body.React("hit"));
        Assert.IsFalse(body.React("long"));
        Assert.AreEqual((BodyMode.Reacting, "hit"), (body.Mode, body.Playing));
        Assert.IsFalse(body.React("unknown"));
        Run(body, 0.6f);
        Assert.AreEqual(BodyMode.Moving, body.Mode);

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(new DefinitionId("blow"), 0.25f, 0, 0.5f, 0)));
        Assert.IsFalse(body.React("hit"));
    }

    [GodotTestMethod]
    public void ABodyTakesTheStanceOfWhatItHoldsAndHoldsItInTheBoneThatTheStanceNames()
    {
        BodyModel body = Make(height: 2);
        HeldThing sword = new(new DefinitionId("steel_sword"), [new DefinitionId("sword")]);
        HeldThing unseen = new(new DefinitionId("unseen"), [new DefinitionId("sword")]);

        body.Apply(new BodyReading(BodyCondition.Up, Held: [unseen, sword]));

        Assert.AreEqual("armed", body.StanceName);
        Skeleton3D skeleton = body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
        Assert.AreEqual("Sword", skeleton.GetNode("Holds root").GetChild(0).Name.ToString());

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(new DefinitionId("slash"), 0.25f, 0.5f, 0.5f, 0)));
        Assert.AreEqual("aim", body.Playing);

        body.Apply(new BodyReading(BodyCondition.Up, Held: []));

        Assert.AreEqual("unarmed", body.StanceName);
        Assert.IsTrue(skeleton.GetNode("Holds root").IsQueuedForDeletion());
        Assert.AreEqual(BodyMode.Moving, body.Mode);
    }

    [GodotTestMethod]
    public void ASpellRaisesTheBodyHoldsItAndLetsGoOnTheEffectWhileAnotherAbilityPlaysTheClipForAny()
    {
        BodyModel body = Make(height: 2);
        DefinitionId fireball = new("fireball");
        DefinitionId[] kinds = [fireball, new("spell")];

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(fireball, 0.5f, 0.2f, 0.2f, 0.05f, kinds)));
        Assert.AreEqual("enter", body.Playing);

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(fireball, 0.5f, 0.2f, 0.2f, 0.2f, kinds)));
        Assert.AreEqual("hold", body.Playing);

        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(fireball, 0.5f, 0.2f, 0.2f, 0.35f, kinds)));
        Assert.AreEqual("blow", body.Playing);

        body.Apply(new BodyReading(BodyCondition.Up));
        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(new DefinitionId("bolt"), 0.5f, 0.2f, 0.2f, 0.05f, [new("bolt")])));
        Assert.AreEqual("blow", body.Playing);

        body.Apply(new BodyReading(BodyCondition.Up));
        DefinitionId ward = new("ward");
        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(ward, 0.5f, 0.2f, 0.2f, 0.05f, [ward])));
        Assert.AreEqual("enter", body.Playing);
    }

    [GodotTestMethod]
    public void AClipThatContentNamesFillsItsSecondsAndBeginsAnewWhenTheWorldSaysSo()
    {
        BodyModel body = Make(height: 2);
        body.Model!.GetNode<AnimationTree>("Tree").Active = false;

        body.Apply(Performing("wave", 1));
        Assert.AreEqual((BodyMode.Performing, "wave"), (body.Mode, body.Playing));
        Assert.AreEqual((0.5f, 0.5f), (SeekOf(body), RateOf(body)));

        body.Apply(Performing("wave", 0.1f));
        Assert.AreEqual(0.05f, SeekOf(body));

        body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("wave", 2, 2) { IsOver = true } });
        Assert.AreEqual((1f, 0f), (SeekOf(body), RateOf(body)));
        body.Apply(Performing("wave", 0));
        Assert.AreEqual((0f, 0.5f), (SeekOf(body), RateOf(body)));

        body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("wave", 4, 0) });
        Assert.AreEqual((0f, 0.25f), (SeekOf(body), RateOf(body)));

        body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("wave", 4, 3) });
        Assert.AreEqual(0.75f, SeekOf(body));

        body.Apply(Performing("missing", 0));
        Assert.AreEqual(BodyMode.Moving, body.Mode);
        body.Apply(Performing("hit", 0));
        Assert.AreEqual((BodyMode.Performing, "hit"), (body.Mode, body.Playing));
        body.Apply(new BodyReading(BodyCondition.Up));
        Assert.AreEqual(BodyMode.Moving, body.Mode);

        static BodyReading Performing(string clip, float elapsed) => new(BodyCondition.Up) { Clip = new CurrentClip(clip, 2, elapsed) };
    }

    [GodotTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AClipBeginsAgainAtItsEndOnlyIfItLoops(bool loops)
    {
        LetClipsRun();
        Animation wave = _clips.GetAnimation("wave");
        wave.PositionTrackInsertKey(0, 1, Vector3.Up);
        BodyModel body = Make(height: 2);
        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        tree.Active = false;

        body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("wave", 1, 0) { Loops = loops } });
        tree.Advance(0);
        tree.Advance(0.5);
        tree.Advance(0.4);
        tree.Advance(0.2);

        Skeleton3D skeleton = body.Model.GetNode<Skeleton3D>("Rig/Skeleton3D");
        Assert.AreEqual(loops ? 0.1f : 1, skeleton.GetBonePosePosition(0).Y, 0.01f);
    }

    // The clips that bodies share are kept in collections for one thread.
    [GodotTestMethod]
    public async Task ABodyOnAThreadShowsInEachFrameWhatOneOnTheMainThreadDoesAndAsksForNoClipThere()
    {
        foreach (string name in new[] { "idle", "hit", "wave", "land" })
        {
            Animation clip = _clips.GetAnimation(name);
            int track = clip.AddTrack(Animation.TrackType.Position3D);
            clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:hips"));
            clip.PositionTrackInsertKey(track, 0, new Vector3(0, name.Length, 0));
            clip.PositionTrackInsertKey(track, clip.Length, new Vector3(name.Length, 0, name[0]));
        }
        using global::Godot.Timer inEachFrame = new() { WaitTime = 0.0001, Autostart = true, ProcessCallback = global::Godot.Timer.TimerProcessCallback.Idle };
        _parent.AddChild(inEachFrame);
        BodyModel[] bodies = [Make(height: 2, hips: 0.9f), Make(height: 2, hips: 0.9f, onThread: true)];
        int asked = 0;
        inEachFrame.Timeout += () =>
        {
            asked++;
            foreach (BodyModel body in bodies)
            {
                switch (asked % 12)
                {
                    case 1:
                        body.React("hit");
                        break;
                    case 5:
                        body.Apply(new BodyReading(BodyCondition.Up, new BodyAction(new DefinitionId("blow"), 0.25f, 0.5f, 0.5f, 0.1f)));
                        break;
                    case 8:
                        body.Apply(new BodyReading(BodyCondition.Up));
                        body.Begin(new DefinitionId("talk"), "land");
                        break;
                }
            }
        };
        HashSet<Vector3> shown = [];

        // How many frames show a pose again depends on how long the first ones take, so it goes on until enough were different.
        for (int frame = 0; frame < 60 || (frame < 600 && shown.Count <= 40); frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            Vector3[] hips = [.. bodies.Select(static body => body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D")).Select(static skeleton => skeleton.GetBonePosePosition(skeleton.FindBone("hips")))];
            Assert.AreEqual(hips[0], hips[1], $"frame {frame}");
            shown.Add(hips[0]);
        }

        Assert.IsGreaterThan(40, shown.Count);
        Assert.AreEqual(System.Environment.CurrentManagedThreadId, _threadsThatAsk.Single());
    }

    [GodotTestMethod]
    public async Task BodiesThatAreSmallOnTheScreenMoveInEverySecondFrameInTurns()
    {
        Animation clip = _clips.GetAnimation("idle");
        int track = clip.AddTrack(Animation.TrackType.Position3D);
        clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:hips"));
        clip.PositionTrackInsertKey(track, 0, Vector3.Zero);
        clip.PositionTrackInsertKey(track, 1, Vector3.Up);
        Camera3D camera = new() { Position = new Vector3(0, 1, 2), Current = true };
        _parent.AddChild(camera);
        BodyModel[] bodies = [Make(height: 2, hips: 0.9f), Make(height: 2, hips: 0.9f, halfRateBelow: 0.1f), Make(height: 2, hips: 0.9f, halfRateBelow: 0.1f, onThread: true), Make(height: 2, hips: 0.9f, halfRateBelow: 0.1f, length: 20)];
        float[] last = new float[4];
        bool[] moved = new bool[4];
        await NextFrame();
        await NextFrame();
        await NextFrame();
        Assert.AreEqual((true, true, true, true), (moved[0], moved[1], moved[2], moved[3]));

        camera.Position = new Vector3(0, 1, 100);
        foreach (BodyModel body in bodies)
        {
            Run(body, 10 * (float)Tick);
        }
        await NextFrame();
        await NextFrame();
        bool wasFirst = moved[1];
        for (int frame = 0; frame < 20; frame++)
        {
            await NextFrame();
            Assert.AreEqual((true, !wasFirst, wasFirst, true), (moved[0], moved[1], moved[2], moved[3]), $"frame {frame}");
            Assert.AreEqual(last[0], last[wasFirst ? 2 : 1], 1e-4f, $"frame {frame}");
            wasFirst = !wasFirst;
        }

        async Task NextFrame()
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            for (int index = 0; index < bodies.Length; index++)
            {
                Skeleton3D skeleton = bodies[index].Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
                float height = skeleton.GetBonePosePosition(skeleton.FindBone("hips")).Y;
                (moved[index], last[index]) = (height != last[index], height);
            }
        }
    }

    private static float SeekOf(BodyModel body) => body.Model!.GetNode<AnimationTree>("Tree").Get($"parameters/Seek {PlaceOf(body)}/seek_request").AsSingle();

    private static float RateOf(BodyModel body) => body.Model!.GetNode<AnimationTree>("Tree").Get($"parameters/Scale {PlaceOf(body)}/scale").AsSingle();

    // Of the clip that was played last, which the tree takes in the next frame.
    private static string PlaceOf(BodyModel body)
    {
        AnimationTree tree = body.Model!.GetNode<AnimationTree>("Tree");
        string asked = tree.Get("parameters/State/transition_request").AsString();
        return (asked.Length > 0 ? asked : tree.Get("parameters/State/current_state").AsString()).Replace("played", "", StringComparison.Ordinal);
    }

    private void Walk(BodyModel body, int ticks, float metersPerSecond = 2)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            _parent.Position += new Vector3(metersPerSecond * (float)Tick, 0, 0);
            body._PhysicsProcess(Tick);
        }
    }

    // The time of a tree stands still while no track finds its bone.
    private void LetClipsRun()
    {
        foreach (StringName name in _clips.GetAnimationList())
        {
            _clips.GetAnimation(name).TrackSetPath(0, new NodePath("Rig/Skeleton3D:root"));
        }
    }

    private static void Run(BodyModel body, float seconds)
    {
        for (float done = 0; done < seconds; done += (float)Tick)
        {
            body._PhysicsProcess(Tick);
        }
    }

    [GodotTestMethod]
    public void ARagdollTurnsTheBonesOfTheModelWhateverTurnTheDefinitionGivesThem()
    {
        BodyModel body = Make(height: 2);
        (Skeleton3D skeleton, int hips, int arm, SkeletonDefinition definition, System.Numerics.Quaternion alongX) = GiveBones(body);
        BonePose[] atRest = [new(new(0, 1, 0), alongX), new(new(-0.5f, 1, 0), alongX)];

        Assert.IsTrue(body.ShowBones(definition, atRest));
        body._Process(1);

        Assert.IsTrue(body.IsRagdoll);
        Assert.IsTrue(skeleton.GetBoneGlobalPose(hips).Origin.IsEqualApprox(new Vector3(0, 1, 0)));
        Assert.IsTrue(skeleton.GetBoneGlobalPose(arm).Origin.IsEqualApprox(new Vector3(-0.5f, 1, 0)));
        Assert.IsTrue(skeleton.GetBoneGlobalPose(arm).Basis.GetRotationQuaternion().IsEqualApprox(Quaternion.Identity));

        System.Numerics.Quaternion turned = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, MathF.PI / 2);
        BonePose[] lying = [new(new(3, 1, 0), turned * alongX), new(new(3, 1, 0.5f), turned * alongX)];
        body.ShowBones(definition, lying);
        body.ShowBones(definition, lying);
        body._Process(1);

        Assert.IsTrue(skeleton.GetBoneGlobalPose(arm).Origin.IsEqualApprox(new Vector3(3, 1, 0.5f)));
        Assert.IsTrue(skeleton.GetBoneGlobalPose(arm).Basis.GetRotationQuaternion().IsEqualApprox(new Quaternion(Vector3.Up, MathF.PI / 2)));
    }

    // Its hips are 20 cm from where the clip had them, and only that is blended away.
    [GodotTestMethod]
    public void ARagdollGoesItsWayFromTheFirstFrame()
    {
        BodyModel body = Make(height: 2);
        (Skeleton3D skeleton, int hips, _, SkeletonDefinition definition, System.Numerics.Quaternion alongX) = GiveBones(body);
        body.Apply(new BodyReading(BodyCondition.Up));
        body.ShowBones(definition, [new(new(0, 1.2f, 0), alongX), new(new(-0.5f, 1.2f, 0), alongX)]);
        body._Process(0);
        Assert.IsTrue(skeleton.GetBoneGlobalPose(hips).Origin.IsEqualApprox(new Vector3(0, 1, 0)));

        BonePose[] thrown = [new(new(1, 1.2f, 0), alongX), new(new(0.5f, 1.2f, 0), alongX)];
        body.ShowBones(definition, thrown);
        body.ShowBones(definition, thrown);
        body._Process(0.075);

        Assert.IsTrue(skeleton.GetBoneGlobalPose(hips).Origin.IsEqualApprox(new Vector3(1, 1.1f, 0)), $"{skeleton.GetBoneGlobalPose(hips).Origin}");
    }

    [GodotTestMethod]
    public void ARagdollThatFellUnseenLiesWhenItComesIntoViewAndLeavesNoBoneBehindWhenItEnds()
    {
        BodyModel body = Make(height: 2);
        (Skeleton3D skeleton, _, int arm, SkeletonDefinition definition, System.Numerics.Quaternion alongX) = GiveBones(body);
        body.Apply(new BodyReading(BodyCondition.Up));
        body.IsSeen = false;
        body.ShowBones(definition, [new(new(3, 0, 0), alongX), new(new(3, 0, 0.7f), alongX)]);
        body._Process(1);

        body.IsSeen = true;
        body._Process(0);
        Assert.IsTrue(skeleton.GetBoneGlobalPose(arm).Origin.IsEqualApprox(new Vector3(3, 0, 0.7f)));

        body.StopBones();
        Assert.IsTrue(skeleton.GetBoneGlobalPose(arm).Origin.IsEqualApprox(new Vector3(-0.5f, 1, 0)));
    }

    [GodotTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AModelMadeUnseenForALimpBodyLiesFromTheFirstFrameAlsoInAPause(bool isPaused)
    {
        BodyModel body = Make(height: 2);
        (Skeleton3D skeleton, _, int arm, SkeletonDefinition definition, System.Numerics.Quaternion alongX) = GiveBones(body);
        body.ProcessMode = isPaused ? Node.ProcessModeEnum.Disabled : Node.ProcessModeEnum.Inherit;
        body.IsSeen = false;

        body.ShowBones(definition, [new(new(3, 0, 0), alongX), new(new(3, 0, 0.7f), alongX)]);
        if (!isPaused)
        {
            body._Process(0);
        }

        Assert.IsTrue(skeleton.GetBoneGlobalPose(arm).Origin.IsEqualApprox(new Vector3(3, 0, 0.7f)), $"{skeleton.GetBoneGlobalPose(arm).Origin}");
    }

    [GodotTestMethod]
    public void ARagdollThatMovesUnseenIsPutOnlyOnceItLiesStillAndAgainWhenItsNodeMoves()
    {
        BodyModel body = Make(height: 2);
        (Skeleton3D skeleton, _, int arm, SkeletonDefinition definition, System.Numerics.Quaternion alongX) = GiveBones(body);
        body.IsSeen = false;
        AssertArm(x: 3, ragdollX: 3);

        AssertArm(x: 3, ragdollX: 4);
        AssertArm(x: 3, ragdollX: 5);
        AssertArm(x: 5, ragdollX: 5);

        // Whoever moves a bone by hand finds it there as long as nothing is put.
        skeleton.SetBoneGlobalPose(arm, new Transform3D(Basis.Identity, new Vector3(9, 0, 0.7f)));
        AssertArm(x: 9, ragdollX: 5);
        _parent.Position += new Vector3(1, 0, 0);
        AssertArm(x: 4, ragdollX: 5);

        void AssertArm(float x, float ragdollX)
        {
            body.ShowBones(definition, [new(new(ragdollX, 0, 0), alongX), new(new(ragdollX, 0, 0.7f), alongX)]);
            body._Process(1);
            Vector3 found = skeleton.GetBoneGlobalPose(arm).Origin;
            Assert.IsTrue(found.IsEqualApprox(new Vector3(x, 0, 0.7f)), $"{found}, expected at {x}");
        }
    }

    [GodotTestMethod]
    public void ALivingRagdollPlaysNoClipAndBlendsFromWhereItLayToGettingUpOrLying()
    {
        BodyModel body = Make(height: 2);
        (Skeleton3D skeleton, _, int arm, SkeletonDefinition definition, System.Numerics.Quaternion alongX) = GiveBones(body);
        Vector3 lay = new(3, 0, 0.7f);
        Vector3 shown = default;
        skeleton.SkeletonUpdated += () => shown = skeleton.GetBoneGlobalPose(arm).Origin;
        body.Apply(new BodyReading(BodyCondition.Up));
        Hang();

        body.Apply(new BodyReading(BodyCondition.Up, Flight: 0.5f) { IsAloft = true, IsRagdoll = true });
        Assert.IsFalse(body.React("hit"));
        Assert.IsNull(body.Playing);
        Assert.IsFalse(body.Model!.GetNode<AnimationTree>("Tree").Active);

        body.StopBones();
        body.Apply(new BodyReading(BodyCondition.Up));
        Assert.AreEqual((BodyMode.GettingUp, "rise"), (body.Mode, body.Playing));
        Update();
        Assert.IsTrue(shown.IsEqualApprox(lay), $"{shown}");
        LimpLayer release = skeleton.GetChildren().OfType<LimpLayer>().Single();
        release._ProcessModificationWithDelta(0.15);
        Update();
        Assert.IsTrue(shown.X is > 0 and < 2.5f, $"{shown}");
        Assert.AreEqual(0, body.FindDrawnBone("arm")!.Value.Origin.DistanceTo(skeleton.GlobalTransform * shown), 1e-4f, "found where it is drawn");
        release._ProcessModificationWithDelta(0.2);
        Assert.IsTrue(release.IsQueuedForDeletion());

        Hang();
        body.StopBones();
        body.Apply(new BodyReading(BodyCondition.Down));
        Assert.AreEqual((BodyMode.Lying, 2f), (body.Mode, body.Model!.GetNode<AnimationTree>("Tree").Get($"parameters/Clip {PlaceOf(body)}/current_position").AsSingle()));

        // The skeleton only takes the notification after a bone moved, which the clips do in each frame.
        void Update()
        {
            skeleton.ResetBonePoses();
            skeleton.Notification((int)Skeleton3D.NotificationUpdateSkeleton);
        }

        void Hang()
        {
            body.ShowBones(definition, [new(new(3, 0, 0), alongX), new(new(lay.X, lay.Y, lay.Z), alongX)]);
            body._Process(1);
        }
    }

    [GodotTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ARagdollBeginsWhereTheGazeTheHandAndAScriptDrewTheBones(bool hasScript)
    {
        BodyModel body = MakeReaching(out Skeleton3D skeleton, out _);
        string[] names = ["chest", "upper", "lower", "hand"];
        SkeletonBone[] bones = [.. names.Select((name, index) => new SkeletonBone { Name = name, Parent = index == 0 ? null : names[index - 1], RadiusMeters = 0.1f, LengthMeters = 0.3f })];
        BonePose[] lying = [.. names.Select(static (_, index) => new BonePose(new(0.3f * index, 0.1f, 0), System.Numerics.Quaternion.Identity))];
        Transform3D[] drawn = new Transform3D[bones.Length];
        skeleton.SkeletonUpdated += () =>
        {
            for (int index = 0; index < drawn.Length; index++)
            {
                drawn[index] = skeleton.GetBoneGlobalPose(skeleton.FindBone(names[index]));
            }
        };
        body.Apply(new BodyReading(BodyCondition.Up));
        body.GazeAt(new System.Numerics.Vector3(3, 2.7f, 3));
        body.ReachFor(BodySide.Left, new System.Numerics.Vector3(0.2f, 2.6f, 0.65f));
        Lowering script = new() { Active = hasScript };
        body.FindScriptPlace()!.AddSibling(script);
        await Frames(120);
        await _tree.ToSignal(_tree, SceneTree.SignalName.PhysicsFrame);
        Transform3D[] before = [.. drawn];

        body.ShowBones(new() { Id = new("man"), MassKilograms = 70, Bones = bones }, lying);
        script.Active = body.FindScriptPlace() is not null;
        body._Process(0);
        skeleton.Advance(0);
        skeleton.Notification((int)Skeleton3D.NotificationUpdateSkeleton);

        for (int index = 0; index < drawn.Length; index++)
        {
            Assert.AreEqual(0, drawn[index].Origin.DistanceTo(before[index].Origin), 2e-3f, names[index]);
            Assert.AreEqual(0, drawn[index].Basis.GetRotationQuaternion().AngleTo(before[index].Basis.GetRotationQuaternion()), 1e-2f, names[index]);
        }
    }

    private sealed partial class Lowering : SkeletonModifier3D
    {
        public override void _ProcessModificationWithDelta(double delta)
        {
            Skeleton3D skeleton = GetSkeleton();
            int chest = skeleton.FindBone("chest");
            skeleton.SetBonePosePosition(chest, skeleton.GetBonePosePosition(chest) + new Vector3(0, 0, -0.4f));
        }
    }

    [GodotTestMethod]
    public void ACueFindsTheModelOfABodyWithoutAllocating()
    {
        Node3D body = new();
        body.AddChild(new Node3D());
        BodyClipPart part = new();
        CueTarget target = new(default, body, default);
        CueChannel hit = new("hit");
        part.Play(target, hit);

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        part.Play(target, hit);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
        body.Free();
    }

    [GodotTestMethod]
    public void AModelThatLacksABoneOfTheRagdollIsLookedThroughOnce()
    {
        BodyModel body = Make(height: 2);
        SkeletonDefinition definition = new() { Id = new("man"), MassKilograms = 70, Bones = [new() { Name = "tail", RadiusMeters = 0.1f, LengthMeters = 0.5f }] };
        BonePose[] poses = [new(default, System.Numerics.Quaternion.Identity)];
        Assert.IsFalse(body.ShowBones(definition, poses));
        body.ShowBones(definition, poses);

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        Assert.IsFalse(body.ShowBones(definition, poses));
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
    }

    [GodotTestMethod]
    public async Task ABodyThatGazesFindsItsTargetFromThePoseOfTheClipAndAPropStaysInItsHandWhileTheChestIsTurned()
    {
        BodyModel body = MakeGazing(out Skeleton3D skeleton, out BoneAttachment3D hand, out BoneAttachment3D head);
        // The clip bows the head.
        int bowed = skeleton.FindBone("head");
        skeleton.SetBonePoseRotation(bowed, skeleton.GetBonePoseRotation(bowed) * new Quaternion(Vector3.Right, 0.5f));
        body.GazeAt(new System.Numerics.Vector3(3, 1.5f, 3));
        await Frames(90);

        Vector3 way = new Vector3(3, 1.5f, 3) - head.GlobalPosition;
        Assert.AreEqual(0, (head.GlobalBasis.Orthonormalized() * Vector3.Back).AngleTo(way), 0.03f);
        Transform3D still = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(skeleton.FindBone("hand"));
        Assert.IsGreaterThan(0.05f, still.Origin.DistanceTo(hand.GlobalPosition), "The chest carries the hand along.");
        Transform3D found = body.FindDrawnBone("hand")!.Value;
        Assert.AreEqual(0, found.Origin.DistanceTo(hand.GlobalPosition), 1e-3f);
        Assert.AreEqual(0, found.Basis.Orthonormalized().GetRotationQuaternion().AngleTo(hand.GlobalBasis.Orthonormalized().GetRotationQuaternion()), 5e-3f);
        Assert.AreEqual(0, body.FindBone("hand")!.Value.ToGodot().DistanceTo(hand.GlobalPosition), 1e-3f);
    }

    [GodotTestMethod]
    public async Task AHeadFollowsAPlaceThatMovesAtOnceAndWaitsBeforeItTurnsToAnother()
    {
        BodyModel body = MakeGazing(out _, out _, out BoneAttachment3D head);
        await LookAt(0, 60);
        for (int frame = 1; frame <= 10; frame++)
        {
            await LookAt(0.1f * frame, 1);
        }
        Assert.IsGreaterThan(0.04f, Yaw());

        await LookAt(1, 90);
        float before = Yaw();
        await LookAt(-1, 5);
        Assert.AreEqual(before, Yaw(), 1e-3f);
        await LookAt(-1, 90);
        Assert.IsLessThan(-0.2f, Yaw());

        float Yaw() => MathF.Atan2(head.GlobalBasis.Z.X, head.GlobalBasis.Z.Z);

        async Task LookAt(float side, int frames)
        {
            System.Numerics.Vector3 place = new(side, 1.5f, 3);
            body.GazeAt(new GazeTarget(new BodyTarget(place)), place);
            await Frames(frames);
        }
    }

    [GodotTestMethod]
    public async Task AGazeLetsGoOfWhoeverFallsAndLeavesTheSkeletonAlone()
    {
        BodyModel body = MakeGazing(out Skeleton3D skeleton, out _, out BoneAttachment3D head);
        body.GazeAt(new System.Numerics.Vector3(3, 1.5f, 3));
        await Frames(60);
        Assert.AreEqual(1, skeleton.GetChildren().Count(static child => child is BoneLayers));

        body.Apply(new BodyReading(BodyCondition.Down));
        await Frames(120);

        Assert.AreEqual(0, skeleton.GetChildren().Count(static child => child is BoneLayers));
        Assert.AreEqual(0, (head.GlobalBasis.Orthonormalized() * Vector3.Back).AngleTo(Vector3.Back), 1e-3f);
    }

    [GodotTestMethod]
    public async Task ABodyThatIsSmallOnTheScreenLooksAtNobody()
    {
        Camera3D camera = new() { Position = new Vector3(0, 1, 5), Current = true };
        _parent.AddChild(camera);
        BodyModel body = MakeGazing(out Skeleton3D skeleton, out _, out _, halfRateBelow: 0.05f);
        body.GazeAt(new System.Numerics.Vector3(3, 1.5f, 3));
        await Frames(20);
        Assert.AreEqual(1, skeleton.GetChildren().Count(static child => child is BoneLayers));

        camera.Position = new Vector3(0, 1, 500);
        await Frames(20);

        Assert.AreEqual(0, skeleton.GetChildren().Count(static child => child is BoneLayers));
    }

    [GodotTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ABodyGoesSlowlyFromTheLastPoseOfAClipToHowItStandsAndAPropStaysInItsHand(bool standsByAClip)
    {
        BodyModel body = MakeRaised(out BoneAttachment3D hand);
        BodyReading stands = new(BodyCondition.Up) { Clip = standsByAClip ? new CurrentClip("hold", 1, 0) { Loops = true } : null };
        body.Apply(Raised);
        await Frames(20);
        body.Apply(stands);
        List<float> heights = [];
        for (int frame = 0; frame < 60; frame++)
        {
            await Frames(1);
            heights.Add(hand.GlobalPosition.Y);
            Assert.AreEqual(heights[^1], body.FindBone("hips")!.Value.Y, 1e-3f);
        }

        Assert.IsGreaterThan(0.9f, heights[2]);
        Assert.IsTrue(heights[14] is > 0.2f and < 0.8f, string.Join(", ", heights));
        Assert.AreEqual(0, heights[^1], 1e-3f);
        Assert.IsTrue(heights.Zip(heights.Skip(1)).All(static pair => pair.Second <= pair.First + 1e-4f), string.Join(", ", heights));
        Assert.IsFalse(hand.GetParent().GetChildren().Any(static child => child is BoneLayers));
    }

    [GodotTestMethod]
    [DataRow(1)]
    [DataRow(15)]
    public async Task WhatBeginsOnTheWayOutOfAClipTakesOverFromThePoseThatIsShown(int framesBefore)
    {
        BodyModel body = MakeRaised(out BoneAttachment3D hand);
        body.Apply(Raised);
        await Frames(20);
        body.Apply(new BodyReading(BodyCondition.Up));
        await Frames(framesBefore);
        float before = hand.GlobalPosition.Y;

        body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("aim", 1, 0) });
        for (int frame = 0; frame < 20; frame++)
        {
            await Frames(1);
            Assert.IsGreaterThan(before - 0.05f, hand.GlobalPosition.Y, $"frame {frame}");
        }

        Assert.AreEqual(1, hand.GlobalPosition.Y, 1e-3f);
        Assert.IsFalse(hand.GetParent().GetChildren().Any(static child => child is BoneLayers));
    }

    [GodotTestMethod]
    public async Task ABodyThatIsPutElsewhereHasNoWayOutOfAClip()
    {
        BodyModel body = MakeRaised(out BoneAttachment3D hand);
        body.Apply(Raised);
        await Frames(20);
        body.Apply(new BodyReading(BodyCondition.Up));
        await Frames(2);

        body.Position += new Vector3(20, 0, 0);
        await Frames(3);

        Assert.AreEqual(0, hand.GlobalPosition.Y, 1e-3f);
    }

    [GodotTestMethod]
    [DataRow(0.6f)]
    [DataRow(0f)]
    public async Task ABodyGoesIntoAClipFromThePoseBeforeAsLongAsContentSays(float seconds)
    {
        BodyModel body = MakeRaised(out BoneAttachment3D hand);
        body.Apply(new BodyReading(BodyCondition.Up));
        await Frames(20);
        body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("aim", 1, 0) { BlendInSeconds = seconds } });
        List<float> heights = [];
        for (int frame = 0; frame < 60; frame++)
        {
            await Frames(1);
            heights.Add(hand.GlobalPosition.Y);
        }

        Assert.AreEqual(1, heights[^1], 1e-3f);
        Assert.IsTrue(seconds == 0 ? heights[1] > 0.999f : heights[2] < 0.1f && heights[14] is > 0.2f and < 0.8f, string.Join(", ", heights));
    }

    // The world makes a step for every second tick here.
    [GodotTestMethod]
    public async Task AClipWithATimeWarpIsSeenAtTheSecondsOfItsCurve()
    {
        Animation wave = _clips.GetAnimation("wave");
        int track = wave.AddTrack(Animation.TrackType.Position3D);
        wave.TrackSetPath(track, new NodePath("Rig/Skeleton3D:hips"));
        wave.PositionTrackInsertKey(track, 0, Vector3.Zero);
        wave.PositionTrackInsertKey(track, wave.Length, Vector3.Up);
        BodyModel body = Make(height: 2, hips: 0.9f);
        BoneAttachment3D hips = new() { BoneName = "hips" };
        body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D").AddChild(hips);
        TimeWarp warp = new([(0, 0), (0.5f, 0.1f), (0.8f, 0.6f), (1.2f, 1)]);
        body.Apply(new BodyReading(BodyCondition.Up));
        await Frames(20);
        float most = 0;
        for (int step = 0; step < 36; step++)
        {
            (float now, float next) = (warp.GetClipSeconds(step / 30f), warp.GetClipSeconds((step + 1) / 30f));
            body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("wave", 1, now) { Rate = (next - now) * 30, BlendInSeconds = 0 } });
            await Frames(2);
            most = MathF.Max(most, MathF.Abs(hips.GlobalPosition.Y - next));
        }

        Assert.IsLessThan(0.05f, most);
    }

    private static readonly BodyReading Raised = new(BodyCondition.Up) { Clip = new CurrentClip("wave", 1, 1) { IsOver = true, BlendOutSeconds = 0.6f } };

    // The hips are at 1 in two clips and at 0 in the others.
    private BodyModel MakeRaised(out BoneAttachment3D hand)
    {
        foreach (string name in new[] { "idle", "walk", "run", "wave", "aim", "hold" })
        {
            Animation clip = _clips.GetAnimation(name);
            int track = clip.AddTrack(Animation.TrackType.Position3D);
            clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:hips"));
            clip.PositionTrackInsertKey(track, 0, name is "wave" or "aim" ? Vector3.Up : Vector3.Zero);
        }
        BodyModel body = Make(height: 2, hips: 0.9f);
        hand = new() { BoneName = "hips" };
        body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D").AddChild(hand);
        return body;
    }

    [GodotTestMethod]
    public void ABodyThatGazesAllocatesNothingInAFrame()
    {
        BodyModel body = MakeGazing(out Skeleton3D skeleton, out _, out _);
        BodyGaze gaze = BodyGaze.TryCreate(Gazing, skeleton, body.GlobalTransform.AffineInverse() * skeleton.GlobalTransform, out _)!;
        (gaze.Target, gaze.TurnsChest) = (new Vector3(3, 1.5f, 3), true);
        gaze.Turn((float)Tick);
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int frame = 0; frame < 60; frame++)
        {
            gaze.Turn((float)Tick);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [GodotTestMethod]
    public async Task AHandReachesItsPlaceWhileTheChestTurnsAndWhatItHoldsGoesWithIt()
    {
        BodyModel body = MakeReaching(out Skeleton3D skeleton, out BoneAttachment3D hand);
        Vector3 place = new(0.2f, 2.6f, 0.65f);
        body.GazeAt(new System.Numerics.Vector3(3, 2.7f, 3));
        body.ReachFor(BodySide.Left, place.ToNumerics());
        await Frames(120);

        // The palm is 8 cm along the hand and 2.5 below it, at the size of the model.
        Assert.AreEqual(0, place.DistanceTo(hand.GlobalTransform * new Vector3(0.08f, -0.025f, 0)), 0.01f);
        Transform3D found = body.FindDrawnBone("finger")!.Value;
        Assert.AreEqual(0, found.Origin.DistanceTo(hand.GlobalTransform * new Vector3(0.1f, 0, 0)), 1e-3f);
        Assert.AreEqual(0, found.Basis.Orthonormalized().GetRotationQuaternion().AngleTo(hand.GlobalBasis.Orthonormalized().GetRotationQuaternion()), 5e-3f);

        body.GazeAt(null);
        body.Apply(new BodyReading(BodyCondition.Down));
        await Frames(120);
        Assert.AreEqual(0, skeleton.GetChildren().Count(static child => child is BoneLayers));
        Assert.AreEqual(0, hand.GlobalPosition.DistanceTo(skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(skeleton.FindBone("hand")).Origin), 1e-3f);
    }

    [GodotTestMethod]
    public async Task AChestThatAGazeAsksForTurnsDuringAClipAndTheHandStillReachesItsPlace()
    {
        BodyModel body = MakeReaching(out Skeleton3D skeleton, out BoneAttachment3D hand);
        BoneAttachment3D chest = new() { BoneName = "chest" };
        skeleton.AddChild(chest);
        Vector3 place = new(0.2f, 2.6f, 0.65f);
        System.Numerics.Vector3 target = new(3, 2.7f, 3);
        body.Apply(new BodyReading(BodyCondition.Up) { Clip = new CurrentClip("hold", 1, 0) { Loops = true } });
        body.ReachFor(BodySide.Left, place.ToNumerics());
        body.GazeAt(target);
        await Frames(120);
        float without = Yaw();

        body.GazeAt(target, chest: 1);
        await Frames(120);

        Assert.AreEqual(0, without, 1e-3f);
        Assert.AreEqual(0.35f, Yaw(), 0.01f);
        Assert.AreEqual(0, place.DistanceTo(hand.GlobalTransform * new Vector3(0.08f, -0.025f, 0)), 0.01f);

        float Yaw()
        {
            Vector3 ahead = chest.GlobalBasis * Vector3.Back;
            return MathF.Atan2(ahead.X, ahead.Z);
        }
    }

    [GodotTestMethod]
    public async Task AHandThatReachesStaysAtItsPlaceOnTheWayOutOfAClipAndItsFingersAreFoundWhereTheyAreDrawn()
    {
        foreach (string name in new[] { "idle", "wave" })
        {
            bool isRaised = name == "wave";
            Animation clip = _clips.GetAnimation(name);
            int track = clip.AddTrack(Animation.TrackType.Position3D);
            clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:chest"));
            clip.PositionTrackInsertKey(track, 0, new Vector3(0, 0, isRaised ? 1.35f : 1.2f));
            track = clip.AddTrack(Animation.TrackType.Rotation3D);
            clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:upper"));
            clip.RotationTrackInsertKey(track, 0, new Quaternion(Vector3.Back, isRaised ? 0.8f : 0));
            track = clip.AddTrack(Animation.TrackType.Position3D);
            clip.TrackSetPath(track, new NodePath("Rig/Skeleton3D:finger"));
            clip.PositionTrackInsertKey(track, 0, isRaised ? new Vector3(0.02f, -0.08f, 0) : new Vector3(0.1f, 0, 0));
        }
        BodyModel body = MakeReaching(out Skeleton3D skeleton, out BoneAttachment3D hand);
        BoneAttachment3D finger = new() { BoneName = "finger" };
        skeleton.AddChild(finger);
        Vector3 place = new(0.2f, 2.6f, 0.65f);
        body.ReachFor(BodySide.Left, place.ToNumerics());
        body.Apply(Raised);
        await Frames(90);

        body.Apply(new BodyReading(BodyCondition.Up));
        for (int frame = 0; frame < 50; frame++)
        {
            await Frames(1);
            Assert.AreEqual(0, place.DistanceTo(hand.GlobalTransform * new Vector3(0.08f, -0.025f, 0)), 0.01f, $"frame {frame}");
            Assert.AreEqual(0, body.FindDrawnBone("finger")!.Value.Origin.DistanceTo(finger.GlobalPosition), 1e-3f, $"frame {frame}");
            Assert.AreEqual(1, skeleton.GetChildren().Count(static child => child is BoneLayers));
        }

        body.ReachFor(BodySide.Left, null);
        await Frames(120);
        Assert.AreEqual(0, skeleton.GetChildren().Count(static child => child is BoneLayers));
    }

    [GodotTestMethod]
    public void ABodyThatReachesAllocatesNothingInAFrame()
    {
        BodyModel body = MakeReaching(out Skeleton3D skeleton, out _);
        BodyReach reach = BodyReach.TryCreate(Reaching, skeleton, body.GlobalTransform.AffineInverse() * skeleton.GlobalTransform, out _)!;
        reach.Tell(BodySide.Left, new ReachPoint(new Vector3(0.2f, 2.6f, 0.65f), 0.1f, TurnsPalm: true));
        reach.Turn((float)Tick);
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int frame = 0; frame < 60; frame++)
        {
            reach.Turn((float)Tick);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static readonly ArmsDefinition Reaching = new() { Left = new() { Upper = "upper", Lower = "lower", Hand = "hand" } };

    // The skeleton lies on its back in the model, with the left arm spread.
    private BodyModel MakeReaching(out Skeleton3D skeleton, out BoneAttachment3D hand)
    {
        BodyModel body = Make(height: 1.8f, gaze: new() { Chest = new() { Bone = "chest" }, Head = new() { Bone = "head" } }, arms: Reaching, build: static made =>
        {
            made.Transform = new Transform3D(new Basis(Vector3.Right, -MathF.PI / 2), Vector3.Zero);
            int above = 0;
            foreach ((string name, Transform3D rest) in new[]
            {
                ("chest", new Transform3D(new Basis(new Quaternion(Vector3.Right, MathF.PI / 2)), new Vector3(0, 0, 1.2f))),
                ("upper", new Transform3D(Basis.Identity, new Vector3(0.2f, 0.3f, 0))),
                ("lower", new Transform3D(Basis.Identity, new Vector3(0.3f, 0, 0))),
                ("hand", new Transform3D(Basis.Identity, new Vector3(0.25f, 0, 0))),
                ("finger", new Transform3D(Basis.Identity, new Vector3(0.1f, 0, 0))),
                ("head", new Transform3D(Basis.Identity, new Vector3(0, 0.5f, 0))),
            })
            {
                int bone = made.AddBone(name);
                made.SetBoneParent(bone, name == "head" ? made.FindBone("chest") : above);
                made.SetBoneRest(bone, rest);
                made.ResetBonePose(bone);
                above = bone;
            }
        });
        body.IsSeen = true;
        skeleton = body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
        hand = new() { BoneName = "hand" };
        skeleton.AddChild(hand);
        return body;
    }

    private static readonly GazeDefinition Gazing = new() { Chest = new() { Bone = "chest" }, Neck = new() { Bone = "neck" }, Head = new() { Bone = "head" }, Eyes = [new() { Bone = "eye" }] };

    // The skeleton lies on its back in the model, and its head has other axes than its neck, as those of real models do.
    private BodyModel MakeGazing(out Skeleton3D skeleton, out BoneAttachment3D hand, out BoneAttachment3D head, float halfRateBelow = 0)
    {
        BodyModel body = Make(height: 1.8f, halfRateBelow: halfRateBelow, gaze: Gazing, build: static made =>
        {
            made.Transform = new Transform3D(new Basis(Vector3.Right, -MathF.PI / 2), Vector3.Zero);
            Quaternion upright = new(Vector3.Right, MathF.PI / 2);
            int chest = Add("chest", 0, new Transform3D(new Basis(upright), new Vector3(0, 0, 1.2f)));
            int neck = Add("neck", chest, new Transform3D(new Basis(Vector3.Up, 0.7f), new Vector3(0, 0.4f, 0)));
            int top = Add("head", neck, new Transform3D(new Basis(Vector3.Up, -0.7f), new Vector3(0, 0.1f, 0)));
            Add("eye", top, new Transform3D(Basis.Identity, new Vector3(0, 0.1f, 0.1f)));
            Add("hand", chest, new Transform3D(new Basis(Vector3.Forward, 0.3f), new Vector3(0.6f, 0, 0.3f)));

            int Add(string name, int parent, Transform3D rest)
            {
                int bone = made.AddBone(name);
                made.SetBoneParent(bone, parent);
                made.SetBoneRest(bone, rest);
                made.ResetBonePose(bone);
                return bone;
            }
        });
        body.IsSeen = true;
        skeleton = body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
        hand = new() { BoneName = "hand" };
        head = new() { BoneName = "head" };
        skeleton.AddChild(hand);
        skeleton.AddChild(head);
        return body;
    }

    private async Task Frames(int count)
    {
        for (int frame = 0; frame < count; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.PhysicsFrame);
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    private static (Skeleton3D Skeleton, int Hips, int Arm, SkeletonDefinition Definition, System.Numerics.Quaternion AlongX) GiveBones(BodyModel body)
    {
        Skeleton3D skeleton = body.Model!.GetNode<Skeleton3D>("Rig/Skeleton3D");
        int hips = skeleton.AddBone("hips");
        int arm = skeleton.AddBone("arm");
        skeleton.SetBoneParent(arm, hips);
        skeleton.SetBoneRest(hips, new Transform3D(Basis.Identity, new Vector3(0, 1, 0)));
        skeleton.SetBoneRest(arm, new Transform3D(Basis.Identity, new Vector3(-0.5f, 0, 0)));
        skeleton.ResetBonePoses();
        // Both bones are drawn along their own Y axis, which the model does not turn that way.
        System.Numerics.Quaternion alongX = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, MathF.PI / 2);
        SkeletonDefinition definition = new()
        {
            Id = new("man"),
            MassKilograms = 70,
            Bones =
            [
                new() { Name = "hips", RadiusMeters = 0.1f, LengthMeters = 0.5f, RestPosition = new(0, 1, 0), RestOrientation = alongX },
                new() { Name = "arm", Parent = "hips", RadiusMeters = 0.1f, LengthMeters = 0.5f, RestPosition = new(0, 0.5f, 0) },
            ],
        };
        return (skeleton, hips, arm, definition, alongX);
    }

    private BodyModel Make(float height, string dead = "fall", bool isAdded = true, float walk = 1, float? run = 5, float? hips = null, Skeleton3D? clipSkeleton = null, float? sprint = null, bool attacks = true, bool onThread = false, float halfRateBelow = 0, float length = 1, JumpClip? jump = null, GazeDefinition? gaze = null, ArmsDefinition? arms = null, Action<Skeleton3D>? build = null, float standsFrom = 0, float? walkLeft = null, StrafeDefinition? strafe = null)
    {
        Node3D root = new() { Name = "Model" };
        Node3D rig = new() { Name = "Rig" };
        Skeleton3D skeleton = new() { Name = "Skeleton3D" };
        skeleton.AddBone("root");
        if (hips is { } high)
        {
            int bone = skeleton.AddBone("hips");
            skeleton.SetBoneParent(bone, 0);
            skeleton.SetBoneRest(bone, new Transform3D(Basis.Identity, new Vector3(0, high, 0)));
        }
        build?.Invoke(skeleton);
        MeshInstance3D mesh = new() { Name = "Mesh", Mesh = new BoxMesh { Size = new Vector3(1, 2, length) }, Position = new Vector3(0, 1, 0) };
        root.AddChild(rig);
        rig.AddChild(skeleton);
        skeleton.AddChild(mesh);
        rig.Owner = root;
        skeleton.Owner = root;
        mesh.Owner = root;
        PackedScene scene = new();
        scene.Pack(root);
        root.Free();
        BodyDefinition definition = new()
        {
            Id = new("body"),
            Scene = "model",
            Height = height,
            Gaze = gaze,
            Arms = arms,
            Strafe = strafe,
            Stances = new OrderedDictionary<string, BodyStance>
            {
                ["unarmed"] = new()
                {
                    Idle = "idle",
                    Walk = new() { Clip = "walk", Speed = walk, StepsAt = [0.5f] },
                    Run = run is { } faster ? new() { Clip = "run", Speed = faster } : null,
                    Sprint = sprint is { } speed ? new() { Clip = "sprint", Speed = speed } : null,
                    WalkLeft = walkLeft is { } left ? new() { Clip = "sidestep", Speed = left } : null,
                    Attack = attacks ? [new() { Clip = "blow", HitAt = 0.5f }] : [],
                    Dead = dead,
                    GetUp = "rise",
                    Thrown = "fly",
                    Aloft = "wave",
                    Jump = jump ?? new() { Clip = "leap" },
                    Land = "land",
                    Reactions = new Dictionary<string, string> { ["hit"] = "hit", ["long"] = "wave" },
                    Actions = new Dictionary<string, ActionSet>
                    {
                        ["spell"] = new() { Clips = [new() { Clip = "blow", HitAt = 0.2f }], Enter = "enter", Hold = "hold" },
                        ["hook"] = new() { Clips = [new() { Clip = "blow", HitAt = 0.5f, Recover = "rise" }] },
                        ["ward"] = new() { Clips = [new() { Clip = "blow", HitAt = 0 }], Enter = "enter", Hold = "hold" },
                        ["fire:bolt"] = new() { Clips = [new() { Clip = "aim", HitAt = 0 }] },
                        ["fire_bolt"] = new() { Clips = [new() { Clip = "blow", HitAt = 0 }] },
                    },
                },
                ["armed"] = new()
                {
                    Marks = [new("sword")],
                    Holds = new Dictionary<string, string> { ["sword"] = "root" },
                    Idle = "idle",
                    Walk = new() { Clip = "walk", Speed = 1 },
                    Run = new() { Clip = "run", Speed = 5 },
                    Attack = attacks ? [new() { Clip = "aim", HitAt = 0.5f }] : [],
                },
            },
        };
        BodyModel body = new(definition, "unarmed", scene, (name, path) =>
        {
            _skeletonPaths.Add(path);
            _threadsThatAsk.Add(System.Environment.CurrentManagedThreadId);
            return _clips.HasAnimation(name) ? _clips.GetAnimation(name) : null;
        }, item => item.Value == "unseen" ? null : new Node3D { Name = "Sword" })
        {
            IsSeen = true,
            AnimatesOnThread = onThread,
            HalfRateBelowShareOfScreen = halfRateBelow,
            ClipSkeleton = clipSkeleton,
            StandsFrom = standsFrom,
        };
        if (isAdded)
        {
            _parent.AddChild(body);
        }
        return body;
    }
}

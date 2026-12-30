// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Content;
using Ore.Physics.Ragdolls;
using Ore.Presentation.Bodies;
using Ore.Simulation.Orders;
using Ore.Simulation.Ragdolls;

namespace Ore.Godot;

/// <summary>The model of a body: stands, walks and runs by how fast its node is drawn to move on the ground or the deck below it, and does the rest by what the world says that it does
/// (see <see cref="Apply"/>). Put it in the node that the host shows for a body, at its feet.</summary>
/// <remarks>A clip that is missing is looked for in the other stances of the body, and if no stance has it, the body stays as it is, with one line
/// in the log.</remarks>
public sealed partial class BodyModel : Node3D
{
    // A node that moves further than this in a second was put somewhere, and did not walk there.
    private const float MostWalkMetersPerSecond = 25;

    // In seconds. The speed that is drawn jumps from step to step, and the legs should not.
    private const float SecondsToFollowSpeed = 0.1f;

    // In metres a second at the size of the model: below the first the body stands, or below half of the second if that is less, and above the second its legs walk. The clips are made for
    // a walk, and slower than that they are in slow motion.
    private const float StandsBelow = 0.05f;
    private const float WalksFromShareOfWalk = 0.5f;

    // In seconds without being seen after which the clips stop.
    private const float SecondsUnseenUntilStopped = 0.5f;

    // The way out is longer, since the body may stand up a step or two from where it lay.
    private const float SecondsToGoLimp = 0.15f;
    private const float SecondsToTakeClips = 0.3f;

    private const int TicksBetweenMeasures = 8;

    private static readonly HashSet<string> Warned = [];

    private readonly BodyDefinition _body;
    private readonly PackedScene _scene;
    private readonly Func<string, string, Animation?> _findClip;
    private readonly Func<DefinitionId, Node3D?>? _makeHeld;
    private readonly VisibleOnScreenNotifier3D _notifier = new();
    private BodyStance _stance;
    private Skeleton3D? _skeleton;
    private string _skeletonPath = "";
    private IReadOnlyList<HeldThing>? _held;
    private BodyTree? _tree;
    private BodyClips? _clips;
    private Vector3 _last;
    private bool _hasLast;

    // By a platform since the last tick, in which the world can have taken several steps.
    private Vector3 _carried;

    private bool _hasRead;
    private bool _isNew = true;
    private bool _isSeen;
    private bool _isStopped;
    private bool _isForcedSeen;
    private float _unseenSeconds;
    private int _ticksUntilMeasured;
    private float _largestMeters;
    private LimpBones? _limp;
    private bool _wasRagdoll;
    private HeldThings? _hands;

    /// <param name="body">How it is shown.</param>
    /// <param name="stanceName">Which of its stances.</param>
    /// <param name="scene">The model, which has a <see cref="Skeleton3D"/> that the clips fit.</param>
    /// <param name="findClip">Gives a clip by its name and the path of the skeleton, which the tracks of the clip have to name, or null if there is
    /// none. The clip is only read, and it can be shared by all bodies.</param>
    /// <param name="makeHeld">Makes what a body holds, by the id of the item, or null if it is not to be seen. It is put in the bone that the stance names
    /// for a mark of the item. Without it nothing is held.</param>
    /// <exception cref="ArgumentException">The body has no such stance.</exception>
    public BodyModel(BodyDefinition body, string stanceName, PackedScene scene, Func<string, string, Animation?> findClip, Func<DefinitionId, Node3D?>? makeHeld = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(findClip);
        _body = body;
        _stance = body.Stances.TryGetValue(stanceName, out BodyStance? found) ? found : throw new ArgumentException($"The body '{body.Id}' has no stance '{stanceName}'.", nameof(stanceName));
        StanceName = stanceName;
        (_scene, _findClip, _makeHeld) = (scene, findClip, makeHeld);
    }

    /// <summary>The name of the stance that the body shows, which follows what it holds.</summary>
    public string StanceName { get; private set; }

    /// <summary>The skeleton that the clips were made for, or null if that is the one of the model. The clips move the hips as high as its legs are long, which is scaled
    /// to the legs of the model.</summary>
    public Skeleton3D? ClipSkeleton { get; init; }

    /// <summary>Whether the model is animated on a thread, beside those of other bodies: see <see cref="BodyModels.AnimatesOnThreads"/>.</summary>
    public bool AnimatesOnThread { get; init; }

    /// <summary>Below which size on the screen the model moves only in every second frame, as a share of the height of the screen, or 0 for never: see
    /// <see cref="BodyModels.HalfRateBelowShareOfScreen"/>.</summary>
    public float HalfRateBelowShareOfScreen { get; init; }

    /// <summary>At which part of its clip the body begins to stand, each time that it does, from 0 to 1. With another for each, people who begin together do not move in step, and do not turn their heads in one move.
    /// <see cref="BodyModels"/> takes it from whose body it is.</summary>
    public float StandsFrom { get; init; }

    /// <summary>The skeleton of the model, once it is in the tree.</summary>
    internal Skeleton3D? Skeleton => _skeleton;

    internal Animation? FindClip(string clip) => _findClip(clip, _skeletonPath);

    private bool IsBuilt => _clips is not null;

    /// <summary>The model, which is scaled to the height of the body.</summary>
    public Node3D? Model { get; private set; }

    /// <summary>How fast the node is drawn to move, in metres a second, followed over a tenth of a second. What a platform adds that carries the body of a <see cref="WorldHost"/> is left out.</summary>
    public float Speed { get; private set; }

    /// <summary>Which clips are blended and how fast they go now.</summary>
    public GaitPace Pace { get; private set; }

    /// <summary>How much of the gait is shown and how much of standing, from 0 for standing.</summary>
    public float Walking { get; private set; }

    private bool IsWalking => Walking > 0.5f;

    /// <summary>Whether the bones are where a ragdoll has them, as <see cref="ShowBones"/> put them.</summary>
    public bool IsRagdoll => _limp?.IsLimp == true;

    /// <summary>Whether the clips run, which they do only while it is seen. Without a window nothing is seen, unless a test says so.</summary>
    public bool IsSeen
    {
        get => _isSeen || _isForcedSeen;
        set => _isForcedSeen = value;
    }

    public override void _Ready()
    {
        Model = _scene.Instantiate<Node3D>();
        if (AnimatesOnThread)
        {
            // The groups of an order run before the main one, which would show what is asked for in a frame only in the next.
            (Model.ProcessThreadGroup, Model.ProcessThreadGroupOrder) = (ProcessThreadGroupEnum.SubThread, 1);
        }
        AddChild(Model);
        Skeleton3D skeleton = Model.FindFirst<Skeleton3D>()
            ?? throw new InvalidOperationException($"The model of the body '{_body.Id}' has no skeleton.");
        (float height, float length) = ModelMeasures.Measure(Model);
        Model.Scale = Vector3.One * (_body.Height / height);
        // Not the width, which the arms of a person make large in the pose that a model rests in.
        _largestMeters = _body.Height * MathF.Max(1, length / height);
        skeleton.MotionScale = ClipSkeleton is null ? 1 : ModelMeasures.MeasureMotionScale(skeleton, ClipSkeleton);
        _skeleton = skeleton;
        _hands = _makeHeld is null ? null : new HeldThings(skeleton, _makeHeld);
        _skeletonPath = Model.GetPathTo(skeleton);
        _tree = new BodyTree(Model, HalfRateBelowShareOfScreen > 0) { StandsFrom = StandsFrom };
        Build();
        _notifier.Aabb = new Aabb(new Vector3(-1, 0, -1), new Vector3(2, _body.Height, 2));
        _notifier.ScreenEntered += OnSeen;
        _notifier.ScreenExited += OnUnseen;
        AddChild(_notifier);
        _isSeen = _notifier.IsOnScreen();
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        _limp?.Draw((float)delta, IsSeen);
    }

    public override void _PhysicsProcess(double delta)
    {
        Vector3 now = GlobalPosition;
        float seconds = (float)delta;
        float drawn = 0;
        bool wasPut = false;
        if (_hasLast && seconds > 0)
        {
            Vector3 way = now - _last - _carried;
            float moved = new Vector2(way.X, way.Z).Length() / seconds;
            wasPut = moved > MostWalkMetersPerSecond;
            drawn = wasPut ? 0 : moved;
        }
        (_last, _hasLast, _carried) = (now, true, Vector3.Zero);
        Speed += (drawn - Speed) * (1 - MathF.Exp(-seconds / SecondsToFollowSpeed));
        _modeSeconds += seconds;
        FollowWay(drawn, seconds);
        if (IsSeen)
        {
            _unseenSeconds = 0;
            if (_isStopped)
            {
                Resume();
            }
            if (HalfRateBelowShareOfScreen > 0 && --_ticksUntilMeasured < 0)
            {
                _ticksUntilMeasured = TicksBetweenMeasures - 1;
                _tree!.IsAtHalfRate = FindShareOfScreen(now) < HalfRateBelowShareOfScreen;
            }
        }
        else if (!_isStopped && IsBuilt && (_unseenSeconds += seconds) > SecondsUnseenUntilStopped)
        {
            _isStopped = true;
            _tree!.IsActive = false;
        }
        if (!_isStopped)
        {
            Follow();
        }
        FinishShortClips();
        ShowWhatLasts();
        FollowLayers(wasPut);
        _isNew = false;
    }

    public override void _ExitTree() => EndBlendOut();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tree?.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>Shows what the world says that the body does. Ask for it again after each step, and when the body appears, comes into view or is
    /// loaded: it shows what is so, wherever it is in it, and a body that is first read as dead lies already.</summary>
    public void Apply(in BodyReading reading)
    {
        if (_tree is null)
        {
            return;
        }
        (GazeTarget, LeftReach, RightReach) = (reading.Gaze, reading.LeftReach, reading.RightReach);
        _wayAngle = reading.WayAngle;
        bool isFirst = !_hasRead;
        _hasRead = true;
        _isNew |= isFirst;
        if (reading.Held is { } held && !ReferenceEquals(held, _held))
        {
            _held = held;
            isFirst |= ChooseStance(held);
        }
        if (!IsBuilt || IsRagdoll)
        {
            return;
        }
        bool wasRagdoll = _wasRagdoll;
        _wasRagdoll = false;
        BodyReading shown = reading.JumpStand is { } standing && FindJumpPart(standing.Stage) is null ? reading.WithoutStand : reading;
        switch (shown.Pose)
        {
            case BodyPose.Dead:
            case BodyPose.Down:
                Lie(isFirst || wasRagdoll);
                break;
            case BodyPose.Thrown:
                if (reading.IsAloft && _clips!.Aloft is { } aloft)
                {
                    HoldAloft(aloft);
                }
                else
                {
                    Fly(reading.Flight!.Value, reading.IsJump, JumpStage.InTheAir);
                }
                break;
            case BodyPose.StandingForJump:
                Fly(shown.JumpStand!.Value.Share, isJump: true, shown.JumpStand.Value.Stage);
                break;
            case BodyPose.Acting:
                Act(reading.Action!.Value);
                break;
            case BodyPose.Performing:
                Perform(reading.Clip!.Value);
                break;
            default:
                Mode = wasRagdoll ? BodyMode.Lying : Mode;
                Stand();
                break;
        }
    }

    /// <summary>Notes how far a platform has carried the body in a step, which is no part of its pace.</summary>
    internal void NoteCarried(Vector3 meters) => _carried += meters;

    // Takes the clips of the stance that is now the body's, which it needs to be built with again.
    private void Build()
    {
        _tree!.IsActive = false;
        _lacking = null;
        _lacksPlan = false;
        _clips = BodyClips.TryMake(_body, StanceName, name => _findClip(name, _skeletonPath), _tree);
        if (_clips is null)
        {
            return;
        }
        _tree.IsActive = !_isStopped && !IsRagdoll;
        Follow();
        if (!CanProcess())
        {
            // In a pause nothing else would take the model out of its rest pose. The first advance of a tree with new nodes moves no bone yet.
            Advance();
            Advance();
        }
    }

    /// <summary>Shows the bones where a ragdoll has them, which the world reads with <see cref="Ore.Simulation.WorldView.TryReadBones"/>. Ask for it again
    /// after each step: the poses are drawn between two steps. The first time the model blends from the pose that its last clip gave, unless it is
    /// first read, and the clips stop until <see cref="StopBones"/>.</summary>
    /// <param name="definition">Its bones, whose names the skeleton of the model has, and whose rest pose is that of the model.</param>
    /// <param name="poses">The pose of each bone of the definition, in world space.</param>
    /// <returns>Whether it shows them. If not, a bone of the definition is missing from the model, which one line in the log says, and it stays as it is.</returns>
    public bool ShowBones(SkeletonDefinition definition, ReadOnlySpan<BonePose> poses)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (_skeleton is not { } skeleton)
        {
            return false;
        }
        bool wasShown = IsRagdoll;
        if (!wasShown)
        {
            LeaveBlendOut();
        }
        _limp ??= new LimpBones(skeleton, definition, this) { StopsClips = true, SecondsIn = SecondsToGoLimp, SecondsOut = SecondsToTakeClips };
        if (!_limp.TryShow(poses, isBlended: _hasRead))
        {
            return false;
        }
        if (!wasShown)
        {
            // What they turned is in the pose from which the bones go now.
            EndStrafe();
            EndGaze();
            EndReach();
            _tree!.IsActive = false;
            SetProcess(true);
            if (!CanProcess())
            {
                // In a pause nothing else would take the model out of its rest pose.
                _limp.Draw(0, IsSeen);
            }
        }
        System.Numerics.Vector3 root = poses[0].Position;
        _notifier.GlobalPosition = new Vector3(root.X, root.Y - (_body.Height / 2), root.Z);
        return true;
    }

    /// <summary>Finds where a bone of the model is in the picture now, such as for a camera that looks at a hand, or gives null if it has none with this name.</summary>
    /// <param name="bone">The name of the bone in the skeleton of the model.</param>
    public System.Numerics.Vector3? FindBone(string bone) =>
        _skeleton is { } skeleton && skeleton.FindBone(bone) is >= 0 and int index ? (skeleton.GetGlobalTransformInterpolated() * PoseOf(index).Origin).ToNumerics() : null;

    /// <summary>Finds the bone in which the body holds an item with these marks, also while it does not, such as for a prop that stands for it. Null if it holds none like that.</summary>
    public string? FindHold(IReadOnlyList<DefinitionId> marks) => _body.FindHold(marks);

    /// <summary>Finds a bone of the model as it is drawn now, with the way it is turned, such as for a prop that hangs on it, or gives null if it has none with this name. Ask for it in a
    /// <c>_Process</c> that comes after that of the model.</summary>
    /// <param name="bone">The name of the bone in the skeleton of the model.</param>
    public Transform3D? FindDrawnBone(string bone) =>
        _skeleton is { } skeleton && skeleton.FindBone(bone) is >= 0 and int index ? skeleton.GetGlobalTransformInterpolated() * PoseOf(index) : null;

    /// <summary>Lets the clips show the body again, blended from where its bones are. With the next <see cref="Apply"/> a body that is up gets up, and one that is down or dead lies.</summary>
    public void StopBones()
    {
        if (!IsRagdoll)
        {
            return;
        }
        _limp!.Stop(isBlended: IsSeen && IsBuilt);
        SetProcess(false);
        _notifier.Position = Vector3.Zero;
        _wasRagdoll = true;
        (Mode, _playing, _plan) = (BodyMode.Moving, null, null);
        if (IsBuilt)
        {
            _tree!.ShowMoving();
            _tree.IsActive = !_isStopped;
        }
    }

    // Gives the body the stance that fits what it holds, and what it holds in its hands.
    // Returns whether it lay, which it still does.
    private bool ChooseStance(IReadOnlyList<HeldThing> held)
    {
        string name = _body.FindStance(held);
        bool wasLying = false;
        if (name != StanceName)
        {
            wasLying = Mode == BodyMode.Lying;
            StanceName = name;
            _stance = _body.Stances[name];
            (Mode, _playing, _plan, _modeSeconds) = (BodyMode.Moving, null, null, 0);
            Build();
        }
        _hands?.Hold(held, _stance);
        return wasLying;
    }

    // Every body of a kind lacks the same clip, and one line says so.
    internal static void Warn(string message)
    {
        if (Warned.Add(message))
        {
            GD.PushWarning(message);
        }
    }

    // Without a camera it counts as large.
    private float FindShareOfScreen(Vector3 feet)
    {
        if (GetViewport().GetCamera3D() is not { } camera)
        {
            return 1;
        }
        Transform3D from = camera.GlobalTransform;
        float depth = camera.Projection == Camera3D.ProjectionType.Orthogonal ? 1 : (from.Origin - feet).Dot(from.Basis.Z);
        // Of the screen's height, one metre at a depth of one metre covers half of this.
        float heightOfMeter = camera.GetCameraProjection().Y.Y;
        return depth > 0 ? _largestMeters * heightOfMeter / (2 * depth) : 1;
    }

    private void Follow()
    {
        if (_tree is null || _clips is null || Model is null)
        {
            return;
        }
        float scale = Model.Scale.X;
        Pace = _clips.Gait.GetPace(Speed, scale);
        if (_way is { } way)
        {
            Pace = Pace with { CyclesPerSecond = _clips.GaitWays.GetCyclesPerSecond(way, Pace, Speed, scale) };
        }
        float own = Speed / scale;
        float walks = _stance.Walk.Speed * WalksFromShareOfWalk;
        float stands = MathF.Min(StandsBelow, walks / 2);
        Walking = Math.Clamp((own - stands) / (walks - stands), 0, 1);
        _tree.SetGait(Pace, Walking);
    }

    // What changes at once, such as when a body comes into view, shows in this frame and not in the next.
    private void Advance()
    {
        if (!_isStopped && _tree!.IsActive)
        {
            _tree.Advance();
        }
    }

    private void OnSeen() => _isSeen = true;

    private void OnUnseen() => _isSeen = false;

    // Where each clip should be now, with no fade.
    private void Resume()
    {
        _isStopped = false;
        if (IsRagdoll)
        {
            return;
        }
        _tree!.IsActive = true;
        if (_playing is { } clip)
        {
            (_, float at, float rate) = Mode switch
            {
                BodyMode.Acting when _plan is { } plan => plan.At(_lastElapsed),
                BodyMode.Performing => (clip, _performed.Elapsed * _performedRate, RateOfPerformed),
                BodyMode.Lying => (clip, clip.Length, 1),
                BodyMode.Thrown when !_repeatsAloft => (clip, _flight, 0),
                _ => (clip, _modeSeconds, 1),
            };
            _tree.CutFade();
            _tree.Seek(at, rate);
        }
        Follow();
        _tree.Advance();
    }
}

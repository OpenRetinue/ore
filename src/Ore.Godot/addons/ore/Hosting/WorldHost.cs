// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ore.Physics;
using Ore.Physics.Ragdolls;
using Ore.Physics.Shapes;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Runs a world, one step in each physics tick, and shows its bodies as nodes. Physics interpolation, which the project
/// has to switch on, draws them between two steps.</summary>
/// <remarks>
/// In a tick comes first the step, then the nodes get their new places, then <see cref="Simulation.Rules.WorldEvents.Deliver"/> calls
/// the game, and last the nodes of bodies that are gone are removed. Nodes that ask the world for something, such as after input,
/// should run before this one, and all others run after it, as <see cref="Node.ProcessPhysicsPriority"/> says.
/// <para>
/// While <see cref="SceneTree.Paused"/> is set, no time passes in the world, but what was asked for lands and is shown.
/// </para>
/// <para>
/// Nobody else takes steps in a world that is shown here.
/// </para>
/// </remarks>
[GlobalClass]
public sealed partial class WorldHost : Node
{
    /// <summary>The <see cref="Node.ProcessPhysicsPriority"/> that this node has unless the scene gives it another.</summary>
    public const int DefaultPriority = -100;

    // A handler can cause the event that it throws at, so that there would be no end.
    private const int MostHandlerErrorsPerTick = 20;

    // In milliseconds. A picture that nobody sees, since a cover is over it, may come 30 times a second.
    private const double DefaultFastForwardBudget = 25;

    private readonly ShowTold _told = new();
    private bool _isAnnouncing;
    private readonly ShownBodies _bodies;
    private readonly ShownProjectiles _projectiles;
    private readonly ShownThings _things = new();
    private readonly BonePose[] _bones = new BonePose[RagdollMotion.MostBones];
    private FastForwardRun? _fastForward;
    private bool _isEndToTell;
    private ulong? _endedInFrame;
    private StepWorker? _worker;
    private bool _isStepAhead;
    private double _ticksInFrame;
    private int _mostTicksBefore;
    private ulong? _roseInFrame;

    public WorldHost()
    {
        ProcessMode = ProcessModeEnum.Always;
        ProcessPhysicsPriority = DefaultPriority;
        _bodies = new ShownBodies(_told);
        _projectiles = new ShownProjectiles(() => World, _told);
        AddChild(_bodies.Root);
        AddChild(_projectiles.Root);
    }

    /// <summary>Told when the node of a body has been made, with the node. A body that is put somewhere and had none gets one then. Showing another world from a handler throws <see cref="InvalidOperationException"/>.</summary>
    public event Action<EntityId, Node3D>? BodyAppeared
    {
        add => _bodies.Appeared += value;
        remove => _bodies.Appeared -= value;
    }

    /// <summary>Told before the node of a body is removed, also when another world is shown, with the node still in the tree. A node that stays on, such as a fading effect, is moved off it by the handler, for the node is freed after. Showing another world from a handler throws <see cref="InvalidOperationException"/>.</summary>
    public event Action<EntityId, Node3D>? BodyGone
    {
        add => _bodies.Went += value;
        remove => _bodies.Went -= value;
    }

    /// <summary>Told when the node of a projectile has been made. Showing another world from a handler throws <see cref="InvalidOperationException"/>.</summary>
    public event Action<EntityId, Node3D>? ProjectileAppeared
    {
        add => _projectiles.Appeared += value;
        remove => _projectiles.Appeared -= value;
    }

    /// <summary>Told before the node of a projectile is removed, with the node still in the tree. Showing another world from a handler throws <see cref="InvalidOperationException"/>.</summary>
    public event Action<EntityId, Node3D>? ProjectileGone
    {
        add => _projectiles.Went += value;
        remove => _projectiles.Went -= value;
    }

    /// <summary>Told when a world is shown, once the nodes of the one before are removed and before the nodes of this one appear. Showing
    /// another world from a handler throws <see cref="InvalidOperationException"/>.</summary>
    public event Action<World>? WorldShown;

    /// <summary>Told at the end of each step, once its events are told and the nodes of what is gone are removed, with the world in
    /// the state that is shown. Once a handler has shown another world, the handlers after it are not told of this step.
    /// A game shows another world best from here: from a handler of <see cref="World.Events"/>, the events of that round that are left still reach whoever
    /// listens to the world before. What a handler asks for waits for the next step, and <see cref="World.CopyTo"/> refuses to save while anything waits. So a game
    /// that saves later than its handlers calls <see cref="World.Land"/> first.</summary>
    public event Action<World>? Stepped;

    /// <summary>Told once when a step throws, with what it threw. The world cannot be used after that, so the host takes no more steps in it and keeps its nodes. A handler may show
    /// another world, such as the last save, and <see cref="RegionLoader.Begin"/> lets go of the ground of this one. The world refuses every request, also to save it, see
    /// <see cref="World.HasFaulted"/>. The exception goes on to the log.</summary>
    public event Action<World, Exception>? WorldFaulted;

    /// <summary>Told when a fast-forward is over and every body has its node, so that a game takes away what it laid over the picture.</summary>
    public event Action? FastForwardEnded;

    /// <summary>How many nodes are made for bodies that appear in one step; the others wait for the next steps, and appear where the world has them
    /// then. The steps that Godot takes in one frame, such as after a long one, count together, except in a fast-forward. A node can take milliseconds to make, so a game that makes models for a wave sets this to a few. The nodes of the bodies that a world has
    /// when it is shown are all made at once. It is 4 until it is set.</summary>
    public int MostBodiesMadePerStep
    {
        get => _bodies.MostMadePerStep;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _bodies.MostMadePerStep = value;
        }
    }

    /// <summary>Whether a step runs on another thread while Godot draws the frame before its tick, so that a long step does not make a long frame. The tick then shows it. It is off at first.</summary>
    /// <remarks>
    /// The step begins once the scripts of the frame are done. Whoever uses the world or its <see cref="World.View"/> before it has ended waits for it, so everybody finds a world between two
    /// steps. Take the view from the world each time and do not keep it. What is asked for after it has begun lands one step later.
    /// <para>
    /// The rules and functions of the game run on that thread, so they touch no node and nothing else that the main thread uses without asking the world first. The same holds for the ground
    /// that the world was made with.
    /// </para>
    /// <para>
    /// The tick takes the step itself in a pause, in a fast-forward, when a frame has several ticks, from the second on, and while no window is drawn.
    /// </para>
    /// </remarks>
    public bool StepsWhileDrawing { get; set; }

    /// <summary>What the step that was shown last took on the other thread, and how long the main thread waited for it. It is zero if the tick took the step itself.</summary>
    public DrawnStep LastDrawnStep { get; private set; }

    /// <summary>After how much time no other node is begun for bodies that appear in one step, beside <see cref="MostBodiesMadePerStep"/> and counted like it. At least one is made. How many
    /// then appear in a step depends on the machine, so leave it out where a run has to repeat exactly. Without it, which is so until it is set, only the number counts.</summary>
    public TimeSpan? MostTimeMakingBodiesPerStep
    {
        get => _bodies.MostTimeMakingPerStep;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value ?? TimeSpan.MaxValue, TimeSpan.Zero, nameof(value));
            _bodies.MostTimeMakingPerStep = value;
        }
    }

    /// <summary>For a check that plays by itself: how many steps a fast-forward takes in each frame in place of what fits into its budget, so that what is done in a frame falls on the same step
    /// however fast the machine is. There is at least one step a tick. It holds for each fast-forward that begins later. Without it, the budget decides.</summary>
    public int? FastForwardStepsPerFrame
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value ?? 1, 1, nameof(value));
            field = value;
        }
    }

    /// <summary>What the last physics tick spent in each of its parts, zero for a tick that showed no world; <see cref="HitchReporter"/> reads it.</summary>
    public HostPhases LastTick { get; private set; }

    /// <summary>Whether the world is fast-forwarded now. A game leaves out meanwhile what is only for a moment, such as a sound or a number that rises, as
    /// <see cref="CuePlayer"/> does.</summary>
    public bool IsFastForwarding => _fastForward is not null;

    /// <summary>The world that is shown, if there is one.</summary>
    public World? World { get; private set; }

    /// <summary>Shows a world in place of the one before, such as a new or a loaded one. The nodes of the one before are removed.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="createNode">Makes the node of a body, which faces +Z at rest, or returns null to show none. This node sets its
    /// position and its rotation, and the game does with the rest of it what it likes. A body without a node is asked for again
    /// when it is put somewhere, and one for which this throws once a second too.</param>
    /// <param name="ground">What is solid in the level. With it, each body is shown on the ground, from which its place can be some
    /// centimetres away. Only what is drawn changes. Whoever stands still does not follow ground that moves, unless they ride on it.</param>
    /// <param name="createProjectile">Makes the node of a projectile, which faces +Z at rest, or returns null to show none. A
    /// projectile without a node is not asked for again, also if the game frees the node or gives it another parent while it flies. The host draws it on the straight line of each step and turns it the way it flies, and ends it where it was stopped, so that an arrow
    /// does not fly on past what it struck. Without it no projectile is shown. All shots of a step get theirs at once, so a game with volleys keeps nodes to use again, and takes them back in <see cref="ProjectileGone"/> by giving them another parent.</param>
    /// <param name="onProjectileHit">Called with the node once it has come to the place of a hit, such as to leave a burst or to make an
    /// arrow stick by giving its node another parent. A node that is gone is removed afterwards unless it has another parent by then.
    /// </param>
    /// <exception cref="InvalidOperationException">The physics ticks of the project are not as many in a second as the steps of the
    /// world.</exception>
    public void Show(
        World world,
        Func<EntityId, Node3D?> createNode,
        ISolidGround? ground = null,
        Func<EntityId, Node3D?>? createProjectile = null,
        Action<ProjectileChange, Node3D>? onProjectileHit = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(createNode);
        if (_told.IsTelling || _isAnnouncing)
        {
            throw new InvalidOperationException("A world cannot be shown from a handler of an event about a node that appeared or went.");
        }
        int ticks = GetTicksPerSecond(world, Engine.TimeScale);
        if (Engine.PhysicsTicksPerSecond != ticks)
        {
            throw new InvalidOperationException(
                $"The world has {world.TicksPerSecond} steps in a second, and Godot {Engine.PhysicsTicksPerSecond} physics ticks at a time "
                + $"scale of {Engine.TimeScale}. Set physics/common/physics_ticks_per_second in the project to {world.TicksPerSecond}, and "
                + $"change the speed with {nameof(SetSpeed)}.");
        }
        StopFastForward();
        ForgetStepAhead();
        _bodies.Clear();
        _projectiles.Clear();
        _things.Clear();
        World = world;
        Announce(world);
        _projectiles.Show(createProjectile, onProjectileHit);
        _bodies.Show(world, createNode, ground);
        _projectiles.Follow(world);
        SetPhysicsProcess(true);
    }

    /// <summary>Keeps a node of the game where a volume or an item on the ground is, such as the deck of a platform or what lies on it. On a ride it is drawn between two steps
    /// like the bodies, so that a deck and those who stand on it move as one, and otherwise it is at its new place at once.</summary>
    /// <remarks>The node stays that of the game. The host lets go of it when the thing is gone, when the item is taken up, when the node leaves the tree and when a world is shown,
    /// so a game calls this again after a load.</remarks>
    /// <param name="thing">The volume or the item.</param>
    /// <param name="node">A node in the tree. It keeps its scale.</param>
    /// <param name="origin">Where the node is from the middle of the volume, turned with it. For a thing of a level whose volume has an <c>offset</c> it is the opposite of
    /// that.</param>
    /// <exception cref="InvalidOperationException">No world is shown.</exception>
    /// <exception cref="ArgumentException">The thing is neither a volume nor an item on the ground, or the node is not in the tree.</exception>
    public void ShowThing(EntityId thing, Node3D node, System.Numerics.Vector3 origin = default)
    {
        _things.Add(WorldToShowIn(node), thing, node, origin);
    }

    /// <summary>Keeps a node of the game where the piece of the solid ground of a thing is, such as a rock that sinks or a wall that rises. It is drawn between two steps, like the
    /// bodies.</summary>
    /// <remarks>The host lets go of the node as in <see cref="ShowThing"/>, and a thing has one node of the two. Whether a piece that is away is still seen is up to the game, see
    /// <see cref="Simulation.State.WorldView.TryGetSolidGround"/>.</remarks>
    /// <param name="thing">The thing.</param>
    /// <param name="node">A node in the tree, in the frame of the piece, which is that of the thing. It keeps its scale.</param>
    /// <exception cref="InvalidOperationException">No world is shown.</exception>
    /// <exception cref="ArgumentException">The thing has no piece of the solid ground, or the node is not in the tree.</exception>
    public void ShowPiece(EntityId thing, Node3D node) => _things.AddPiece(WorldToShowIn(node), thing, node);

    private World WorldToShowIn(Node3D node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (World is null)
        {
            throw new InvalidOperationException("No world is shown.");
        }
        return node.IsInsideTree() ? World : throw new ArgumentException("The node is not in the tree.", nameof(node));
    }

    private void Announce(World world)
    {
        _isAnnouncing = true;
        TellEach(WorldShown, world);
        _isAnnouncing = false;
    }

    // A handler that throws does not stop the others. One that shows another world does, since the world of the call is no longer shown.
    private void TellEach(Action<World>? handlers, World world)
    {
        foreach (Action<World> handler in Delegate.EnumerateInvocationList(handlers))
        {
            if (World != world)
            {
                return;
            }
            try
            {
                handler(world);
            }
            catch (Exception error)
            {
                GD.PushError(error.ToString());
            }
        }
    }

    /// <summary>Finds the node of a body. During the events of the step in which the body was removed, it is still there.</summary>
    public bool TryGetNode(EntityId body, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Node3D? node)
        => _bodies.TryGetNode(body, out node);

    /// <summary>Finds the space at which somebody with a visible node is seen, as they are drawn now. Between two steps that is behind their place in the world, and on stairs above or
    /// below it.</summary>
    /// <param name="who">Who it is.</param>
    /// <param name="shape">Their body, or their hitbox if that stands apart, or the space of their bones while they live and hang limp.</param>
    internal bool TryGetDrawn(EntityId who, out TargetShape shape)
    {
        shape = default;
        if (!TryGetVisible(who, out Node3D? node, out CylinderShape body))
        {
            return false;
        }
        shape = TryReadLimp(who, out ReadOnlySpan<BonePose> bones) ? RagdollShape.Around(bones) : ShapeAt(who, node, body);
        return true;
    }

    private bool TryGetVisible(EntityId who, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Node3D? node, out CylinderShape body)
    {
        body = default;
        return TryGetNode(who, out node) && node.IsVisibleInTree() && World!.View.TryGetBody(who, out body);
    }

    private TargetShape ShapeAt(EntityId who, Node3D node, in CylinderShape body)
    {
        Transform3D drawn = node.GetGlobalTransformInterpolated();
        System.Numerics.Vector3 place = drawn.Origin.ToNumerics();
        return World!.View.TryGetHitbox(who, out Hitbox hitbox) && hitbox.IsApart ? hitbox.At(place, MathF.Atan2(drawn.Basis.Z.X, drawn.Basis.Z.Z)) : new(body, place);
    }

    /// <summary>Finds the top of somebody as they are drawn now, such as for a life bar: of a body with a visible node, of a hitbox that stands apart from it, or of a volume that
    /// has life, such as a door.</summary>
    public bool TryGetTop(EntityId who, out Vector3 top)
    {
        top = default;
        if (World is null || !World.Exists(who) || !World.View.TryGetTarget(who, out TargetShape target))
        {
            return false;
        }
        if (!target.IsVolume)
        {
            if (!TryGetVisible(who, out Node3D? node, out CylinderShape body))
            {
                return false;
            }
            if (TryReadLimp(who, out ReadOnlySpan<BonePose> bones))
            {
                // The root of the bones is the middle of the body, and swings less than its limbs do.
                System.Numerics.Vector3 root = bones[0].Position;
                top = new(root.X, root.Y + (body.Height / 2), root.Z);
                return true;
            }
            target = ShapeAt(who, node, body);
        }
        top = new(target.Bottom.X, (2 * target.Middle.Y) - target.Bottom.Y, target.Bottom.Z);
        return true;
    }

    private bool TryReadLimp(EntityId who, out ReadOnlySpan<BonePose> bones)
    {
        bones = default;
        if (!World!.View.TryGetRagdoll(who, out CurrentRagdoll ragdoll) || !ragdoll.HasBones || !World.View.TryReadBones(who, _bones, out int count) || count == 0)
        {
            return false;
        }
        bones = _bones.AsSpan(0, count);
        return true;
    }

    /// <summary>Adds the bodies that have a node now.</summary>
    public void FindShown(List<EntityId> found) => _bodies.FindShown(found);

    /// <summary>Sets how fast the game runs, with all that Godot animates and simulates. 1 is the normal speed, and for a stop there is
    /// <see cref="SceneTree.Paused"/>. It is rounded, so that each step stays one physics tick, and <see cref="Engine.TimeScale"/> then
    /// has the speed. Setting that alone would leave the world as fast as before.
    /// Where several want another speed, such as a key and a window, <see cref="GameSpeed"/> calls this for them.</summary>
    /// <exception cref="InvalidOperationException">No world is shown.</exception>
    public void SetSpeed(double speed)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(speed);
        if (World is null)
        {
            throw new InvalidOperationException("No world is shown.");
        }
        if (Engine.IsInPhysicsFrame())
        {
            GameSpeed.KeepScaleOfFrame();
        }
        int ticks = GetTicksPerSecond(World, speed);
        int watched = Math.Max(1, (int)Math.Round(ticks * WatchedShare));
        if (watched > Engine.PhysicsTicksPerSecond)
        {
            _roseInFrame = Engine.GetProcessFrames();
            LimitTicks();
        }
        Engine.PhysicsTicksPerSecond = watched;
        Engine.TimeScale = (double)watched / World.TicksPerSecond;
        GameSpeed.WatchedShare = (double)watched / ticks;
    }

    /// <summary>At which share of the speed that <see cref="SetSpeed"/> gives the game is watched, such as half of it in a preview. The seconds of the player go along with it, see
    /// <see cref="GameSpeed.ToSecondsOfPlayer"/>, so that all is as in a game that is watched at 1.</summary>
    internal double WatchedShare
    {
        get;
        set
        {
            if (value == field)
            {
                return;
            }
            field = value;
            if (World is not null)
            {
                SetSpeed(Engine.TimeScale / GameSpeed.WatchedShare);
            }
        }
    } = 1;

    /// <summary>Takes several whole steps in each frame until it is told to stop, such as to run through a scene. <see cref="Stepped"/> and all else is told of each step as always.
    /// Speed, physics ticks and sound of Godot stay as they are. While the tree is paused it takes one step a tick, in which no time passes.</summary>
    /// <param name="follow">Called after each step, such as <see cref="SceneFastForward.Follow"/>. In the step in which it says <see cref="FastForwardPace.Stop"/> the fast-forward
    /// is over, and the next step is taken in the next frame.</param>
    /// <param name="budget">The time in each frame for steps, of which there is at least one a tick, unless <see cref="FastForwardStepsPerFrame"/> is set. It is 25 ms if none is given, which suits a picture that is covered. A game that shows the
    /// world running gives less than a frame lasts.</param>
    /// <exception cref="InvalidOperationException">No world is shown.</exception>
    public void FastForward(Func<World, FastForwardPace> follow, TimeSpan? budget = null)
    {
        ArgumentNullException.ThrowIfNull(follow);
        if (World is null)
        {
            throw new InvalidOperationException("No world is shown.");
        }
        _fastForward = new FastForwardRun(follow, budget ?? TimeSpan.FromMilliseconds(DefaultFastForwardBudget), FastForwardStepsPerFrame);
        _isEndToTell = false;
    }

    /// <summary>Ends a fast-forward, such as when the player asks for it. Showing another world does it too.</summary>
    public void StopFastForward()
    {
        if (_fastForward is not null)
        {
            _fastForward = null;
            _isEndToTell = true;
            _endedInFrame = Engine.GetProcessFrames();
        }
    }

    /// <summary>Whether a frame takes one step at most, since without <c>--fixed-fps</c> a long one would take several and leave out seconds.</summary>
    internal bool HasOneStepPerFrame
    {
        get;
        set
        {
            if (value == field)
            {
                return;
            }
            field = value;
            if (value)
            {
                _mostTicksBefore = Engine.MaxPhysicsStepsPerFrame;
                LimitTicks();
            }
            else
            {
                Engine.MaxPhysicsStepsPerFrame = _mostTicksBefore;
            }
        }
    }

    // Godot takes the time of the ticks that it leaves out from that of the frame. Once a second has more ticks than in the frame before, that can be more than the frame lasted, and
    // scripts would get a time below 0. So the next frame has all its ticks, of which one takes a step.
    private void LimitTicks()
    {
        if (HasOneStepPerFrame)
        {
            Engine.MaxPhysicsStepsPerFrame = _roseInFrame >= Engine.GetProcessFrames() ? _mostTicksBefore : 1;
        }
    }

    /// <summary>Takes no more steps in this frame, however many ticks it has.</summary>
    internal void LeaveOutRestOfFrame() => _endedInFrame = Engine.GetProcessFrames();

    public override void _PhysicsProcess(double delta)
    {
        LastTick = default;
        // Godot has settled how many ticks this frame has, and the player could do nothing in those that are left.
        if (World is not { } world || _endedInFrame == Engine.GetProcessFrames())
        {
            return;
        }
        _endedInFrame = null;
        bool goesOn;
        do
        {
            _fastForward?.BeginStep();
            TakeStep(world);
            goesOn = World == world && GoesOnInThisTick(world);
        }
        while (goesOn);
        if (HasOneStepPerFrame && !IsFastForwarding && !GetTree().Paused)
        {
            LeaveOutRestOfFrame();
        }
        if (_isEndToTell && !IsFastForwarding && !_bodies.AreWaiting)
        {
            _isEndToTell = false;
            FastForwardEnded?.Invoke();
        }
    }

    private bool GoesOnInThisTick(World world)
    {
        if (_fastForward is not { } run)
        {
            return false;
        }
        run.EndStep();
        FastForwardPace pace = run.Follow(world);
        // It may have shown another world or begun anew.
        if (_fastForward != run)
        {
            return false;
        }
        if (pace == FastForwardPace.Stop)
        {
            StopFastForward();
        }
        return pace == FastForwardPace.Fast && !GetTree().Paused && run.HasTimeForAnother();
    }

    private void TakeStep(World world)
    {
        long at = Stopwatch.GetTimestamp();
        bool isAhead = _isStepAhead;
        if (!isAhead)
        {
            // What landed and ended between the steps can be read only until the next one begins.
            DeliverEvents(world);
            LastTick += new HostPhases { Events = TakeSince(ref at) };
            if (World != world)
            {
                return;
            }
        }
        bool isPaused = !isAhead && GetTree().Paused;
        LastDrawnStep = default;
        try
        {
            if (isAhead)
            {
                _isStepAhead = false;
                LastDrawnStep = _worker!.Finish();
            }
            else if (isPaused)
            {
                world.StepPaused();
            }
            else
            {
                world.Step();
            }
        }
        catch (Exception error)
        {
            // The world cannot be used after that.
            SetPhysicsProcess(false);
            LastTick = default;
            foreach (Action<World, Exception> handler in Delegate.EnumerateInvocationList(WorldFaulted))
            {
                TellEach(faulted => handler(faulted, error), world);
            }
            throw;
        }
        LastTick += new HostPhases { Step = TakeSince(ref at) };
        _projectiles.Follow(world);
        LastTick += new HostPhases { Projectiles = TakeSince(ref at) };
        // A hit handler may have loaded another world.
        if (World != world)
        {
            return;
        }
        _bodies.Follow(world, isPaused, IsFastForwarding);
        _things.Follow(world);
        LastTick += new HostPhases { Bodies = TakeSince(ref at) };
        DeliverEvents(world);
        // A handler may have loaded another world.
        bool isShown = World == world;
        if (isShown)
        {
            _bodies.RemoveGone();
        }
        LastTick += new HostPhases { Events = TakeSince(ref at) };
        if (!isShown)
        {
            return;
        }
        TellEach(Stepped, world);
        LastTick += new HostPhases { Handlers = TakeSince(ref at) };
    }

    public override void _EnterTree()
    {
        RenderingServer.FramePreDraw += StepAhead;
        // After the input and the steps, and before the scripts of the frame.
        GetTree().ProcessFrame += KeepScaleOfFrame;
    }

    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= StepAhead;
        GetTree().ProcessFrame -= KeepScaleOfFrame;
        (WatchedShare, HasOneStepPerFrame) = (1, false);
        GameSpeed.ForgetScaleOfFrame();
        // The step stays, and is shown if the host comes back.
        _worker?.Dispose();
    }

    // Of the host and not static, since Godot takes the same static method of two hosts for one connection.
    private void KeepScaleOfFrame() => GameSpeed.KeepScaleOfFrame();

    // The scripts of this frame are done, and the next thing that the main thread does is to draw.
    private void StepAhead()
    {
        if (!CanStepAhead() || World is not { } world)
        {
            return;
        }
        DeliverEvents(world);
        // A handler may have loaded another world, paused the game or begun a fast-forward.
        if (World != world || !CanStepAhead())
        {
            return;
        }
        _worker ??= new StepWorker();
        (world.BeforeUse, world.BeforeViewRead) = (_worker.Wait, _worker.ThrowIfReadBesideStep);
        _isStepAhead = true;
        _worker.Begin(world);
    }

    // The next frame may be somewhat shorter or longer than this one. A step that begins one frame too early only lands later what is asked for meanwhile, and one that
    // does not begin makes the next frame long.
    private bool CanStepAhead() => StepsWhileDrawing && !_isStepAhead && !IsFastForwarding && IsPhysicsProcessing() && !GetTree().Paused
        && Engine.GetPhysicsInterpolationFraction() + (1.5 * _ticksInFrame) >= 1;

    /// <summary>Waits for a step that runs while Godot draws, for what the step changes and the main thread uses without the world.</summary>
    internal void WaitForStep() => _worker?.Wait();

    private void ForgetStepAhead()
    {
        WaitForStep();
        _isStepAhead = false;
        if (World is { } before)
        {
            (before.BeforeUse, before.BeforeViewRead) = (null, null);
        }
    }

    /// <summary>Told in each frame, also in a pause, with the seconds that it has lasted for the player.</summary>
    internal event Action<double>? FramePassed;

    public override void _Process(double delta)
    {
        double seconds = GameSpeed.ToSecondsOfPlayer(delta);
        _ticksInFrame = seconds / GameSpeed.WatchedShare * Engine.PhysicsTicksPerSecond;
        LimitTicks();
        FramePassed?.Invoke(seconds);
        if (_projectiles.IsEmpty)
        {
            return;
        }
        _projectiles.Draw((float)Engine.GetPhysicsInterpolationFraction());
    }

    private static TimeSpan TakeSince(ref long at)
    {
        long now = Stopwatch.GetTimestamp();
        TimeSpan taken = Stopwatch.GetElapsedTime(at, now);
        at = now;
        return taken;
    }

    private static int GetTicksPerSecond(World world, double speed) => Math.Max(1, (int)Math.Round(world.TicksPerSecond * speed));

    // The events of this step have to be told before the next one, so a handler that throws does not stop the others.
    private static void DeliverEvents(World world)
    {
        for (int errors = 0; errors < MostHandlerErrorsPerTick; errors++)
        {
            try
            {
                world.Events.Deliver();
                return;
            }
            catch (Exception error)
            {
                GD.PushError(error.ToString());
            }
        }
    }
}

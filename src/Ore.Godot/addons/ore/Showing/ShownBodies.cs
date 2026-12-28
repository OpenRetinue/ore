// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ore.Navigation;
using Ore.Physics;
using Ore.Presentation.Debugging;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Godot;

/// <summary>The nodes of the bodies of a world, each on the ground below its place, or above it if it hovers. Knows which node shows which body, and how far
/// above its place each one is drawn.</summary>
internal sealed class ShownBodies(ShowTold told)
{
    // In metres.
    private const float Everywhere = 1e9f;

    // In metres. Places follow the ground to within this, and the gap between two floors is larger.
    private const float GroundReach = 1;

    // The navigation mesh is a ramp where the ground has stairs, so whoever was shown on each stair at once would shake.
    private const float SecondsToSettle = 0.1f;
    private const float Settled = 1e-3f;

    private readonly Dictionary<EntityId, ShownBody> _shown = [];
    private readonly List<EntityId> _gone = [];
    private readonly List<EntityId> _waiting = [];

    // Whose node could not be made. They are asked for again once a second.
    private readonly List<EntityId> _failed = [];
    private readonly FaultLog _faults = new(GD.PushError);
    private int _made;
    private TimeSpan _spentMaking;
    private ulong? _madeInFrame;
    private World? _world;
    private IDisposable? _hiding;
    private Func<EntityId, Node3D?>? _createNode;
    private ISolidGround? _ground;

    /// <summary>Told when a node is made for a body, with the node.</summary>
    public event Action<EntityId, Node3D>? Appeared;

    /// <summary>Told before the node of a body is removed, when the node can still be read.</summary>
    public event Action<EntityId, Node3D>? Went;

    // Pauses with the game, which the host does not.
    public Node Root { get; } = new() { Name = "Bodies", ProcessMode = Node.ProcessModeEnum.Pausable };

    /// <summary>How many nodes are made for new bodies in one step, or in all steps of one drawn frame. The others wait for a following step, and appear where the world has them then.</summary>
    public int MostMadePerStep { get; set; } = 4;

    /// <summary>After how much time in the same span no other node is begun, or null for no such limit.</summary>
    public TimeSpan? MostTimeMakingPerStep { get; set; }

    private bool HasMadeEnough => _made >= MostMadePerStep || _spentMaking >= MostTimeMakingPerStep;

    /// <summary>Whether bodies wait for their node.</summary>
    public bool AreWaiting => _waiting.Count > 0;

    public void Clear()
    {
        _hiding?.Dispose();
        _waiting.Clear();
        _failed.Clear();
        _faults.Clear();
        foreach ((EntityId body, ShownBody shown) in _shown)
        {
            told.Remove(Root, body, shown.Node, Went);
        }
        _shown.Clear();
    }

    public void Show(World world, Func<EntityId, Node3D?> createNode, ISolidGround? ground)
    {
        _world = world;
        _hiding = world.Events.Listen<HiddenChanged>(happened => _shown.GetValueOrDefault(happened.Event.Who)?.Hide(world.View.IsHidden(happened.Event.Who)));
        _createNode = createNode;
        _ground = ground;
        List<EntityId> bodies = [];
        world.View.FindNear(System.Numerics.Vector3.Zero, Everywhere, bodies);
        foreach (EntityId body in bodies)
        {
            // Where somebody took off who is in the middle of a jump is not known.
            NavigationPlace place = world.View.GetPlace(body);
            Add(body, place, world.View.GetFacing(body), GetLift(world.View.GetPlaceOnGround(body)));
        }
    }

    public bool TryGetNode(EntityId body, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Node3D? node)
    {
        node = _shown.GetValueOrDefault(body)?.Node;
        return GodotObject.IsInstanceValid(node);
    }

    /// <summary>Takes in what changed in the step that was just taken, and draws each body that moved or is still settling.</summary>
    /// <param name="world">The world.</param>
    /// <param name="isPaused">Whether no time passed in the step.</param>
    /// <param name="isFastForwarding">Whether many steps are taken in a frame on purpose, each with nodes of its own.</param>
    public void Follow(World world, bool isPaused, bool isFastForwarding)
    {
        _gone.Clear();
        // A long frame is followed by one with several steps, which would be long too if each made as many. Steps that Godot did not ask for belong to no frame.
        ulong frame = Engine.GetProcessFrames();
        if (isFastForwarding || !Engine.IsInPhysicsFrame() || _madeInFrame != frame)
        {
            (_made, _spentMaking) = (0, TimeSpan.Zero);
        }
        _madeInFrame = frame;
        if (_failed.Count > 0 && !isPaused && world.Tick % world.TicksPerSecond == 0)
        {
            _waiting.AddRange(_failed);
            _failed.Clear();
        }
        MakeWaiting(world);
        IReadOnlyList<BodyChange> changes = world.BodyChanges;
        for (int index = 0; index < changes.Count; index++)
        {
            Follow(world, changes[index]);
        }
        float share = isPaused ? 0 : 1 - MathF.Exp(-1 / (SecondsToSettle * world.TicksPerSecond));
        foreach ((EntityId body, ShownBody shown) in _shown)
        {
            // One that is gone keeps its height until its node is taken.
            if (world.View.Exists(body))
            {
                shown.HoverWanted = world.View.GetHoverHeight(body);
            }
            if ((shown.HasChanged || shown.Lift != shown.LiftWanted || shown.Hover != shown.HoverWanted) && GodotObject.IsInstanceValid(shown.Node))
            {
                shown.Settle(share);
                shown.Place();
            }
        }
    }

    public void FindShown(List<EntityId> found)
    {
        foreach ((EntityId body, ShownBody shown) in _shown)
        {
            if (GodotObject.IsInstanceValid(shown.Node))
            {
                found.Add(body);
            }
        }
    }

    /// <summary>Removes the nodes of the bodies that the last <see cref="Follow(World, bool, bool)"/> saw go. Until then they can be found.
    /// </summary>
    public void RemoveGone()
    {
        foreach (EntityId body in _gone)
        {
            if (_shown.Remove(body, out ShownBody? shown))
            {
                told.Remove(Root, body, shown.Node, Went);
            }
        }
    }

    private void MakeWaiting(World world)
    {
        WorldView view = world.View;
        int kept = 0;
        for (int index = 0; index < _waiting.Count; index++)
        {
            EntityId body = _waiting[index];
            if (!view.Exists(body) || view.IsAway(body))
            {
                continue;
            }
            if (HasMadeEnough)
            {
                _waiting[kept++] = body;
                continue;
            }
            NavigationPlace place = view.GetPlace(body);
            float facing = view.GetFacing(body);
            if (Add(body, place, facing, GetLift(view.GetPlaceOnGround(body))) is { } shown)
            {
                (shown.Position, shown.Facing, shown.HasChanged) = (place.Position, facing, true);
            }
        }
        _waiting.RemoveRange(kept, _waiting.Count - kept);
    }

    private void Follow(World world, in BodyChange change)
    {
        if (change.Causes.HasFlag(BodyChangeCauses.Gone))
        {
            _waiting.Remove(change.Body);
            _failed.Remove(change.Body);
            _gone.Add(change.Body);
            return;
        }
        bool isPut = change.Causes.HasFlag(BodyChangeCauses.Put);
        if (!_shown.TryGetValue(change.Body, out ShownBody? shown) || !GodotObject.IsInstanceValid(shown.Node))
        {
            if (!isPut || _waiting.Contains(change.Body))
            {
                return;
            }
            _failed.Remove(change.Body);
            if (HasMadeEnough)
            {
                _waiting.Add(change.Body);
                return;
            }
            if ((shown = Add(change.Body, change.PlaceBefore, change.FacingBefore, GetLift(change.PlaceBefore))) is null)
            {
                return;
            }
        }
        else if (isPut)
        {
            shown.PutAt(change.PlaceBefore, change.FacingBefore, GetLift(change.PlaceBefore));
            shown.Node.ResetPhysicsInterpolation();
        }
        (shown.Position, shown.Facing, shown.HasChanged) = (change.Place.Position, change.Facing, true);
        if (_ground is null)
        {
            return;
        }
        if (world.View.TryGetJump(change.Body, out CurrentJump jump))
        {
            // From that of the takeoff to that of the landing, whatever is below.
            if (shown.Jump != jump.Jump)
            {
                (shown.Jump, shown.LiftAtTakeoff) = (jump.Jump, shown.Lift);
            }
            shown.Lift = shown.LiftWanted = float.Lerp(shown.LiftAtTakeoff, GetLift(jump.Landing), jump.Share);
            return;
        }
        (shown.Jump, shown.LiftWanted) = (default, GetLift(world.View.IsAloft(change.Body) ? world.View.GetPlaceOnGround(change.Body) : change.Place));
    }

    private ShownBody? Add(EntityId body, in NavigationPlace place, float facing, float lift)
    {
        long began = Stopwatch.GetTimestamp();
        try
        {
            if (_createNode!(body) is not { } node)
            {
                return null;
            }
            ShownBody shown = new(node);
            shown.Hide(_world!.View.IsHidden(body));
            shown.Hover = shown.HoverWanted = _world.View.GetHoverHeight(body);
            shown.PutAt(place, facing, lift);
            _shown[body] = shown;
            _made++;
            Root.AddChild(node);
            told.Tell(Appeared, body, node);
            return shown;
        }
        catch (Exception error)
        {
            _faults.Write(body, _createNode!, error);
            _failed.Add(body);
            return null;
        }
        finally
        {
            _spentMaking += Stopwatch.GetElapsedTime(began);
        }
    }

    // How far the ground is above a place.
    private float GetLift(in NavigationPlace place) =>
        _ground is not null && _ground.TryFindGround(place.Position, GroundReach, out GroundHit hit) ? hit.Height - place.Position.Y : 0;

    /// <summary>What was last shown of a body.</summary>
    private sealed class ShownBody(Node3D node)
    {
        private bool _isHidden;

        public Node3D Node { get; } = node;

        public System.Numerics.Vector3 Position { get; set; }

        public float Facing { get; set; }

        public bool HasChanged { get; set; }

        /// <summary>How far above its place it is shown.</summary>
        public float Lift { get; set; }

        public float LiftWanted { get; set; }

        /// <summary>How far above that it is shown because it hovers.</summary>
        public float Hover { get; set; }

        public float HoverWanted { get; set; }

        /// <summary>The jump that it is on, or the default.</summary>
        public EntityId Jump { get; set; }

        public float LiftAtTakeoff { get; set; }

        public void PutAt(in NavigationPlace place, float facing, float lift)
        {
            (Position, Facing) = (place.Position, facing);
            Lift = LiftWanted = lift;
            Jump = default;
            Place();
        }

        // Only a change is told, so that a game can hide the node for reasons of its own.
        public void Hide(bool isHidden)
        {
            if (_isHidden != isHidden && GodotObject.IsInstanceValid(Node))
            {
                _isHidden = isHidden;
                Node.Visible = !isHidden;
                if (!isHidden)
                {
                    // Godot 4.8 passes over hidden nodes when it finds where to draw them, and what is below this one would stay where it was last drawn.
                    Place();
                }
            }
        }

        public void Settle(float share)
        {
            Lift = Approach(Lift, LiftWanted, share);
            Hover = Approach(Hover, HoverWanted, share);
        }

        private static float Approach(float from, float to, float share) => Math.Abs(to - from) <= Settled ? to : from + ((to - from) * share);

        public void Place()
        {
            Node.Position = new Vector3(Position.X, Position.Y + Lift + Hover, Position.Z);
            Node.Rotation = new Vector3(0, Facing, 0);
            HasChanged = false;
        }
    }
}

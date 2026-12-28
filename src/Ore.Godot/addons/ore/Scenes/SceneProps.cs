// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Content;
using Ore.Navigation;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Staging;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Draws the props of scenes: at the bone on which each hangs, and on its way from one to another.</summary>
public sealed partial class SceneProps : Node3D
{
    // After the models, whose bones it reads.
    internal const int Priority = 100;

    // In seconds. It is over before what is let go 0.3 m above the ground strikes that.
    private const float ComesToItsFallIn = 0.15f;

    private readonly WorldHost _host;
    private readonly StagedProps _props;
    private readonly Func<DefinitionId, Node3D?> _createProp;
    private readonly Func<EntityId, string, Transform3D?>? _findBone;
    private readonly Func<EntityId, IReadOnlyList<DefinitionId>, string?>? _findHold;
    private readonly Dictionary<EntityId, Shown> _shown = [];
    private readonly List<StagedPropInWorld> _found = [];
    private readonly List<EntityId> _gone = [];
    private readonly HashSet<string> _told = [];
    private FrameFraction _fraction;
    private long? _tick;

    /// <param name="host">Which shows the world.</param>
    /// <param name="props">What <see cref="StagingRules.AddStaging"/> has given.</param>
    /// <param name="createProp">Makes the node of a prop, by the id of its entity, or gives null for one that is not seen. At a bone it has the origin and the axes of the bone, as what somebody holds, so give what lies in the palm or hovers over it an offset within the node. What
    /// has a <c>projectile</c> flies with its +Z axis ahead. A prop that stands for what somebody wears has the id of that item, so give what <see cref="BodyModels"/> gets for what a body holds.</param>
    /// <param name="findBone">Gives a bone of somebody as it is drawn, such as with <see cref="BodyModel.FindDrawnBone"/>, or null if their model has none with this name. A prop is then where
    /// the simulation has it.</param>
    /// <param name="findHold">Gives the bone in which somebody holds an item with some marks, such as with <see cref="BodyModel.FindHold"/>, or null. A prop that stands for the item leaves from there and comes back to it.</param>
    public SceneProps(WorldHost host, StagedProps props, Func<DefinitionId, Node3D?> createProp, Func<EntityId, string, Transform3D?>? findBone = null,
        Func<EntityId, IReadOnlyList<DefinitionId>, string?>? findHold = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(props);
        ArgumentNullException.ThrowIfNull(createProp);
        (_host, _props, _createProp, _findBone, _findHold) = (host, props, createProp, findBone, findHold);
        ProcessPriority = Priority;
    }

    public override void _EnterTree() => _host.WorldShown += Clear;

    public override void _ExitTree() => _host.WorldShown -= Clear;

    public override void _Process(double delta)
    {
        if (_host.World is not { } world)
        {
            return;
        }
        WorldView view = world.View;
        float part = _fraction.Follow(view);
        if (_tick != view.Tick)
        {
            _tick = view.Tick;
            Follow(view);
        }
        foreach (Shown one in _shown.Values)
        {
            Draw(view, one, part);
        }
    }

    /// <summary>Finds where a prop was drawn last, such as for those who look at it, or gives null if it is not seen.</summary>
    /// <param name="prop">The prop.</param>
    public System.Numerics.Vector3? FindDrawnPosition(EntityId prop) =>
        _shown.TryGetValue(prop, out Shown? one) && one is { Holder.Visible: true, Before: { } drawn } ? drawn.Origin.ToNumerics() : null;

    /// <summary>Whether it hangs on an arm of somebody, or is on its way there or from there, so that it moves with that arm.</summary>
    internal bool HangsOn(EntityId prop, EntityId who, BodyModel model, BodySide arm)
    {
        if (!_shown.TryGetValue(prop, out Shown? one))
        {
            return false;
        }
        return IsOn(one.Prop.To?.First) || IsOn(one.Prop.To?.Second) || (one.IsUnderWay && (IsOn(one.Prop.From?.First) || IsOn(one.Prop.From?.Second)));

        bool IsOn(BodyAnchor? at) => at is { } anchor && anchor.Of == who && (IsHold(one, anchor) ? one.Hold : anchor.Bone) is { } bone && model.IsOnArm(arm, bone);
    }

    private void Follow(WorldView world)
    {
        _props.Find(world, _found);
        _gone.Clear();
        foreach ((EntityId id, Shown one) in _shown)
        {
            // One that has struck is drawn over the last step too.
            if (one.IsOver || !one.IsUnderWay)
            {
                _gone.Add(id);
            }
            one.IsOver = true;
        }
        foreach (StagedPropInWorld prop in _found)
        {
            _gone.Remove(prop.Id);
            if (!_shown.TryGetValue(prop.Id, out Shown? one))
            {
                one = new Shown(prop, Create(prop.What));
                TakeFromWearer(one);
                _shown.Add(prop.Id, one);
            }
            else if (one.Prop.Way != prop.Way || one.Prop.Since != prop.Since)
            {
                one.Begin(prop);
            }
            (one.Prop, one.IsOver) = (prop, false);
        }
        foreach (EntityId id in _gone)
        {
            Shown one = _shown[id];
            // Told at the end, since a model may get its bones some frames later.
            if (one.LacksBone is { } bone && _told.Add(bone))
            {
                GD.PushWarning($"A prop of a scene hung on the bone '{bone}', which the model of whoever had it lacks.");
            }
            one.Free();
            _shown.Remove(id);
        }
    }

    // It is as large as they held it, and begins where that was.
    private void TakeFromWearer(Shown one)
    {
        StagedPropInWorld prop = one.Prop;
        if (prop.StandsFor is not { } stands || (one.Hold = _findHold?.Invoke(stands.Wearer, prop.Marks)) is not { } hold || _findBone?.Invoke(stands.Wearer, hold) is not { } drawn)
        {
            return;
        }
        one.Size = drawn.Basis.Scale.X;
        if (prop.Falls || prop.Tumble is not null || (prop.From is { } from && IsHold(one, from.First)))
        {
            one.Before = drawn.Orthonormalized();
            one.Begin(prop);
        }
    }

    private static bool IsHold(Shown one, BodyAnchor at) => one.Prop.StandsFor is { } stands && at.Of == stands.Wearer && at.Bone == stands.Slot;

    private void Draw(WorldView world, Shown one, float part)
    {
        StagedPropInWorld prop = one.Prop;
        float seconds = SecondsSince(world, prop.Since, part);
        float share = prop.Seconds > 0 ? Math.Min(seconds / prop.Seconds, 1) : 1;
        Vector3 start = FindPlace(world, prop.From, prop.Start, one, out _);
        Vector3 end = FindPlace(world, prop.To, prop.End, one, out Quaternion? held);
        one.IsUnderWay = share < 1;
        Vector3 position = prop.Tumble is { } fall ? fall.PositionBefore.ToGodot().Lerp(fall.Position.ToGodot(), part) : prop.GetPoint(start.ToNumerics(), end.ToNumerics(), seconds).ToGodot();
        if (one.IsNew)
        {
            // What goes on from where it was drawn does not jump, also if the simulation has it elsewhere.
            one.Offset = one.Before is { } before && (prop.Seconds > 0 || prop.Tumble is not null) ? before.Origin - position : Vector3.Zero;
            one.IsNew = false;
        }
        float comes = prop.Tumble is null ? share : Math.Min(seconds / ComesToItsFallIn, 1);
        position += one.Offset * (1 - comes);
        Quaternion turn = prop.Tumble is { } tumble ? FindTurn(one, tumble, part, comes) : FindTurn(one, held, start, end, seconds, share);
        float scale = prop.GetScale(SecondsSince(world, prop.ScaleSince, part));
        one.Before = new Transform3D(new Basis(turn), position);
        // Godot has no turn for a size of 0.
        one.Holder.Visible = scale > 1e-3f;
        if (one.Holder.Visible)
        {
            one.Holder.Transform = new Transform3D(new Basis(turn).Scaled(Vector3.One * scale * one.Size), position);
        }
    }

    // The simulation does not know how it was turned in the hand.
    private static Quaternion FindTurn(Shown one, in PropTumble tumble, float part, float comes)
    {
        Quaternion falls = tumble.OrientationBefore.ToGodot().Normalized().Slerp(tumble.Orientation.ToGodot().Normalized(), part);
        return one.TurnBefore is { } before ? before.Slerp(falls, comes) : falls;
    }

    private static Quaternion FindTurn(Shown one, Quaternion? held, Vector3 start, Vector3 end, float seconds, float share)
    {
        StagedPropInWorld prop = one.Prop;
        if (prop.Falls)
        {
            Quaternion before = one.TurnBefore ?? held ?? Quaternion.Identity;
            return before.Slerp(one.FindLying(before), share);
        }
        (System.Numerics.Vector3 from, System.Numerics.Vector3 to) = (start.ToNumerics(), end.ToNumerics());
        if (share >= 1 && held is { } hand)
        {
            one.InHand ??= prop.GetTurnInHand(from, to, hand.ToNumerics());
        }
        return prop.GetTurn(from, to, seconds, one.TurnBefore?.ToNumerics(), held?.ToNumerics(), one.InHand).ToGodot();
    }

    // The turn is null if nobody has it there.
    private Vector3 FindPlace(WorldView world, PlaceOnBody? asked, System.Numerics.Vector3 simulated, Shown one, out Quaternion? held)
    {
        held = null;
        if (asked is not { Point: null } place)
        {
            return simulated.ToGodot();
        }
        Vector3 first = FindEnd(world, place.First, place.IsOnOne ? simulated : _props.FindPosition(world, place.First) ?? simulated, one, out Quaternion turn);
        held = turn;
        if (place.Second is not { } other)
        {
            return first;
        }
        if (_host.TryGetNode(place.First.Of, out Node3D? body))
        {
            held = body.GetGlobalTransformInterpolated().Basis.GetRotationQuaternion();
        }
        return first.Lerp(FindEnd(world, other, _props.FindPosition(world, other) ?? simulated, one, out _), place.Share);
    }

    private Vector3 FindEnd(WorldView world, BodyAnchor at, System.Numerics.Vector3 simulated, Shown one, out Quaternion turn)
    {
        turn = Quaternion.Identity;
        if (!_host.TryGetNode(at.Of, out Node3D? body) || !world.Exists(at.Of) || !world.TryGetPlace(at.Of, out NavigationPlace place))
        {
            return simulated.ToGodot();
        }
        if ((IsHold(one, at) ? one.Hold : at.Bone) is { } bone && _findBone is not null)
        {
            if (_findBone(at.Of, bone) is { } drawn)
            {
                one.LacksBone = null;
                turn = drawn.Basis.Orthonormalized().GetRotationQuaternion();
                return drawn.Origin;
            }
            one.LacksBone = bone;
        }
        Transform3D seen = body.GetGlobalTransformInterpolated();
        turn = seen.Basis.Orthonormalized().GetRotationQuaternion();
        Vector3 way = (simulated - place.Position).ToGodot();
        // The body turns between two steps, and what is before it goes round with it.
        return seen.Origin + (at.Offset is null ? way : turn * (new Quaternion(Vector3.Up, -world.GetFacing(at.Of)) * way));
    }

    private static float SecondsSince(WorldView world, long since, float part) => Math.Max(0, world.Tick - since - 1 + part) / world.TicksPerSecond;

    private Node3D Create(DefinitionId what)
    {
        // It is drawn between two steps here.
        Node3D holder = new() { PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off, Visible = false };
        if (_createProp(what) is { } node)
        {
            holder.AddChild(node);
        }
        AddChild(holder);
        return holder;
    }

    private void Clear(World world)
    {
        foreach (Shown one in _shown.Values)
        {
            one.Free();
        }
        _shown.Clear();
        _tick = null;
    }

    private sealed class Shown(StagedPropInWorld prop, Node3D holder)
    {
        private Quaternion? _lying;

        public Node3D Holder { get; } = holder;

        public StagedPropInWorld Prop { get; set; } = prop;

        /// <summary>The bone in which whoever wears what it stands for holds that, or null.</summary>
        public string? Hold { get; set; }

        /// <summary>How large what it stands for is in their hand.</summary>
        public float Size { get; set; } = 1;

        /// <summary>Whether its way is not drawn yet.</summary>
        public bool IsNew { get; set; } = true;

        public bool IsUnderWay { get; set; }

        /// <summary>Whether the world has it no longer.</summary>
        public bool IsOver { get; set; }

        /// <summary>Where it was drawn last.</summary>
        public Transform3D? Before { get; set; }

        /// <summary>How it was turned as its way began.</summary>
        public Quaternion? TurnBefore { get; private set; }

        /// <summary>How far from its way it was drawn as that began.</summary>
        public Vector3 Offset { get; set; }

        /// <summary>How it is turned in the hand that has caught it.</summary>
        public System.Numerics.Quaternion? InHand { get; set; }

        public string? LacksBone { get; set; }

        public void Begin(in StagedPropInWorld way)
        {
            (Prop, IsNew, InHand, _lying) = (way, true, null, null);
            TurnBefore = Before?.Basis.GetRotationQuaternion();
        }

        /// <summary>The nearest turn in which its longest side lies on the ground.</summary>
        public Quaternion FindLying(Quaternion before)
        {
            if (_lying is { } known)
            {
                return known;
            }
            Vector3 size = SizeOf(Holder, Transform3D.Identity)?.Size ?? Vector3.Zero;
            Vector3 side = before * (size.X > size.Y && size.X > size.Z ? Vector3.Right : size.Y > size.Z ? Vector3.Up : Vector3.Back);
            Vector3 level = side with { Y = 0 };
            level = level.LengthSquared() > 1e-4f ? level.Normalized() : Vector3.Back;
            _lying = (new Quaternion(side.Normalized(), level) * before).Normalized();
            return _lying.Value;
        }

        public void Free()
        {
            if (IsInstanceValid(Holder))
            {
                Holder.QueueFree();
            }
        }

        private static Aabb? SizeOf(Node node, Transform3D at)
        {
            Aabb? size = node is VisualInstance3D seen ? at * seen.GetAabb() : null;
            foreach (Node child in node.GetChildren())
            {
                if (SizeOf(child, child is Node3D placed ? at * placed.Transform : at) is { } its)
                {
                    size = size?.Merge(its) ?? its;
                }
            }
            return size;
        }
    }
}

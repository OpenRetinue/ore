// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Simulation;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>The nodes of the projectiles of a world. Knows how far each one has been drawn along the line of its step, where it was
/// stopped, and when it is over.</summary>
/// <param name="shownWorld">What the host shows now. A handler that loads another world changes it.</param>
/// <param name="told">Tells the handlers.</param>
internal sealed class ShownProjectiles(Func<World?> shownWorld, ShowTold told)
{
    private readonly Dictionary<EntityId, ShownProjectile> _flying = [];
    private readonly HashSet<EntityId> _unshown = [];
    private readonly List<EntityId> _landed = [];
    private Func<EntityId, Node3D?>? _createProjectile;
    private Action<ProjectileChange, Node3D>? _onHit;

    /// <summary>Told when a node is made for a projectile, with the node.</summary>
    public event Action<EntityId, Node3D>? Appeared;

    /// <summary>Told before the node of a projectile is removed, when the node can still be read.</summary>
    public event Action<EntityId, Node3D>? Went;

    // Pauses with the game, which the host does not.
    public Node Root { get; } = new() { Name = "Projectiles", ProcessMode = Node.ProcessModeEnum.Pausable };

    public bool IsEmpty => _flying.Count == 0;

    public void Clear()
    {
        foreach ((EntityId id, ShownProjectile flying) in _flying)
        {
            told.Remove(Root, id, flying.Visual, Went);
        }
        _flying.Clear();
        _unshown.Clear();
    }

    public void Show(Func<EntityId, Node3D?>? createProjectile, Action<ProjectileChange, Node3D>? onHit)
    {
        _createProjectile = createProjectile;
        _onHit = onHit;
    }

    /// <summary>Takes in the projectiles of the step that was just taken.</summary>
    public void Follow(World world)
    {
        // What was drawn in the last step has been drawn to its end by now.
        Finish(isLate: true);
        if (shownWorld() != world)
        {
            return;
        }
        foreach (ShownProjectile flying in _flying.Values)
        {
            flying.Rest();
        }
        IReadOnlyList<ProjectileChange> changes = world.ProjectileChanges;
        for (int index = 0; index < changes.Count; index++)
        {
            ProjectileChange change = changes[index];
            bool isGone = change.Causes.HasFlag(ProjectileChangeCauses.Gone);
            if (isGone ? _unshown.Remove(change.Projectile) : _unshown.Contains(change.Projectile))
            {
                continue;
            }
            if (!_flying.TryGetValue(change.Projectile, out ShownProjectile? flying))
            {
                if (isGone && (change.Causes & (ProjectileChangeCauses.New | ProjectileChangeCauses.Put)) == 0)
                {
                    continue;
                }
                Node3D? node = null;
                try
                {
                    node = _createProjectile?.Invoke(change.Projectile);
                }
                catch (Exception error)
                {
                    GD.PushError(error.ToString());
                }
                if (node is null)
                {
                    if (!isGone)
                    {
                        _unshown.Add(change.Projectile);
                    }
                    continue;
                }
                flying = new ShownProjectile(node);
                _flying[change.Projectile] = flying;
                flying.Follow(change);
                flying.Draw(0);
                Root.AddChild(node);
                told.Tell(Appeared, change.Projectile, node);
                continue;
            }
            if (ShowTold.IsHeld(Root, flying.Visual))
            {
                flying.Follow(change);
                flying.Draw(0);
            }
        }
    }

    /// <summary>Draws each along its line up to the part of the step that Godot has reached.</summary>
    public void Draw(float part)
    {
        foreach (ShownProjectile flying in _flying.Values)
        {
            if (ShowTold.IsHeld(Root, flying.Visual))
            {
                flying.Draw(part);
            }
        }
        Finish(isLate: false);
    }

    // A node is drawn to its end when its part of the step is over. One that is late is finished by the next step.
    private void Finish(bool isLate)
    {
        _landed.Clear();
        // Made only when needed. A hit handler can show another world, which finishes again, so they are not kept between calls.
        List<(ProjectileChange Hit, Node3D Node)>? hits = null;
        List<(EntityId Id, Node3D Node)>? removed = null;
        foreach ((EntityId id, ShownProjectile flying) in _flying)
        {
            if (!ShowTold.IsHeld(Root, flying.Visual))
            {
                _landed.Add(id);
                if (shownWorld()?.Exists(id) == true)
                {
                    _unshown.Add(id);
                }
            }
            else if (isLate || flying.IsDrawnToEnd)
            {
                flying.DrawToEnd();
                if (flying.TakeHit() is { } hit && _onHit is not null)
                {
                    (hits ??= []).Add((hit, flying.Visual));
                }
                if (flying.IsGone)
                {
                    _landed.Add(id);
                    (removed ??= []).Add((id, flying.Visual));
                }
            }
        }
        foreach (EntityId id in _landed)
        {
            _flying.Remove(id);
        }
        if (hits is null && removed is null)
        {
            return;
        }
        // A handler may load another world, which changes what is flying, so none is called while it is gone through.
        World? world = shownWorld();
        foreach ((ProjectileChange hit, Node3D node) in hits ?? [])
        {
            if (shownWorld() == world && GodotObject.IsInstanceValid(node))
            {
                try
                {
                    _onHit!(hit, node);
                }
                catch (Exception error)
                {
                    GD.PushError(error.ToString());
                }
            }
        }
        // Told of nothing once another world is shown: they belong to the one before, and are only freed.
        bool isStillShown = shownWorld() == world;
        foreach ((EntityId id, Node3D node) in removed ?? [])
        {
            if (isStillShown)
            {
                told.Remove(Root, id, node, Went);
            }
            else
            {
                ShowTold.FreeUnlessTaken(Root, node);
            }
        }
    }

    /// <summary>The rotation of what flies so, with its +Z axis ahead.</summary>
    public static Quaternion TurnAlong(Vector3 velocity)
    {
        Vector3 way = velocity.Normalized();
        Vector3 up = Math.Abs(way.Y) > 0.99f ? Vector3.Forward : Vector3.Up;
        return Basis.LookingAt(-way, up).GetRotationQuaternion();
    }

    /// <summary>What was last shown of a projectile.</summary>
    private sealed class ShownProjectile
    {
        private System.Numerics.Vector3 _before;
        private System.Numerics.Vector3 _position;
        private float _fraction = 1;
        private float _part;
        private Quaternion _turnBefore;
        private Quaternion _turn;
        private bool _turnsAtOnce = true;
        private ProjectileChange? _hit;

        public ShownProjectile(Node3D node)
        {
            Visual = node;
            // It does not follow Godot's interpolation, which would not end it where it was stopped.
            node.PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off;
        }

        public Node3D Visual { get; }

        public bool IsGone { get; private set; }

        public bool IsDrawnToEnd => _part >= _fraction;

        public void Follow(in ProjectileChange change)
        {
            (_before, _position, _fraction, _part) = (change.PositionBefore, change.Position, change.Fraction, 0);
            IsGone = change.Causes.HasFlag(ProjectileChangeCauses.Gone);
            _hit = change.Causes.HasFlag(ProjectileChangeCauses.Hit) ? change : null;
            _turnBefore = _turn;
            if (change.Velocity.LengthSquared() > 0)
            {
                _turn = TurnAlong(change.Velocity.ToGodot());
                if (_turnsAtOnce || change.Causes.HasFlag(ProjectileChangeCauses.Put))
                {
                    _turnBefore = _turn;
                }
                _turnsAtOnce = false;
                Visual.Quaternion = _turnBefore;
            }
            // Whatever has bounced or was turned away points its new way from there on.
            _turnsAtOnce |= change.Causes.HasFlag(ProjectileChangeCauses.Hit) || change.Causes.HasFlag(ProjectileChangeCauses.Deflected);
        }

        // It was not in the list in this step, so it is where it was.
        public void Rest()
        {
            (_before, _turnBefore, _fraction, _part) = (_position, _turn, 0, 0);
            _hit = null;
            IsGone = false;
        }

        public ProjectileChange? TakeHit()
        {
            ProjectileChange? hit = _hit;
            _hit = null;
            return hit;
        }

        public void DrawToEnd() => Draw(_fraction);

        public void Draw(float part)
        {
            _part = part;
            float share = _fraction > 0 ? Math.Min(part / _fraction, 1) : 1;
            Visual.Position = System.Numerics.Vector3.Lerp(_before, _position, share).ToGodot();
            if (_turnBefore != _turn)
            {
                Visual.Quaternion = _turnBefore.Slerp(_turn, share);
            }
        }
    }
}

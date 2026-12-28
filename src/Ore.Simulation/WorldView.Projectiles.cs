// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Combat;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads projectiles.</content>
public sealed partial class WorldView
{
    /// <summary>How far from the point on which somebody stands an area can still reach them at most, in metres, such as for the radius in which to look for volumes that may touch them.</summary>
    /// <param name="who">Who stands there.</param>
    [NoAllocation]
    public float GetReachOf(EntityId who) => _runner.OnGround.GetReachOf(who);

    /// <summary>Where a projectile is, how it flies and how long it still does.</summary>
    /// <exception cref="InvalidOperationException">It is not a projectile, or the rule has asked to change it in this call.</exception>
    public Projectile GetProjectile(EntityId projectile) => _runner.Projectiles.ProjectileOf(Get(projectile, _runner.Projectiles.ProjectileKind));

    /// <summary>As <see cref="GetProjectile"/>, if an entity is a projectile.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool TryGetProjectile(EntityId entity, out Projectile projectile)
    {
        bool isProjectile = TryGet(entity, _runner.Projectiles.ProjectileKind, out ProjectileState state);
        projectile = isProjectile ? _runner.Projectiles.ProjectileOf(state) : default;
        return isProjectile;
    }

    internal ProjectileDeflection? AskToDeflect(in ArrivingProjectile arriving, RandomNumbers random, out EntityId rule) =>
        _runner.Questions.Deflect(arriving, random, out rule);

    internal Intercepted? AskToIntercept(in ArrivingAttack attack, RandomNumbers random) => _runner.Questions.Intercept(attack, random);

    /// <summary>Whether a projectile could strike somebody if it met them now, by <see cref="ProjectileOptions.Meets"/> and by whom it has struck already.</summary>
    /// <exception cref="InvalidOperationException">It is not a projectile.</exception>
    public bool CanStrike(EntityId projectile, EntityId who) => _runner.Projectiles.CanStrike(projectile, who);

    /// <summary>Whether a projectile has struck somebody already and cannot strike them again yet.</summary>
    /// <exception cref="InvalidOperationException">It is not a projectile.</exception>
    public bool HasStruck(EntityId projectile, EntityId who) => _runner.Projectiles.HasStruck(projectile, who);

    internal ProjectileState StateOf(in Projectile projectile) => _runner.Projectiles.StateOf(projectile);

    /// <summary>Finds the projectiles that fly near a point, such as to draw where they are. None that is away is among them.</summary>
    /// <param name="point">The point, in world coordinates.</param>
    /// <param name="radius">How far the surface of a projectile may be from the point, in metres.</param>
    /// <param name="found">Gets the projectiles in place of what it has, the one that was created first before the others.</param>
    public void FindProjectiles(Vector3 point, float radius, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Projectiles.FindProjectiles(point, radius, found);
    }

    /// <summary>Finds the projectiles that circle around somebody who holds them, as <see cref="ProjectileCircle.IsHeld"/> says. None that is away is among them. It costs nothing while nobody holds any.</summary>
    /// <param name="around">Who holds them.</param>
    /// <param name="found">Gets the projectiles in place of what it has, the one that was created first before the others.</param>
    public void FindCircling(EntityId around, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Projectiles.FindCircling(around, found);
    }

    /// <summary>A number that rises whenever a projectile is made, flies on, is changed, leaves the world or returns to it, or is gone. An answer that was worked out from the projectiles alone holds as long as it stays the same. It
    /// is not comparable after loading.</summary>
    public long RevisionOfProjectiles => _runner.Projectiles.Revision;

    /// <summary>Finds the projectiles that may come to somebody: those that are aimed at them, and those that would pass over or under them or through them on their way, however their speed changes. Walls do not count.
    /// None that is away or circles is among them.</summary>
    /// <param name="who">Whom they may be aimed at.</param>
    /// <param name="body">The space in which they would be struck.</param>
    /// <param name="found">Gets the projectiles in place of what it has, the one that was created first before the others.</param>
    public void FindProjectilesToward(EntityId who, in TargetShape body, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Projectiles.FindProjectilesToward(who, body, found);
    }

    /// <summary>Finds whom a projectile passes over: all whom it has struck so far, those for whom somebody has stepped in, and those of <see cref="NewEntity.SplitFrom"/> and <see cref="NewEntity.PassesOver"/>. They may be gone.</summary>
    /// <param name="projectile">The projectile.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindStruck(EntityId projectile, List<WeakId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Projectiles.FindStruck(projectile, found);
    }
}

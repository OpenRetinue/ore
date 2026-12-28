// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Incoming;

/// <summary>Which shots reach somebody and how soon, kept for all who ask about them until a projectile or the space of that one changes. Whose shot it is does not count here.</summary>
internal sealed class ReachingShots
{
    private readonly Dictionary<EntityId, (TargetShape Body, int First, int Count)> _targets = [];
    private readonly List<(EntityId Shot, float Seconds)> _shots = [];
    private (long Tick, long Projectiles) _asOf;

    public static ReachingShots Of(WorldView world) => world.PerWorld<ReachingShots>();

    /// <summary>One of those that <see cref="Find"/> has found.</summary>
    public (EntityId Shot, float Seconds) this[int index] => _shots[index];

    /// <summary>Finds the shots that reach somebody.</summary>
    /// <returns>Where they are in this list until the projectiles change, the one that was created first before the others.</returns>
    [NoAllocation]
    public (int First, int Count) Find(WorldView world, EntityId who, in TargetShape body)
    {
        (long, long) now = (world.Tick, world.RevisionOfProjectiles);
        if (_asOf != now)
        {
            _asOf = now;
            _targets.Clear();
            _shots.Clear();
        }
        if (_targets.TryGetValue(who, out (TargetShape Body, int First, int Count) known) && known.Body == body)
        {
            return (known.First, known.Count);
        }
        using RentedList<EntityId> near = new();
        world.FindProjectilesToward(who, body, near.List);
        int first = _shots.Count;
        foreach (EntityId one in near.List)
        {
            Projectile shot = world.GetProjectile(one);
            float seconds = IncomingShots.GetSeconds(shot, body, isTarget: shot.Target == who);
            if (float.IsFinite(seconds))
            {
                _shots.Add((one, seconds));
            }
        }
        _targets[who] = (body, first, _shots.Count - first);
        return (first, _shots.Count - first);
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Lists for presentation how projectiles have flown, come and gone since the list before.</summary>
internal sealed class ProjectileChangeList(RuleRunner runner, StateKind<ProjectileState> kind)
{
    private readonly RuleRunner _runner = runner;
    private readonly StateKind<ProjectileState> _kind = kind;
    private readonly List<ProjectileChange> _listed = [];
    private readonly Dictionary<EntityId, SeenProjectile> _seen = [];

    // Since the last list: how projectiles have flown, and which have returned or were loaded.
    private readonly Dictionary<EntityId, ProjectileChange> _flights = [];
    private readonly HashSet<EntityId> _put = [];
    private long _listsMade;

    public IReadOnlyList<ProjectileChange> Listed => _listed;

    /// <summary>Notes that a projectile has come back or was loaded, so that it is not drawn as new.</summary>
    public void NotePut(EntityId entity)
    {
        if (_runner.Store.Has(entity, _kind))
        {
            _put.Add(entity);
        }
    }

    /// <summary>Notes how a projectile has flown in this step.</summary>
    public void NoteFlight(in ProjectileChange flight) => _flights[flight.Projectile] = flight;

    public void List()
    {
        _listed.Clear();
        _listsMade++;
        foreach (EntityId projectile in _runner.Store.With(_kind))
        {
            bool isHere = _runner.Exists(projectile) && !_runner.IsAway(projectile);
            bool wasHere = _seen.ContainsKey(projectile);
            bool hasFlown = _flights.TryGetValue(projectile, out ProjectileChange change);
            if (!hasFlown)
            {
                ProjectileState state = _runner.Store.Get(projectile, _kind);
                change = new(
                    projectile, default, state.Position, state.Position, state.Velocity, isHere ? 1 : 0, default, default);
            }
            ProjectileChangeCauses causes = change.Causes
                | (isHere ? ProjectileChangeCauses.None : ProjectileChangeCauses.Gone)
                | (_put.Contains(projectile) ? ProjectileChangeCauses.Put
                    : wasHere ? ProjectileChangeCauses.None
                    : ProjectileChangeCauses.New);
            if (hasFlown || (isHere ? causes != ProjectileChangeCauses.None : wasHere))
            {
                _listed.Add(change with { Causes = causes });
            }
            if (isHere)
            {
                _seen[projectile] = new(change.Position, _listsMade);
            }
            else
            {
                _seen.Remove(projectile);
            }
        }
        foreach ((EntityId projectile, SeenProjectile seen) in _seen)
        {
            if (seen.List != _listsMade)
            {
                _listed.Add(new(
                    projectile, ProjectileChangeCauses.Gone, seen.Position, seen.Position, Vector3.Zero, 0, default, default));
                _seen.Remove(projectile);
            }
        }
        _flights.Clear();
        _put.Clear();
    }

    private readonly record struct SeenProjectile(Vector3 Position, long List);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

// Shots are made so often that what is needed until they land is used again.
internal sealed partial class RuleRunner
{
    private readonly ArrayStock<StateValue> _statesOfShots = new();
    private readonly ArrayStock<RuleParameters> _rulesOfShots = new();
    private readonly ArrayStock<ClaimSet> _claimsOfShots = new();
    private readonly Stack<StateKind<ProjectileState>.Reused> _flights = [];

    // What a record, a name or facts add is not made room for.
    private static bool IsPlainShot(NewEntity entity) =>
        entity is { Projectile: not null, Item: null, Body: null, Hitbox: null, BoundingRadius: null, Place: null, Volume: null, IsGroup: false, Name: null, Record: null, Facts.Count: 0, Given.Count: 0 };

    private EntityId AskToCreateShot(NewEntity entity, EntityId asker, Lasts lasts)
    {
        ProjectileState flight = Projectiles.StateOfNew(entity.Projectile!.Value);
        StateValue? struck = entity is { SplitFrom: null, PassesOver: null } ? null : Projectiles.StruckOfNew(entity.SplitFrom, entity.PassesOver);
        EntityId id = Reserve(asker, lasts);
        RuleParameters[] rules = _rulesOfShots.Rent(entity.Rules.Count);
        ClaimSet[] claims = _claimsOfShots.Rent(rules.Length);
        try
        {
            for (int index = 0; index < rules.Length; index++)
            {
                rules[index] = entity.Rules[index];
                _schema.RuleOf(rules[index]).GetDuration(rules[index]);
                claims[index] = DeclaredClaims(rules[index], id, isOfStep: false);
            }
        }
        catch
        {
            DropNew(id);
            throw;
        }
        int own = entity.States.Count;
        StateValue[] states = _statesOfShots.Rent(own + (struck is null ? 1 : 2));
        for (int index = 0; index < own; index++)
        {
            states[index] = entity.States[index];
        }
        StateKind<ProjectileState>.Reused reused = _flights.TryPop(out StateKind<ProjectileState>.Reused? free) ? free : new(_schema.Projectile);
        reused.Value = flight;
        states[own] = reused;
        if (struck is not null)
        {
            states[^1] = struck;
        }
        Ask(new RuleRequest(RuleRequestKind.Create, id, asker) { Rules = rules, RuleClaims = claims, States = states, IsShot = true, Lasts = lasts });
        return id;
    }

    // Only once it has landed or was refused. One that failed on the way is left to the collector.
    private void ReuseShot(in RuleRequest request)
    {
        foreach (StateValue state in request.States!)
        {
            if (state is StateKind<ProjectileState>.Reused flight)
            {
                _flights.Push(flight);
            }
        }
        _statesOfShots.Return(request.States);
        _rulesOfShots.Return(request.Rules!);
        _claimsOfShots.Return(request.RuleClaims!);
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads conditions and other claims.</content>
public sealed partial class WorldView
{
    /// <summary>Whether something holds somebody, such as a stun, see <see cref="ClaimOptions.HoldsTarget"/>.</summary>
    public bool IsHeld(EntityId who) => _runner.IsHeld(who);

    /// <summary>Whether something has left the active world and not returned.</summary>
    public bool IsAway(EntityId entity) => _runner.IsAway(entity);

    /// <summary>Whether something came into the world in this step, so that no picture has shown it yet.</summary>
    public bool CameInThisStep(EntityId entity) => _runner.CameInThisStep(entity);

    /// <summary>Whether somebody can act: neither down, dead nor away. Without life in the game nobody is down.</summary>
    public bool IsUp(EntityId who) => Exists(who) && !IsAway(who) && _runner.ConditionOf(who) == LifeCondition.Up;

    /// <summary>Whether somebody is dead. Without life in the game nobody is.</summary>
    public bool IsDead(EntityId who) => _runner.ConditionOf(who) == LifeCondition.Dead;

    /// <summary>Whether a claim of a kind is held on an entity, such as whether somebody is stunned.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool Has(EntityId entity, ClaimKind kind) => !GetClaims(entity, kind).IsEmpty;

    /// <summary>Whether somebody can notice, strike and choose somebody else, as far as the claim of
    /// <see cref="RuleSchemaBuilder.AddUntargetable"/> says. It stops everybody but its target and the members of the target's group.</summary>
    /// <param name="who">Who would do it. Whoever is gone is in no group.</param>
    /// <param name="target">Whom they would do it to.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to change such a claim in this call.</exception>
    public bool CanTarget(EntityId who, EntityId target) => _runner.CanTarget(who, target);

    /// <summary>At which share of its speed the world should run, from the slowest of the rules that slow time, such as <see cref="Amounts.SlowTime"/>, or 1 without any. The host carries it
    /// out, since a step is as long as ever.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change such a claim in this call.</exception>
    public float GetTimeScale() => _runner.GetTimeScale();

    /// <summary>The claims of a kind that are held on an entity, the earliest first. Those of sleeping rules are set aside and not
    /// among them. They may be read until the call ends.</summary>
    /// <exception cref="ArgumentException">The kind is not declared.</exception>
    /// <exception cref="InvalidOperationException">The rule has asked to change them in this call.</exception>
    public ReadOnlySpan<HeldClaim> GetClaims(EntityId entity, ClaimKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return _runner.ClaimsOn(entity, kind);
    }

    /// <summary>The values of the claims that <see cref="GetClaims"/> gives, in the same order.</summary>
    /// <inheritdoc cref="GetClaims" path="/exception"/>
    public ReadOnlySpan<T> GetClaimValues<T>(EntityId entity, ClaimKind<T> kind)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(kind);
        return _runner.ClaimValuesOn(entity, kind);
    }

    /// <summary>Why somebody who is held cannot begin an order that a rule gives, or the game by default. Null if they can.</summary>
    internal Refusal? CheckHolds(in Attach order, EntityId by) => _runner.CheckHolds(order with { Asker = by });

    internal Refusal? CheckClaims(in ClaimRequest request) => _runner.CheckClaims(request);

    internal bool IsHeldAway(EntityId entity) => _runner.IsHeldAway(entity);
}

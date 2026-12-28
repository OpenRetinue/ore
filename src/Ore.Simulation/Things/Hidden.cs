// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Its owner, a person or a thing, is not seen, as <see cref="HidingRules.IsHidden"/> tells the picture. They are still there, so that others can notice them
/// and strike them, unless it says otherwise. Content calls it <c>things:hidden</c>, and <see cref="HidingRules.AddHiding"/> adds it.</summary>
public sealed record Hidden : RuleParameters
{
    /// <summary>Whether others walk into them. If not, walkers and arrivals pass through a person, and a volume with <see cref="Blocks"/> closes neither the ground nor
    /// sight. Of several on one owner, one that says so is enough.</summary>
    public bool InTheWay { get; init; } = true;

    /// <summary>Whether everybody can notice, strike and choose them. If not, only the members of their group can, as <see cref="WorldView.CanTarget"/> tells. Of several on
    /// one owner, one that says so is enough.</summary>
    public bool Targetable { get; init; } = true;
}

internal sealed class HiddenRule(TellOperation<HiddenChanged> tellChanged, BodyMovement? movement, ConditionKind untargetable) : Rule<Hidden>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<FellAsleep>, IReactTo<Ended>
{
    public const string Name = "things:hidden";

    private readonly BodyMovement? _movement = movement;
    private readonly TellOperation<HiddenChanged> _tellChanged = tellChanged;
    private readonly ConditionKind _untargetable = untargetable;

    protected internal override Lifetime? GetLifetime(Hidden parameters) => Lifetime.UntilRemoved;

    protected internal override bool StaysEnded(Hidden parameters) => true;

    protected internal override string? FindFault(Hidden parameters) =>
        !parameters.InTheWay && _movement is null ? "'inTheWay' needs the movement of the game, which AddHiding was not given" : null;

    protected internal override void AddClaims(Hidden parameters, EntityId owner, ClaimList claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        if (!parameters.InTheWay && _movement is not null)
        {
            claims.Add(_movement.Blocking.On(owner, BodyBlocking.NotInTheWay));
        }
        if (!parameters.Targetable)
        {
            claims.Add(_untargetable.On(owner));
        }
    }

    protected internal override SleepReasons GetStaysAwakeWhile(Hidden parameters) => SleepReasons.OwnerDead;

    public void React(RuleContext rule, in Attached happened) => rule.Request(_tellChanged, new HiddenChanged(rule.Owner));

    public void React(RuleContext rule, in Awoke happened) => TellIfIdle(rule, happened.Reasons);

    public void React(RuleContext rule, in FellAsleep happened) => TellIfIdle(rule, happened.Reasons);

    // Whoever is away or held stays hidden.
    private void TellIfIdle(RuleContext rule, SleepReasons reasons)
    {
        if ((reasons & SleepReasons.NeedFails) != SleepReasons.None)
        {
            rule.Request(_tellChanged, new HiddenChanged(rule.Owner));
        }
    }

    public void React(RuleContext rule, in Ended happened)
    {
        // It can also end with what it is bound to, such as a part in a scene that its owner leaves by being removed.
        if (happened.Reason != EndReason.OwnerRemoved && rule.Exists(rule.Owner))
        {
            rule.Request(_tellChanged, new HiddenChanged(rule.Owner));
        }
    }
}

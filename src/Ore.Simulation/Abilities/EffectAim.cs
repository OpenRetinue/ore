// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Where something happens.</summary>
/// <param name="User">Who uses the ability. They can be gone once a shot arrives.</param>
/// <param name="Target">Whom it is done to, or the default for nobody.</param>
/// <param name="Point">The middle of what happens, such as of an area.</param>
internal readonly record struct EffectAim(EntityId User, EntityId Target, Vector3 Point)
{
    /// <summary>From where a blow pushes.</summary>
    public Vector3 From { get; init; }

    /// <summary>Where the ability was aimed, on the ground, or where its shot ended.</summary>
    public Vector3 Aimed { get; init; }

    /// <summary>The direction away from what a shot has struck, or zero if it struck nothing.</summary>
    public Vector3 Normal { get; init; }

    /// <summary>Whether the death of the user does it, who may be gone. <see cref="AbilityShot.From"/> of <see cref="Shot"/> is where their middle was.</summary>
    public bool IsOfDeath { get; init; }

    /// <summary>Whether <see cref="Point"/> is one on the ground that was aimed at some time ago.</summary>
    public bool IsOnGround { get; init; }

    /// <summary>The middle of the area that it is in, if it is in one.</summary>
    public Vector3? Middle { get; init; }

    /// <summary>Whether the area that it is in counted a dead one.</summary>
    public bool IsOfDead { get; init; }

    /// <summary>The numbers that the area it is in has worked out once for what begins with each later, or null.</summary>
    public AbilityShot? Kept { get; init; }

    /// <summary>The share of its harm and its push that a blow has.</summary>
    public float Share { get; init; } = 1;

    /// <summary>The blow of the swing with which the user strikes, or null if that has no blows. What a shot carries has none.</summary>
    public SwungBlow? Blow { get; init; }

    /// <summary>Whether that blow is not the first, so that nothing but the strikes in hand happens.</summary>
    public bool IsLaterBlow { get; init; }

    public bool IsReaction { get; init; }

    /// <summary>The shot that does it, or null for the user.</summary>
    public AbilityShot? Shot { get; init; }

    /// <summary>Whom formulas read as the user, which for a shot is whoever shot it, also if it is that of somebody else by now.</summary>
    public EntityId FormulaUser => Shot?.FormulaUser ?? User;

    /// <summary>Who strikes, if it is not the user.</summary>
    public EntityId? Source { get; init; }

    /// <summary>Whom formulas read as the maker, or null, see <see cref="AbilityShot.Maker"/>.</summary>
    public EntityId? Maker { get; init; }

    /// <summary>The maker if it is their deed, or null.</summary>
    public EntityId? MadeBy => Shot is null ? Maker : Shot.MadeBy;

    /// <summary>Whether no reaction answers it. What a maker does through somebody else is answered by none, or their own could set it off again without end.</summary>
    public bool IsUnanswered => IsReaction || (MadeBy is { } maker && maker != User);

    /// <summary>The item with which it is done, or null. What a shot does where it ends has none.</summary>
    public ItemInUse? Item { get; init; }

    /// <summary>The item from which its shots can leave, since it is used for them, or the default. Unlike <see cref="Item"/> it is known for those that leave later.</summary>
    public EntityId ShootsWith { get; init; }

    /// <summary>Where the one was whom the reaction answers, if they are dead or gone and so no target, or null.</summary>
    public WhereStruck? Struck { get; init; }

    /// <summary>The turn of the chain that it is in, or 0.</summary>
    public int Turn { get; init; }

    /// <summary>The harm that the reaction answers which does it, or null.</summary>
    public AnsweredHarm? Harm { get; init; }

    /// <summary>The aim of what is done with the numbers that a shot has kept: where it ends, or by an area, a chain or a death.</summary>
    public static EffectAim Of(AbilityShot kept, EntityId target, Vector3 point) =>
        new(kept.User, target, point) { Shot = kept, Maker = kept.Maker, IsReaction = kept.IsReaction, Harm = kept.Harm };

    /// <summary>Lets formulas read what there is beside the user and the target.</summary>
    public void LendTo(FactScope scope) => (scope.Lent, scope.AlsoLent, scope.Point) = (ChainTurn.Of(Turn) ?? (ILentRole?)Item, Harm, Aimed);
}

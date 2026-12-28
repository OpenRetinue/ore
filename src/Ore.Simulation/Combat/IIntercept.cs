// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Has somebody else take what is about to strike the owner, or whoever wears it, such as a guard who steps in.</summary>
/// <remarks>The rules of the target are asked in the order in which they were attached, once for each shot that touches them, before
/// <see cref="Projectiles.IDeflectProjectiles"/>, and once for each use of an ability that strikes them. The first that names somebody ends the question, and all of the shot
/// or the use is for them. Nobody steps in for them in turn. An attack of a game asks by <see cref="Rules.OperationRolls.AskToIntercept"/>.</remarks>
public interface IIntercept
{
    /// <summary>Says who takes it, or null to let it strike. What the answer uses up counts only if somebody steps in.</summary>
    /// <param name="rule">The use of the rule, with its owner and the state of the world.</param>
    /// <param name="attack">What is about to strike.</param>
    Interception? Intercept(RuleAnswer rule, in ArrivingAttack attack);
}

/// <summary>A shot or the use of an ability that is about to strike somebody.</summary>
/// <param name="Target">Whom it is about to strike, who is not always the owner of the rule that is asked.</param>
/// <param name="Attacker">Who does it, or the default for nobody. They may be gone.</param>
/// <param name="Ability">The ability that is used, or the default for a shot.</param>
/// <param name="Projectile">The shot, or the default for a use.</param>
/// <param name="Point">Where the shot is, or the middle of the target.</param>
public readonly record struct ArrivingAttack(EntityId Target, EntityId Attacker, DefinitionId Ability, EntityId Projectile, Vector3 Point);

/// <summary>Who steps in.</summary>
/// <param name="Guard">Who takes the attack in place of its target.</param>
public readonly record struct Interception(EntityId Guard) : IHasChance
{
    /// <summary>How likely it is, where 1 is always. Nothing is drawn for 0 or less, or for 1 or more.</summary>
    public double Chance { get; init; } = 1;

    /// <summary>The ability of a shot, for <see cref="Intercepted"/>, or the default if it has none.</summary>
    public DefinitionId Ability { get; init; }
}

/// <summary>Somebody has stepped in for somebody else. The hit, the blow or what turns the shot away follows, and is about the guard,
/// unless the shot has struck them on its way already.</summary>
/// <remarks>The target, the guard and the projectile are told, and the attacker as <see cref="AsSource"/>. <see cref="WorldEvents.Listen{TEvent}"/> passes it on for the
/// target and for a projectile, but not once more for the guard.</remarks>
/// <param name="Guard">Who stepped in.</param>
/// <param name="Target">For whom.</param>
/// <param name="Attacker">Whose attack it is, or the default for nobody. They may be gone.</param>
/// <param name="Rule">The rule that did it, which may have ended with it.</param>
/// <param name="Ability">The ability of the attack, or the default for none.</param>
/// <param name="Projectile">The shot, or the default for the use of an ability.</param>
/// <param name="Point">Where the shot was stopped, or the middle of the target.</param>
public readonly record struct Intercepted(EntityId Guard, EntityId Target, EntityId Attacker, EntityId Rule, DefinitionId Ability, EntityId Projectile, Vector3 Point);

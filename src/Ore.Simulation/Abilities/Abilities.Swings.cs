// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

public sealed partial class Abilities
{
    internal NextBlowOperation NextBlow => field ??= new(this);

    /// <summary>The blows of a swing for a use that begins now, or none if the ability strikes with no weapon in hand.</summary>
    internal HarmList<SwungBlow> WorkOutBlows(WorldView world, EntityId user, AbilityDefinition ability, WeaponSwing? swing) =>
        swing is { Blows.Count: > 0 } && PlanOf(ability).HasBlowsOfSwings ? Weapons.WorkOutBlows(world, user, swing, hasSecond: FindWeapon(world, user, IndexOf(BlowWeapon.Second)) is not null) : default;

    internal static int IndexOf(BlowWeapon weapon) => weapon == BlowWeapon.Second ? 1 : 0;

    /// <summary>Whether somebody has the weapon in hand that a blow names, or any if it names none.</summary>
    internal bool HasWeaponFor(WorldView world, EntityId user, in SwungBlow blow) => FindWeapon(world, user, IndexOf(blow.Weapon ?? BlowWeapon.First)) is not null;

    /// <summary>The weapon whose swing was drawn just now, if that has blows, and otherwise the default.</summary>
    internal EntityId FindSwungWith(WorldView world, EntityId user, AbilityDefinition ability, WeaponSwing? swing) =>
        swing is { Blows.Count: > 0 } ? FindSwingingWeapon(world, user, ability) ?? default : default;

    /// <summary>Whether the weapon of the swing is still the one that strikes first, or is in any hand for an ability that takes one hand after the other.</summary>
    internal bool IsSwungWith(WorldView world, EntityId user, AbilityAction action)
    {
        int end = PlanOf(action.Ability.Definition).Weapons == StrikeWeapons.Alternate ? SlotNames.Most : 1;
        for (int index = 0; index < end && FindWeapon(world, user, index) is { } weapon; index++)
        {
            if (weapon == action.SwungWith)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The blow of a use whose weapon has to reach. One that names a weapon which nobody holds is left out, so it does not count.</summary>
    internal BlowOfUse GetBlow(WorldView world, EntityId user, AbilityAction action, int index = 0) =>
        PlanOf(action.Ability.Definition).GetBlow(index < action.Blows.Count && HasWeaponFor(world, user, action.Blows[index]) ? action.Blows[index].Weapon : null);

    // A time of its own that reads something is not known apart from that of the blows, so the use counts as going on.
    private bool HasOnlyBlowsLeft(WorldView world, EntityId rule, AbilityAction action, in AbilityActionState state)
    {
        float own = 0;
        return action.Blows.Count > 1 && state.Shots.Left == 0 && state.Left == default && !PlanOf(action.Ability.Definition).StrikesInArea
            && (state.IsOver || action.Ability.Definition.Lasts is not { } lasts || (TryGetConstant(lasts, out own) && world.GetSecondsOfTimer(rule, AbilityActionTimer.Over) >= own));
    }

    // The shortest range at the effect of all swings that can be drawn, or null if none of them can name the weapon of its first blow.
    private float? FindShortestOfSwings(WorldView world, EntityId user, AbilityDefinition ability)
    {
        if (!Weapons.NamesFirstWeapons || !PlanOf(ability).HasBlowsOfSwings)
        {
            return null;
        }
        float? shortest = null;
        IReadOnlyList<WeaponSwing> swings = FindSwings(world, user, ability);
        for (int index = 0; index < swings.Count; index++)
        {
            BlowWeapon? weapon = swings[index].Blows.Count > 0 ? swings[index].Blows[0].Weapon : null;
            weapon = weapon is { } named && FindWeapon(world, user, IndexOf(named)) is null ? null : weapon;
            float range = GetRange(world, user, ability, PlanOf(ability).GetBlow(weapon))!.Value;
            shortest = Math.Min(shortest ?? range, range);
        }
        return shortest;
    }

    /// <summary>Passes the turn on after a blow that did not reach, for an ability that takes one hand after the other.</summary>
    internal void PassTurn(RuleContext rule, AbilityAction action, in SwungBlow blow)
    {
        if (PlanOf(action.Ability.Definition).Weapons == StrikeWeapons.Alternate
            && FindWeapon(rule.World, rule.Owner, blow.Weapon is { } named ? IndexOf(named) : FindNextWeapon(rule.World, rule.Owner)) is { } weapon)
        {
            rule.Request(RememberHand, new LastHand(rule.Owner, SlotsOf(rule.World, weapon))).MayBeRefused();
        }
    }

    /// <summary>Strikes again with the weapons in hand, for a blow of a swing after the first. Nothing else of the ability happens.</summary>
    internal void StrikeAgain(RuleContext rule, AbilityAction action, AbilityTarget target, in SwungBlow blow)
    {
        AbilityPlan plan = PlanOf(action.Ability.Definition);
        EffectAim aim = AimAt(rule.World, rule.Owner, plan.Ability, target, action.IsReaction) with
        {
            Harm = action.Harm,
            Blow = blow,
            IsLaterBlow = true,
        };
        for (int index = 0; index < plan.Do.Count; index++)
        {
            if (plan.Do[index].StrikesInHand)
            {
                plan.Do[index].DoInTurn(rule, aim);
            }
        }
    }
}

/// <summary>What a range is read about at a blow, in place of the ability alone, so that it is that of the weapon that strikes.</summary>
/// <param name="Ability">The ability.</param>
/// <param name="Weapon">The weapon that the blow names, or null for what the strike of the ability says.</param>
internal sealed record BlowOfUse(AbilityDefinition Ability, BlowWeapon? Weapon);

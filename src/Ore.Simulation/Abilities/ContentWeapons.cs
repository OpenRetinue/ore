// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Finds what somebody strikes with and its numbers in the content, for a game that gives no <see cref="AbilityOptions.GetWeapon"/>.</summary>
internal sealed class ContentWeapons(EntityDefinitions entities, FactNames names, Func<Hands?> getHands)
{
    // As many as there are slots, so that a game whose answer is never null does not stop the world.
    private const int Most = SlotNames.Most;

    private readonly EntityDefinitions _entities = entities;
    private readonly FactNames _names = names;
    private readonly Func<Hands?> _getHands = getHands;
    private readonly Lazy<bool> _hasSwings = new(() => entities.All.Any(static one => one.AllSwings.Any()));

    private readonly Lazy<bool> _namesFirstWeapons = new(() => entities.All.Any(static one => one.AllSwings.Any(static swing => swing.Blows is [{ Weapon: not null }, ..])));

    /// <summary>Whether the first blow of any swing names its weapon, so that the reach before the wind-up depends on what can be drawn.</summary>
    public bool NamesFirstWeapons => _namesFirstWeapons.Value;

    /// <summary>Whether the content has any, so that a strike can do without harm of its own.</summary>
    public bool HasAny => _entities.All.Any(static one => one.Weapon is not null);

    /// <summary>Whether there are any swings, so that a use without them asks for no weapon.</summary>
    public bool HasSwings => _hasSwings.Value;

    /// <summary>Draws one of the swings of a weapon by their weights, or gives the only one. The random numbers go on only if there are several.</summary>
    public WeaponSwing? DrawSwing(WorldView world, RandomNumbers random, EntityId user, EntityId weapon)
    {
        IReadOnlyList<WeaponSwing> swings = FindSwings(world, user, weapon);
        if (swings.Count == 0)
        {
            return null;
        }
        if (swings.Count == 1)
        {
            return swings[0];
        }
        double all = 0;
        for (int index = 0; index < swings.Count; index++)
        {
            all += swings[index].Weight;
        }
        double left = random.NextDouble() * all;
        int drawn = 0;
        while (drawn < swings.Count - 1 && (left -= swings[drawn].Weight) >= 0)
        {
            drawn++;
        }
        return swings[drawn];
    }

    /// <summary>The blows of a swing for a use that begins now. Each comes at least one step after the one before, also if a formula puts it earlier.
    /// One after the first that needs a second weapon is not among them if there is none.</summary>
    public HarmList<SwungBlow> WorkOutBlows(WorldView world, EntityId user, WeaponSwing swing, bool hasSecond)
    {
        HarmList<SwungBlow> blows = default;
        FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, user);
        try
        {
            long latest = -1;
            for (int index = 0; index < swing.Blows.Count; index++)
            {
                SwingBlow blow = swing.Blows[index];
                // The first takes no time, and what comes with the effect goes by its weapon.
                if (index > 0 && blow.Weapon == BlowWeapon.Second && !hasSecond)
                {
                    continue;
                }
                float after = blow.After?.Evaluate(scope) ?? 0;
                SwungBlow made = float.IsFinite(after) ? new(index + 1, Math.Max(0, after), blow.Weapon, blow.Share) : throw new InvalidOperationException($"'{blow.After}' of the swing '{swing.Id}' is {after}, which is no time.");
                if (made.GetStep(world.TicksPerSecond) <= latest)
                {
                    made = made with { After = (float)((latest + 1.0) / world.TicksPerSecond) };
                }
                latest = made.GetStep(world.TicksPerSecond);
                blows.Add(made);
            }
            return blows;
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>The swings that somebody has with a weapon, or none if all are alike.</summary>
    public IReadOnlyList<WeaponSwing> FindSwings(WorldView world, EntityId user, EntityId weapon) =>
        FindNumbers(world, user, weapon)?.Swings is not { } swings ? []
            : swings.Name is not { } name ? swings.Own
            : _entities.TryGet(world, user, out EntityDefinition? kind) && kind.WeaponSwings.TryGetValue(name, out IReadOnlyList<WeaponSwing>? named) ? named : [];

    private WeaponNumbers? FindNumbers(WorldView world, EntityId user, EntityId weapon) =>
        _entities.TryGet(world, weapon == default ? user : weapon, out EntityDefinition? kind) ? kind.Weapon : null;

    /// <summary>The weapons that strike in the hands, in their order, or null after the last. Whoever holds none strikes with what they are, such as a wolf with its teeth,
    /// and has the default.</summary>
    public EntityId? Find(WorldView world, EntityId user, int index)
    {
        if (_getHands()?.TryFindWeapon(world, user, index, out EntityId weapon) == true)
        {
            return weapon;
        }
        return index == 0 && FindNumbers(world, user, weapon: default) is not null ? default(EntityId) : null;
    }

    /// <summary>What <see cref="Find"/> gives, with what it deals.</summary>
    public WeaponBlow? Get(WorldView world, EntityId user, int index) =>
        Find(world, user, index) is { } weapon ? new(weapon, FindNumbers(world, user, weapon) is { } numbers ? WorkOut(world, user, numbers) : new BlowNumbers([])) : null;

    /// <summary>A number of the weapon that somebody strikes with, by the content. Of several that strike at once, the shortest range counts, and otherwise the
    /// number of the first.</summary>
    /// <param name="scope">Who has which role.</param>
    /// <param name="weapons">Which weapons the ability strikes with that asks.</param>
    /// <param name="user">Who strikes.</param>
    /// <param name="name">The number.</param>
    /// <param name="findWeapon">What they strike with.</param>
    /// <param name="next">Which one is next for an ability that strikes with one after the other.</param>
    /// <param name="swing">What was drawn for this use, if a time of it asks.</param>
    public float GetNumber(
        FactScope scope, StrikeWeapons weapons, EntityId user, string name, Func<WorldView, EntityId, int, EntityId?> findWeapon, Func<WorldView, EntityId, int> next, WeaponSwing? swing)
    {
        WorldView world = scope.World;
        if (weapons != StrikeWeapons.All || name != WeaponNumbers.Range)
        {
            return Read(world, user, name, findWeapon(world, user, weapons == StrikeWeapons.Alternate ? next(world, user) : 0), swing);
        }
        float least = float.PositiveInfinity;
        for (int index = 0; index < Most && findWeapon(world, user, index) is { } weapon; index++)
        {
            least = Math.Min(least, Read(world, user, name, weapon, null));
        }
        return float.IsFinite(least) ? least : 0;
    }

    /// <summary>A number of one weapon with what rules add to it, or 0 without a weapon.</summary>
    public float Read(WorldView world, EntityId user, string name, EntityId? weapon, WeaponSwing? swing) =>
        weapon is { } found ? ReadOwn(world, user, name, found, swing) + (float)world.GetAddedToWeapon(found, user, name) : 0;

    private float ReadOwn(WorldView world, EntityId user, string name, EntityId weapon, WeaponSwing? swing)
    {
        Formula? number = null;
        if (FindNumbers(world, user, weapon) is not { } numbers
            || !(swing?.Numbers.TryGetValue(name, out number) == true || numbers.Numbers.TryGetValue(name, out number)))
        {
            return 0;
        }
        FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, user);
        try
        {
            return number!.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
    }

    private BlowNumbers WorkOut(WorldView world, EntityId user, WeaponNumbers weapon)
    {
        FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, user);
        try
        {
            HarmList<HarmRange> parts = default;
            for (int index = 0; index < weapon.Harm.Count; index++)
            {
                AbilityHarm part = weapon.Harm[index];
                float least = Math.Max(0, part.Least.Evaluate(scope));
                parts.Add(new HarmRange(part.Kind, least, Math.Max(0, part.Most?.Evaluate(scope) ?? least), part.Chance));
            }
            return new(parts, weapon.HitChance?.Evaluate(scope) ?? 1, weapon.CriticalChance?.Evaluate(scope) ?? 0, weapon.CriticalFactor?.Evaluate(scope) ?? 2, weapon.CanBeCritical);
        }
        finally
        {
            scope.Return();
        }
    }
}

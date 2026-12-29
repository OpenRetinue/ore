// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Abilities;

/// <summary>What a use of an ability costs, which is amounts, items, a cooldown and a place among what it leaves behind, and whether somebody can pay it.</summary>
/// <param name="abilities">The abilities, which know the plans and work out the numbers.</param>
internal sealed class AbilityPrices(Abilities abilities)
{
    private readonly Abilities _abilities = abilities;

    /// <summary>The cooldown, the costs and the limit of what it leaves behind.</summary>
    public Refusal? CheckPrice(WorldView world, EntityId user, AbilityDefinition ability) =>
        FindPriceProblem(world, user, ability, ignoresCooldown: false, out double number, out string? name) is var kind && kind == default ? null
            : kind == AbilityReasons.CoolingDown ? new Refusal("it is ready in {Number:0.#} s") { Kind = kind, Number = number }
            : kind == AbilityReasons.NotFull ? new Refusal("'{Of}' is not full") { Kind = kind, Number = number, Of = new(name!) }
            : kind == AbilityReasons.TooExpensive ? new Refusal("it costs {Number:0.#} {Of}") { Kind = kind, Number = number, Of = new(name!) }
            : kind == ItemRefusals.NotEnoughItems ? CheckTakes(world, user, ability, saysWhy: true)
            : new Refusal("there can be only {Number}") { Kind = kind, Number = number };

    /// <summary>Whether the cooldown, the costs and the limit let it be used, as <see cref="CheckPrice"/> says, without a refusal.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="ignoresCooldown">Whether it counts as ready.</param>
    /// <param name="kind">The kind of refusal that <see cref="CheckPrice"/> would give, or the default.</param>
    public bool PriceAllows(WorldView world, EntityId user, AbilityDefinition ability, bool ignoresCooldown, out DefinitionId kind)
    {
        kind = FindPriceProblem(world, user, ability, ignoresCooldown, out _, out _);
        return kind == default;
    }

    /// <summary>What it costs somebody or their group, by the names of the amounts.</summary>
    public IReadOnlyList<(string Name, double Cost, AbilityHolder Of)> FindCosts(WorldView world, EntityId user, AbilityDefinition ability)
    {
        if (ability.Costs.Count == 0 && ability.Spends.Count == 0)
        {
            return [];
        }
        List<(string Name, double Cost, AbilityHolder Of)> costs = new(ability.Costs.Count + ability.Spends.Count);
        AddCosts(world, user, ability, costs);
        return costs;
    }

    /// <summary>Adds what it costs somebody or their group, by the names of the amounts.</summary>
    public void AddCosts(WorldView world, EntityId user, AbilityDefinition ability, List<(string Name, double Cost, AbilityHolder Of)> costs)
    {
        foreach ((string name, AbilityCost cost) in _abilities.PlanOf(ability).Costs)
        {
            costs.Add((name, _abilities.Ask(world, user, ability, AbilityNumbers.Cost, cost.Amount), cost.Of));
        }
        for (int index = 0; index < ability.Spends.Count; index++)
        {
            string name = ability.Spends[index];
            costs.Add((name, world.GetMaximum(user, _abilities.Amounts[name]), AbilityHolder.User));
        }
    }

    /// <summary>The items that it uses up now.</summary>
    public IReadOnlyList<ItemTaken> FindTaken(WorldView world, EntityId user, AbilityDefinition ability)
    {
        if (ability.Takes.Count == 0)
        {
            return [];
        }
        List<ItemTaken> taken = new(ability.Takes.Count);
        PlanTakes(world, user, ability, saysWhy: false, taken);
        return taken;
    }

    /// <inheritdoc cref="Abilities.TryGetCooldown"/>
    public static bool TryGetCooldown(WorldView world, EntityId user, AbilityDefinition ability, out CooldownLeft left)
    {
        left = default;
        if (ability.Cooldown is not { } shared)
        {
            return false;
        }
        EntityId group = shared.Of == AbilityHolder.Group ? Abilities.GroupOf(world, user) : default;
        for (int index = 0; index <= shared.Shared.Count; index++)
        {
            DefinitionId name = NameOfCooldown(ability, index);
            if (Cooldowns.TryGet(world, user, name, out CooldownLeft own) && own.Seconds > left.Seconds)
            {
                left = own;
            }
            if (group != default && Cooldowns.TryGet(world, group, name, out CooldownLeft common) && common.Seconds > left.Seconds)
            {
                left = common;
            }
        }
        return left.Seconds > 0;
    }

    /// <summary>Begins its cooldowns.</summary>
    public void BeginCooldowns(RuleContext rule, EntityId user, AbilityDefinition ability)
    {
        if (ability.Cooldown is { } cooldown)
        {
            float seconds = _abilities.GetCooldown(rule.World, user, ability)!.Value;
            EntityId waits = FindWhoWaits(rule.World, user, cooldown);
            for (int index = 0; index <= cooldown.Shared.Count; index++)
            {
                Cooldowns.Begin(rule, waits, NameOfCooldown(ability, index), seconds);
            }
        }
    }

    /// <summary>For how many seconds the ability itself would wait if its cooldowns began now, or 0 without any.</summary>
    public double GetLongestCooldown(WorldView world, EntityId user, AbilityDefinition ability)
    {
        double longest = 0;
        if (ability.Cooldown is { } cooldown)
        {
            float seconds = _abilities.GetCooldown(world, user, ability)!.Value;
            EntityId waits = FindWhoWaits(world, user, cooldown);
            for (int index = 0; index <= cooldown.Shared.Count; index++)
            {
                longest = Math.Max(longest, world.Get(Cooldowns.Seconds, new CooldownSeconds(waits, NameOfCooldown(ability, index), seconds)));
            }
        }
        return longest;
    }

    private static EntityId FindWhoWaits(WorldView world, EntityId user, AbilityCooldown cooldown) =>
        cooldown.Of == AbilityHolder.Group && Abilities.GroupOf(world, user) is var group && group != default ? group : user;

    /// <summary>How many of what it leaves behind somebody can have out, or null for any number.</summary>
    public int? LimitOf(WorldView world, EntityId user, AbilityDefinition ability) =>
        ability.Leaves?.Limit is { } limit ? Math.Max(1, (int)MathF.Round(_abilities.Evaluate(limit, world, user, ability))) : null;

    private DefinitionId FindPriceProblem(WorldView world, EntityId user, AbilityDefinition ability, bool ignoresCooldown, out double number, out string? name)
    {
        (number, name) = (0, null);
        if (!ignoresCooldown && TryGetCooldown(world, user, ability, out CooldownLeft left))
        {
            number = left.Seconds;
            return AbilityReasons.CoolingDown;
        }
        for (int index = 0; index < ability.Spends.Count; index++)
        {
            string spent = ability.Spends[index];
            Amount amount = _abilities.Amounts[spent];
            if (!world.Has(user, amount) || world.Get(user, amount) < world.GetMaximum(user, amount))
            {
                (number, name) = (world.Has(user, amount) ? world.GetMaximum(user, amount) : 0, spent);
                return AbilityReasons.NotFull;
            }
        }
        foreach ((string paid, AbilityCost price) in _abilities.PlanOf(ability).Costs)
        {
            Amount amount = _abilities.Amounts[paid];
            double cost = _abilities.Ask(world, user, ability, AbilityNumbers.Cost, price.Amount);
            EntityId payer = price.Of == AbilityHolder.Group ? Abilities.GroupOf(world, user) : user;
            if (cost > (payer != default && world.Has(payer, amount) ? world.Get(payer, amount) : 0))
            {
                (number, name) = (cost, paid);
                return AbilityReasons.TooExpensive;
            }
        }
        if (CheckTakes(world, user, ability, saysWhy: false) is not null)
        {
            return ItemRefusals.NotEnoughItems;
        }
        if (ability.Leaves?.AtLimit == AbilityAtLimit.Refuses && LimitOf(world, user, ability) is { } limit && Abilities.CountLeft(world, user, ability) >= limit)
        {
            number = limit;
            return AbilityReasons.Limit;
        }
        return default;
    }

    // One with a count of 0 or less takes nothing.
    private void AddTakes(WorldView world, EntityId user, AbilityDefinition ability, List<ItemTake> takes)
    {
        for (int index = 0; index < ability.Takes.Count; index++)
        {
            ItemTake take = ability.Takes[index].For(world, user, _abilities.Evaluate(ability.Takes[index].Count, world, user, ability));
            if (take.Count > 0)
            {
                takes.Add(take);
            }
        }
    }

    // Adds the items that an ability uses up now, or returns why it cannot.
    private Refusal? PlanTakes(WorldView world, EntityId user, AbilityDefinition ability, bool saysWhy, List<ItemTaken> plan)
    {
        if (ability.Takes.Count == 0)
        {
            return null;
        }
        using RentedList<ItemTake> takes = new();
        AddTakes(world, user, ability, takes.List);
        return world.PlanTake(takes.List, user, plan, saysWhy);
    }

    private Refusal? CheckTakes(WorldView world, EntityId user, AbilityDefinition ability, bool saysWhy)
    {
        using RentedList<ItemTaken> plan = new();
        return PlanTakes(world, user, ability, saysWhy, plan.List);
    }

    // The ability itself comes first, and then those that share its cooldown.
    private static DefinitionId NameOfCooldown(AbilityDefinition ability, int index) =>
        index == 0 ? ability.Id : ability.Cooldown!.Shared[index - 1];
}

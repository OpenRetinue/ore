// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Diagnostics.CodeAnalysis;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>The rarities and modifiers of the content.</summary>
public sealed class ItemModifiers
{
    private static readonly Refusal IsHighest = new("there is no higher rarity for it") { Kind = ItemRefusals.NoHigherRarity };

    private readonly Func<EntityDefinitions?> _getDefinitions;
    private readonly Func<IReadOnlyList<ItemRarity>> _rarities;
    private readonly Lazy<ModifierCatalog<RuleParameters>> _catalog;

    internal ItemModifiers(Func<IReadOnlyList<ItemRarity>> rarities, Func<IReadOnlyList<ItemModifier<RuleParameters>>> modifiers, Func<EntityDefinitions?>? getDefinitions = null)
    {
        _getDefinitions = getDefinitions ?? (static () => null);
        Change = new ChangeMadeItemOperation(this, _getDefinitions);
        _rarities = rarities;
        _catalog = new(() => new ModifierCatalog<RuleParameters>(modifiers()));
    }

    internal Formula? Luck { get; set; }

    internal Func<DefinitionId, DefinitionId> GetCurrentRarity { get; init; } = static id => id;

    internal Func<IReadOnlyList<PickedModifier>, IReadOnlyList<PickedModifier>> BringBack { get; init; } = static picked => picked;

    /// <summary>What an item from a record was made with, under the ids of today.</summary>
    public MadeItem WithCurrentIds(MadeItem made)
    {
        ArgumentNullException.ThrowIfNull(made);
        return made with { Rarity = GetCurrentRarity(made.Rarity), Modifiers = BringBack(made.Modifiers) };
    }

    /// <summary>Gives an item that exists another rarity and other modifiers. A rule asks for it with <see cref="RuleContext.Request{TRequest, TOutcome}"/>, and the game with
    /// <see cref="World.Request{TRequest, TOutcome}"/>.</summary>
    public Operation<ChangeMadeItem, MadeItemChanged> Change { get; }

    /// <summary>The rarities, in the order of the content.</summary>
    public IReadOnlyList<ItemRarity> Rarities => _rarities();

    /// <summary>The modifiers of the content. It is known once the game is built.</summary>
    public ModifierCatalog<RuleParameters> Catalog => _catalog.Value;

    /// <summary>The rarity with an id, or null if the content has none.</summary>
    public ItemRarity? FindRarity(DefinitionId id) => Rarities.FirstOrDefault(rarity => rarity.Id == id);

    /// <summary>Rolls what an item of a definition is made with: a rarity by weight among those its level allows, or the wanted one, or the
    /// next lower one if the level does not allow it; then as many modifiers as the rarity draws, of those that fit its marks and level.
    /// There are fewer if fewer fit, and none without a rarity.</summary>
    /// <param name="marks">The marks of the item's definition.</param>
    /// <param name="level">The item level.</param>
    /// <param name="wanted">The rarity that a table asks for, or null to draw one.</param>
    /// <param name="luck">What raises the chance of more modifiers, as in <see cref="ItemRarity.LuckScale"/>.</param>
    /// <param name="random">The random numbers of the world.</param>
    public MadeItem Roll(IReadOnlyList<DefinitionId> marks, int level, ItemRarity? wanted, double luck, RandomNumbers random)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(random);
        return RollAs(marks, level, wanted is null ? RarityChoice.Draw(Rarities, level, random, luck) : RarityChoice.ForLevel(Rarities, wanted, level), luck, random, []);
    }

    private MadeItem RollAs(
        IReadOnlyList<DefinitionId> marks, int level, ItemRarity? rarity, double luck, RandomNumbers random, OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>> named)
    {
        List<PickedModifier> picked = [];
        foreach ((string id, IReadOnlyDictionary<string, ModifierRoll> rolls) in named)
        {
            if (Catalog.TryGet(new(id), out ItemModifier<RuleParameters>? modifier))
            {
                picked.Add(new PickedModifier(modifier.Id, modifier.Roll(random, rolls)));
            }
        }
        if (rarity is null)
        {
            return new MadeItem(level, default, picked);
        }
        return AddDrawn(marks, level, rarity, rarity.DrawCount(level, luck, random), random, picked);
    }

    private MadeItem AddDrawn(IReadOnlyList<DefinitionId> marks, int level, ItemRarity rarity, int count, RandomNumbers random, List<PickedModifier> picked)
    {
        if (count > 0)
        {
            new ModifierPicker<RuleParameters>(Catalog).Pick(ModifierRequest.For(rarity, marks.ToHashSet(), level, count), random, picked);
        }
        return new MadeItem(level, rarity.Id, picked);
    }

    /// <summary>Asks for an item to be raised to the next rarity that is not <see cref="ItemRarity.OnlyNamed"/>. It keeps its modifiers. A number of them is drawn from those of the new
    /// rarity that are more than it has, and the missing ones are drawn as when an item is made. What its definition names in <see cref="EntityDefinition.Made"/> does not count.</summary>
    /// <param name="rule">The rule that asks.</param>
    /// <param name="item">The item.</param>
    /// <param name="by">Who does it, or the default for nobody.</param>
    /// <param name="luck">What raises the chance of more modifiers, as in <see cref="ItemRarity.LuckScale"/>.</param>
    /// <returns>The request, which is refused for what <see cref="FindUpgrade"/> says, and as <see cref="Change"/> is.</returns>
    public Request<MadeItemChanged> Upgrade(RuleContext rule, EntityId item, EntityId by = default, double luck = 0)
    {
        if (FindUpgrade(rule.World, item, out ItemRarity? next) is { } why)
        {
            return rule.Request(Change, new ChangeMadeItem(item, new MadeItem(0, default, [])) { By = by, Why = why });
        }
        _getDefinitions()!.TryGet(rule.World, item, out EntityDefinition? what);
        TryGetMade(rule.World, item, out MadeItem? before);
        List<PickedModifier> picked = [.. before?.Modifiers ?? []];
        int drawn = picked.Count(one => what!.Made?.Modifiers.ContainsKey(one.Modifier.Value) != true);
        int level = LevelOf(what!, before);
        MadeItem made = AddDrawn(what!.Marks, level, next!, next!.DrawCount(level, luck, rule.Random, above: drawn) - drawn, rule.Random, picked);
        return rule.Request(Change, new ChangeMadeItem(item, made) { By = by, FollowsBefore = true, Before = before });
    }

    /// <summary>Finds the rarity to which <see cref="Upgrade"/> would raise an item, such as for a window that shows it.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="item">The item.</param>
    /// <param name="next">The rarity, or null if there is none. It is also given if the item level is too low for it.</param>
    /// <returns>Null, or why it cannot be raised.</returns>
    public Refusal? FindUpgrade(WorldView world, EntityId item, out ItemRarity? next)
    {
        ArgumentNullException.ThrowIfNull(world);
        next = null;
        if (_getDefinitions() is not { } definitions || !world.IsItem(item) || !definitions.TryGet(world, item, out EntityDefinition? what))
        {
            return Refusal.Mistake("it is not an item of the content");
        }
        if (what.Stack > 1 || what.OnlyRarity is not null)
        {
            return IsHighest;
        }
        ItemRarity? now = TryGetMade(world, item, out MadeItem? made) ? FindRarity(made.Rarity) : null;
        next = RarityChoice.Above(Rarities, now?.Rank);
        if (now is null && next is { Counts.Count: 0 })
        {
            // It is what an item without a rarity is already.
            next = RarityChoice.Above(Rarities, next.Rank);
        }
        return next is null ? IsHighest
            : LevelOf(what, made) < next.LeastItemLevel
                ? new Refusal("its item level is too low for the next rarity") { Kind = ItemRefusals.LevelTooLow, Number = next.LeastItemLevel, Of = next.Id }
            : null;
    }

    private static int LevelOf(EntityDefinition what, MadeItem? made) => made?.Level ?? GetLevel(what, drawn: null);

    /// <summary>An item of a definition, made with what <see cref="Roll(IReadOnlyList{DefinitionId}, int, ItemRarity?, double, RandomNumbers)"/> gave. The rules of its modifiers are given by them, and are
    /// matched to the modifiers of the content whenever a world is loaded.</summary>
    public NewEntity Make(EntityDefinitions entities, EntityDefinition definition, MadeItem made, NavigationPlace? place = null)
    {
        ArgumentNullException.ThrowIfNull(entities);
        NewEntity entity = entities.Make(definition, place);
        return entity with { Rules = [.. entity.Rules.Where(static rule => rule is not MakeItem), made], Given = [.. entity.Given, .. GiftsOf(made)] };
    }

    /// <summary>The rules of a new entity that make it what <see cref="EntityDefinition.Made"/> says, where nothing has been rolled for it yet.</summary>
    public static IReadOnlyList<RuleParameters> GetRules(EntityDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Made is null ? [] : [new MakeItem(definition.Id)];
    }

    /// <summary>What an item was made with, if it was made by <see cref="Make"/>.</summary>
    public static bool TryGetMade(WorldView world, EntityId item, [NotNullWhen(true)] out MadeItem? made)
    {
        ArgumentNullException.ThrowIfNull(world);
        made = world.FindMadeAsIf(item) as MadeItem ?? world.FindParameters<MadeItem>(item);
        return made is not null;
    }

    /// <summary>Rolls what a drawn item is made with, or returns null for one without an item level. What its definition says in <see cref="EntityDefinition.Made"/> holds against
    /// the draw. An item that names its rarity has that one.</summary>
    /// <param name="drop">What was drawn.</param>
    /// <param name="random">The random numbers of the world.</param>
    /// <param name="luck">What <see cref="ItemRarity.WeightPerLuck"/> and <see cref="ItemRarity.LuckScale"/> count for.</param>
    /// <param name="isGone">Whether an item is not to be had in a rarity any more, or null if each is. It gets a lower rarity then, and null is returned if there is none.</param>
    public MadeItem? Roll(LootDrop<EntityDefinition> drop, RandomNumbers random, double luck = 0, Func<EntityDefinition, ItemRarity?, bool>? isGone = null)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (GetLevel(drop) is not { } level)
        {
            return null;
        }
        ItemRarity? rarity = (drop.Item.OnlyRarity ?? drop.DrawnRarity) is { } known ? (known == default ? null : FindRarity(known))
            : drop.Rarity is { Count: > 0 } listed ? DrawListed(listed, level, random)
            : RarityChoice.Draw(Rarities, level, random, luck);
        while (isGone?.Invoke(drop.Item, rarity) == true)
        {
            if (drop.Item.OnlyRarity is not null || rarity is null || FindNext(rarity, level) is not { } next)
            {
                return null;
            }
            rarity = next;
        }
        return RollAs(drop.Item.Marks, level, rarity, luck, random, Merge(drop.Item.Made?.Modifiers, drop.Modifiers));
    }

    // The next rarity that an item can have which names none.
    private ItemRarity? FindNext(ItemRarity rarity, int level)
    {
        ItemRarity? next = RarityChoice.Next(Rarities, rarity);
        while (next is not null && (next.OnlyNamed || level < next.LeastItemLevel))
        {
            next = RarityChoice.Next(Rarities, next);
        }
        return next;
    }

    private static int? GetLevel(in LootDrop<EntityDefinition> drop) => drop.Item.Made is null ? drop.Level : GetLevel(drop.Item, drop.Level);

    private static int GetLevel(EntityDefinition what, int? drawn) => what.Made?.Level ?? drawn ?? Math.Max(what.Loot?.Levels.Least ?? 1, 1);

    /// <summary>The modifiers that a definition names and those that a loot entry does, which replace others of the same name.</summary>
    internal static OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>> Merge(OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>>? ofItem, OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>>? ofEntry)
    {
        if (ofItem is null || ofEntry is null)
        {
            return ofItem ?? ofEntry ?? [];
        }
        OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>> both = new(ofItem);
        foreach ((string id, IReadOnlyDictionary<string, ModifierRoll> rolls) in ofEntry)
        {
            both[id] = rolls;
        }
        return both;
    }

    /// <summary>Finds modifiers and rolls that do not exist, and ranges that are none.</summary>
    internal IEnumerable<(string Path, string Message)> CheckNamed(OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>> named)
    {
        foreach ((string id, IReadOnlyDictionary<string, ModifierRoll> rolls) in named)
        {
            if (!Catalog.TryGet(new(id), out ItemModifier<RuleParameters>? modifier))
            {
                yield return (id, $"There is no modifier '{id}'.");
                continue;
            }
            foreach ((string name, ModifierRoll range) in rolls)
            {
                if (!modifier.Rolls.TryGetValue(name, out ModifierRoll roll))
                {
                    yield return ($"{id}.{name}", $"The modifier '{id}' does not roll '{name}'.");
                }
                else if (!(range with { Whole = roll.Whole }).IsValid)
                {
                    yield return ($"{id}.{name}", $"A roll goes from 'least' to 'most'{(roll.Whole ? ", and here in whole numbers" : "")}.");
                }
            }
        }
    }

    /// <summary>Says why named modifiers cannot be on one item, or returns null.</summary>
    /// <param name="named">Their ids. One that does not exist is passed over.</param>
    /// <param name="rarities">The rarities that the item can have, or null for all.</param>
    internal string? FindClash(IEnumerable<string> named, IReadOnlyList<DefinitionId>? rarities)
    {
        List<ItemModifier<RuleParameters>> all = [.. named.Select(id => Catalog.TryGet(new(id), out ItemModifier<RuleParameters>? modifier) ? modifier : null).OfType<ItemModifier<RuleParameters>>()];
        for (int index = 0; index < all.Count; index++)
        {
            if (all.Take(index).FirstOrDefault(other => other.IsKeptFrom(all[index])) is { } other)
            {
                return $"'{other.Id}' and '{all[index].Id}' keep each other away by their families.";
            }
        }
        ItemRarity[] possible = [.. rarities is null ? Rarities : rarities.Select(FindRarity).OfType<ItemRarity>()];
        (int prefixes, int suffixes) = (all.Count(static one => one.Slot == ModifierSlot.Prefix), all.Count(static one => one.Slot == ModifierSlot.Suffix));
        return possible.Length == 0 || Array.Exists(possible, one => prefixes <= one.MostPrefixes && suffixes <= one.MostSuffixes) ? null
            : $"There are {prefixes} prefixes and {suffixes} suffixes, and no rarity that the item can have holds so many.";
    }

    /// <summary>The luck of a draw, as <see cref="ModifierOptions.Luck"/> says.</summary>
    public double GetLuck(IFormulaScope scope)
    {
        if (Luck is null)
        {
            return 0;
        }
        // One formula serves every draw, and each has other roles.
        FactScope? facts = scope as FactScope;
        facts?.MayLackAny = true;
        float luck;
        try
        {
            luck = Luck.Evaluate(scope);
        }
        finally
        {
            facts?.MayLackAny = false;
        }
        return float.IsFinite(luck) ? luck : throw new InvalidOperationException($"The luck '{Luck}' is {luck}.");
    }

    /// <summary>A rarity that the level allows, also one that only named items have, or null.</summary>
    /// <param name="listed">The weights that a loot entry lists, or null for those of the rarities.</param>
    /// <param name="level">The item level.</param>
    /// <param name="scope">What the luck is read from.</param>
    /// <param name="random">The random numbers of the world.</param>
    public ItemRarity? DrawRarity(IReadOnlyDictionary<string, double>? listed, int level, IFormulaScope scope, RandomNumbers random)
    {
        ArgumentNullException.ThrowIfNull(random);
        return listed is { Count: > 0 } ? DrawListed(listed, level, random)
            : RarityChoice.Draw(Rarities, level, random, GetLuck(scope), withOnlyNamed: true);
    }

    // Null if all weights are 0, or if the level allows neither the drawn one nor a lower one.
    private ItemRarity? DrawListed(IReadOnlyDictionary<string, double> weights, int level, RandomNumbers random)
    {
        ItemRarity? wanted = null;
        double left = random.NextDouble() * weights.Values.Sum(static weight => Math.Max(weight, 0));
        foreach ((string id, double weight) in weights.Where(static one => one.Value > 0).OrderBy(static one => one.Key, StringComparer.Ordinal))
        {
            wanted = FindRarity(new DefinitionId(id));
            left -= weight;
            if (left < 0)
            {
                break;
            }
        }
        return wanted is null ? null : RarityChoice.ForLevel(Rarities, wanted, level);
    }

    internal float Read(FactScope scope, string roll)
    {
        WorldView world = scope.World;
        DefinitionId giver = scope.Rule == default ? default : world.GetGiver(scope.Rule);
        if (giver == default || world.FindParameters<MadeItem>(world.GetOwner(scope.Rule)) is not { } made
            || made.Modifiers.FirstOrDefault(picked => picked.Modifier == giver) is not { } picked)
        {
            throw new InvalidOperationException($"'roll({roll})' reads what a modifier rolled, so only what the modifier gives its item can read it.");
        }
        // A roll that the content added after the item was made counts as its least.
        return picked.Values.TryGetValue(roll, out float value) ? value
            : Catalog.TryGet(giver, out ItemModifier<RuleParameters>? modifier) && modifier.Rolls.TryGetValue(roll, out ModifierRoll range) ? range.Least
            : 0;
    }

    internal IEnumerable<ContentProblem> CheckFit(LoadedState loaded)
    {
        List<(EntityId Owner, MadeItem Made)> items = loaded.FindRules<MadeItem>();
        if (items.Count == 0)
        {
            return [];
        }
        ILookup<EntityId, (EntityId Use, EntityId Owner, DefinitionId Giver, string Rule)> given = loaded.FindGiven().ToLookup(static one => one.Owner);
        HashSet<DefinitionId> gone = [];
        foreach ((EntityId item, MadeItem made) in items)
        {
            gone.UnionWith(made.Modifiers.Select(static picked => picked.Modifier).Where(id => !Catalog.TryGet(id, out _)));
            // What one that is gone gave stays with the item and sleeps, since ModifierGivers.IsGiven is false for it.
            foreach ((EntityId use, _, DefinitionId giver, string rule) in given[item].Where(one => !gone.Contains(one.Giver)))
            {
                if (!GiftsOf(made).Any(one => one.Giver == giver && loaded.HasParameters(use, one.Rule)))
                {
                    loaded.Refuse($"The item {item} has a rule '{rule}' from the modifier '{giver}', which no longer gives it in that form.");
                }
            }
        }
        return gone.Select(static id => new ContentProblem
        {
            Path = "save",
            Code = ContentErrors.UnknownDefinition,
            Message = $"The modifier '{id}' is gone, so the items that have it lose what it gave.",
        });
    }

    /// <summary>The rules that its modifiers give an item, each with the modifier.</summary>
    internal IEnumerable<(DefinitionId Giver, RuleParameters Rule)> GiftsOf(MadeItem made) =>
        made.Modifiers.SelectMany(picked => Catalog.TryGet(picked.Modifier, out ItemModifier<RuleParameters>? modifier)
            ? modifier.Gives.Values.Select(rule => (picked.Modifier, rule))
            : []);

    internal static IEnumerable<DefinitionFault> Check(ItemRarity rarity)
    {
        if (!(double.IsFinite(rarity.Weight) && rarity.Weight >= 0))
        {
            yield return new("$.weight", "A weight is 0 or more.");
        }
        if (!double.IsFinite(rarity.WeightPerLuck))
        {
            yield return new("$.weightPerLuck", "It is a number.");
        }
        if (rarity.LeastItemLevel < 0 || rarity.MostPrefixes < 0 || rarity.MostSuffixes < 0)
        {
            yield return new("$", "Levels and numbers of prefixes and suffixes are 0 or more.");
        }
        for (int index = 0; index < rarity.Counts.Count; index++)
        {
            if (rarity.Counts[index] is not { Count: >= 0, Weight: >= 0 and var weight } || !double.IsFinite(weight))
            {
                yield return new($"$.counts[{index}]", "A count and its weight are 0 or more.");
            }
        }
    }

    internal static IEnumerable<DefinitionFault> Check(ItemModifier<RuleParameters> modifier)
    {
        if (!(double.IsFinite(modifier.Weight) && modifier.Weight >= 0))
        {
            yield return new("$.weight", "A weight is 0 or more.");
        }
        foreach ((string name, ModifierRoll roll) in modifier.Rolls)
        {
            if (!roll.IsValid)
            {
                yield return new($"$.rolls.{name}", "A roll goes from 'least' to 'most', in whole numbers if it is 'whole'.");
            }
        }
        if (modifier.Family is { } family && modifier.Excludes.Contains(family))
        {
            yield return new("$.excludes", $"It is of the family '{family}', which it keeps away, so it could never be on an item.");
        }
    }
}

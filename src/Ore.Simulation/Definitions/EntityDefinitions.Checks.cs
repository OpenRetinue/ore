// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Abilities;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Definitions;

/// <content>What is wrong with a definition, a rule or a save.</content>
public sealed partial class EntityDefinitions
{
    private static (string? Member, string? Fault) FindFault(DeathBody death, bool hasBody, bool isVolume) =>
        death.Kind != DeathBodyKind.Clip && !hasBody && !(isVolume && death.Kind == DeathBodyKind.Remove) ? ("", "Only what has a body can leave one.")
        : death.Kind == DeathBodyKind.Ragdoll && death.Skeleton is null ? (".skeleton", "A ragdoll has a skeleton.")
        : death.Kind == DeathBodyKind.Remove && death.Skeleton is not null ? (".skeleton", "A body that is removed has no skeleton.")
        : death.RemoveAfterSeconds > 0 && death.Kind != DeathBodyKind.Remove ? (".removeAfterSeconds", "Only a body that is removed waits for it.")
        : !(death.RemoveSpreadSeconds >= 0 && death.RemoveSpreadSeconds <= death.RemoveAfterSeconds) ? (".removeSpreadSeconds", "It is from 0 to 'removeAfterSeconds'.")
        : (null, null);

    /// <summary>Finds what is wrong with a definition beyond its form, for the <c>check</c> of <see cref="ContentCatalog.AddDefinitions"/>.
    /// </summary>
    public IEnumerable<DefinitionFault> Check(EntityDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return
        [
            .. CheckKind(definition),
            .. CheckBody(definition),
            .. CheckState(definition),
            .. CheckNeeds(definition),
            .. CheckWeapon(definition),
            .. CheckItem(definition),
            .. CheckUse(definition),
            .. CheckEquipment(definition),
            .. CheckHolds(definition),
            .. CheckDrops(definition),
        ];
    }

    private IEnumerable<DefinitionFault> CheckKind(EntityDefinition definition)
    {
        // What has a body can do without movement, such as a target that stands still.
        (string Member, bool IsThere, string? Missing)[] kinds =
        [
            ("body", definition.Body is not null, null),
            ("volume", definition.Volume is not null, _rules.HasVolumes ? null : nameof(RuleSchemaBuilder.AddVolumes)),
            ("projectile", definition.Projectile is not null, _rules.HasProjectiles ? null : nameof(RuleSchemaBuilder.AddProjectiles)),
            ("isItem", definition.IsItem, _rules.HasItems ? null : nameof(RuleSchemaBuilder.AddItems)),
            ("isGroup", definition.IsGroup, _rules.HasGroups ? null : nameof(RuleSchemaBuilder.AddGroups)),
        ];
        (string Member, bool IsThere, string? Missing)[] given = [.. kinds.Where(static kind => kind.IsThere)];
        foreach ((string member, _, string? missing) in given)
        {
            if (missing is not null)
            {
                yield return new($"$.{member}", $"The game has no such entities. Its rules need {nameof(RuleSchemaBuilder)}.{missing}.");
            }
        }
        if (given.Length > 1)
        {
            yield return new($"$.{given[1].Member}", $"An entity cannot have both '{given[0].Member}' and '{given[1].Member}'.");
        }
    }

    private static IEnumerable<DefinitionFault> CheckBody(EntityDefinition definition)
    {
        if (definition.Body is { Radius: 0 })
        {
            yield return new("$.body.radius", "A body has a radius above 0. Somebody who is only heard has a small one and the rule 'things:hidden' with 'inTheWay' false.");
        }
        if (definition.Hitbox is not null && definition.Body is null)
        {
            yield return new("$.hitbox", "Only what has a 'body' has a hitbox.");
        }
        if (definition.Hitbox is { Size: { } size } && !(size.X > 0 && size.Y > 0 && size.Z > 0))
        {
            yield return new("$.hitbox.size", "Each side of a hitbox is above 0.");
        }
        if (definition.Hitbox is { Size: not null } both && (both.Radius > 0 || both.Height > 0))
        {
            yield return new("$.hitbox.size", "A hitbox has a 'radius' and a 'height', or a 'size', and not both. One that inherits the others removes them with null.");
        }
        if (definition.Hitbox is { Radius: 0, Size: null })
        {
            yield return new("$.hitbox.radius", "A hitbox has a radius above 0, or a 'size'.");
        }
        if (definition.Hitbox is { Height: 0, Offset: not null, Size: null })
        {
            yield return new("$.hitbox.height", "A hitbox with an 'offset' has a height above 0.");
        }
        if (definition.Hitbox is { IsApart: false } && definition.Hitbox?.Height < definition.Body?.Height / 2)
        {
            yield return new("$.hitbox.height", "It is at least half as high as the 'body', since everybody aims at the middle of that.");
        }
        if (definition.ClipHitboxes is { } byClip)
        {
            if (definition.Hitbox is not { Size: not null })
            {
                yield return new("$.clipHitboxes", "They need a 'hitbox' with a 'size', which holds while no clip has a box.");
            }
            if (!(byClip.Scale > 0 && float.IsFinite(byClip.Scale)))
            {
                yield return new("$.clipHitboxes.scale", "It is above 0.");
            }
        }
        if (definition.BoundingRadius is { } bounding && !(definition.Body is not null && bounding > 0 && float.IsFinite(bounding)))
        {
            yield return new("$.boundingRadius", definition.Body is null ? "Only what has a 'body' has a bounding radius." : "It is above 0.");
        }
        if (definition.AttachmentPoints.Count > 0 && definition.Body is null && !definition.IsItem)
        {
            yield return new("$.attachmentPoints", "Only an item or what has a 'body' has attachment points.");
        }
        if (definition.AttachmentPoint is { } attachmentPoint && !(definition.IsItem && definition.AttachmentPoints.ContainsKey(attachmentPoint)))
        {
            yield return new("$.attachmentPoint", definition.IsItem ? $"It is one of the 'attachmentPoints' of the item, and '{attachmentPoint}' is none." : "Only an item says from where its shots leave. A body has 'attachmentPoints'.");
        }
        if (definition.Falls is not null && (definition.Body is not null || definition.Volume is not null || definition.IsGroup))
        {
            yield return new("$.falls", "Only what a scene can drop as a prop falls so, which has no 'body' and no 'volume' and is no group.");
        }
        if (definition.Projectile is { HitsAgainAfter: not null, PassesThrough: 0 })
        {
            yield return new("$.projectile.hitsAgainAfter", "What hits somebody again goes on after a hit, so it needs 'passesThrough'.");
        }
    }

    private IEnumerable<DefinitionFault> CheckState(EntityDefinition definition)
    {
        for (int index = 0; index < definition.Amounts.Count; index++)
        {
            DefinitionId amount = definition.Amounts[index];
            string? wrong = !IsLife(amount) ? GetAmounts()?.ByName.ContainsKey(amount.Value) == true ? null : $"There is no amount '{amount}'."
                : _rules.Life is null ? $"The game has no life. Its rules need {nameof(RuleSchemaBuilder)}.{nameof(RuleSchemaBuilder.AddLife)}."
                : GetsLifeFromGame(definition) ? $"The game gives it life already, in {nameof(EntityOptions)}.{nameof(EntityOptions.GetStates)}." : null;
            if (wrong is not null)
            {
                yield return new($"$.amounts[{index}]", wrong);
            }
        }
        if (definition.Volume is { Shape.Kind: not VolumeShapeKind.Box } && HasLife(definition))
        {
            yield return new("$.volume", "A volume with life is a box.");
        }
        if (definition.Death is { } death && FindFault(death, definition.Body is not null, definition.Volume is not null) is ({ } deathMember, { } deathFault))
        {
            yield return new($"$.death{deathMember}", deathFault);
        }
        foreach ((string name, JsonElement value) in definition.Facts)
        {
            string? problem = null;
            try
            {
                ReadFact(name, value);
            }
            catch (ArgumentException error)
            {
                problem = error.Message;
            }
            if (problem is not null)
            {
                yield return new($"$.facts.{name}", problem);
            }
        }
        if (definition.Attributes.Count > 0)
        {
            foreach (DefinitionFault fault in GetAttributes()?.FindFaults(definition.Attributes) ?? [new("$.attributes", "The game has no attributes.")])
            {
                yield return fault;
            }
        }
        if (definition.Made is not null && Modifiers is null)
        {
            yield return new("$.made", "It needs rarities and modifiers, which the game does not have.");
        }
    }

    private IEnumerable<DefinitionFault> CheckNeeds(EntityDefinition definition)
    {
        if (definition.Needs.Count > 0 && !definition.IsItem)
        {
            yield return new("$.needs", "Only an item has needs.");
        }
        for (int index = 0; index < definition.Needs.Count; index++)
        {
            Condition condition = definition.Needs[index].If;
            if (FindFault(condition, "The need of an item", "wearer") is { } problem)
            {
                yield return new($"$.needs[{index}].if", problem);
            }
        }
    }

    private IEnumerable<DefinitionFault> CheckWeapon(EntityDefinition definition)
    {
        IEnumerable<(string Path, Formula Formula)> formulas = (definition.Weapon?.Formulas ?? []).Select(static one => ($"$.weapon{one.Member}", one.Formula))
            .Concat(definition.WeaponSwings.SelectMany(static named => named.Value.SelectMany((swing, index) => swing.Formulas.Select(one => ($"$.weaponSwings.{named.Key}[{index}]{one.Member}", one.Formula)))));
        foreach ((string path, _) in formulas.Where(one => Names.RolesIn(one.Formula).Any(static role => role != FactNames.Owner)))
        {
            yield return new(path, "The numbers of a weapon read only whoever strikes, without a role.");
        }
        if (definition.Weapon is { } weapon)
        {
            foreach (string wrong in AbilityPlan.FindFaultsOfBlow(weapon.Harm, weapon.HitChance, weapon.CriticalChance))
            {
                yield return new("$.weapon", wrong);
            }
            foreach (DefinitionFault fault in IdKeys.FindFaults(weapon.Numbers.Keys, "$.weapon.numbers").Concat(CheckSwings(weapon.Swings.Own, "$.weapon.swings")))
            {
                yield return fault;
            }
            foreach ((string path, string name) in FindNumbersOfSwings(weapon.Swings.Own, "$.weapon.swings").Where(one => one.Name != WeaponNumbers.Range && !weapon.Numbers.ContainsKey(one.Name)))
            {
                yield return new(path, OnlyTimes);
            }
        }
        foreach ((DefinitionId name, IReadOnlyList<WeaponSwing> swings) in definition.WeaponSwings)
        {
            foreach (DefinitionFault fault in CheckSwings(swings, $"$.weaponSwings.{name}"))
            {
                yield return fault;
            }
        }
    }

    private const string OnlyTimes = "A swing changes only times, by numbers that the weapon has too.";

    private static IEnumerable<(string Path, string Name)> FindNumbersOfSwings(IReadOnlyList<WeaponSwing> swings, string path) =>
        swings.SelectMany((swing, index) => swing.Numbers.Keys.Select(name => ($"{path}[{index}].numbers.{name}", name)));

    private static IEnumerable<DefinitionFault> CheckSwings(IReadOnlyList<WeaponSwing> swings, string path)
    {
        for (int index = 0; index < swings.Count; index++)
        {
            WeaponSwing swing = swings[index];
            if (!(swing.Weight > 0 && double.IsFinite(swing.Weight)) || swings.Take(index).Any(other => other.Id == swing.Id))
            {
                yield return new($"{path}[{index}]", "A swing has an id of its own and a weight above 0.");
            }
            foreach ((int blow, string fault) in FindFaultsOfBlows(swing.Blows))
            {
                yield return new($"{path}[{index}].blows[{blow}]", fault);
            }
        }
        foreach ((string number, _) in FindNumbersOfSwings(swings, path).Where(static one => one.Name == WeaponNumbers.Range))
        {
            yield return new(number, OnlyTimes);
        }
    }

    /// <summary>What is wrong between the weapons whose swings are a name and those who have swings by that name, once all are known.</summary>
    internal static IEnumerable<ContentProblem> FindFaultsOfNamedSwings<T>(IReadOnlyList<FoundValue<T>> all)
        where T : EntityDefinition
    {
        HashSet<DefinitionId> had = [.. all.SelectMany(static one => one.Value.WeaponSwings.Keys)];
        ILookup<DefinitionId, WeaponNumbers> weapons = all.Select(static one => one.Value.Weapon).OfType<WeaponNumbers>().Where(static weapon => weapon.Swings.Name is not null).ToLookup(static weapon => weapon.Swings.Name!.Value);
        foreach (FoundValue<T> one in all)
        {
            if (one.Value.Weapon?.Swings.Name is { } wanted && !had.Contains(wanted))
            {
                yield return one.Problem($"Nobody has swings by the name '{wanted}' in 'weaponSwings'.", ".weapon.swings");
            }
            foreach ((DefinitionId name, IReadOnlyList<WeaponSwing> swings) in one.Value.WeaponSwings.Where(entry => weapons.Contains(entry.Key)))
            {
                foreach ((string path, string number) in FindNumbersOfSwings(swings, $".weaponSwings.{name}").Where(found => found.Name != WeaponNumbers.Range && !weapons[name].Any(weapon => weapon.Numbers.ContainsKey(found.Name))))
                {
                    yield return one.Problem($"No weapon whose swings are '{name}' has the number '{number}'.", path);
                }
            }
        }
    }

    private static IEnumerable<(int Index, string Wrong)> FindFaultsOfBlows(IReadOnlyList<SwingBlow> blows)
    {
        double before = 0;
        for (int index = 0; index < blows.Count; index++)
        {
            (Formula? after, double share) = (blows[index].After, blows[index].Share);
            if (index == WeaponSwing.MostBlows)
            {
                yield return (index, $"A swing has at most {WeaponSwing.MostBlows} blows.");
            }
            if (index == 0 ? after is not null : after is null)
            {
                yield return (index, index == 0 ? "The first blow comes at the effect, so it has no 'after'." : "A blow after the first says with 'after' how many seconds after the effect it comes.");
            }
            else if (after is { IsConstant: true })
            {
                double seconds = after.Evaluate(null);
                if (!(seconds > before && double.IsFinite(seconds)))
                {
                    yield return (index, "'after' counts from the effect, so it is above 0 and above that of the blow before.");
                }
                before = seconds;
            }
            if (!(share >= 0 && double.IsFinite(share)))
            {
                yield return (index, "'share' is not below 0.");
            }
        }
    }

    private IEnumerable<DefinitionFault> CheckItem(EntityDefinition definition)
    {
        if (definition.Stack != 1 && (definition.Stack < 1 || !definition.IsItem || definition.Rules.Count > 0 || definition.Holds.Count > 0 || definition.Equipment is not null))
        {
            yield return new("$.stack", "Only an item without 'rules', 'holds' and 'equipment' stacks, and at least one is a pile.");
        }
        if (definition.ItemSet is not null && (!definition.IsItem || definition.Stack > 1 || ItemSets is null))
        {
            yield return new("$.itemSet", ItemSets is null ? "The game has not called AddItemSets, so there are none." : "Only an item that does not stack belongs to an item set.");
        }
        if (definition.SetPiece is not null && definition.ItemSet is null)
        {
            yield return new("$.setPiece", "Only an item with an 'itemSet' is a piece of one.");
        }
        if (definition.Value is not null && !definition.IsItem)
        {
            yield return new("$.value", "Only an item has a value.");
        }
        if (definition.Becomes is not null
            && (!definition.IsItem || definition.Rules.Count > 0 || definition.Holds.Count > 0 || definition.Equipment is not null || definition.Use is not null || definition.Takes.Count > 0))
        {
            yield return new("$.becomes", "Only an item without 'rules', 'holds', 'equipment', 'use' and 'takes' becomes an amount.");
        }
    }

    private static IEnumerable<DefinitionFault> CheckUse(EntityDefinition definition)
    {
        if (definition.Use is { } use)
        {
            if (!definition.IsItem || use.Uses < 1 || (use.Stays && definition.Stack > 1))
            {
                yield return new("$.use", "Only an item is used, at least once, and one that 'stays' when it is empty does not stack.");
            }
            if (use.Holds is { } holds ? !(holds > 0 && double.IsFinite(holds)) || use.Uses != 1 || use.Most < 1 : use.Most != 1)
            {
                yield return new("$.use", "It has 'uses', or 'holds' above 0, with which 'most' says how many one use can reach, from 1 on.");
            }
            if (use.Pours is not null && use.Holds is null)
            {
                yield return new("$.use.pours", "Only what 'holds' something can be poured.");
            }
            if (use.Holds is not null && use.Ability.Definition.PaysAt == AbilityPayment.Start)
            {
                yield return new("$.use.ability", $"'{use.Ability.Id}' is paid for at the start, when nobody knows yet how much is needed of what the item holds.");
            }
            if (use.Ability.Definition.On.Count > 0)
            {
                yield return new("$.use.ability", $"Only an event starts '{use.Ability.Id}'.");
            }
            if (use.Ability.Definition.Takes.Any(cost => cost.What.Id == definition.Id || definition.Marks.Contains(cost.What.Id)))
            {
                yield return new("$.use.ability", $"'{use.Ability.Id}' takes an item of this kind too, so a use would be paid for twice.");
            }
        }
    }

    private IEnumerable<DefinitionFault> CheckEquipment(EntityDefinition definition)
    {
        if (definition.Takes.Count > 0 && (!definition.IsItem || definition.Takes.Values.Any(static count => count < 1)))
        {
            yield return new("$.takes", "Only an item takes slots, and at least one of each kind that it names.");
        }
        if ((definition.Takes.Count > 0 || definition.Equipment is not null) && GetEquipment() is null)
        {
            yield return new(definition.Takes.Count > 0 ? "$.takes" : "$.equipment", "The game has not called AddEquipment, so nobody has slots.");
        }
        if (definition.Equipment is not null && (definition.IsGroup || definition.Volume is not null))
        {
            yield return new("$.equipment", "A group and what has a 'volume' wear nothing.");
        }
        foreach ((int index, string fault) in FindSlotsOfHolds(definition).Faults)
        {
            yield return new($"$.holds[{index}].{(definition.Holds[index].Slots.Count > 0 ? "slots" : "worn")}", fault);
        }
    }

    private IEnumerable<DefinitionFault> CheckHolds(EntityDefinition definition)
    {
        if (definition.IsGroup && definition.Holds.Count > 0)
        {
            yield return new("$.holds", "A group holds no items.");
        }
        for (int index = 0; index < definition.Holds.Count; index++)
        {
            HeldAtStart held = definition.Holds[index];
            string path = $"$.holds[{index}].{(held.Item is null ? "table" : "item")}";
            if (held.Worn && held.Amount > held.Item!.Definition.Stack)
            {
                yield return new($"$.holds[{index}].amount", $"Only one pile is worn, and '{held.Item.Id}' has a stack of {held.Item.Definition.Stack}.");
            }
            if (held.Table is { } drawnFrom && FindFaultOfHeld(drawnFrom.Definition) is { } fault)
            {
                yield return new(path, fault);
                continue;
            }
            EntityDefinition[] items = [.. ItemsIn(held)];
            if (Array.Find(items, static item => !item.IsItem) is { } other)
            {
                yield return new(path, $"'{other.Id}' is no item, so nobody can hold it.");
            }
            else if (LeadsTo(items, definition))
            {
                yield return new(path, HoldsItselfText(definition));
            }
        }
    }

    private IEnumerable<DefinitionFault> CheckDrops(EntityDefinition definition)
    {
        for (int index = 0; index < definition.Drops.Count; index++)
        {
            Drop drop = definition.Drops[index];
            string path = $"$.drops[{index}].{(drop.Item is null ? "table" : "item")}";
            if ((drop.Table is { } table ? FindFaultOfDrop(table.Definition) : drop.Item!.Definition is { IsItem: false } other ? NoItem(other) : null) is { } fault)
            {
                yield return new(path, fault);
            }
        }
    }

    private readonly ConditionalWeakTable<EntityDefinition, SlotSet[]> _slotsOfHolds = [];

    /// <summary>The slots in which each of its holds is worn, for a definition without a fault.</summary>
    internal IReadOnlyList<SlotSet> GetSlotsOfHolds(EntityDefinition definition)
    {
        if (!_slotsOfHolds.TryGetValue(definition, out SlotSet[]? slots))
        {
            _slotsOfHolds.AddOrUpdate(definition, slots = [.. FindSlotsOfHolds(definition).Slots]);
        }
        return slots;
    }

    /// <summary>Works out in which slots each of its holds is worn, one after the other, and what has none.</summary>
    private (IReadOnlyList<SlotSet> Slots, IReadOnlyList<(int Index, string Fault)> Faults) FindSlotsOfHolds(EntityDefinition definition)
    {
        SlotSet[] slots = new SlotSet[definition.Holds.Count];
        List<(int Index, string Fault)> faults = [];
        SlotSet taken = default;
        for (int index = 0; index < slots.Length; index++)
        {
            HeldAtStart held = definition.Holds[index];
            if (!held.Worn)
            {
                continue;
            }
            if (GetEquipment() is not { } equipment || definition.Equipment?.Definition is not { } layout)
            {
                faults.Add((index, $"'{definition.Id}' names no equipment, so it wears nothing."));
                continue;
            }
            if (held.Slots.FirstOrDefault(name => !layout.Slots.ContainsKey(name)) is { } unknown)
            {
                faults.Add((index, $"The equipment '{layout.Id}' has no slot '{unknown}'."));
                continue;
            }
            IReadOnlyList<SlotSet> all = equipment.FindWays(layout, held.Item!.Definition);
            ulong wish = equipment.SlotsOf(held.Slots).Bits;
            SlotSet[] ways = [.. all.Where(way => (wish & ~way.Bits) == 0)];
            if (ways.Length == 0)
            {
                faults.Add((index, $"'{held.Item.Id}' does not fit there. Its 'takes' says what it needs."));
                continue;
            }
            slots[index] = Array.Find(ways, way => !way.Overlaps(taken));
            if (slots[index].IsEmpty)
            {
                faults.Add((index, "Another item is worn where it would go."));
            }
            taken = new(taken.Bits | slots[index].Bits);
        }
        return (slots, faults);
    }

    /// <summary>What is wrong with a rule wherever content writes it: in a definition, an ability, a trigger, a scene, or inside another rule.</summary>
    internal IEnumerable<ContentProblem> FindFaultyRules(ContentCatalog content, LoadReport? report) =>
        content.FindAll<RuleParameters>(nested: true)
            .SelectMany(found => new[]
            {
                (Found: found, Problem: _rules.FindFault(found.Value, report), At: ""),
                (Found: found, Problem: found.Value.While is { } condition ? FindFault(condition, "The 'while' of a rule", "owner") : null, At: ".while"),
            })
            .Where(static one => one.Problem is not null)
            .Select(static one => one.Found.Problem(one.Problem!, one.At));

    private string? FindFault(Condition condition, string what, string whom) =>
        Names.RolesIn(condition).Any(static role => role != FactNames.Owner) ? $"{what} reads only its {whom}, without a role."
        : FindUnsteady(condition) is { } name ? $"{what} cannot read '{name}', since nothing tells when that changes."
        : null;

    private string? FindUnsteady(Condition condition) =>
        condition.Functions.Any(function => !Names.IsSteadyFunction(function)) ? condition.ToString()
        : GetAttributes() is { } attributes ? attributes.FindUnsteady(condition)
        : condition.Variables.Where(variable => !Names.IsSteady(variable)).Select(variable => Names.Variables[variable].Name).FirstOrDefault();

    /// <summary>The ways through items that a table finds by their marks, which are known only after <see cref="FindItemsFor"/>. The others are found by <see cref="Check(EntityDefinition)"/>.</summary>
    internal static IEnumerable<(string Path, string Message)> FindHoldsOfItself(EntityDefinition definition) =>
        definition.Holds.Index().Where(held => HoldsItself(definition, held.Item)).Select(held => ($".holds[{held.Index}].{(held.Item.Item is null ? "table" : "item")}", HoldsItselfText(definition)));

    private static bool HoldsItself(EntityDefinition definition, HeldAtStart held) => LeadsTo(ItemsIn(held), definition);

    private static string HoldsItselfText(EntityDefinition definition) => $"'{definition.Id}' would hold itself, so there would be no end.";

    private static bool LeadsTo(IEnumerable<EntityDefinition> items, EntityDefinition wanted)
    {
        HashSet<DefinitionId> seen = [];
        return items.Any(item => LeadsTo(item, wanted, seen));
    }

    private static bool LeadsTo(EntityDefinition from, EntityDefinition wanted, HashSet<DefinitionId> seen) =>
        from.Id == wanted.Id || (from.Holds.Count > 0 && seen.Add(from.Id) && from.Holds.SelectMany(ItemsIn).Any(item => LeadsTo(item, wanted, seen)));
}

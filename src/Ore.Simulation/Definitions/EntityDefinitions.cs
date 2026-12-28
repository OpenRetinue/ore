// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Definitions;

/// <summary>Creates entities from their definitions, from <see cref="EntityRules.AddEntities"/>.</summary>
/// <remarks>An entity is saved as it is, with the id of its definition. If that has changed after a load, the entity keeps its body, its rules
/// and their numbers, and whatever is read through <see cref="TryGet"/> is new.</remarks>
public sealed partial class EntityDefinitions
{
    private readonly EntityOptions _options;
    private readonly Func<DefinitionId, EntityDefinition?> _find;
    private readonly Func<string, string, string, Func<DefinitionId, EntityDefinition?>> _addLayers;
    private readonly RuleSchemaBuilder _rules;
    private readonly StateKind<DefinitionId> _kind;

    // What all that is made from a definition begins with. A world copies it when it creates one.
    private readonly ConditionalWeakTable<EntityDefinition, SharedParts> _shared = [];

    internal EntityDefinitions(
        EntityOptions options,
        Func<DefinitionId, EntityDefinition?> find,
        Func<string, string, string, Func<DefinitionId, EntityDefinition?>> addLayers,
        FactNames names,
        RuleSchemaBuilder rules,
        StateKind<DefinitionId> kind) =>
        (_options, _find, _addLayers, Names, _rules, _kind) = (options, find, addLayers, names, rules, kind);

    /// <inheritdoc cref="DefinitionCatalog{T}.AddLayers"/>
    internal Func<DefinitionId, EntityDefinition?> AddLayers(string folder, string parent, string member) => _addLayers(folder, parent, member);

    internal FactNames Names { get; }

    /// <summary>The layer of the rules that a thing of a level writes, once the levels are added.</summary>
    internal Func<DefinitionId, EntityDefinition?>? FindLayerOfThing { get; set; }

    /// <summary>The rules that a thing of a level has: those of what it is made from, changed by those that it writes.</summary>
    internal IEnumerable<RuleParameters> RulesOf(DefinitionId thing, DefinitionId? what) =>
        (FindLayerOfThing?.Invoke(thing) ?? (what is { } made ? Find(made) : null)) is { } definition ? definition.Rules.Values : [];

    internal Func<IEnumerable<EntityDefinition>> GetAll { get; set; } = static () => [];

    internal IEnumerable<EntityDefinition> All => GetAll();

    internal Func<GameAttributes?> GetAttributes { get; set; } = static () => null;

    internal Func<GameAmounts?> GetAmounts { get; set; } = static () => null;

    internal Func<Equipment?> GetEquipment { get; set; } = static () => null;

    internal float SpawnWithin => _options.SpawnWithin;

    /// <summary>Rolls the items that loot tables give an item level, if the game has modifiers.</summary>
    internal ItemModifiers? Modifiers { get; set; }

    /// <summary>The definition with an id, or null if there is none.</summary>
    public EntityDefinition? Find(DefinitionId id) => _find(id);

    internal Func<DefinitionId, DefinitionId> GetCurrentId { get; set; } = static id => id;

    /// <summary>The definition with an id from a record, which may be a former one, or null if there is none.</summary>
    public EntityDefinition? FindFormer(DefinitionId id) => _find(GetCurrentId(id));

    /// <summary>An entity to create. Whatever is different for this one, such as its name or its group, is changed with <c>with</c> before
    /// that.</summary>
    /// <param name="id">The definition.</param>
    /// <param name="place">Where it stands or lies, or null for nowhere yet. A volume needs it. An item can get a holder instead, through
    /// <see cref="NewEntity.Item"/>.</param>
    /// <param name="facing">How it faces there, as in <see cref="Movement.Turning"/>.</param>
    /// <exception cref="ArgumentException">There is no such definition, it is a volume without a place, it is shot, or a fact does not fit.
    /// </exception>
    public NewEntity Make(DefinitionId id, NavigationPlace? place = null, float facing = 0) =>
        Make(Find(id) ?? throw new ArgumentException($"There is no entity definition '{id}'.", nameof(id)), place, facing);

    /// <inheritdoc cref="Make(DefinitionId, NavigationPlace?, float)"/>
    /// <param name="definition">The definition.</param>
    /// <param name="place"></param>
    /// <param name="facing"></param>
    public NewEntity Make(EntityDefinition definition, NavigationPlace? place = null, float facing = 0)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (definition.Volume is not null && place is null)
        {
            throw new ArgumentException($"'{definition.Id}' is a volume, so it needs a place.", nameof(place));
        }
        return definition.Projectile is null ? MakeEntity(definition, place, facing)
            : throw new ArgumentException($"'{definition.Id}' is shot, so it needs a velocity. Use {nameof(MakeShot)}.", nameof(definition));
    }

    /// <summary>A shot to create, such as an arrow.</summary>
    /// <param name="definition">The definition, with <see cref="EntityDefinition.Projectile"/>.</param>
    /// <param name="position">Where it starts, in world coordinates.</param>
    /// <param name="velocity">In metres per second, such as from <see cref="Projectiles.ProjectileAim"/>.</param>
    /// <param name="shooter">Who shoots it, or the default for nobody.</param>
    /// <param name="target">Whom it is aimed at, or the default for nobody.</param>
    /// <exception cref="ArgumentException">It is nothing that flies, it cannot fly like this, or a fact does not fit.</exception>
    public NewEntity MakeShot(EntityDefinition definition, Vector3 position, Vector3 velocity, EntityId shooter = default, EntityId target = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Projectile is { } flight
            ? MakeEntity(definition, null, 0, projectile: flight.From(position, velocity, shooter, target))
            : throw new ArgumentException($"'{definition.Id}' has no 'projectile', so nobody can shoot it.", nameof(definition));
    }

    /// <summary>What all shots from a definition have in common, or null if each has to be made with <see cref="MakeShot"/>, since it has facts, a skill gives it rules or it
    /// cannot fly. The states that the game adds are not among it.</summary>
    internal ShotParts? FindPartsOfShots(EntityDefinition definition) =>
        definition is { Projectile: not null, Facts.Count: 0, Body: null, Hitbox: null, BoundingRadius: null, Volume: null, IsGroup: false }
            && GetAttributes()?.GetGiven(definition) is null or { Count: 0 }
            ? new([.. MakeOwnStates(definition)], [.. MakeRules(definition, definition.Holds.Count > 0)])
            : null;

    /// <summary>The states of a new shot. The game may make its own anew for each.</summary>
    internal IReadOnlyList<StateValue> StatesOfShot(EntityDefinition definition, ShotParts parts)
    {
        using RentedList<StateValue> ofGame = new();
        ofGame.List.AddRange(_options.GetStates?.Invoke(definition) ?? []);
        return ofGame.List.Count == 0 ? parts.States : [.. parts.States, .. ofGame.List];
    }

    /// <summary>One that stands nowhere yet, for whoever gives it later what it holds, with <see cref="HoldAtStart"/>.</summary>
    internal NewEntity MakeWithoutHeld(EntityDefinition definition) => MakeEntity(definition, null, 0, holds: false);

    /// <summary>One without a body and rules, which only looks like the definition.</summary>
    internal NewEntity MakeProp(EntityDefinition definition) => new() { States = [_kind.WithValue(definition.Id)] };

    private NewEntity MakeEntity(EntityDefinition definition, NavigationPlace? place, float facing, bool holds = true, Projectile? projectile = null)
    {
        SharedParts shared = _shared.GetValue(definition, MakeShared);
        return new()
        {
            States = MakeStates(definition),
            Facts = shared.Facts,
            Body = definition.Body,
            Hitbox = definition.Hitbox,
            BoundingRadius = definition.BoundingRadius,
            Place = definition.Body is null ? null : place,
            Facing = facing,
            Volume = definition.Volume?.At(place!.Value.Position, facing),
            Projectile = projectile,
            Item = definition.IsItem && place is { } ground ? new NewItem(ground) { Facing = facing } : null,
            IsGroup = definition.IsGroup,
            Given = shared.Given,
            Rules = holds ? shared.Rules : shared.RulesWithoutHeld,
        };
    }

    private SharedParts MakeShared(EntityDefinition definition)
    {
        RuleParameters[] rules = [.. MakeRules(definition, holds: false)];
        return new(
            [.. definition.Facts.Select(fact => ReadFact(fact.Key, fact.Value))],
            definition.IsItem ? [] : GetAttributes()?.GetGiven(definition) ?? [],
            definition.Holds.Count > 0 ? [.. MakeRules(definition, holds: true)] : rules,
            rules);
    }

    private List<StateValue> MakeStates(EntityDefinition definition)
    {
        List<StateValue> states = MakeOwnStates(definition);
        states.AddRange(_options.GetStates?.Invoke(definition) ?? []);
        return states;
    }

    private List<StateValue> MakeOwnStates(EntityDefinition definition)
    {
        List<StateValue> states = new(1 + definition.Amounts.Count) { _kind.WithValue(definition.Id) };
        for (int index = 0; index < definition.Amounts.Count; index++)
        {
            DefinitionId amount = definition.Amounts[index];
            states.Add(IsLife(amount) ? _rules.Life!.WithFull() : GetAmounts()!.Begin(amount));
        }
        return states;
    }

    private List<RuleParameters> MakeRules(EntityDefinition definition, bool holds)
    {
        List<RuleParameters> rules = new(definition.Rules.Count + (holds ? 1 : 0));
        foreach (RuleParameters rule in definition.Rules.Values)
        {
            rules.Add(rule);
        }
        if (Modifiers is not null)
        {
            rules.AddRange(ItemModifiers.GetRules(definition));
        }
        if (holds)
        {
            rules.Add(new HoldAtStart(definition.Id));
        }
        return rules;
    }

    /// <summary>The definition from which something was created.</summary>
    /// <returns>Whether there is one of this kind. After a load the content may no longer have it.</returns>
    public bool TryGet<T>(WorldView world, EntityId entity, [NotNullWhen(true)] out T? definition)
        where T : EntityDefinition
    {
        ArgumentNullException.ThrowIfNull(world);
        definition = world.TryGet(entity, _kind, out DefinitionId id) ? Find(id) as T : null;
        return definition is not null;
    }

    /// <summary>Whether an entity was created from a definition with a mark.</summary>
    public bool HasMark(WorldView world, EntityId entity, DefinitionId mark) =>
        TryGet(world, entity, out EntityDefinition? definition) && definition.Marks.Contains(mark);

    /// <summary>Whether an entity was created from the definition with an id, from one that inherits from it, or from one with a mark of that name.</summary>
    public bool IsOfKind(WorldView world, EntityId entity, DefinitionId kind) =>
        TryGet(world, entity, out EntityDefinition? definition) && (definition.Marks.Contains(kind) || IsOrInherits(definition.Id, kind));

    private bool IsOrInherits(DefinitionId id, DefinitionId kind)
    {
        if (id == kind)
        {
            return true;
        }
        IReadOnlyList<DefinitionId> parents = GetParents(id);
        for (int index = 0; index < parents.Count; index++)
        {
            if (IsOrInherits(parents[index], kind))
            {
                return true;
            }
        }
        return false;
    }

    internal Func<DefinitionId, IReadOnlyList<DefinitionId>> GetParents { get; set; } = static _ => [];

    /// <summary>Whether another definition inherits from one, and may complete it.</summary>
    internal bool IsBuiltUpon(DefinitionId id) => All.Any(one => GetParents(one.Id).Contains(id));

    /// <summary>Whether somebody wears an item with this id or mark. One in a set of weapons that was not chosen does not count, as its rules do not.</summary>
    public bool Wears(WorldView world, EntityId wearer, DefinitionId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (EntityId worn in world.ItemsInUse(wearer))
        {
            if (IsOrHasMark(world, worn, item))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether somebody has an item with this id or mark: worn, carried, or in a bag that they hold, however deep.</summary>
    public bool Holds(WorldView world, EntityId holder, DefinitionId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<EntityId> all = new();
        using RentedList<EntityId> inside = new();
        world.FindHeld(holder, all.List);
        for (int index = 0; index < all.List.Count; index++)
        {
            if (IsOrHasMark(world, all.List[index], item))
            {
                return true;
            }
            world.FindHeld(all.List[index], inside.List);
            all.List.AddRange(inside.List);
        }
        return false;
    }

    internal bool IsOrHasMark(WorldView world, EntityId item, DefinitionId name) =>
        TryGet(world, item, out EntityDefinition? definition) && (definition.Id == name || definition.Marks.Contains(name));

    private static bool IsLife(DefinitionId amount) => amount == new DefinitionId(FillRule.Life);

    /// <summary>Whether what is made from it has life, by <see cref="EntityDefinition.Amounts"/> or <see cref="EntityOptions.GetStates"/>.</summary>
    internal bool HasLife(EntityDefinition definition) => definition.Amounts.Any(IsLife) || GetsLifeFromGame(definition);

    private bool GetsLifeFromGame(EntityDefinition definition) =>
        _options.GetStates?.Invoke(definition).Any(state => state.Kind == _rules.Life?.State) == true;

    /// <summary>What somebody gets when they die: what they drop, and what removes the body.</summary>
    internal IReadOnlyList<RuleParameters> GetRulesOfDeath(WorldView world, EntityId who, EntityId source)
    {
        if (!TryGet(world, who, out EntityDefinition? kind) || (kind.Drops.Count == 0 && kind.Death is not { Kind: DeathBodyKind.Remove }))
        {
            return [];
        }
        List<RuleParameters> rules = [];
        if (kind.Drops.Count > 0 && !world.IsTransient(who))
        {
            rules.Add(new Dropped(kind.Id, new WeakId(source)));
        }
        if (kind.Death is { Kind: DeathBodyKind.Remove } death)
        {
            rules.Add(new Vanishing(death.RemoveAfterSeconds, death.RemoveSpreadSeconds));
        }
        return rules;
    }

    private NewFact ReadFact(string name, JsonElement value)
    {
        FactDefinition fact = Names.FactOf(name) is { Of: FactOwner.Actor } found ? found
            : throw new ArgumentException($"There is no fact '{name}' of an actor.", nameof(name));
        return new NewFact(fact, fact.Read(value));
    }

    private sealed record SharedParts(NewFact[] Facts, IReadOnlyList<(DefinitionId Giver, RuleParameters Rule)> Given, RuleParameters[] Rules, RuleParameters[] RulesWithoutHeld);
}

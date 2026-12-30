// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Physics.Shapes;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Growth;
using Ore.Simulation.Hitboxes;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Things;
using Ore.Simulation.Trade;

namespace Ore.Simulation.Definitions;

/// <summary>What an entity is when it is created: an archer, a chest or a sword. A game builds its own record upon it, such as one with a
/// model and a price, and one definition builds upon others through <c>inherits</c>.</summary>
/// <remarks>What never changes in play, such as a price, is read through <see cref="EntityDefinitions.TryGet"/>. What changes is a state, which
/// <see cref="EntityOptions.GetStates"/> makes for a new entity.</remarks>
public record EntityDefinition : IDefinition, ITrains
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>What it is, for whatever asks for things of a sort, such as <c>beast</c> or <c>heavy</c>. Formulas ask with <c>has_mark(beast)</c> and
    /// <c>wears(heavy)</c>. Those of a definition that inherits replace the others.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>The space it takes up, for something that stands somewhere.</summary>
    public CylinderShape? Body { get; init; }

    /// <summary>The space in which projectiles and areas reach it, such as with its arms and its shield, or null for its <see cref="Body"/>. It can be wider or narrower, and is
    /// at least half as high, so that the middle of the body, at which all aim, is in it. With an <see cref="Hitbox.Offset"/> it stands apart, such as at the arm of a giant, has any size, and all aim at
    /// its own middle, and so does a box, which turns with the facing. Walking, room and the reach of a blow by hand go by the body.</summary>
    public Hitbox? Hitbox { get; init; }

    /// <summary>The boxes that take the place of the <see cref="Hitbox"/> while it plays a clip that has some, or null for that one always. It needs a hitbox with a
    /// <see cref="Hitbox.Size"/>.</summary>
    public ScaledClipHitboxes? ClipHitboxes { get; init; }

    /// <summary>The radius of a ball around the middle of the body, or of a hitbox that stands apart, in metres. An area reaches it as soon as it touches this ball. Null for the <see cref="Hitbox"/> or the
    /// <see cref="Body"/>. Projectiles do not count it.</summary>
    public float? BoundingRadius { get; init; }

    /// <summary>Places on it by name, such as a hand of a body or the tip of a staff, from which shots can leave. Those of an item count from the point of its holder that has the
    /// name of the slot in which it is worn, or else from their shoulders.</summary>
    public OrderedDictionary<string, BodyOffset> AttachmentPoints { get; init; } = [];

    /// <summary>For an item: which of its <see cref="AttachmentPoints"/> the shots of an ability leave from that it gives or that strikes with it as the weapon, unless the ability names
    /// one.</summary>
    public string? AttachmentPoint { get; init; }

    /// <summary>What becomes of its body when it dies, or null for <see cref="DeathBodyKind.Clip"/>.</summary>
    public DeathBody? Death { get; init; }

    /// <summary>The volume that it is, for something without a body, such as a trap or a door.</summary>
    public EntityVolume? Volume { get; init; }

    /// <summary>How it flies, for something that is shot, such as an arrow.</summary>
    public EntityProjectile? Projectile { get; init; }

    /// <summary>As what it falls when a scene drops it, or null to come straight to the ground.</summary>
    public EntityFall? Falls { get; init; }

    /// <summary>Whether it is an item, which somebody holds or which lies on the ground.</summary>
    public bool IsItem { get; init; }

    /// <summary>For an item: how many can be one pile, such as 20 arrows. What stacks has no rules, holds or equipment of its own, so that each is like the others.
    /// </summary>
    public int Stack { get; init; } = 1;

    /// <summary>How the entries of loot tables that say what an item has to be find it, or null if only those do that name it.</summary>
    public ItemLoot? Loot { get; init; }

    /// <summary>For an item: what each of it is made with, such as the modifiers of a named sword, or null for what a table draws.</summary>
    public ItemMaking? Made { get; init; }

    /// <summary>The only rarity that it has, or null for any.</summary>
    internal DefinitionId? OnlyRarity => Made?.Rarity ?? Loot?.Rarity;

    /// <summary>What it does when somebody uses it, for an item such as a potion, or null.</summary>
    public ItemUse? Use { get; init; }

    /// <summary>For an item: the amount that each becomes for whoever gets it, such as a coin the money of a party. It counts for a receiver who has this amount, or else
    /// for their group. For anybody else it is an item as any other.</summary>
    public DefinitionReference<AmountDefinition>? Becomes { get; init; }

    /// <summary>Whether it is a group, as <see cref="NewEntity.IsGroup"/> says.</summary>
    public bool IsGroup { get; init; }

    /// <summary>Its rules. The names only serve to change or remove one in a definition that inherits. They are attached in the order in
    /// which they stand there: those of the first parent, those that the next parents add, then its own. One that is changed keeps its
    /// turn.</summary>
    public OrderedDictionary<string, RuleParameters> Rules { get; init; } = [];

    /// <summary>The facts of an actor that do not begin with their default, by their names.</summary>
    public OrderedDictionary<string, JsonElement> Facts { get; init; } = [];

    /// <summary>What is otherwise in its attributes, by their ids: a number or a formula for <see cref="AttributeDefinition.Is"/>, or an object that also
    /// has another <c>least</c> or <c>most</c>.</summary>
    /// <exception cref="ArgumentException">One is there twice, in another case.</exception>
    public OrderedDictionary<string, LimitedFormula> Attributes
    {
        get;
        init => field = new OrderedDictionary<string, LimitedFormula>(value, StringComparer.OrdinalIgnoreCase);
    } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The amounts that it has, such as mana, and <c>life</c> for what can be harmed and die. Those of a definition that inherits replace the others.</summary>
    public IReadOnlyList<DefinitionId> Amounts { get; init; } = [];

    /// <summary>Whether it gains experience, in all attributes that <see cref="AttributeDefinition.Grows"/>.</summary>
    public bool Learns { get; init; }

    /// <summary>The experience that it brings as a foe: to whoever harms it, by the harm, to whoever it harms, and to those who have killed it. Each of these at
    /// most once. The formula reads the entity itself, as in <c>20 * level</c>.</summary>
    public Formula? Worth { get; init; }

    /// <summary>For an item: what one of it is worth, for the prices of a <see cref="Store"/>: one number, or one for each amount.</summary>
    public ItemValue? Value { get; init; }

    /// <summary>For a weapon: what whoever strikes with it gains experience in, unless the ability says something else.</summary>
    public DefinitionReference<AttributeDefinition>? Trains { get; init; }

    /// <summary>For armour: what its wearer gains experience in when they are harmed.</summary>
    public DefinitionReference<AttributeDefinition>? TrainsWhenHarmed { get; init; }

    /// <summary>For an item: what its wearer needs, as in <c>{ "if": "strength &gt;= 30", "reason": "needs_strength" }</c>. If one fails, it stays on and
    /// does nothing until it holds again, see <see cref="WorldView.FindIdleItems"/>. What the item itself gives does not count for it.</summary>
    /// <remarks>The conditions read attributes, facts and marks of the wearer, and facts of the world. Nothing tells when anything else changes, such as
    /// life or the hour.</remarks>
    public IReadOnlyList<UseNeed> Needs { get; init; } = [];

    /// <summary>The slots in which it wears things, or null if it wears nothing. An item has them for what is set into it, such as gems.</summary>
    public DefinitionReference<EquipmentLayout>? Equipment { get; init; }

    /// <summary>For an item: how many slots of each kind it takes when it is worn, as in <c>{ "hand": 2 }</c>, or a slot by its name. Without it, nobody wears
    /// it.</summary>
    public OrderedDictionary<string, int> Takes { get; init; } = [];

    /// <summary>For an item: the item set of which it is a piece, or null.</summary>
    public DefinitionReference<ItemSetDefinition>? ItemSet { get; init; }

    /// <summary>For an item of an <see cref="ItemSet"/>: which piece of it this is, or null for one of its own under its <see cref="Id"/>. Items of one set with the same name are one piece.</summary>
    public DefinitionId? SetPiece { get; init; }

    /// <summary>What a blow with it does: for an item in a hand that strikes, or for somebody themselves while they hold none, such as the bite of a wolf.</summary>
    public WeaponNumbers? Weapon { get; init; }

    /// <summary>For somebody who strikes: their swings with the weapons whose <see cref="WeaponNumbers.Swings"/> are a name, by that name. With a weapon whose name is not here they strike as with one
    /// without swings.</summary>
    public OrderedDictionary<DefinitionId, IReadOnlyList<WeaponSwing>> WeaponSwings { get; init; } = [];

    /// <summary>All swings that it writes, for its weapon and by name.</summary>
    internal IEnumerable<WeaponSwing> AllSwings => (Weapon?.Swings.Own ?? []).Concat(WeaponSwings.Values.SelectMany(static swings => swings));

    /// <summary>What it holds from the start.</summary>
    public IReadOnlyList<HeldAtStart> Holds { get; init; } = [];

    /// <summary>What lies beside it once it has died. It is drawn and made then, and once only, also if it comes back to life and dies again.</summary>
    public IReadOnlyList<Drop> Drops { get; init; } = [];

    IEnumerable<DefinitionReference<AttributeDefinition>?> ITrains.Trained => [Trains, TrainsWhenHarmed];
}

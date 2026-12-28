// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.Facts;

namespace Ore.Simulation.State;

/// <summary>A kind of state that an entity can have, declared in a <see cref="StateSchemaBuilder"/>.</summary>
public abstract class StateKind
{
    private protected StateKind(string name, int version, int index)
    {
        Name = name;
        Version = version;
        Index = index;
    }

    /// <summary>The name in a save, such as <c>example:frost</c>.</summary>
    public string Name { get; }

    /// <summary>The version of the saved form.</summary>
    public int Version { get; }

    /// <summary>Whether it is kept when its region is left and when a game goes on from a waypoint, as the life of the party and the position of a door
    /// are. What does not last, such as an order or a wound of a monster, is as new then.</summary>
    public bool IsLasting { get; internal init; }

    /// <summary>Whether an item loses it when somebody else gets it or it is put down, such as the shelf of a store on which it lies.</summary>
    public bool EndsWithHolder { get; internal init; }

    /// <summary>Whether it has an <see cref="ItemMemory{T}"/>, which the methods below ask.</summary>
    internal virtual bool IsMemory => false;

    /// <inheritdoc cref="ItemMemory{T}.EndsWith"/>
    internal virtual bool EndsWith(WorldView world, EntityId holder) => EndsWithHolder;

    /// <inheritdoc cref="ItemMemory{T}.IsWrittenBy"/>
    internal virtual bool IsWrittenBy(WorldView world, EntityId asker) => false;

    /// <summary>Gives a pile what it remembers once another has joined it.</summary>
    /// <param name="store">The storage.</param>
    /// <param name="pile">The pile.</param>
    /// <param name="other">The other one, or the default for one that remembers nothing.</param>
    internal virtual void Join(EntityStore store, EntityId pile, EntityId other)
    {
    }

    /// <summary>The place in the schema. It depends on the order of the declarations, so it is never saved.</summary>
    internal int Index { get; }

    /// <summary>Whether values that are kept depend on it, so that they are worked out again when it changes.</summary>
    internal bool ChangesValues { get; set; }

    /// <summary>What a change of a state of this kind raises, if a game said so.</summary>
    internal Rules.ChangeAspect? Aspect { get; set; }

    internal abstract IStateStore CreateStore();

    /// <summary>That an entity to create has none of it, although something else gives it.</summary>
    internal StateValue AsNone() => new None(this);

    /// <summary>Takes what an entity has of it, or null if it has none. What it gives writes that in the saved form, also when the entity has changed since.</summary>
    internal abstract Func<JsonElement>? Take(EntityStore store, EntityId entity);

    /// <summary>Whether what lasts of it is as something has it that has just been made, so that a record can leave it out.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="store">The storage.</param>
    /// <param name="entity">The entity.</param>
    /// <param name="asNew">What it is made with, or null if it is made without.</param>
    internal abstract bool IsAsNew(WorldView world, EntityStore store, EntityId entity, StateValue? asNew);

    /// <summary>Takes what lasts of it as <see cref="Take"/> does.</summary>
    internal virtual Func<JsonElement>? TakeLasting(WorldView world, EntityStore store, EntityId entity) => Take(store, entity);

    /// <summary>Whether an entity has none of it, or only the default of its type.</summary>
    internal virtual bool IsDefault(EntityStore store, EntityId entity) => false;

    /// <summary>Reads what <see cref="Take"/> gave, to give it to another entity.</summary>
    /// <exception cref="JsonException">It does not fit the type, or is of a version that cannot be read.</exception>
    internal StateValue Read(JsonElement saved, int version) => version == Version ? ReadValue(saved)
        : throw new JsonException($"'{Name}' was saved in version {version}, which version {Version} cannot read.");

    /// <summary>Whether <see cref="WithoutResets"/> can take anything out.</summary>
    internal virtual bool HasResets => false;

    /// <summary>What <see cref="Take"/> gave, without what a load resets of it.</summary>
    internal virtual JsonElement WithoutResets(JsonElement saved, int version, FactResets resets) => saved;

    private protected abstract StateValue ReadValue(JsonElement saved);

    internal ArgumentException HasNoDueTimes() => new($"'{Name}' was declared without due times.");

    /// <summary>The name in a save.</summary>
    public override string ToString() => Name;

    private sealed class None(StateKind kind) : StateValue
    {
        public override StateKind Kind => kind;

        internal override void GiveTo(EntityStore store, EntityId entity) => store.Clear(entity, kind);
    }
}

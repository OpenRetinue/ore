// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>A kind of state with one value for each entity that has it.</summary>
public sealed class StateKind<T> : StateKind
    where T : struct
{
    internal StateKind(string name, int version, int index, ValueForm<T> form)
        : base(name, version, index) => Form = form;

    /// <summary>This state with a value, for an entity to create.</summary>
    public StateValue WithValue(T value) => new Value(this, value);

    internal ValueForm<T> Form { get; }

    /// <summary>The form in which a value lasts, or null if it lasts as it is. It gives null for one that says no more than content does.</summary>
    internal Func<WorldView, EntityId, T, T?>? LastsAs { get; init; }

    internal override IStateStore CreateStore() => new StateStore<T>(this);

    internal override Func<JsonElement>? Take(EntityStore store, EntityId entity) => store.TryGet(entity, this, out T value) ? Form.WriteLater(value) : null;

    internal override bool IsAsNew(WorldView world, EntityStore store, EntityId entity, StateValue? asNew) =>
        !store.TryGet(entity, this, out T value) ? asNew is null
            : FindLasting(world, entity, value) is not { } lasting || (TryRead(asNew, out T first) && EqualityComparer<T>.Default.Equals(lasting, first));

    internal override Func<JsonElement>? TakeLasting(WorldView world, EntityStore store, EntityId entity) =>
        store.TryGet(entity, this, out T value) && FindLasting(world, entity, value) is { } lasting ? Form.WriteLater(lasting) : null;

    internal override bool IsDefault(EntityStore store, EntityId entity) => !store.TryGet(entity, this, out T value) || EqualityComparer<T>.Default.Equals(value, default);

    /// <summary>Reads what an entity is made with, if it is a value of this type.</summary>
    internal static bool TryRead(StateValue? made, out T value)
    {
        value = made is Value known ? known.Is : default;
        return made is Value;
    }

    private T? FindLasting(WorldView world, EntityId entity, T value) => LastsAs is null ? value : LastsAs(world, entity, value);

    private protected override StateValue ReadValue(JsonElement saved) => WithValue(Form.Read(saved));

    /// <summary>One that is given again and again, with another value each time.</summary>
    internal sealed class Reused(StateKind<T> kind) : StateValue
    {
        public override StateKind Kind => kind;

        public T Value { get; set; }

        internal override void GiveTo(EntityStore store, EntityId entity) => store.Set(entity, kind, Value);
    }

    private sealed class Value(StateKind<T> kind, T value) : StateValue
    {
        public override StateKind Kind => kind;

        public T Is => value;

        internal override void GiveTo(EntityStore store, EntityId entity) => store.Set(entity, kind, value);
    }
}

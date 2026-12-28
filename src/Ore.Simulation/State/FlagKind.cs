// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>A kind of state without a value: an entity has it or not.</summary>
public sealed class FlagKind : StateKind
{
    internal FlagKind(string name, int index)
        : base(name, version: 1, index)
    {
    }

    /// <summary>This state, for an entity to create.</summary>
    public StateValue AsValue() => new Value(this);

    internal override IStateStore CreateStore() => new FlagStore();

    internal override Func<JsonElement>? Take(EntityStore store, EntityId entity) => store.Has(entity, this) ? static () => JsonSerializer.SerializeToElement(true) : null;

    internal override bool IsAsNew(WorldView world, EntityStore store, EntityId entity, StateValue? asNew) => store.Has(entity, this) == asNew is Value;

    private protected override StateValue ReadValue(JsonElement saved) => AsValue();

    private sealed class Value(FlagKind kind) : StateValue
    {
        public override StateKind Kind => kind;

        internal override void GiveTo(EntityStore store, EntityId entity) => store.Set(entity, kind);
    }
}

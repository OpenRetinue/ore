// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>A kind of link from an entity to one other entity, such as the holder of an item.</summary>
public sealed class LinkKind : StateKind
{
    internal LinkKind(string name, int index, TargetRemoval onTargetRemoved, bool refuseLoops)
        : base(name, version: 1, index)
    {
        OnTargetRemoved = onTargetRemoved;
        RefusesLoops = refuseLoops;
    }

    /// <summary>What happens to the link when the entity it leads to is removed.</summary>
    internal TargetRemoval OnTargetRemoved { get; }

    /// <summary>Whether an entity can never lead back to itself, as a bag cannot hold itself.</summary>
    public bool RefusesLoops { get; }

    /// <summary>This link to a target, for an entity to create. The creation is refused if the target is gone by then.
    /// </summary>
    public StateValue WithTarget(EntityId target) => new Value(this, target);

    internal override IStateStore CreateStore() => new LinkStore(this);

    // It leads to an entity, which nothing that outlives the world can name.
    internal override Func<JsonElement>? Take(EntityStore store, EntityId entity) => throw new NotSupportedException($"The link '{Name}' cannot last.");

    internal override bool IsAsNew(WorldView world, EntityStore store, EntityId entity, StateValue? asNew) => throw new NotSupportedException($"The link '{Name}' cannot last.");

    private protected override StateValue ReadValue(JsonElement saved) => throw new NotSupportedException($"The link '{Name}' cannot last.");

    private sealed class Value(LinkKind kind, EntityId target) : StateValue
    {
        public override StateKind Kind => kind;

        internal override EntityId? Needs => target;

        internal override LinkKind? Link => kind;

        internal override void GiveTo(EntityStore store, EntityId entity) => store.Link(entity, kind, target);
    }
}

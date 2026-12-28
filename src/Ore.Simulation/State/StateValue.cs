// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>A state with its value, or a link with its target, for an entity that is yet to be created.</summary>
public abstract class StateValue
{
    private protected StateValue()
    {
    }

    /// <summary>The state that it is a value of.</summary>
    public abstract StateKind Kind { get; }

    /// <summary>What has to exist for this, or null.</summary>
    internal virtual EntityId? Needs => null;

    /// <summary>The kind of link that needs it, or null.</summary>
    internal virtual LinkKind? Link => null;

    internal abstract void GiveTo(EntityStore store, EntityId entity);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Simulation.State;

/// <summary>
/// Remembers an entity that may be gone, such as the last attacker. Unlike an <see cref="EntityId"/>, it can be part of
/// saved state. It keeps nothing alive and is not cleared when the entity goes, so whoever uses it has to ask whether
/// the entity still exists.
/// </summary>
[JsonConverter(typeof(WeakIdJsonConverter))]
public readonly record struct WeakId : IOnlyInPlay
{
    /// <summary>Remembers an entity. The default remembers nobody.</summary>
    public WeakId(EntityId entity) => Target = entity;

    internal EntityId Target { get; }

    /// <inheritdoc cref="EntityId.ToString"/>
    public override string ToString() => Target.ToString();
}

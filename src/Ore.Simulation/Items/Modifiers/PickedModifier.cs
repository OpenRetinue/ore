// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>A modifier that an item was made with, and what was rolled for it, by the names of its rolls. The item keeps this.</summary>
public sealed record PickedModifier(DefinitionId Modifier, IReadOnlyDictionary<string, float> Values)
{
    /// <summary>Whether another is the same modifier with the same numbers.</summary>
    internal bool IsAlike(PickedModifier other) =>
        Modifier == other.Modifier && Values.Count == other.Values.Count
        && Values.All(value => other.Values.TryGetValue(value.Key, out float its) && its == value.Value);
}

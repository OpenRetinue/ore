// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Simulation.Statuses;

/// <summary>A state that somebody can be in, by its name: a status, a kind of them, or a condition of the game such as stunned.</summary>
/// <param name="Name">The id of the status or of the kind, or the name of the condition.</param>
/// <param name="IsCondition">Whether it is a condition.</param>
[method: JsonConstructor]
public readonly record struct NamedState(DefinitionId Name, bool IsCondition)
{
    /// <summary>A status, or any of a kind.</summary>
    public static NamedState Status(DefinitionId statusOrKind) => new(statusOrKind, IsCondition: false);

    /// <summary>A condition by its name, whatever holds them in it.</summary>
    public static NamedState Condition(string name) => new(new(name), IsCondition: true);
}

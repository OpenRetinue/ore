// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;

namespace Ore.Dialogue.YarnSpinner.Compiler;

/// <summary>What texts can use.</summary>
public sealed record YarnCompilerOptions
{
    public required FactNames Names { get; init; }

    public required GameCommands Commands { get; init; }

    /// <summary>Finds the definitions that texts name in a function, as <see cref="ContentCatalog.Find"/> does. Without it they are not
    /// checked.</summary>
    public Func<Type, DefinitionId, IDefinition?>? FindDefinition { get; init; }

    /// <summary>What to say of one that is not found, as <see cref="ContentCatalog.Deny"/> does.</summary>
    public Func<Type, DefinitionId, string>? DenyDefinition { get; init; }
}

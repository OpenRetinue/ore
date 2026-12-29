// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;

namespace Ore.Simulation.State;

/// <summary>
/// Every kind of state a simulation can hold. It does not change, so several simulations can share one.
/// </summary>
public sealed class StateSchema
{
    private readonly StateKind[] _kinds;
    private readonly Dictionary<string, StateKind> _kindsByName;

    internal StateSchema(StateKind[] kinds)
    {
        _kinds = kinds;
        // An amount of the content is a kind by its id, and an id is the same in any case.
        _kindsByName = kinds.ToDictionary(kind => kind.Name, StringComparer.OrdinalIgnoreCase);
        Lasting = [.. kinds.Where(static kind => kind.IsLasting)];
    }

    /// <summary>The kinds, each at its <see cref="StateKind.Index"/>.</summary>
    internal ReadOnlySpan<StateKind> Kinds => _kinds;

    /// <summary>Those that last.</summary>
    internal StateKind[] Lasting { get; }

    internal bool TryGetKind(string name, [NotNullWhen(true)] out StateKind? kind) =>
        _kindsByName.TryGetValue(name, out kind);
}

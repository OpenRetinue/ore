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

    private readonly (string Prefix, Func<string, string>? CurrentNameOf)[] _losable;

    internal StateSchema(StateKind[] kinds, (string Prefix, Func<string, string>? CurrentNameOf)[] losable)
    {
        _kinds = kinds;
        _losable = losable;
        // An amount of the content is a kind by its id, and an id is the same in any case.
        _kindsByName = kinds.ToDictionary(kind => kind.Name, StringComparer.OrdinalIgnoreCase);
        Lasting = [.. kinds.Where(static kind => kind.IsLasting)];
    }

    /// <summary>The kinds, each at its <see cref="StateKind.Index"/>.</summary>
    internal ReadOnlySpan<StateKind> Kinds => _kinds;

    /// <summary>Those that last.</summary>
    internal StateKind[] Lasting { get; }

    internal bool MayBeGone(string name) => Array.Exists(_losable, one => name.StartsWith(one.Prefix, StringComparison.Ordinal));

    /// <summary>The name of today for a kind in a record, which the content may have named otherwise.</summary>
    internal string CurrentNameOf(string name) =>
        Array.Find(_losable, one => name.StartsWith(one.Prefix, StringComparison.Ordinal)).CurrentNameOf is { } find ? find(name) : name;

    internal bool TryGetKind(string name, [NotNullWhen(true)] out StateKind? kind) =>
        _kindsByName.TryGetValue(name, out kind);
}

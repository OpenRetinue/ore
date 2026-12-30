// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Rules;

/// <summary>Gives equal lists of names the same array, so that a rule that is attached again and again makes none.</summary>
internal sealed class SharedNames : IEqualityComparer<DefinitionId[]>, IAlternateEqualityComparer<ReadOnlySpan<DefinitionId>, DefinitionId[]>
{
    private readonly HashSet<DefinitionId[]> _known;

    public SharedNames() => _known = new(this);

    public DefinitionId[] Get(ReadOnlySpan<DefinitionId> names)
    {
        if (!_known.GetAlternateLookup<ReadOnlySpan<DefinitionId>>().TryGetValue(names, out DefinitionId[]? known))
        {
            _known.Add(known = names.ToArray());
        }
        return known;
    }

    public DefinitionId[] Create(ReadOnlySpan<DefinitionId> alternate) => alternate.ToArray();

    public bool Equals(DefinitionId[]? x, DefinitionId[]? y) => x.AsSpan().SequenceEqual(y);

    public bool Equals(ReadOnlySpan<DefinitionId> alternate, DefinitionId[] other) => alternate.SequenceEqual(other);

    public int GetHashCode(DefinitionId[] obj) => GetHashCode(obj.AsSpan());

    public int GetHashCode(ReadOnlySpan<DefinitionId> alternate)
    {
        HashCode code = default;
        foreach (DefinitionId name in alternate)
        {
            code.Add(name);
        }
        return code.ToHashCode();
    }
}

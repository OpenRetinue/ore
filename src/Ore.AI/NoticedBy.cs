// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;

namespace Ore.AI;

/// <summary>How somebody is noticed, as far as the engine does it. A game adds ids of its own, such as for a noise.</summary>
public static class NoticedBy
{
    /// <summary>The observer sees them.</summary>
    public static DefinitionId Sight { get; } = new("ai:sight");

    /// <summary>They have harmed the observer.</summary>
    public static DefinitionId Harm { get; } = new("ai:harm");

    /// <summary>A projectile of theirs has struck the observer, or was aimed at them and ended within
    /// <see cref="AwarenessOptions.NearMissMeters"/>.</summary>
    public static DefinitionId Shot { get; } = new("ai:shot");

    /// <summary>They healed somebody whom the observer knows.</summary>
    public static DefinitionId Healing { get; } = new("ai:healing");

    /// <summary>A friend has told them, see <see cref="SharedAwareness"/> and <see cref="AwarenessOptions.Alarms"/>. What somebody was told
    /// like this they do not tell again.</summary>
    public static DefinitionId Friend { get; } = new("ai:friend");

    /// <summary>They were made a threat on purpose, see <see cref="Awareness.ChangeThreat"/>.</summary>
    public static DefinitionId ThreatChange { get; } = new("ai:change-threat");

    private static readonly DefinitionId[] All = [Sight, Harm, Shot, Healing, Friend, ThreatChange];

    /// <summary>What is wrong with the kinds that a rule names, or null. Only the engine gives those that begin with <c>ai:</c>.</summary>
    /// <param name="kinds">The kinds.</param>
    /// <param name="besides">Another one that the rule knows, or the default for none.</param>
    [IgnoreAllocation]
    internal static string? FindFault(IEnumerable<DefinitionId> kinds, DefinitionId besides = default)
    {
        DefinitionId unknown = kinds.FirstOrDefault(kind => kind.Value.StartsWith("ai:", StringComparison.OrdinalIgnoreCase) && !All.Contains(kind) && kind != besides);
        return unknown == default ? null : $"the engine has no kind '{unknown}', only {string.Join(", ", besides == default ? All : [.. All, besides])}";
    }
}

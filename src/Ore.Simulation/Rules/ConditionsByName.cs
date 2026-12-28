// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>The conditions that a game has declared, for rules of content that name one of them.</summary>
internal sealed class ConditionsByName(IReadOnlyList<ClaimKind> claims)
{
    private readonly IReadOnlyList<ClaimKind> _claims = claims;

    // A rule is asked for each change of a condition, and the claims are complete once the first world asks.
    private readonly Lazy<Dictionary<string, ClaimKind[]>> _lists = new(() =>
        claims.OfType<ConditionKind>().ToDictionary(static condition => condition.Name, static condition => new ClaimKind[] { condition }, StringComparer.Ordinal));

    public bool Knows(string name) => _claims.Any(claim => claim is ConditionKind && claim.Name == name);

    public bool HoldsTarget(string name) => _claims.Any(claim => claim is ConditionKind { Options.HoldsTarget: true } && claim.Name == name);

    public IReadOnlyList<ClaimKind> ListOf(string? name) => name is not null && _lists.Value.TryGetValue(name, out ClaimKind[]? list) ? list : [];

    public string? FindFault(string? name) => name is null || Knows(name) ? null : $"The game has no condition '{name}'.";
}

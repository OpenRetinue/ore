// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Attributes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

/// <summary>Gives experience to the group of its owner, or to the owner if they are in none, split evenly among those who can gain it,
/// as for a kill but wherever they are. It ends at once. Content gives it with <c>share_experience {who} {attribute} {amount}</c>.</summary>
/// <param name="Attribute">What it trains.</param>
/// <param name="Amount">How much in all.</param>
public sealed record ShareExperience(DefinitionReference<AttributeDefinition> Attribute, double Amount) : RuleParameters, ITrains
{
    IEnumerable<DefinitionReference<AttributeDefinition>?> ITrains.Trained => [Attribute];
}

internal sealed class ShareExperienceRule(Earning earning) : Rule<ShareExperience>, IReactTo<Attached>
{
    private readonly Earning _earning = earning;

    protected internal override string? FindFault(ShareExperience parameters) =>
        parameters.Amount is >= 0 and < double.PositiveInfinity ? null : "The amount of experience is 0 or more, and finite.";

    // The owner only names the group.
    protected internal override Lifetime? GetLifetime(ShareExperience parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(ShareExperience parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    public void React(RuleContext rule, in Attached happened)
    {
        ShareExperience share = Parameters(rule);
        _earning.Share(rule, rule.Owner, share.Attribute.Definition, share.Amount);
        rule.End();
    }
}

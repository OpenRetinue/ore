// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Sends whoever uses or enters its owner, with their party, to an arrival in another region. Content calls it
/// <c>regions:exit</c>, and <see cref="Journeys"/> makes the journey.</summary>
public sealed record RegionExit : RuleParameters
{
    /// <summary>Where it leads.</summary>
    public required DefinitionReference<Arrival> To { get; init; }

    /// <summary>What starts the journey. Without one given, that somebody uses the thing.</summary>
    public ExitWhen When { get; init; }
}

internal sealed class ExitRule : Rule<RegionExit>
{
    protected internal override Lifetime? GetLifetime(RegionExit parameters) => Lifetime.UntilRemoved;

    protected internal override Refusal? Check(RegionExit parameters, EntityId owner, WorldView world) =>
        parameters.When == ExitWhen.Enter && !world.IsVolume(owner) ? Refusal.Mistake("only a volume can be entered") : null;
}

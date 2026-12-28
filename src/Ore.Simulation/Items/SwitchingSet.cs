// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Somebody changes to another set of weapons, which <see cref="World.ChooseSet"/> attaches when
/// <see cref="ItemOptions.SwitchSeconds"/> gives a time. Content cannot have it.</summary>
/// <param name="Number">The set that comes into use at the end.</param>
/// <param name="Seconds">How long it takes.</param>
public sealed record SwitchingSet(int Number, float Seconds) : RuleParameters, IOnlyInPlay;

/// <summary>How far somebody is in changing their set of weapons, such as for a bar.</summary>
/// <param name="To">The set that comes into use at the end.</param>
/// <param name="Seconds">How long it takes in all.</param>
/// <param name="SecondsLeft">How long it still takes.</param>
public readonly record struct SetSwitch(int To, float Seconds, float SecondsLeft);

internal sealed class SwitchingSetRule : Rule<SwitchingSet>, IAction, IReactTo<Ended>
{
    internal const string Name = "ore:switching-set";

    protected internal override float GetDuration(SwitchingSet parameters) => parameters.Seconds;

    protected internal override string? FindFault(SwitchingSet parameters) =>
        float.IsFinite(parameters.Seconds) && parameters.Seconds > 0 ? null : "it takes no time";

    protected internal override Refusal? Check(SwitchingSet parameters, EntityId owner, WorldView world) =>
        world.CheckChoosingSetNow(new ChooseSet(owner, parameters.Number));

    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason == EndReason.Finished)
        {
            rule.ChooseSet(new ChooseSet(rule.Owner, Parameters(rule).Number));
        }
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Lets an actor remember where somebody unseen has struck them from, until they have looked there. The brain attaches it, and only one with the choice
/// <see cref="Investigate"/>. Content calls it <c>ai:investigates</c>.</summary>
/// <param name="Other">Who struck first.</param>
/// <param name="Place">Where they stood then.</param>
public sealed record Investigates(EntityId Other, NavigationPlace Place) : RuleParameters;

/// <param name="Other">Who struck last.</param>
/// <param name="Place">Where they stood then.</param>
/// <param name="FromTick">When the first blow fell, from which on they wait.</param>
internal readonly record struct InvestigatesState(WeakId Other, NavigationPlace Place, long FromTick);

internal sealed class InvestigatesRule : Rule<Investigates, InvestigatesState>, IReactTo<Attached>, IReactTo<StruckUnseen>
{
    internal static readonly StackId Stack = new("ai:investigates");

    private static readonly Refusal RemembersAlready = new("they remember a blow already") { Kind = new("ore:same-as-present") };

    protected override StackId? GetStack(Investigates parameters) => Stack;

    protected override bool EndsWhenItThrows => true;

    protected override Lifetime? GetLifetime(Investigates parameters) => Lifetime.UntilDown;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Investigates> arriving) => StackAnswer.KeepPresent(RemembersAlready);

    public void React(RuleContext rule, in Attached happened) => SetState(rule, new(new WeakId(Parameters(rule).Other), Parameters(rule).Place, rule.Tick));

    public void React(RuleContext rule, in StruckUnseen happened) => SetState(rule, State(rule) with { Other = new WeakId(happened.Other), Place = happened.Place });
}

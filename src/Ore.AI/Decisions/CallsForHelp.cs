// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Remembering;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>A blow that hurts its owner is told to friends near them, each of whom feels a threat of its own by the kind of the blow. A friend is whoever would
/// fight the attacker, knows them already and would not fight the owner. Whoever is <see cref="Dormant"/> and wakes from an alarm need not know the attacker: they are told as by any
/// alarm. Whoever hears of it does not pass it on. Content calls it
/// <c>ai:calls-for-help</c>.</summary>
/// <param name="Range">How near a friend has to be, in metres.</param>
public sealed record CallsForHelp(float Range) : RuleParameters
{
    /// <summary>Whether nothing solid may be between the owner and a friend.</summary>
    public bool InSight { get; init; } = true;

    /// <summary>The share of the harm that counts for each friend.</summary>
    public double Share { get; init; } = 1;
}

internal sealed class CallsForHelpRule(BrainOptions options) : Rule<CallsForHelp>, IReactTo<Attached>, IReactTo<Attacked>
{
    private static readonly Refusal CallsAlready = new("they call for help like that already") { Kind = new("ore:same-as-present") };

    private readonly BrainOptions _options = options;

    protected override StackId? GetStack(CallsForHelp parameters) => new StackId("ai:calls-for-help");

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<CallsForHelp> arriving) =>
        present.Parameters == arriving.Parameters ? StackAnswer.KeepPresent(CallsAlready) : StackAnswer.Replace;

    protected override string? FindFault(CallsForHelp parameters) =>
        parameters.Range > 0 && float.IsFinite(parameters.Range) && parameters.Share > 0 && double.IsFinite(parameters.Share) ? null : Fault(parameters);

    // Text only for a fault in the content.
    [IgnoreAllocation]
    private static string Fault(CallsForHelp parameters) => $"nobody calls for help like {parameters}";

    public void React(RuleContext rule, in Attached happened)
    {
        if (!CallsOfAllRule.TryFind(rule.World, out _))
        {
            rule.Attach(new Attach(rule.World.Entity, CallsOfAll.Instance), out _).MayBeRefused();
        }
    }

    public void React(RuleContext rule, in Attacked happened)
    {
        WorldView world = rule.World;
        HarmOutcome outcome = happened.Outcome;
        CallsForHelp calls = Parameters(rule);
        if (outcome.LifeLost > 0 && world.Exists(outcome.Context.Source) && world.TryGetPlace(rule.Owner, out NavigationPlace place) && CallsOfAllRule.TryFind(world, out EntityId all))
        {
            Awareness awareness = _options.Awareness;
            awareness.Gathering.Add(rule, all, new Gathered(
                new WeakId(rule.Owner), new WeakId(outcome.Context.Source), place.Position, calls.Range, calls.Share * outcome.LifeLost,
                awareness.Options.GetHarmKind(world, outcome), HarmMeans.Of(outcome.Context))
            {
                InSight = calls.InSight,
            });
        }
    }
}

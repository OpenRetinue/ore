// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Remembering;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Lets an actor guard somebody: they belong near them, and know at once who strikes at them or harms them. It ends
/// when that one goes down, dies or is gone, so whoever attached it can decide anew. Content calls it <c>ai:guard</c>.</summary>
/// <param name="Who">Whom they guard.</param>
/// <param name="Share">The share of the harm to them that counts as if it was done to the guard.</param>
public sealed record Guard(EntityId Who, double Share = 1) : RuleParameters;

internal sealed class GuardRule(Life life, Awareness awareness)
    : Rule<Guard>, IReactTo<Attached>, IReactTo<Awoke>, IReactToWatched<Harmed>, IReactToWatched<Attacked>, IReactToWatched<WentDown>,
        IReactToWatched<Died>, IReactToWatched<Removed>
{
    private static readonly Refusal GuardsThem = new("they guard them already") { Kind = new("ore:same-as-present") };

    internal static readonly StackId Stack = new("ai:guard");

    private readonly Life _life = life;
    private readonly Awareness _awareness = awareness;

    protected override StackId? GetStack(Guard parameters) => Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Guard> arriving) =>
        present.Parameters == arriving.Parameters ? StackAnswer.KeepPresent(GuardsThem) : StackAnswer.Replace;

    protected override string? FindFault(Guard parameters) =>
        parameters.Share >= 0 && double.IsFinite(parameters.Share) ? null : Fault(parameters);

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Fault(Guard parameters) => $"nobody guards like {parameters}";

    protected override Refusal? Check(Guard parameters, EntityId owner, WorldView world) =>
        parameters.Who == owner ? Mistakes.Mistake("nobody guards like {Subject}", subject: parameters) : _life.CheckThatItCanAct(world, parameters.Who);

    public void React(RuleContext rule, in Attached happened) => rule.Watch(Parameters(rule).Who);

    // Whoever sleeps misses what they watch.
    public void React(RuleContext rule, in Awoke happened)
    {
        if (_life.CheckThatItCanAct(rule.World, Parameters(rule).Who) is not null)
        {
            rule.End();
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Harmed happened) => NoticeHarm(rule, watched, happened.Outcome);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Attacked happened) => NoticeHarm(rule, watched, happened.Outcome);

    private void NoticeHarm(RuleContext rule, EntityId watched, in HarmOutcome outcome)
    {
        EntityId source = outcome.Context.Source;
        if (source != rule.Owner && source != watched && rule.World.Exists(source) && rule.World.TryGetPlace(source, out _))
        {
            _awareness.Notice(rule, new MemoryChange(MemoryChangeKind.Notice, rule.Owner, default)
            {
                Other = source,
                How = NoticedBy.Friend,
                Amount = Parameters(rule).Share * outcome.LifeLost,
                HeardFrom = rule.World.TryGetPlace(watched, out NavigationPlace place) ? place.Position : null,
            });
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in WentDown happened) => rule.End();

    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened) => rule.End();

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => rule.End();
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Remembering;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Tells friends of all calls for help of a step at once. The first <see cref="CallsForHelp"/> attaches it to the world.</summary>
internal sealed record CallsOfAll : RuleParameters
{
    public static CallsOfAll Instance { get; } = new();
}

internal sealed class CallsOfAllRule(BrainOptions options) : Rule<CallsOfAll>, IRunEachStep, ITellsGathered
{
    private static readonly StackId Stack = new("ai:calls-of-all");

    private static readonly Refusal HearsAlready = new("the world hears them already") { Kind = new("ore:same-as-present") };

    private readonly BrainOptions _options = options;

    public StepPhase Phase => Gathering.Phase;

    public static bool TryFind(WorldView world, out EntityId use)
    {
        using RentedList<EntityId> found = new();
        world.FindStack(world.Entity, Stack, found.List);
        use = found.List.Count > 0 ? found.List[0] : default;
        return found.List.Count > 0;
    }

    protected override StackId? GetStack(CallsOfAll parameters) => Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<CallsOfAll> arriving) => StackAnswer.KeepPresent(HearsAlready);

    public void Run(RuleContext rule) => _options.Awareness.Gathering.Tell(rule, this);

    public void FindListeners(RuleContext rule, List<Gathered> rows, List<EntityId> listeners) =>
        Gathering.FindForEach(rule.World, rows, 0, static (world, in one, _, found) => world.FindNear(one.From, one.Range ?? 0, found), listeners);

    public bool CanTellOf(RuleContext rule, EntityId source, in Gathered one) => rule.World.TryGetPlace(source, out _);

    // The ray comes last, since it costs the most.
    public bool Hears(RuleContext rule, EntityId listener, EntityId source, in Gathered one, out double threat)
    {
        WorldView world = rule.World;
        threat = 0;
        return listener != source && world.TryResolve(one.To, out EntityId caller) && _options.IsHostile(world, listener, source) && !_options.IsHostile(world, listener, caller)
            && (_options.Awareness.TryGetKnown(world, listener, source, out _) || DormantRule.WakesFromAlarm(world, listener))
            && (!one.InSight || (world.TryGetPlace(caller, out _) && world.IsClear(caller, listener, SolidFor.Sight)));
    }

    // Whoever does not know the attacker is woken as by any alarm.
    public bool TryFindNews(RuleContext rule, EntityId listener, in Deed deed, List<Deed> deeds, in Gathered first, out MemoryChange news)
    {
        WorldView world = rule.World;
        news = Awareness.HarmTo(
            listener, deed.Source, deed.Amount, _options.Awareness.TryGetKnown(world, listener, deed.Source, out _) ? deed.How : NoticedBy.Friend,
            first.Harm.GetValueOrDefault().ToContext(world, first.To, deed.Source), deed.Nearest);
        return true;
    }
}

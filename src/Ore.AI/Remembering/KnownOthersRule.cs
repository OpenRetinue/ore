// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Threats;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>Keeps the list of everybody whom an actor knows. There is one for each actor who knows anybody.</summary>
internal sealed record KnownOthers : RuleParameters
{
    public static KnownOthers Instance { get; } = new();
}

internal enum KnownTimer
{
    Forget,
}

internal sealed class KnownOthersRule(Awareness awareness, RememberOperation remember, ShareOperation share, ListKind<KnownRow> rows)
    : Rule<KnownOthers>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<Looked>, IReactTo<KnownChanged>, IReactTo<AbilityUsed>, IReactToTimer<KnownTimer>
{
    private static readonly ListMatch<KnownRow, bool> IsSeen = static (in KnownRow row, in bool wanted) => row.IsSeen == wanted;

    private static readonly Refusal KnowsAlready = new("they keep what they know already") { Kind = new("ore:same-as-present") };

    private readonly Awareness _awareness = awareness;
    private readonly RememberOperation _remember = remember;
    private readonly ShareOperation _share = share;
    private readonly ListKind<KnownRow> _rows = rows;

    protected override StackId? GetStack(KnownOthers parameters) => Awareness.Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<KnownOthers> arriving) => StackAnswer.KeepPresent(KnowsAlready);

    public void React(RuleContext rule, in Attached happened) => Awareness.AttachAwarenessOfAll(rule);

    // The condition of the rule of its threats may have changed while both slept, and that one is told only if it wakes.
    public void React(RuleContext rule, in Awoke happened) => _awareness.UpdateThreatRate(rule);

    public void React(RuleContext rule, in Looked happened)
    {
        MemoryChange look = new(MemoryChangeKind.Look, rule.Owner, rule.Id) { Range = happened.Range, Near = happened.Near };
        if (happened.Range == 0 || !GroupMemory.TryFind(rule.World, rule.Owner, out EntityId use, out SharedAwareness? shared))
        {
            rule.Request(_remember, look);
            return;
        }
        rule.Request(_remember, look with { Memory = use, MemoryRange = shared.Range })
            .Then((_share, _rows, new ShareSightings(use, rule.Owner, shared.Range) { Table = rule.Id }), static (rule, looked, told) =>
            {
                if (rule.World.TryFindInList(rule.Id, told._rows, true, IsSeen, out _))
                {
                    rule.Request(told._share, told.Item3).MayBeRefused();
                }
            });
    }

    public void React(RuleContext rule, in AbilityUsed happened)
    {
        if (happened.Target.Who == rule.Owner && happened.User != rule.Owner && !happened.TurnsOff)
        {
            _awareness.NoteAttack(rule, rule.Owner, happened.User);
        }
    }

    public void React(RuleContext rule, in KnownChanged happened)
    {
        // To find who is next takes the whole table. If the timer comes too soon, it is looked for then.
        if (happened.Observer != rule.Owner || happened.ForgetTick is not { } forgetTick)
        {
            return;
        }
        // It is due in this step, and the timer that runs for it would only fire in the next one if it started again.
        if (forgetTick <= rule.Tick)
        {
            return;
        }
        if (forgetTick == long.MaxValue)
        {
            rule.StopTimer(KnownTimer.Forget);
            return;
        }
        long ticks = forgetTick - rule.Tick;
        rule.StartTimer(KnownTimer.Forget, (float)ticks / rule.World.TicksPerSecond, countsWhileAsleep: true);
    }

    public void ReactToTimer(RuleContext rule, KnownTimer timer, int times) =>
        rule.Request(_remember, new MemoryChange(MemoryChangeKind.Forget, rule.Owner, rule.Id));
}

/// <summary>Hears for the whole world what changes what actors know of somebody else, such as a death.</summary>
internal sealed record AwarenessOfAll : RuleParameters
{
    public static AwarenessOfAll Instance { get; } = new();
}

internal sealed class AwarenessOfAllRule(Awareness awareness, RememberOperation remember, ForgetDeadOperation forgetDead, ListKind<WeakId> knownBy)
    : Rule<AwarenessOfAll>, IRunEachStep, ITellsGathered, IReactInRole<Died, AsPlace>, IReactInRole<Healed, AsPlace>
{
    internal static readonly StackId Stack = new("ai:awareness");

    private static readonly Refusal HearsAlready = new("the world hears it already") { Kind = new("ore:same-as-present") };

    private readonly Awareness _awareness = awareness;
    private readonly RememberOperation _remember = remember;
    private readonly ForgetDeadOperation _forgetDead = forgetDead;
    private readonly ListKind<WeakId> _knownBy = knownBy;

    public StepPhase Phase => Gathering.Phase;

    protected override StackId? GetStack(AwarenessOfAll parameters) => Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<AwarenessOfAll> arriving) => StackAnswer.KeepPresent(HearsAlready);

    // Everybody who knew them forgets them, in the order in which they came to know them.
    public void ReactInRole(RuleContext rule, in Died happened, AsPlace role)
    {
        WorldView world = rule.World;
        EntityId dead = happened.Who;
        using RentedList<WeakId> knownBy = new();
        world.GetList(dead, _knownBy, knownBy.List);
        ForgetDead forget = new(dead);
        foreach (WeakId known in knownBy.List)
        {
            if (world.TryResolve(known, out EntityId observer) && Awareness.TryFindTable(world, observer, out EntityId table))
            {
                forget.Add(observer, table);
                if (forget.Count == ForgetDead.MostObservers)
                {
                    Ask(rule, forget);
                    forget = new(dead);
                }
            }
        }
        if (forget.Count > 0)
        {
            Ask(rule, forget);
        }
    }

    // If one of them is gone by then, the others still forget, each by a change of their own.
    private void Ask(RuleContext rule, in ForgetDead forget) =>
        rule.Request(_forgetDead, forget).IfRefused((_remember, Forget: forget), static (rule, _, state) =>
        {
            for (int index = 0; index < state.Forget.Count; index++)
            {
                (EntityId observer, EntityId table) = state.Forget[index];
                rule.Request(state._remember, new MemoryChange(MemoryChangeKind.Died, observer, table) { Other = state.Forget.Dead }).MayBeRefused();
            }
        });

    // Whoever heals somebody whom an observer sees may become a threat to them, as the <see cref="ThreatMade"/> of it says.
    public void ReactInRole(RuleContext rule, in Healed happened, AsPlace role)
    {
        EntityId healed = happened.Outcome.Heal.Target;
        EntityId healer = happened.Outcome.Heal.Source;
        if (healer == default || !(happened.Outcome.LifeGained > 0))
        {
            return;
        }
        using RentedList<WeakId> knownBy = new();
        rule.World.GetList(healed, _knownBy, knownBy.List);
        if (knownBy.List.Count > 0)
        {
            _awareness.Gathering.Add(rule, rule.Id, new Gathered(new WeakId(healed), new WeakId(healer), default, null, happened.Outcome.LifeGained, NoticedBy.Healing, null));
        }
    }

    public void Run(RuleContext rule) => _awareness.Gathering.Tell(rule, this);

    public void FindListeners(RuleContext rule, List<Gathered> rows, List<EntityId> listeners) =>
        Gathering.FindForEach(rule.World, rows, _awareness, static (world, in one, awareness, found) =>
        {
            found.Clear();
            if (world.TryResolve(one.To, out EntityId healed))
            {
                awareness.FindObservers(world, healed, found);
            }
        }, listeners);

    public bool CanTellOf(RuleContext rule, EntityId source, in Gathered one) => RememberOperation.IsThere(rule.World, source, _awareness.Options.Life);

    // The threat is asked for each who was healed, since it depends on whether the observer fights them.
    public bool Hears(RuleContext rule, EntityId listener, EntityId source, in Gathered one, out double threat)
    {
        WorldView world = rule.World;
        threat = 0;
        if (listener != source && world.TryResolve(one.To, out EntityId healed) && _awareness.Sees(world, listener, healed))
        {
            threat = _awareness.Threats.Of(world, new ThreatMade(listener, source, one.How, one.Amount)
            {
                Healed = healed,
                IsOnlooker = !_awareness.IsInFightWith(world, listener, healed),
            });
        }
        return threat > 0;
    }

    public bool TryFindNews(RuleContext rule, EntityId listener, in Deed deed, List<Deed> deeds, in Gathered first, out MemoryChange news)
    {
        news = new MemoryChange(MemoryChangeKind.Notice, listener, default) { Other = deed.Source, How = deed.How, Amount = deed.Amount, Threat = deed.Threat };
        return true;
    }
}

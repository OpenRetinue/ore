// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What the target gets first, then somebody near them, and so on. Its numbers are those of the user when it began, or when the shot left that ended there.</summary>
public sealed record AbilityChain
{
    /// <summary>The most turns that a chain can have, whatever its formula says.</summary>
    public const int MostTurns = 32;

    internal const float UsualSeconds = 0.2f;

    /// <summary>How many turns there are in all, with that of the target.</summary>
    public required Formula Most { get; init; }

    /// <summary>How far away the next one may be in metres, to their body.</summary>
    public required Formula Within { get; init; }

    /// <summary>Who can be next, with the names of <see cref="AbilityDefinition.Targets"/>.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public required IReadOnlyList<string> Counts { get; init; }

    /// <summary>What has to hold for the next one, who is the <c>target</c> in it.</summary>
    public Condition? When { get; init; }

    /// <summary>Whether nothing that stops shots may be between the last one and the next.</summary>
    public bool NeedsSight { get; init; }

    /// <summary>Around whom the next one is looked for.</summary>
    public ChainLink From { get; init; }

    /// <summary>What makes somebody the better next one, by names of its own, or null to go by the distance alone. The sum is their score, and the highest goes first, of equal
    /// ones the nearest. The formulas read what <see cref="When"/> reads. One that is not finite counts as 0.</summary>
    public IReadOnlyDictionary<string, Formula>? Prefers { get; init; }

    /// <summary>To whom the next one is nearest among those who can be next. Of two as near their ids decide.</summary>
    public ChainLink NearestTo { get; init; }

    /// <summary>Whether somebody can have another turn, but never two in a row.</summary>
    public bool Again { get; init; }

    /// <summary>Seconds from one turn to the next, or null for a fifth of a second.</summary>
    public Formula? Seconds { get; init; }

    /// <summary>In place of <see cref="Seconds"/>: how fast it goes to the next one, in metres per second.</summary>
    public float? Speed { get; init; }

    /// <summary>What happens at each turn to whoever has it, who then is the <c>target</c>. Formulas in it can read <c>turn</c>, which is 1 for the first.</summary>
    public required IReadOnlyList<AbilityEffect> Do { get; init; }
}

/// <summary>One of those who had a turn of an <see cref="AbilityChain"/>.</summary>
public enum ChainLink
{
    /// <summary>The one who had the last turn.</summary>
    Last,

    /// <summary>The one who had the first turn.</summary>
    First,
}

/// <summary>Which turn of a chain it is, for the formulas in it. Its role is none of the game, so content can neither name it nor read <c>turn</c> elsewhere.</summary>
internal sealed class ChainTurn : ILentRole
{
    public const string RoleName = "turn of a chain";

    public const string Name = "turn";

    private static readonly ChainTurn[] All = [.. Enumerable.Range(1, AbilityChain.MostTurns).Select(static number => new ChainTurn(number))];

    private ChainTurn(int number) => Number = number;

    public int Number { get; }

    string ILentRole.Role => RoleName;

    EntityId ILentRole.Who => default;

    /// <summary>The turn with a number, or null for 0, which is outside of a chain.</summary>
    public static ChainTurn? Of(int number) => number == 0 ? null : number <= All.Length ? All[number - 1] : new(number);
}

/// <summary>The numbers of a chain from when it began.</summary>
/// <param name="Most">How many turns there are.</param>
/// <param name="Within">As in <see cref="AbilityChain.Within"/>.</param>
/// <param name="Seconds">As in <see cref="AbilityChain.Seconds"/>.</param>
/// <param name="Turns">The numbers of its effects at each turn, or once if they are the same at all.</param>
internal sealed record KeptChain(int Most, float Within, float Seconds, IReadOnlyList<AbilityShot> Turns)
{
    public AbilityShot this[int turn] => Turns[Math.Min(turn, Turns.Count) - 1];
}

/// <param name="By">How much of each amount, or of <see cref="Harm"/>.</param>
/// <param name="Over">As in <see cref="AbilityEffect.Over"/>, or 0 without it.</param>
internal sealed record KeptGift(IReadOnlyDictionary<string, float> By, float Over)
{
    /// <summary>The name under which the harm of an <see cref="AbilityWound"/> is kept.</summary>
    public const string Harm = "harm";
}

/// <summary>On an entity that is there while a chain goes on, and is the means of its blows.</summary>
/// <param name="Kept">The ability with its numbers.</param>
/// <param name="Effect">Which of the kept effects it is.</param>
/// <param name="IsOfHit">Whether it is among those of <see cref="AbilityDefinition.OnHit"/>.</param>
/// <param name="First">Who has the first turn. They may be gone later.</param>
/// <param name="At">Where they were as it began.</param>
/// <param name="Source">Who strikes, if it is not the user.</param>
internal sealed record ChainUnderWay(AbilityShot Kept, int Effect, bool IsOfHit, EntityId First, Vector3 At, EntityId? Source) : RuleParameters, IContinuesUse;

/// <param name="Turn">The last turn that has begun or is on its way.</param>
/// <param name="From">Who had the one before it.</param>
/// <param name="To">Who has it.</param>
/// <param name="Left">Where it left from.</param>
/// <param name="At">Where they were as it left.</param>
internal readonly record struct ChainState(int Turn, WeakId From, WeakId To, Vector3 Left, Vector3 At);

internal enum ChainTimer
{
    Arrive,
}

internal sealed class ChainRule(Abilities abilities, ChainSetOffOperation setOff, ChainArrivedOperation arrived) : Rule<ChainUnderWay, ChainState>, IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<ChainTimer>
{
    private readonly Abilities _abilities = abilities;
    private readonly ChainSetOffOperation _setOff = setOff;
    private readonly ChainArrivedOperation _arrived = arrived;

    protected internal override bool EndsWhenItThrows => true;

    public void React(RuleContext rule, in Ended happened) => OwnEntity.EndWith(rule, happened);

    public void React(RuleContext rule, in Attached happened)
    {
        ChainUnderWay chain = Parameters(rule);
        SetState(rule, new(1, default, new WeakId(chain.First), chain.Kept.From?.Point ?? chain.At, chain.At));
        if (rule.World.TryGetTarget(chain.First, out _))
        {
            PlannedOf(chain).TakeTurn(rule, chain, 1, chain.First, chain.Kept.From?.Point ?? chain.At);
        }
        GoOnAfterIt(rule);
    }

    public void ReactToTimer(RuleContext rule, ChainTimer timer, int times)
    {
        WorldView world = rule.World;
        ChainUnderWay chain = Parameters(rule);
        ChainState state = State(rule);
        PlannedChain planned = PlannedOf(chain);
        EntityId who = state.To.Target;
        bool isThere = world.Exists(who);
        bool hasEffect = isThere && world.TryGetTarget(who, out _) && _abilities.Options.Life.IsDead(world, who) == planned.Definition.Counts.Contains(AbilityPlan.Dead);
        rule.Request(_arrived, new ChainArrives(isThere ? who : rule.Owner, new(chain.Kept.User, chain.Kept.Ability.Id, state.From.Target, who, state.Turn, hasEffect))).MayBeRefused();
        if (hasEffect)
        {
            planned.TakeTurn(rule, chain, state.Turn, who, state.Left);
        }
        GoOnAfterIt(rule);
    }

    private PlannedChain PlannedOf(ChainUnderWay chain) => _abilities.PlanOf(chain.Kept.Ability.Definition).GetEffect(chain.Effect, chain.IsOfHit).Chain!;

    // Once all that the turn did is done, so that nobody is next who has died of it.
    private void GoOnAfterIt(RuleContext rule) => rule.Request(_abilities.WaitForTurn, new EffectTurn(rule.World.Entity)).Then(this, static (rule, _, chain) =>
    {
        if (rule.Exists(rule.Id))
        {
            chain.GoOn(rule);
        }
    });

    private void GoOn(RuleContext rule)
    {
        WorldView world = rule.World;
        ChainUnderWay chain = Parameters(rule);
        ChainState state = State(rule);
        EntityId user = chain.Kept.User;
        PlannedChain planned = PlannedOf(chain);
        KeptChain numbers = chain.Kept.Chains![chain.Effect]!;
        using RentedList<WeakId> had = new();
        world.GetList(rule.Owner, _setOff.Had, had.List);
        had.List.Add(state.To);
        Vector3 from = PlannedChain.PointOf(world, state.To, state.At);
        if (state.Turn >= numbers.Most || !world.Exists(user) || _abilities.Options.Life.IsDead(world, user)
            || !planned.TryFindNext(world, chain, state.Turn + 1, from, had.List, out EntityId next, out Vector3 at))
        {
            rule.Remove(rule.Owner);
            return;
        }
        float seconds = planned.Definition.Speed is { } speed ? Vector3.Distance(from, at) / speed : numbers.Seconds;
        SetState(rule, new(state.Turn + 1, state.To, new WeakId(next), from, at));
        rule.Request(_setOff, new ChainSetsOff(
            rule.Owner, new(user, chain.Kept.Ability.Id, state.To.Target, next, from, state.Turn + 1, seconds), planned.Definition.Again ? [] : [.. had.List])).MayBeRefused();
        rule.StartTimer(ChainTimer.Arrive, seconds);
    }
}

/// <param name="Chain">The entity of the chain.</param>
/// <param name="Told">What is told.</param>
/// <param name="Had">All who cannot have another turn.</param>
internal readonly record struct ChainSetsOff(EntityId Chain, ChainSetOff Told, IReadOnlyList<WeakId> Had);

internal sealed class ChainSetOffOperation(ListKind<WeakId> had) : Operation<ChainSetsOff, ChainSetsOff>
{
    public ListKind<WeakId> Had { get; } = had;

    protected internal override void Describe(in ChainSetsOff request, OperationScope scope)
    {
        scope.AddTarget(request.Told.To);
        scope.SetSource(request.Told.User);
        scope.SetMeans(request.Chain);
        scope.AllowChange(request.Chain, Had);
    }

    protected internal override ChainSetsOff Resolve(in ChainSetsOff request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in ChainSetsOff outcome) => false;

    protected internal override void Apply(in ChainSetsOff request, in ChainSetsOff outcome, OperationChanges changes) =>
        changes.SetList<WeakId>(outcome.Chain, Had, [.. outcome.Had]);

    protected internal override void Tell(in ChainSetsOff request, in ChainSetsOff outcome, OperationEvents events) => events.Tell(outcome.Told);
}

/// <param name="There">Whom it comes to, or the entity of the chain if they are gone.</param>
/// <param name="Told">What is told.</param>
internal readonly record struct ChainArrives(EntityId There, ChainArrived Told);

internal sealed class ChainArrivedOperation : Operation<ChainArrives, ChainArrives>
{
    protected internal override void Describe(in ChainArrives request, OperationScope scope)
    {
        scope.AddTarget(request.There);
        scope.SetSource(request.Told.User);
    }

    protected internal override ChainArrives Resolve(in ChainArrives request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in ChainArrives outcome) => false;

    protected internal override void Apply(in ChainArrives request, in ChainArrives outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in ChainArrives request, in ChainArrives outcome, OperationEvents events) => events.Tell(outcome.Told);
}

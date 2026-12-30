// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Profiling;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Asks rules: whether they refuse, what they contribute to a value, and whether they replace an outcome.</summary>
internal sealed class RuleQuestions(RuleRunner runner, RuleSchema schema, OwnerRules ownerRules)
{
    private const int DeepestValue = 32;

    private static readonly Refusal DoesNotTrade = new("they do not trade now") { Kind = ItemRefusals.DoesNotTrade };

    private readonly ProfilerMarker _refuse = runner.Profiler.Register(PartGroup.Question, "Refuse");
    private readonly ProfilerMarker _replace = runner.Profiler.Register(PartGroup.Question, "Replace");
    private readonly ProfilerMarker _explain = runner.Profiler.Register(PartGroup.Question, "Explain");
    private readonly ProfilerMarker _addHarm = runner.Profiler.Register(PartGroup.Question, "AddHarm");
    private readonly ProfilerMarker _askPayment = runner.Profiler.Register(PartGroup.Question, "AskPayment");
    private readonly ProfilerMarker _deflect = runner.Profiler.Register(PartGroup.Question, "Deflect");
    private readonly ProfilerMarker _intercept = runner.Profiler.Register(PartGroup.Question, "Intercept");
    private readonly List<QuestionFrame> _frames = [];
    private readonly List<string> _values = [];
    private readonly Dictionary<StateKind, AnsweredStates> _states = [];

    // Where the states were added, so that the last ones can be taken back.
    private readonly List<AnsweredStates> _stateOrder = [];
    private readonly List<EntityId> _usedUp = [];
    private List<(EntityId Owner, Amount Amount, double Paid)> _payments = [];
    private List<(EntityId Owner, Amount Amount, double Paid)> _duePayments = [];
    private int _framesInUse;
    private bool _isForOperation;

    /// <summary>Whether an operation lands or something is asked, so that what answers used up is still wanted.</summary>
    public bool AreUnderWay => _isForOperation || _framesInUse > 0;

    /// <summary>Whether a rule has used itself up for an answer, so that it no longer counts for the same operation.</summary>
    public bool HasUsedUp => _usedUp.Count > 0;

    /// <summary>Begins the questions of an operation, for which rules see what they used up before.</summary>
    public void Begin()
    {
        Forget(default);
        _isForOperation = true;
    }

    /// <summary>Forgets what the answers used up, since the operation does not happen.</summary>
    public void Drop()
    {
        Forget(default);
        _isForOperation = false;
    }

    /// <summary>Applies what the answers used up.</summary>
    public void Apply()
    {
        _isForOperation = false;
        foreach (AnsweredStates states in _stateOrder)
        {
            states.ApplyTo(runner);
        }
        _stateOrder.Clear();
        foreach (EntityId use in _usedUp)
        {
            runner.EndUsedUp(use);
        }
        _usedUp.Clear();
        // Working out a maximum is a question too, and would forget the payments.
        (_payments, _duePayments) = (_duePayments, _payments);
        foreach ((EntityId owner, Amount amount, double paid) in _duePayments)
        {
            runner.ChangeAmount(owner, amount, -paid);
        }
        _duePayments.Clear();
    }

    public Refusal? AskToRefuse<TRequest>(Participants participants, in TRequest request)
        where TRequest : struct
    {
        using ProfilerScope scope = _refuse.Begin();
        QuestionFrame frame = BeginFrame();
        try
        {
            Collect<IRefuse<TRequest>>(frame, participants);
            CountRules(_refuse, participants, frame);
            foreach (Answerer asked in frame.Answerers)
            {
                if (_usedUp.Contains(asked.Use))
                {
                    continue;
                }
                Mark before = MarkNow();
                try
                {
                    var rule = (IRefuse<TRequest>)asked.Attached.Declaration.Rule;
                    if (rule.Refuse(AnswerOf(asked), request, asked.Role) is { } refusal)
                    {
                        return refusal;
                    }
                }
                catch (Exception error) when (LeaveOut(asked, error))
                {
                    Forget(before);
                }
            }
            return null;
        }
        finally
        {
            EndFrame(frame);
        }
    }

    public double Get<TQuestion>(Value<TQuestion> value, in TQuestion question)
        where TQuestion : struct =>
        Explain(value, question, null).Value;

    /// <param name="value">The value.</param>
    /// <param name="question">What is asked.</param>
    /// <param name="found">Gets what was contributed in the order in which it counts, unless it is null.</param>
    public Explanation Explain<TQuestion>(Value<TQuestion> value, in TQuestion question, List<Contribution>? found)
        where TQuestion : struct
    {
        ArgumentNullException.ThrowIfNull(value);
        using ProfilerScope scope = _explain.Begin();
        string name = value.Name;
        if (_values.Count == DeepestValue)
        {
            throw new QuestionException(
                $"The values {string.Join(", ", _values.Append(name).Distinct())} ask for each other without end.");
        }
        QuestionFrame frame = BeginFrame();
        _values.Add(name);
        try
        {
            Participants participants = frame.Participants;
            bool hasContributors = runner.Kinds.HasAny(typeof(IContribute<TQuestion>));
            participants.Begin(name, findsOthers: hasContributors);
            value.Describe(question, new QuestionScope(participants));
            double start = value.GetBase(question, runner.View);
            if (hasContributors)
            {
                Collect<IContribute<TQuestion>>(frame, participants);
                CountRules(_explain, participants, frame);
            }
            frame.Answerers.Sort(static (left, right) => left.Use.Serial.CompareTo(right.Use.Serial));
            DefinitionId? attribute = value.GetAttribute(question);
            foreach (Answerer asked in frame.Answerers)
            {
                bool isNamed = attribute is not null && asked.Attached.Attributes is not null;
                if (isNamed && !asked.Attached.Attributes.AsSpan().Contains(attribute!.Value))
                {
                    continue;
                }
                if (!isNamed || !asked.Attached.Declaration.IsSteady)
                {
                    runner.Kept.NoteOtherRead();
                }
                if (_usedUp.Contains(asked.Use))
                {
                    runner.Kept.NoteOtherRead();
                    continue;
                }
                (Mark before, int count) = (MarkNow(), frame.Contributions.Count);
                try
                {
                    var rule = (IContribute<TQuestion>)asked.Attached.Declaration.Rule;
                    rule.Contribute(
                        AnswerOf(asked), question, asked.Role, new Contributions(frame.Contributions, asked.Use, asked.Owner));
                }
                catch (Exception error) when (LeaveOut(asked, error))
                {
                    Forget(before);
                    frame.Contributions.RemoveRange(count, frame.Contributions.Count - count);
                }
            }
            double result = value.Limit(
                question, value.Combine(start, CollectionsMarshal.AsSpan(frame.Contributions), runner.View), runner.View);
            if (found is not null)
            {
                found.Clear();
                found.AddRange(frame.Contributions.OrderBy(static one => one.Stage));
            }
            return double.IsNaN(result)
                ? throw new QuestionException($"The value {name} came out as no number, from {start} and what rules contributed.")
                : new Explanation(start, result);
        }
        finally
        {
            _values.RemoveAt(_values.Count - 1);
            EndFrame(frame);
            ForgetOutsideOperation();
        }
    }

    /// <summary>The uses of <see cref="IAddHarm"/>. Without any, nobody is asked.</summary>
    internal StepRules HarmAdders { get; } = new();

    /// <summary>The uses of rules that add to the numbers of a weapon. Without any, nobody is asked.</summary>
    internal StepRules WeaponNumberAdders { get; } = new();

    /// <summary>The parts of a blow, with those that the rules of its source and weapon add.</summary>
    public HarmList<HarmRange> AddHarm(in HarmContext context, HarmList<HarmRange> parts)
    {
        if (HarmAdders.Uses.Count == 0)
        {
            return parts;
        }
        using ProfilerScope scope = _addHarm.Begin();
        QuestionFrame frame = BeginFrame();
        try
        {
            frame.Participants.Begin(nameof(AddHarm));
            Describe<AtRelease>(context, new QuestionScope(frame.Participants));
            Collect<IAddHarm>(frame, frame.Participants);
            CountRules(_addHarm, frame.Participants, frame);
            frame.Answerers.Sort(static (left, right) => left.Use.Serial.CompareTo(right.Use.Serial));
            foreach (Answerer asked in frame.Answerers)
            {
                if (_usedUp.Contains(asked.Use))
                {
                    continue;
                }
                Mark before = MarkNow();
                HarmList<HarmRange> partsBefore = parts;
                try
                {
                    var rule = (IAddHarm)asked.Attached.Declaration.Rule;
                    rule.AddHarm(AnswerOf(asked), context, asked.Role, new HarmAdditions(ref parts));
                }
                catch (Exception error) when (LeaveOut(asked, error))
                {
                    Forget(before);
                    parts = partsBefore;
                }
            }
            return HarmValues.Raise(parts);
        }
        finally
        {
            EndFrame(frame);
            ForgetOutsideOperation();
        }

        static void Describe<TRound>(in HarmContext context, QuestionScope scope)
            where TRound : struct, IBlowRound => TRound.Describe(context, scope);
    }

    /// <summary>Asks the rules of <see cref="MoveItems.PaymentBy"/> what is paid. If one of them fails, nothing is given away for nothing.</summary>
    public Refusal? AskPayment(in MoveItems request, List<Payment> payments)
    {
        for (int index = 0; index < request.Moves.Count; index++)
        {
            ItemMove move = request.Moves[index];
            if (!runner.Exists(move.Item) || (move.From != default && !runner.Exists(move.From)) || (move.To != default && !runner.Exists(move.To)))
            {
                return Refusal.Gone;
            }
        }
        using ProfilerScope scope = _askPayment.Begin();
        QuestionFrame frame = BeginFrame();
        try
        {
            frame.Participants.Begin(nameof(AskPayment), findsOthers: false);
            if (runner.Exists(request.PaymentBy))
            {
                frame.Participants.AddTarget(request.PaymentBy);
                Collect<IAskPayment>(frame, frame.Participants);
                CountRules(_askPayment, frame.Participants, frame);
            }
            bool isAsked = false;
            foreach (Answerer asked in frame.Answerers)
            {
                if (asked.Owner != request.PaymentBy || _usedUp.Contains(asked.Use))
                {
                    continue;
                }
                isAsked = true;
                Mark before = MarkNow();
                try
                {
                    if (((IAskPayment)asked.Attached.Declaration.Rule).AskPayment(AnswerOf(asked), request, payments) is { } refusal)
                    {
                        return refusal;
                    }
                }
                catch (Exception error) when (LeaveOut(asked, error))
                {
                    return DoesNotTrade;
                }
                finally
                {
                    // It is asked several times for one move.
                    Forget(before);
                }
            }
            return isAsked ? null : DoesNotTrade;
        }
        finally
        {
            EndFrame(frame);
            ForgetOutsideOperation();
        }
    }

    /// <summary>What the first rule of a body that turns a projectile away makes of it, or null if none does.</summary>
    /// <param name="arriving">The projectile.</param>
    /// <param name="random">Draws whether a chance holds.</param>
    /// <param name="use">Gets the rule.</param>
    [NoAllocation]
    public ProjectileDeflection? Deflect(in ArrivingProjectile arriving, RandomNumbers random, out EntityId use) =>
        FindFirst(_deflect, nameof(Deflect), arriving.Body, arriving, AskToDeflect, random, out use);

    /// <summary>The uses of <see cref="IIntercept"/>. Without any, nobody is asked.</summary>
    internal StepRules Interceptors { get; } = new();

    /// <summary>Who steps in by the first rule of a target that names somebody, or null if none does.</summary>
    /// <param name="attack">The attack.</param>
    /// <param name="random">Draws whether a chance holds.</param>
    [NoAllocation]
    public Intercepted? Intercept(in ArrivingAttack attack, RandomNumbers random) =>
        Interceptors.Uses.Count > 0 && FindFirst(_intercept, nameof(Intercept), attack.Target, attack, AskToIntercept, random, out EntityId use) is { } found
            ? new(found.Guard, attack.Target, attack.Attacker, use, attack.Projectile == default ? attack.Ability : found.Ability, attack.Projectile, attack.Point)
            : null;

    private static readonly AskOne<IIntercept, ArrivingAttack, Interception> AskToIntercept =
        static (IIntercept rule, RuleAnswer answer, in ArrivingAttack attack) => rule.Intercept(answer, attack);

    private static readonly AskOne<IDeflectProjectiles, ArrivingProjectile, ProjectileDeflection> AskToDeflect =
        static (IDeflectProjectiles rule, RuleAnswer answer, in ArrivingProjectile arriving) => rule.Deflect(answer, arriving);

    private delegate TAnswer? AskOne<TRule, TAsked, TAnswer>(TRule rule, RuleAnswer answer, in TAsked asked)
        where TAnswer : struct;

    // The first answer of a rule of the target whose chance holds. What the others would have used up is forgotten.
    [NoAllocation]
    private TAnswer? FindFirst<TRule, TAsked, TAnswer>(
        ProfilerMarker marker, string name, EntityId target, in TAsked question, AskOne<TRule, TAsked, TAnswer> ask, RandomNumbers random, out EntityId use)
        where TRule : class
        where TAnswer : struct, IHasChance
    {
        using ProfilerScope scope = marker.Begin();
        QuestionFrame frame = BeginFrame();
        use = default;
        try
        {
            frame.Participants.Begin(name, findsOthers: false);
            frame.Participants.AddTarget(target);
            Collect<TRule>(frame, frame.Participants);
            CountRules(marker, frame.Participants, frame);
            frame.Answerers.Sort(static (left, right) => left.Use.Serial.CompareTo(right.Use.Serial));
            foreach (Answerer asked in frame.Answerers)
            {
                if (!asked.Role.IsTarget || _usedUp.Contains(asked.Use))
                {
                    continue;
                }
                Mark before = MarkNow();
                try
                {
                    var rule = (TRule)(object)asked.Attached.Declaration.Rule;
                    if (ask(rule, AnswerOf(asked), question) is { Chance: > 0 } answer && (answer.Chance >= 1 || random.Chance(answer.Chance)))
                    {
                        use = asked.Use;
                        return answer;
                    }
                }
                catch (Exception error) when (LeaveOut(asked, error))
                {
                }
                Forget(before);
            }
            return null;
        }
        finally
        {
            EndFrame(frame);
        }
    }

    /// <param name="participants">Who takes part in the operation.</param>
    /// <param name="outcome">The outcome so far.</param>
    /// <param name="replaced">Gets the rules that replaced it by another one.</param>
    public TOutcome Replace<TOutcome>(
        Participants participants, TOutcome outcome, List<(EntityId Use, OutcomeReplaced<TOutcome> Replaced)> replaced)
        where TOutcome : struct
    {
        using ProfilerScope scope = _replace.Begin();
        QuestionFrame frame = BeginFrame();
        try
        {
            Collect<IReplace<TOutcome>>(frame, participants);
            CountRules(_replace, participants, frame);
            foreach (ref Answerer asked in CollectionsMarshal.AsSpan(frame.Answerers))
            {
                asked = asked with { Stage = ((IReplace<TOutcome>)asked.Attached.Declaration.Rule).Stage };
            }
            frame.Answerers.Sort(static (left, right) =>
            {
                // CompareTo of an enum allocates.
                int order = (int)left.Stage - (int)right.Stage;
                order = order != 0 ? order : right.Role.IsTarget.CompareTo(left.Role.IsTarget);
                return order != 0 ? order : left.Use.Serial.CompareTo(right.Use.Serial);
            });
            foreach (Answerer asked in frame.Answerers)
            {
                if (_usedUp.Contains(asked.Use))
                {
                    continue;
                }
                Mark before = MarkNow();
                try
                {
                    var rule = (IReplace<TOutcome>)asked.Attached.Declaration.Rule;
                    TOutcome after = rule.Replace(AnswerOf(asked), outcome, asked.Role);
                    if (!EqualityComparer<TOutcome>.Default.Equals(outcome, after))
                    {
                        replaced.Add((asked.Use, new OutcomeReplaced<TOutcome>(outcome, after)));
                        outcome = after;
                    }
                }
                catch (Exception error) when (LeaveOut(asked, error))
                {
                    Forget(before);
                }
            }
            return outcome;
        }
        finally
        {
            EndFrame(frame);
        }
    }

    public TState GetState<TState>(EntityId use, StateKind<TState> kind)
        where TState : struct =>
        _stateOrder.Count > 0
            && _states.TryGetValue(kind, out AnsweredStates? states)
            && ((AnsweredStates<TState>)states).TryGet(use, out TState state)
                ? state
                : runner.Store.Get(use, kind);

    public void SetState<TState>(EntityId use, StateKind<TState> kind, in TState state)
        where TState : struct
    {
        if (!_states.TryGetValue(kind, out AnsweredStates? states))
        {
            states = new AnsweredStates<TState>(kind);
            _states.Add(kind, states);
        }
        ((AnsweredStates<TState>)states).Add(use, state);
        _stateOrder.Add(states);
    }

    public void UseUp(EntityId use)
    {
        // What is being worked out holds for this answer alone.
        runner.Kept.NoteOtherRead();
        if (!_usedUp.Contains(use))
        {
            _usedUp.Add(use);
        }
    }

    public double GetLeft(EntityId owner, Amount amount)
    {
        if (!runner.View.Has(owner, amount))
        {
            return 0;
        }
        double left = runner.View.Get(owner, amount);
        foreach ((EntityId payer, Amount from, double paid) in _payments)
        {
            left -= payer == owner && from == amount ? paid : 0;
        }
        return Math.Max(0, left);
    }

    public double Pay(EntityId owner, Amount amount, double most)
    {
        ArgumentNullException.ThrowIfNull(amount);
        if (amount is Life || !(most >= 0))
        {
            throw new ArgumentException($"An answer cannot pay {most} of '{amount}'.", nameof(amount));
        }
        double paid = Math.Min(most, GetLeft(owner, amount));
        if (paid > 0)
        {
            _payments.Add((owner, amount, paid));
        }
        return paid;
    }

    private QuestionFrame BeginFrame()
    {
        if (_framesInUse == _frames.Count)
        {
            _frames.Add(new QuestionFrame(runner));
        }
        return _frames[_framesInUse++];
    }

    private void EndFrame(QuestionFrame frame)
    {
        frame.Answerers.Clear();
        frame.Contributions.Clear();
        _framesInUse--;
    }

    private void ForgetOutsideOperation()
    {
        if (!_isForOperation && _framesInUse == 0)
        {
            Forget(default);
        }
    }

    public Mark MarkNow() => new(_stateOrder.Count, _usedUp.Count, _payments.Count);

    // Forgets what was used up since a mark.
    public void Forget(Mark mark)
    {
        for (int index = _stateOrder.Count - 1; index >= mark.States; index--)
        {
            _stateOrder[index].RemoveLast();
        }
        _stateOrder.RemoveRange(mark.States, _stateOrder.Count - mark.States);
        _usedUp.RemoveRange(mark.UsedUp, _usedUp.Count - mark.UsedUp);
        _payments.RemoveRange(mark.Payments, _payments.Count - mark.Payments);
    }

    // Whether the step goes on without the answer of a rule that failed.
    private bool LeaveOut(in Answerer asked, Exception error)
    {
        if (error is QuestionException)
        {
            return false;
        }
        runner.Kept.NoteOtherRead();
        runner.ReportFailure(asked.Attached.Declaration.Name, asked.Use, error);
        return !runner.ThrowsOnError;
    }

    private RuleAnswer AnswerOf(in Answerer asked) =>
        new(this, runner.View, asked.Use, asked.Owner, asked.Attached);

    private void Collect<THandler>(QuestionFrame frame, Participants participants)
        where THandler : class
    {
        if (!runner.Kinds.HasAny(typeof(THandler)))
        {
            return;
        }
        foreach (EntityId target in participants.Targets)
        {
            CollectFrom<THandler>(target, frame, participants);
        }
        (EntityId source, EntityId means) = (participants.Source, participants.Means);
        if (!participants.Targets.Contains(source))
        {
            CollectFrom<THandler>(source, frame, participants);
        }
        if (means != source && !participants.Targets.Contains(means))
        {
            CollectFrom<THandler>(means, frame, participants);
        }
        foreach (EntityId place in participants.Places)
        {
            if (place != source && place != means && !participants.Targets.Contains(place))
            {
                CollectFrom<THandler>(place, frame, participants);
            }
        }
        foreach (EntityId group in participants.Groups)
        {
            if (group != source && group != means && !participants.Targets.Contains(group))
            {
                CollectFrom<THandler>(group, frame, participants);
            }
        }
        if (!participants.TakesPart(runner.World))
        {
            CollectFrom<THandler>(runner.World, frame, participants);
        }
    }

    private void CollectFrom<THandler>(EntityId owner, QuestionFrame frame, Participants participants)
        where THandler : class
    {
        Role role = RoleOf(owner, participants);
        Role withWearer = runner.TryGetActingFor(owner, out EntityId wearer) && participants.TakesPart(wearer) ? role.With(RoleOf(wearer, participants)) : role;
        CollectFrom<THandler>(owner, withWearer, runner.ActsOnlyForItsSet(owner) ? role : withWearer, frame);
        foreach (EntityId item in runner.ItemsActing(owner))
        {
            if (!participants.TakesPart(item))
            {
                Role worn = role.AsWorn();
                CollectFrom<THandler>(item, worn, runner.ActsOnlyForItsSet(item) ? null : worn, frame);
            }
        }
    }

    private Role RoleOf(EntityId owner, Participants participants) => new(
        participants.Targets.Contains(owner),
        owner == participants.Source,
        owner == participants.Means,
        owner == runner.World || participants.Places.Contains(owner),
        participants.Groups.Contains(owner));

    // The rules of an item set can have another role than the others of its piece, which have none if they do not act for whoever takes part.
    private void CollectFrom<THandler>(EntityId owner, in Role ofSet, in Role? ofOthers, QuestionFrame frame)
        where THandler : class
    {
        if (ownerRules.Of(owner, typeof(THandler)) is not { } uses)
        {
            return;
        }
        foreach (EntityId use in uses)
        {
            AttachedRule attached = runner.Store.Get(use, schema.Rule);
            if (attached.Declaration.Rule is THandler && (runner.IsOfStep(use) ? ofSet : ofOthers) is { } role && runner.MayAnswer(use))
            {
                frame.Answerers.Add(new Answerer(use, owner, attached, role, default));
            }
        }
    }

    // For the profiler: how many rules the owners that take part have, and how many of them answered. Only while it is on.
    private void CountRules(ProfilerMarker marker, Participants participants, QuestionFrame frame)
    {
        if (!runner.Profiler.Enabled)
        {
            return;
        }
        long examined = 0;
        foreach (EntityId target in participants.Targets)
        {
            examined += CountRulesWithItems(target);
        }
        (EntityId source, EntityId means) = (participants.Source, participants.Means);
        examined += participants.Targets.Contains(source) ? 0 : CountRulesWithItems(source);
        examined += means == source || participants.Targets.Contains(means) ? 0 : CountRulesWithItems(means);
        foreach (EntityId place in participants.Places)
        {
            examined += place == source || place == means || participants.Targets.Contains(place) ? 0 : CountRulesWithItems(place);
        }
        foreach (EntityId group in participants.Groups)
        {
            examined += group == source || group == means || participants.Targets.Contains(group) ? 0 : CountRulesWithItems(group);
        }
        examined += participants.TakesPart(runner.World) ? 0 : CountRulesWithItems(runner.World);
        marker.Count(examined, frame.Answerers.Count);
    }

    private long CountRulesWithItems(EntityId owner)
    {
        long count = ownerRules.Of(owner)?.Count ?? 0;
        foreach (EntityId item in runner.ItemsActing(owner))
        {
            count += ownerRules.Of(item)?.Count ?? 0;
        }
        return count;
    }

    internal readonly record struct Mark(int States, int UsedUp, int Payments);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Keeps the uses of a line in their sequence. The strength of each is its place, and the first one has the highest.</content>
internal sealed partial class RuleRunner
{


    private static readonly Refusal StepBeforeFailed = new("a step before it has failed") { Kind = new("ore:step-before-failed") };

    private readonly Participants _atTurn;

    private Predicate<EntityId>? _isNoWaitingStep;

    // The rule whose turn has come, which is not asked whether it can begin itself.
    private EntityId _hasItsTurn;

    public RuleParameters ParametersOf(EntityId use) => Store.Get(use, _schema.Rule).Parameters;

    public string RuleNameOf(EntityId use) => _schema.RuleOf(ParametersOf(use)).Name;

    public EntityId AttachedBy(EntityId use) => Store.TryGet(use, _schema.AttachedBy, out WeakId by) ? by.Target : default;

    public EntityId GiverOf(EntityId attachedBy) =>
        Store.TryGet(attachedBy, _schema.Rule, out AttachedRule attached) && attached.Parameters is IPartOfGiver part ? part.Giver : attachedBy;

    public EntityId GiverOf(in Attach attach) => GiverOf(attach.Use != default && Store.Has(attach.Use, _schema.Rule) ? AttachedBy(attach.Use) : attach.Asker);

    [NoAllocation]
    public void FindStack(EntityId owner, StackId stack, List<EntityId> found)
    {
        FindRules(owner, found);
        int kept = 0;
        foreach (EntityId use in CollectionsMarshal.AsSpan(found))
        {
            if (StackOf(use) == stack)
            {
                found[kept++] = use;
            }
        }
        found.RemoveRange(kept, found.Count - kept);
        if (stack.IsLine && found.Count > 1)
        {
            SortByStrength(found);
        }
    }

    [NoAllocation]
    private void SortByStrength(List<EntityId> uses) => uses.Sort(_byStrength ??= CompareStrength);

    private int CompareStrength(EntityId left, EntityId right) =>
        Store.Get(right, _schema.Strength).CompareTo(Store.Get(left, _schema.Strength));

    [NoAllocation]
    public void FindRules(EntityId owner, List<EntityId> found)
    {
        found.Clear();
        foreach (EntityId use in OwnerRules.Of(owner) ?? _none)
        {
            if (Exists(use))
            {
                found.Add(use);
            }
        }
    }

    [NoAllocation]
    public bool TryFindRule<TParameters>(EntityId owner, out EntityId rule, [NotNullWhen(true)] out TParameters? parameters, bool alsoIdle)
        where TParameters : RuleParameters
    {
        foreach (EntityId use in OwnerRules.Of(owner) ?? _none)
        {
            if (Exists(use) && Store.Get(use, _schema.Rule).Parameters is TParameters found && (alsoIdle || !IsIdle(use)))
            {
                (rule, parameters) = (use, found);
                return true;
            }
        }
        (rule, parameters) = (default, null);
        return false;
    }

    public bool TryGetClip(EntityId owner, out CurrentClip clip)
    {
        clip = default;
        if (_schema.Animated is not { } animated || ClaimsOn(owner, animated).IsEmpty)
        {
            return false;
        }
        foreach (EntityId use in OwnerRules.Of(owner) ?? _none)
        {
            if (Exists(use) && IsAwakeAsIf(use) && Store.Get(use, _schema.Rule).Parameters is Animate animate)
            {
                if (animate.KeepsPose)
                {
                    clip = animate.At(GetSecondsOfTimer(use, NameOfTimer(use, AnimateTimer.Over)), 1f / TicksPerSecond);
                    return true;
                }
                float elapsed = animate.Loops ? (float)(GetSecondsOfTimer(use, NameOfTimer(use, AnimateTimer.Again)) ?? 0) : Math.Max(0, animate.TotalSeconds - GetTimeLeft(use));
                clip = animate.AfterSeconds(elapsed, 1f / TicksPerSecond);
                return true;
            }
        }
        return false;
    }

    [NoAllocation]
    public void FindRulesAttachedBy(EntityId by, List<EntityId> found)
    {
        found.Clear();
        List<(EntityId By, EntityId Use)> all = _attachedBy.Uses;
        for (int index = _attachedBy.FindFirst(by); index < all.Count && all[index].By == by; index++)
        {
            if (Exists(all[index].Use))
            {
                found.Add(all[index].Use);
            }
        }
    }

    public void FindRules<TParameters>(List<EntityId> found)
        where TParameters : RuleParameters
    {
        found.Clear();
        foreach (EntityId use in Store.With(_schema.Rule))
        {
            if (Exists(use) && Store.Get(use, _schema.Rule).Parameters is TParameters)
            {
                found.Add(use);
            }
        }
        // The store has another order after a load.
        found.Sort(static (one, other) => one.Value.CompareTo(other.Value));
    }

    [NoAllocation]
    private StackId? StackOf(EntityId use)
    {
        AttachedRule attached = Store.Get(use, _schema.Rule);
        return attached.Declaration.GetStack(attached.Parameters);
    }

    public StackId? FindStackFor(RuleParameters parameters) => _schema.RuleOf(parameters).GetStack(parameters);

    private bool IsLine(RuleParameters parameters) => FindStackFor(parameters) is { IsLine: true };

    // Only the present one is met, since the others have nothing that could be interrupted.
    private StackPlan PlanLine(in Attach attach, RuleDeclaration arriving, StackId stack)
    {
        StackPlan plan = RentPlan(attach);
        EntityId source = attach.Source ?? default;
        List<EntityId> line = RentList();
        FindStack(attach.Owner, stack, line);
        RemoveOutsideStack(line, stack, source);
        Placing placing = attach.Placing == Placing.AsStep && !HasOrderOfPlayer(line) ? Placing.Replace : attach.Placing;
        bool waits = placing is Placing.AtEnd or Placing.AtEndOrReplace or Placing.AsStep;
        plan.Strength = line.Count == 0 ? 0
            : waits ? Store.Get(line[^1], _schema.Strength) - 1
            : Store.Get(line[0], _schema.Strength) + 1;
        RemoveEnded(line);
        EntityId present = FindAwake(line);
        present = present == default && line.Count > 0 ? line[0] : present;
        EntityId beside = FindBeside(line, present);
        if (placing == Placing.AsStep)
        {
            plan.IsAhead = true;
            if (CountSteps(line, beside) >= _schema.MostSteps)
            {
                plan.Refusal = TooManySteps(_schema.MostSteps);
                ReturnList(line);
                return plan;
            }
        }
        bool isReplaced = placing == Placing.Replace;
        if (present != default && !waits)
        {
            StackAnswer answer = Meet(plan, present, arriving, stack, source);
            if (plan.Refusal is not null)
            {
                ReturnList(line);
                return plan;
            }
            isReplaced |= answer.Kind == StackAnswerKind.Replace;
            if (answer.Kind == StackAnswerKind.KeepBoth && FindRoom(plan, present, arriving))
            {
                isReplaced = false;
            }
        }
        foreach (EntityId use in line)
        {
            // What goes on beside the present one shares its end, and what comes beside it leaves those alone that wait.
            bool goes = use == present ? isReplaced
                : use == beside ? isReplaced || plan.IsBeside
                : placing == Placing.Replace && !plan.IsBeside;
            if (use != plan.Renewed && goes)
            {
                plan.Replace(use);
            }
        }
        if (placing == Placing.AtEndOrReplace)
        {
            line.Remove(present);
            line.Remove(beside);
            MeetWaiting(plan, line, arriving, stack, source);
        }
        ReturnList(line);
        if (!waits && plan.Renewed == default)
        {
            FindInterrupted(plan);
        }
        return plan;
    }

    // Whether the present order and the arriving one stay awake together, which the plan says then.
    private bool FindRoom(StackPlan plan, EntityId present, RuleDeclaration arriving)
    {
        AttachedRule attached = Store.Get(present, _schema.Rule);
        RuleParameters parameters = plan.Attach.Parameters;
        plan.IsBeside = attached.Declaration.LeavesRoomFor(attached.Parameters, present, parameters, GiverOf(plan.Attach), View);
        if (!plan.IsBeside && !arriving.LeavesRoomFor(parameters, default, attached.Parameters, GiverOf(AttachedBy(present)), View))
        {
            return false;
        }
        plan.Shares = present;
        if (plan.IsBeside)
        {
            // The places of the others are whole numbers apart.
            plan.Strength = Store.Get(present, _schema.Strength) - 0.5;
        }
        return true;
    }

    private EntityId FindBeside(List<EntityId> line, EntityId present)
    {
        foreach (EntityId use in line)
        {
            if (IsBeside(use, present))
            {
                return use;
            }
        }
        return default;
    }

    private bool IsBeside(EntityId use, EntityId present) => Store.TryGetTarget(use, _schema.Beside, out EntityId target) && target == present;

    private void RemoveOutsideStack(List<EntityId> line, StackId stack, EntityId source)
    {
        int kept = 0;
        for (int index = 0; index < line.Count; index++)
        {
            if (IsInStack(line[index], stack, source))
            {
                line[kept++] = line[index];
            }
        }
        line.RemoveRange(kept, line.Count - kept);
    }

    private void RemoveEnded(List<EntityId> line)
    {
        int kept = 0;
        for (int index = 0; index < line.Count; index++)
        {
            if (!_ending.Contains(line[index]) && !IsOver(line[index]))
            {
                line[kept++] = line[index];
            }
        }
        line.RemoveRange(kept, line.Count - kept);
    }

    private EntityId FindAwake(List<EntityId> line)
    {
        foreach (EntityId use in line)
        {
            if (IsAwake(use))
            {
                return use;
            }
        }
        return default;
    }

    private void MeetWaiting(StackPlan plan, List<EntityId> waiting, RuleDeclaration arriving, StackId stack, EntityId source)
    {
        foreach (EntityId use in waiting)
        {
            if (plan.Attach.Asker == default && IsWaitingStep(use))
            {
                plan.Replace(use);
                continue;
            }
            StackAnswer answer = Meet(plan, use, arriving, stack, source);
            if (answer.Kind is StackAnswerKind.KeepPresent or StackAnswerKind.Renew)
            {
                plan.ClearReplaced();
                return;
            }
            if (answer.Kind == StackAnswerKind.Replace)
            {
                plan.Replace(use);
            }
        }
    }

    /// <summary>What a step is going to do, as its rule tells it, or null.</summary>
    [NoAllocation]
    public StepOutline? PreviewStep(EntityId use)
    {
        AttachedRule attached = Store.Get(use, _schema.Rule);
        return attached.Declaration.Preview(use, attached.Parameters, OwnerOf(use), View);
    }

    /// <summary>Whether a use waits as a step behind others, and has not begun.</summary>
    [NoAllocation]
    public bool IsWaitingStep(EntityId use) => Store.Has(use, _schema.Step) && Store.Has(use, _schema.NeverAwake);

    private bool IsOrderOfPlayer(EntityId use) => AttachedBy(use) == default && !ComesBetween(use);

    private bool HasOrderOfPlayer(List<EntityId> line)
    {
        foreach (EntityId use in line)
        {
            if (!_ending.Contains(use) && !IsOver(use) && IsOrderOfPlayer(use))
            {
                return true;
            }
        }
        return false;
    }

    private int CountSteps(List<EntityId> line, EntityId beside)
    {
        int count = 0;
        foreach (EntityId use in line)
        {
            count += use != beside && IsOrderOfPlayer(use) ? 1 : 0;
        }
        return count;
    }

    // Made when a player adds one too many.
    [IgnoreAllocation]
    private static Refusal TooManySteps(int most) => new("no more than {Number} orders can follow each other") { Kind = new("ore:too-many-steps"), Number = most };

    // Before the next one wakes, which only asks to.
    private void EndStepsAfter(EntityId failed, EndReason reason, Refusal? why)
    {
        bool isTakenOut = reason == EndReason.Cancelled && Store.Has(failed, _schema.NeverAwake);
        AttachedRule attached = Store.Get(failed, _schema.Rule);
        if (reason is not (EndReason.Failed or EndReason.Cancelled) || isTakenOut || (reason == EndReason.Failed && _schema.WhenAStepFails == FailedStep.IsLeftOut)
            || attached.Declaration.GetStack(attached.Parameters) is not { IsLine: true } stack || !IsOrderOfPlayer(failed))
        {
            return;
        }
        List<EntityId> line = RentList();
        FindStack(OwnerOf(failed), stack, line);
        line.RemoveAll(_isNoWaitingStep ??= use => !IsWaitingStep(use));
        if (line.Count > 0 && !(reason == EndReason.Failed && HasLostTarget(failed, attached, why)))
        {
            foreach (EntityId step in line)
            {
                if (Exists(step))
                {
                    EndRule(step, EndReason.Cancelled, reason == EndReason.Failed ? StepBeforeFailed : null);
                }
            }
        }
        ReturnList(line);
    }

    private bool HasLostTarget(EntityId failed, in AttachedRule attached, Refusal? why)
    {
        if (why?.Kind == Refusal.Gone.Kind)
        {
            return true;
        }
        try
        {
            return attached.Declaration.HasLostTarget(attached.Parameters, OwnerOf(failed), View);
        }
        catch (Exception error)
        {
            Report(attached.Declaration.Name, failed, error);
            return false;
        }
    }

    // Why a use cannot begin, or null.
    private Refusal? CheckStart(in Attach attach, bool isAhead = false)
    {
        RuleDeclaration declaration = _schema.RuleOf(attach.Parameters);
        return IsLine(attach.Parameters) && (ReasonsFor(attach) & SleepReasons.OwnerDead) != SleepReasons.None
            ? OwnerHasDied
            : isAhead ? declaration.CheckAhead(attach.Parameters, attach.Owner, View)
            : declaration.Check(attach.Parameters, attach.Owner, View);
    }

    // Why one that waited in a line cannot begin now that its turn has come, or null. Whoever could refuse it is asked again.
    public Refusal? CheckTurn(EntityId use)
    {
        AttachedRule attached = Store.Get(use, _schema.Rule);
        if (!IsLine(attached.Parameters))
        {
            return null;
        }
        if (FindLostClaim(use) is { } lost)
        {
            return new Refusal("the claim '{Subject}' cannot be had any more") { Kind = new("ore:claim-lost"), Subject = lost.Kind };
        }
        _hasItsTurn = use;
        Questions.Begin();
        try
        {
            Attach again = AttachAgain(use, attached.Parameters);
            RequestsOf(_schema.Attach).Describe(_atTurn, again);
            return CheckStart(again) ?? Questions.AskToRefuse(_atTurn, again);
        }
        catch (Exception error)
        {
            ReportFailure(attached.Declaration.Name, use, error);
            if (ThrowsOnError)
            {
                throw;
            }
            return Refusal.Failed;
        }
        finally
        {
            Questions.Drop();
            _hasItsTurn = default;
        }
    }

    private LostClaim? FindLostClaim(EntityId use)
    {
        // The order of the storage is not the same after a load.
        List<EntityId> claims = ListSources(use, _schema.ClaimOf);
        LostClaim? found = null;
        foreach (EntityId claim in claims)
        {
            if (Store.TryGet(claim, _schema.LostClaim, out LostClaim lost))
            {
                found = lost;
                break;
            }
        }
        ReturnList(claims);
        return found;
    }

    // What was asked for when it came into the line. It interrupts nothing any more.
    private Attach AttachAgain(EntityId use, RuleParameters parameters)
    {
        List<EntityId> bonds = [];
        List<EntityId> sources = ListSources(use, _schema.BondOf);
        foreach (EntityId bond in sources)
        {
            if (Store.TryGetTarget(bond, _schema.BoundTo, out EntityId target))
            {
                bonds.Add(target);
            }
        }
        ReturnList(sources);
        EntityId owner = OwnerOf(use);
        Store.TryGetTarget(use, _schema.WhileInside, out EntityId volume);
        return new Attach(owner, parameters)
        {
            WhileInside = volume,
            Source = SourceOf(use),
            Ability = Store.TryGet(use, _schema.Ability, out DefinitionId ability) ? ability : default,
            IsLasting = Store.Has(use, _schema.Lasting),
            BoundTo = bonds,
            Lasts = Store.Has(use, _schema.WhileAwake) ? Lasts.WhileAwake
                : Store.Has(use, _schema.EndsWith) ? Lasts.WithRule
                : Lasts.ByItself,
            Placing = Placing.AtEnd,
            Claims = DeclaredClaims(parameters, owner, IsOfStep(use)),
            Use = use,
        };
    }
}

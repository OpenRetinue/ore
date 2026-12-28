// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Ends actions for the orders that interrupt them, and tells an order later of what it has missed.</content>
internal sealed partial class RuleRunner
{
    private static readonly Refusal AskerAsleep = new("the rule that asks for it sleeps or has ended") { Kind = new("ore:asker-ended") };

    public bool IsAction(RuleParameters parameters) => _schema.RuleOf(parameters).Action is not null;

    // An order may have been replaced or put aside after it asked for an action.
    private Refusal? CheckThatItHasItsTurn(in Attach attach) =>
        attach.Asker != default && !attach.IsOfNewEntity && IsAction(attach.Parameters) && !IsAwake(attach.Asker)
            ? AskerAsleep
            : null;

    private void FindInterrupted(StackPlan plan)
    {
        foreach (EntityId use in OwnerRules.Of(plan.Attach.Owner) ?? _none)
        {
            if (!Exists(use) || _ending.Contains(use) || IsOver(use))
            {
                continue;
            }
            AttachedRule attached = Store.Get(use, _schema.Rule);
            if (attached.Declaration.Action is { } action
                && (!IsAwake(use) || action.EndsFor(new PresentRule(this, use, attached.Parameters), plan.Attach)))
            {
                plan.Interrupt(use);
            }
        }
    }

    private void EndInterrupted(IReadOnlyList<EntityId> uses)
    {
        for (int index = 0; index < uses.Count; index++)
        {
            EntityId use = uses[index];
            if (Exists(use))
            {
                EndRule(use, EndReason.Cancelled);
            }
        }
    }

    private void AskToEndActionsOf(EntityId order)
    {
        foreach (EntityId use in OwnerRules.Of(OwnerOf(order)) ?? _none)
        {
            if (Exists(use) && IsAction(ParametersOf(use)) && AttachedBy(use) == order)
            {
                Ask(new RuleRequest(RuleRequestKind.RemoveStarted, use, order) { Reason = EndReason.Cancelled });
            }
        }
    }

    private void TellAsker(EntityId asker, in StartedRuleEnded happened)
    {
        bool isThere = Store.Exists(asker);
        Events.Note(OwnerOf(isThere ? asker : happened.Rule), isThere ? asker : default, happened);
        if (!Exists(asker) || (!Store.Has(asker, _schema.Asleep) && !_waking.ContainsKey(asker)))
        {
            Call(asker, new EventCall<StartedRuleEnded>(happened));
        }
        else if (Store.Get(asker, _schema.Rule).Declaration.Rule is IReactTo<StartedRuleEnded>)
        {
            MissedEnd missed = new(
                new WeakId(happened.Rule), happened.Reason, happened.Why?.Reason, happened.Why is { } why && why.Kind != default ? why.Kind : null, happened.Why?.Condition?.Name, happened.HadBegun);
            Store.Add(asker, _schema.MissedEnds, missed);
        }
    }

    public void AskToTellDone(EntityId use) => Ask(new RuleRequest(RuleRequestKind.TellDone, use, use));

    public void AskToLetGo(EntityId use, EntityId asker)
    {
        ThrowIfNoRule(use);
        Ask(new RuleRequest(RuleRequestKind.LetGo, use, asker));
    }

    private void LandLetGo(EntityId use, EntityId asker)
    {
        if (AttachedBy(use) == asker)
        {
            LetGo(asker, use);
        }
    }

    private bool IsStillOf(EntityId started, EntityId starter) =>
        (Store.TryGetTarget(started, _schema.EndsWith, out EntityId with) && with == starter) || AttachedBy(started) == starter;

    private void LetGo(EntityId asker, EntityId use)
    {
        _attachedBy.Remove(asker, use);
        Store.Clear(use, _schema.AttachedBy);
        Store.Clear(use, _schema.EndsWith);
        Store.Clear(use, _schema.WhileAwake);
        NoteChangeOfRule(use);
    }

    private void LandDone(EntityId use)
    {
        EntityId asker = AttachedBy(use);
        if (!Exists(asker) || Store.Get(asker, _schema.Rule).Declaration.Rule is not IReactTo<StartedRuleDone>)
        {
            return;
        }
        LetGo(asker, use);
        StartedRuleDone happened = new(use);
        Events.Note(OwnerOf(asker), asker, happened);
        if (!Store.Has(asker, _schema.Asleep) && !_waking.ContainsKey(asker))
        {
            Call(asker, new EventCall<StartedRuleDone>(happened));
        }
        else
        {
            Store.Add(asker, _schema.MissedEnds, new MissedEnd(new WeakId(use), default, null, null, null, HadBegun: true, IsDone: true));
        }
    }

    private bool HasMissedEnds(EntityId use)
    {
        foreach (ListEntry<MissedEnd> _ in Store.Entries(use, _schema.MissedEnds))
        {
            return true;
        }
        return false;
    }

    private void TellMissedEnds(EntityId use)
    {
        if (!HasMissedEnds(use))
        {
            return;
        }
        List<MissedEnd> missed = [];
        foreach (ListEntry<MissedEnd> entry in Store.Entries(use, _schema.MissedEnds))
        {
            missed.Add(entry.Value);
        }
        Store.Clear(use, _schema.MissedEnds);
        foreach (MissedEnd end in missed)
        {
            if (end.IsDone)
            {
                Call(use, new EventCall<StartedRuleDone>(new(end.Rule.Target)));
                continue;
            }
            Refusal? why = end.Why is null
                ? null
                : new Refusal(end.Why) { Kind = end.Kind ?? default, Condition = Array.Find(_schema.Claims, kind => kind.Name == end.Condition) };
            Call(use, new EventCall<StartedRuleEnded>(new(end.Rule.Target, end.Reason, why, end.HadBegun)));
        }
    }
}

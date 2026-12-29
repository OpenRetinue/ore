// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Says what a hold does to each rule of whoever is held.</content>
internal sealed partial class RuleRunner
{
    private bool IsOrder(RuleParameters parameters) => IsLine(parameters) && !IsAction(parameters);

    // Whoever wears the owner, if the owner is an item in use. A hold on that one counts as one on the item.
    private bool ActsForAnother(in Attach attach, out EntityId wearer)
    {
        wearer = ActsFor(attach.Owner, IsOfStep(attach));
        return wearer != attach.Owner;
    }

    private bool ActsForAnother(EntityId use, out EntityId wearer)
    {
        wearer = ActsForOf(use);
        return wearer != OwnerOf(use);
    }

    /// <summary>Why an order or an action cannot begin for somebody who is held, or null.</summary>
    public Refusal? CheckHolds(in Attach attach) =>
        CheckHolds(attach, attach.Owner) ?? (ActsForAnother(attach, out EntityId wearer) ? CheckHolds(attach, wearer) : null);

    private Refusal? CheckHolds(in Attach attach, EntityId held)
    {
        bool isOrder = IsOrder(attach.Parameters);
        if (!isOrder && !IsAction(attach.Parameters))
        {
            return null;
        }
        foreach (ClaimKind kind in _schema.HoldingClaims)
        {
            bool mayWait = attach.IsOfNewEntity || kind.Options.NewOrders == NewOrdersWhileHeld.TakenForLater;
            foreach (HeldClaim hold in IndexOf(kind).Of(held))
            {
                if (!(isOrder && mayWait) && !IsFreeOf(attach, kind, hold))
                {
                    return DeclarationNameOf(hold.Rule) is { } name
                        ? new Refusal("'{Subject}' holds its owner with '{Condition}'") { Kind = new("ore:held"), Subject = name, Condition = kind }
                        : new Refusal("the game holds its owner with '{Condition}'") { Kind = new("ore:held"), Condition = kind };
                }
            }
        }
        return null;
    }

    // Whether a hold makes a rule sleep that is there or arrives.
    private bool SleepsWhileHeld(in Attach attach)
    {
        RuleDeclaration declaration = _schema.RuleOf(attach.Parameters);
        if (declaration.Action is not null || (!IsOrder(attach.Parameters) && !declaration.SleepsWhileHeld(attach.Parameters)))
        {
            return false;
        }
        return IsHeldBack(attach, attach.Owner) || (ActsForAnother(attach, out EntityId wearer) && IsHeldBack(attach, wearer));
    }

    private bool IsHeldBack(in Attach attach, EntityId held)
    {
        foreach (ClaimKind kind in _schema.HoldingClaims)
        {
            foreach (HeldClaim hold in IndexOf(kind).Of(held))
            {
                if (!IsFreeOf(attach, kind, hold))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private bool EndsWhileHeld(EntityId use)
    {
        EntityId owner = OwnerOf(use);
        return EndsWhileHeld(use, owner) || (ActsForAnother(use, out EntityId wearer) && EndsWhileHeld(use, wearer));
    }

    private bool EndsWhileHeld(EntityId use, EntityId held)
    {
        RuleParameters parameters = ParametersOf(use);
        bool isOrder = IsOrder(parameters);
        if (!IsHeld(held) || (!isOrder && !IsAction(parameters)))
        {
            return false;
        }
        Attach attach = AsAttach(use);
        bool isStep = IsWaitingStep(use);
        foreach (ClaimKind kind in _schema.HoldingClaims)
        {
            bool ends = kind.Options.Orders == OrdersWhileHeld.Ended || (isStep && kind.Options.EndsSteps);
            foreach (HeldClaim hold in IndexOf(kind).Of(held))
            {
                bool mayStay = isOrder && (!ends || Store.Get(use, _schema.Order) > hold.Order);
                if (!mayStay && !IsFreeOf(attach, kind, hold))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private Attach AsAttach(EntityId use) => new(OwnerOf(use), ParametersOf(use)) { Source = SourceOf(use), Use = use };

    // Whether a hold leaves a rule alone: it belongs to the hold, may go on by itself, or was started by one that does.
    private bool IsFreeOf(in Attach attach, ClaimKind kind, in HeldClaim hold)
    {
        bool isThere = attach.Use != default && Store.Has(attach.Use, _schema.Rule);
        if (!isThere && MayGoOn(attach, isThere, kind, hold))
        {
            return true;
        }
        EntityId top = TopOf(hold.Rule);
        for (EntityId use = isThere ? attach.Use : AskerOf(attach); use != default; use = StarterOf(use))
        {
            // What a starter may do itself counts only if it is held too. One that has ended was marked as it did.
            if (use == top
                || IsMarkedFree(use, hold.Rule)
                || (Exists(use) && ActsForOf(use) == ActsFor(attach.Owner, IsOfStep(attach)) && MayGoOn(AsAttach(use), true, kind, hold)))
            {
                return true;
            }
        }
        return false;
    }

    private bool MayGoOn(in Attach attach, bool isThere, ClaimKind kind, in HeldClaim hold)
    {
        if (!IsOrder(attach.Parameters) && !IsAction(attach.Parameters))
        {
            return false;
        }
        bool wasThereBefore = isThere && Store.Get(attach.Use, _schema.Order) < hold.Order;
        return (wasThereBefore ? kind.Options.Orders == OrdersWhileHeld.GoingOn : kind.Options.NewOrders == NewOrdersWhileHeld.Taken)
            || MayPass(kind, kind.Options.MayPass, attach)
            || (!wasThereBefore && MayPass(kind, kind.Options.MayPassIfNew, attach));
    }

    // Nobody passes whom the function of the game fails for.
    private bool MayPass(ClaimKind kind, HoldExemption? exemption, in Attach attach)
    {
        try
        {
            return exemption?.Invoke(attach, View) == true;
        }
        catch (Exception error)
        {
            Report(kind.Name, default, error);
            return false;
        }
    }

    // The highest rule that a hold is a part of. Whoever gave an order is not a part of what comes of it.
    private EntityId TopOf(EntityId holder)
    {
        EntityId top = holder;
        while (!IsOrder(ParametersOf(top)) && StarterOf(top) is var starter && starter != default && IsPartOf(top, starter))
        {
            top = starter;
        }
        return top;
    }

    private bool IsPartOf(EntityId use, EntityId starter) =>
        (Store.TryGetTarget(use, _schema.EndsWith, out EntityId with) && with == starter)
            || (IsAction(ParametersOf(use)) && IsOrder(ParametersOf(starter)) && AttachedBy(use) == starter);

    private EntityId StarterOf(EntityId use) => Store.TryGetTarget(use, _schema.StartedBy, out EntityId starter) ? starter : default;

    // What an entity is created with was not started by whoever created it.
    private EntityId AskerOf(in Attach attach) => attach.IsOfNewEntity || !Store.Exists(attach.Asker) ? default : attach.Asker;

    // One that has ended meanwhile passes on what it was free of, as to whatever it had started before.
    private void LinkToStarter(in Attach attach)
    {
        EntityId starter = AskerOf(attach);
        while (starter != default && !Exists(starter))
        {
            PassOnMarks(starter, attach.Use);
            starter = StarterOf(starter);
        }
        if (starter != default)
        {
            Store.Link(attach.Use, _schema.StartedBy, starter);
        }
    }

    private bool IsMarkedFree(EntityId use, EntityId holder)
    {
        foreach (ListEntry<WeakId> entry in Store.Entries(use, _schema.FreeOf))
        {
            if (entry.Value.Target == holder)
            {
                return true;
            }
        }
        return false;
    }

    private void MarkFree(EntityId use)
    {
        EntityId owner = OwnerOf(use);
        MarkFree(use, owner);
        if (ActsForAnother(use, out EntityId wearer))
        {
            MarkFree(use, wearer);
        }
    }

    private void MarkFree(EntityId use, EntityId held)
    {
        Attach attach = AsAttach(use);
        foreach (ClaimKind kind in _schema.HoldingClaims)
        {
            foreach (HeldClaim hold in IndexOf(kind).Of(held))
            {
                if (hold.Rule != use && !IsMarkedFree(use, hold.Rule) && IsFreeOf(attach, kind, hold))
                {
                    Store.Add(use, _schema.FreeOf, new WeakId(hold.Rule));
                }
            }
        }
    }

    private void PassOnMarks(EntityId from, EntityId to)
    {
        foreach (ListEntry<WeakId> mark in Store.Entries(from, _schema.FreeOf))
        {
            if (!IsMarkedFree(to, mark.Value.Target))
            {
                Store.Add(to, _schema.FreeOf, mark.Value);
            }
        }
    }

    // What a rule started that ends counts as started by whoever started that one, and stays free of what it was free of.
    private void PassOnStarted(EntityId use)
    {
        EntityId starter = StarterOf(use);
        List<EntityId> started = ListSources(use, _schema.StartedBy);
        foreach (EntityId next in started)
        {
            PassOnMarks(use, next);
            MarkFree(next);
            if (starter == default)
            {
                Store.Clear(next, _schema.StartedBy);
            }
            else
            {
                Store.Link(next, _schema.StartedBy, starter);
            }
        }
        ReturnList(started);
    }
}

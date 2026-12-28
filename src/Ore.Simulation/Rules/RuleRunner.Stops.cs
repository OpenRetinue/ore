// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Stops rules that name a condition of their owner.</content>
internal sealed partial class RuleRunner
{
    // Which condition of its owner does not let a rule be awake, or null. Whoever gives way to it does not count.
    private Refusal? FindStop(in Attach attach)
    {
        IEnumerable<ClaimKind> kinds = _schema.RuleOf(attach.Parameters).GetStoppedBy(attach.Parameters);
        if (kinds is IReadOnlyList<ClaimKind> list)
        {
            for (int index = 0; index < list.Count; index++)
            {
                if (FindStop(attach, list[index]) is { } stop)
                {
                    return stop;
                }
            }
            return null;
        }
        foreach (ClaimKind kind in kinds)
        {
            if (FindStop(attach, kind) is { } stop)
            {
                return stop;
            }
        }
        return null;
    }

    private Refusal? FindStop(in Attach attach, ClaimKind kind)
    {
        foreach (HeldClaim held in IndexOf(kind).Of(attach.Owner))
        {
            if (!GivesWay(held.Rule, attach.Use) && !IsFreeOf(attach, kind, held))
            {
                return new Refusal("its owner is '{Condition}'") { Kind = new("ore:stopped"), Condition = kind };
            }
        }
        return null;
    }

    private static bool Names(IEnumerable<ClaimKind> kinds, ClaimKind kind)
    {
        if (kinds is not IReadOnlyList<ClaimKind> list)
        {
            return kinds.Contains(kind);
        }
        for (int index = 0; index < list.Count; index++)
        {
            if (list[index] == kind)
            {
                return true;
            }
        }
        return false;
    }

    // Nothing stops a use whose rule fails to say what does.
    private Refusal? FindStop(EntityId use)
    {
        try
        {
            return FindStop(AsAttach(use));
        }
        catch (Exception error)
        {
            Report(NameOf(use), use, error);
            return null;
        }
    }

    private bool StopsAny(ClaimKind kind, EntityId owner)
    {
        foreach (EntityId use in OwnerRules.Of(owner) ?? _none)
        {
            try
            {
                if (IsAwake(use) && Names(_schema.RuleOf(ParametersOf(use)).GetStoppedBy(ParametersOf(use)), kind))
                {
                    return true;
                }
            }
            catch (Exception error)
            {
                Report(NameOf(use), use, error);
            }
        }
        return false;
    }
}

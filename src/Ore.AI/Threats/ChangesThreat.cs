// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Threats;

/// <summary>What the command <c>change_threat</c> attaches. It changes the threat at once and ends.</summary>
/// <param name="Observer">Who feels the threat, or the default for everybody who knows <paramref name="Other"/>.</param>
/// <param name="Other">Whose threat it is, or the default for everybody whom the observer knows.</param>
/// <param name="Factor">What it is multiplied by, before something is added.</param>
/// <param name="Added">What is added.</param>
/// <param name="ShareOfGreatest">To which share of the greatest other threat it rises at least, in place of the other two, or null.</param>
internal sealed record ChangesThreat(EntityId Observer, EntityId Other, double Factor, double Added, double? ShareOfGreatest) : RuleParameters
{
    private const string Who = "who";
    private const string Of = "of";
    private const string FactorName = "factor";
    private const string AddName = "add";
    private const string ShareName = "shareOfGreatest";

    public static void AddCommand(GameCommands commands) => commands.Add(
        "change_threat",
        [
            CommandParameter.Somebody(Who).AsOptional(), CommandParameter.Somebody(Of).AsOptional(), CommandParameter.Formula(FactorName, 0).AsOptional(),
            CommandParameter.Formula(AddName).AsOptional(), CommandParameter.Formula(ShareName, 0).AsOptional(),
        ],
        static call =>
        {
            EntityId observer = call.Has(Who) ? call[Who] : default;
            EntityId other = call.Has(Of) ? call[Of] : default;
            return new Attach(observer == default ? other : observer, new ChangesThreat(
                observer,
                other,
                call.Has(FactorName) ? call.GetNumber(FactorName) : 1,
                call.Has(AddName) ? call.GetNumber(AddName) : 0,
                call.Has(ShareName) ? call.GetNumber(ShareName) : null));
        },
        waits: false,
        findFault: FindFault);

    private static string? FindFault(IReadOnlyDictionary<string, object> given)
    {
        bool changes = given.ContainsKey(FactorName) || given.ContainsKey(AddName);
        return !given.ContainsKey(Who) && !given.ContainsKey(Of) ? $"'change_threat' needs '{Who}', '{Of}' or both."
            : changes == given.ContainsKey(ShareName) ? $"'change_threat' needs '{FactorName}', '{AddName}' or both, or else '{ShareName}' alone."
            : !changes && !given.ContainsKey(Of) ? $"'{ShareName}' needs '{Of}'."
            : null;
    }
}

internal sealed class ChangesThreatRule(Awareness awareness) : Rule<ChangesThreat>, IReactTo<Attached>
{
    private readonly Awareness _awareness = awareness;

    protected override SleepReasons GetStaysAwakeWhile(ChangesThreat parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    public void React(RuleContext rule, in Attached happened)
    {
        ChangesThreat change = Parameters(rule);
        using RentedList<EntityId> observers = new();
        if (change.Observer == default)
        {
            _awareness.FindObservers(rule.World, change.Other, observers.List);
        }
        else
        {
            observers.List.Add(change.Observer);
        }
        foreach (EntityId observer in observers.List)
        {
            if (observer == change.Other)
            {
                continue;
            }
            if (change.ShareOfGreatest is { } share)
            {
                _awareness.RaiseThreat(rule, observer, change.Other, share);
            }
            else
            {
                _awareness.ChangeThreat(rule, observer, change.Other, change.Factor, change.Added);
            }
        }
        rule.End();
    }
}

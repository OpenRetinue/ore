// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Narrative.Triggers;

/// <summary>What the world tells of, and what a trigger can wait for.</summary>
internal enum Happening
{
    Entered,
    Left,

    /// <summary>Somebody is inside as the trigger begins or is turned on. The trigger finds them itself.</summary>
    FoundInside,

    /// <summary>A volume came, was removed, or was turned off or on.</summary>
    Switched,
    Died,
    Harmed,

    /// <summary>A blow has hit, which can take life too.</summary>
    Struck,
    Signal,
    Refused,
    Spawned,
    SpawnedDied,
    Cleared,
    TalkEnded,
    Taken,

    /// <summary>It is an hour, by the name of <see cref="TriggerIndex.FindHour"/>.</summary>
    Hour,

    /// <summary>A trigger has fired, which is a signal for others.</summary>
    Fired,
}

/// <summary>The triggers of a game by what they wait for. Each list has the order of their ids, which is that in which they hear of one thing.</summary>
internal sealed class TriggerIndex
{
    private static readonly TriggerPlan[] None = [];

    private readonly Dictionary<DefinitionId, TriggerPlan> _byId;
    private readonly Dictionary<(Happening What, DefinitionId Name), TriggerPlan[]> _waiting;
    private readonly Dictionary<string, TriggerPlan[]> _byFact;
    private readonly Dictionary<float, DefinitionId> _hours;

    public TriggerIndex(TriggerPlan[] plans)
    {
        All = plans;
        _byId = plans.ToDictionary(static plan => plan.Trigger.Id);
        _waiting = plans.SelectMany(static plan => WaitsFor(plan).Distinct().Select(what => (What: what, Plan: plan)))
            .GroupBy(static one => one.What, static one => one.Plan)
            .ToDictionary(static group => group.Key, static group => group.ToArray());
        _byFact = plans.SelectMany(static plan => plan.Facts.Select(fact => (Fact: fact, Plan: plan)))
            .GroupBy(static one => one.Fact, static one => one.Plan, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.ToArray(), StringComparer.Ordinal);
        _hours = plans.SelectMany(static plan => plan.Trigger.On).Select(static cause => cause.Hour).OfType<float>().Distinct().ToDictionary(static hour => hour, TriggerCause.NameOfHour);
        AskingForQuests = [.. plans.Where(static plan => plan.AsksForQuests)];
        MayNeedLooks = [.. plans.Where(static plan => plan.AsksForWhatIsNotTold || plan.AsksWhoIsInside)];
    }

    public TriggerPlan[] All { get; }

    public TriggerPlan[] AskingForQuests { get; }

    /// <summary>Those for which something counts that nobody tells of.</summary>
    public TriggerPlan[] MayNeedLooks { get; }

    [NoAllocation]
    public TriggerPlan? Get(DefinitionId id) => _byId.TryGetValue(id, out TriggerPlan? found) ? found : null;

    [NoAllocation]
    public TriggerPlan[] FindWaiting(Happening what, DefinitionId name) => _waiting.TryGetValue((what, name), out TriggerPlan[]? found) ? found : None;

    [NoAllocation]
    public TriggerPlan[] FindReading(string fact) => _byFact.TryGetValue(fact, out TriggerPlan[]? found) ? found : None;

    /// <summary>The name of an hour that some trigger waits for, or the default.</summary>
    [NoAllocation]
    public DefinitionId FindHour(float hour) => _hours.GetValueOrDefault(hour);

    private static IEnumerable<(Happening What, DefinitionId Name)> WaitsFor(TriggerPlan plan)
    {
        // It can fire again only once it has done everything.
        yield return (Happening.Fired, plan.Trigger.Id);
        foreach (TriggerCause cause in plan.Trigger.On)
        {
            foreach (Happening what in Enum.GetValues<Happening>())
            {
                if (cause.NameOf(what) is { } name)
                {
                    yield return (what, name);
                }
            }
            foreach (DefinitionId volume in (cause.Inside ?? cause.Empty ?? []).Select(static volume => volume.Id))
            {
                yield return (Happening.Entered, volume);
                yield return (Happening.Left, volume);
                yield return (Happening.Switched, volume);
            }
            // A blow that takes life is told as one that has hit.
            if (cause.Harmed is { } harmed)
            {
                yield return (Happening.Struck, harmed.Id);
            }
            if (cause.Signal is { } signal)
            {
                yield return (Happening.Fired, signal);
            }
        }
    }
}

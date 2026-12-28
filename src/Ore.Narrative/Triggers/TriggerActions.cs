// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Triggers;

/// <summary>What one trigger does, and what is said when some of it cannot be done.</summary>
internal sealed class TriggerActions(TriggerDefinition trigger, IReadOnlyList<PlannedAction> actions, FactNames names) : IActionGiver
{
    private Action<RuleContext, Refusal>? _reports;

    public IReadOnlyList<PlannedAction> All { get; } = actions;

    /// <summary>Whether the trigger is as new after the load of a save at a waypoint, so that it does them once more.</summary>
    public bool ResetsOnLoad => trigger.ResetsOnLoad;

    /// <summary>What to do when something was refused, made once.</summary>
    public Action<RuleContext, Refusal> Reports => _reports ??= Report;

    /// <summary>Does one of them, if a save does not ask for more than there are.</summary>
    // Made when an action starts, not at each step. A command may keep the scope for its callbacks, so it is not given back to the pool.
    [IgnoreAllocation]
    public void Start(RuleContext rule, int action, in TriggerPeople people)
    {
        if (action >= All.Count)
        {
            return;
        }
        WorldView world = rule.World;
        FactScope scope = people.Make(names, world);
        try
        {
            All[action].Start(rule, scope, people.Activator, this);
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"The trigger '{trigger.Id}' failed at the action with the index {action}.", error);
        }
    }

    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct => request.IfRefused(Reports);

    public void FollowRule(RuleContext rule, in Attach attach) => rule.Attach(attach, out _).IfRefused(Reports);

    // Made when something that a trigger does is refused.
    [IgnoreAllocation]
    public void Report(RuleContext rule, Refusal why)
    {
        string message = $"Something that the trigger '{trigger.Id}' does was refused: {why.Reason}.";
        if (why.IsMistake)
        {
            rule.ReportError(message);
        }
        else if (why.Kind == LevelScenes.NoActivatorKind)
        {
            rule.Warn(message);
        }
        else
        {
            rule.Inform(message);
        }
    }
}

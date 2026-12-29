// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

/// <summary>Does what is true after a scene, all in one step. The last call of the scene attaches it, so this happens once at every end.</summary>
[NoAllocation]
internal sealed class EndSceneRule(LevelScenes scenes) : Rule<EndScene>, IReactTo<Attached>, IReactTo<DoAfterwards>
{
    private readonly LevelScenes _scenes = scenes;
    private readonly ReportingGiver _giver = new((rule, why) => Report(rule, why, scenes));
    private readonly ReportingGiver _quietGiver = new(static (_, _) => { });

    protected override Lifetime? GetLifetime(EndScene parameters) => Lifetime.UntilRemoved;

    public void React(RuleContext rule, in Attached happened)
    {
        EndScene end = Parameters(rule);
        if (_scenes.GetPlan(end.Scene) is { } plan)
        {
            for (int index = 0; index < plan.LastMovements.Count && end.Held.Count > 0; index++)
            {
                rule.Request(_scenes.TellAfterwards, new DoAfterwards(rule.Owner, rule.Id, index, IsMovement: true));
            }
            // Before it counts, since whatever waits for that must not find the actors.
            if (end.Stage is { } its && rule.World.TryResolve(its, out EntityId stage))
            {
                rule.Request(_scenes.TellStageCloses, new StageCloses(rule.Owner, stage));
            }
            if (end.How != SceneEnd.BrokenOff || plan.Scene.CountsIfBrokenOff)
            {
                rule.Request(_scenes.Counts, new CountScene(rule.Owner, end.Scene));
            }
            // Each is done in a call of its own, since it may read what the one before has changed.
            for (int index = 0; index < plan.Afterwards.Count; index++)
            {
                rule.Request(_scenes.TellAfterwards, new DoAfterwards(rule.Owner, rule.Id, index));
            }
        }
        rule.Request(_scenes.TellEnded, new SceneEnded(rule.Owner, end.Scene, end.How, end.Activator, WhyOf(end)))
            .Then(static (rule, _) => rule.End())
            .IfRefused(static (rule, _) => rule.End());
    }

    // Made when a scene is broken off.
    [IgnoreAllocation]
    private static Refusal? WhyOf(EndScene end) => end.Why is { } why ? new Refusal(why) { Kind = new("ore:ended") } : null;

    // A scene does what it does afterwards once, when it ends, with a scope of its own and the people that it had. A command may keep the scope for its callbacks, so it is not rented.
    [IgnoreAllocation]
    public void React(RuleContext rule, in DoAfterwards happened)
    {
        EndScene end = Parameters(rule);
        if (happened.Rule != rule.Id || _scenes.GetPlan(end.Scene) is not { } plan)
        {
            return;
        }
        if (happened.IsMovement)
        {
            foreach (PlannedAction put in ScenePlan.PutAfter(plan.LastMovements[happened.Index], end.Held, end.Places))
            {
                put.Start(rule, new FactScope(_scenes.Names, rule.World, FindRoles(rule.World, end)) { Origin = end.Origin }, end.Activator, _giver);
            }
            return;
        }
        if (plan.Scene.Afterwards[happened.Index].After?.Contains(end.How) == false)
        {
            return;
        }
        WorldView world = rule.World;
        PlannedAction action = plan.Afterwards[happened.Index];
        FactScope scope = new(_scenes.Names, world, FindRoles(world, end)) { Origin = end.Origin };
        bool isForAbsent = action.Command is { } command
            ? command.Names.Except(command.Several).Any(IsAbsent) || (command.Several.Count > 0 && command.Several.All(IsAbsent))
            : plan.Scene.Afterwards[happened.Index] is { Attach: not null, To: { } to } && IsAbsent(to);
        if (isForAbsent && action.Command?.Actors.Count > 0)
        {
            return;
        }
        if (action.Command is { Actors.Count: > 0, Several: { Count: > 0 } several } && several.Any(IsAbsent))
        {
            action = action.Without(IsAbsent);
        }
        if (_scenes.AddAbsent(world, plan, end, action, scope) is { } wider)
        {
            if (!action.Applies(scope))
            {
                return;
            }
            scope = wider;
        }
        action.Start(rule, scope, end.Activator, isForAbsent ? _quietGiver : _giver);

        bool IsAbsent(string role) => _scenes.IsAbsent(world, plan, end, role);
    }

    // Made for each thing that is done once a scene has ended.
    [IgnoreAllocation]
    private (string, EntityId)[] FindRoles(WorldView world, EndScene end) =>
        [.. end.Cast.Where(one => _scenes.Names.Roles.Contains(one.Role) && world.Exists(one.Who)).Select(static one => (one.Role, one.Who))];

    // Made when something that a scene does afterwards is refused.
    [IgnoreAllocation]
    private static void Report(RuleContext rule, Refusal why, LevelScenes scenes)
    {
        EndScene end = Parameters(rule);
        if (why.Subject is string role && scenes.GetPlan(end.Scene) is { } plan && scenes.IsAbsent(rule.World, plan, end, role))
        {
            return;
        }
        rule.Warn($"Something that the scene '{end.Scene}' does afterwards was refused: {why.Reason}.");
    }
}

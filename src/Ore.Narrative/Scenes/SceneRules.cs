// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Narrative.Triggers;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>The setup call of scenes for a game.</summary>
public static class SceneRules
{
    private const string Speaker = "speaker";
    private const string Origin = "origin";
    private const string Facing = "facing";

    /// <summary>Adds scenes, the commands <c>play {scene}</c> and <c>stop_scene {scene}</c>, and for conditions <c>has_played(gate_opens)</c>.</summary>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static LevelScenes AddScenes(this GameSetup setup, SceneOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(options);
        RuleSchemaBuilder rules = setup.Rules;
        setup.Facts.AddRole(LevelTriggers.Activator);
        foreach (string role in options.Roles.Keys)
        {
            setup.Facts.AddRole(role);
        }
        setup.AddLastStep(() => (options.StartedBy ?? []).Where(role => !setup.Facts.Roles.Contains(role)).Select(role => new ContentProblem
        {
            Path = options.Folder,
            Code = ContentErrors.Invalid,
            Message = $"'{role}' in 'StartedBy' is not a role that the game has added.",
        }));
        DefinitionCatalog<Shot> shots = setup.Content.AddDefinitions<Shot>(options.ShotFolder, optional: true, check: FindFaultsOfShot);
        DefinitionCatalog<Lighting> lights = setup.Content.AddDefinitions<Lighting>(options.LightFolder, optional: true, check: Lighting.FindFaults);
        setup.Content.AddDefinitions<TimelineDefinition>(options.TimelineFolder, optional: true, check: timeline => TimelineChecks.Check(timeline, setup.Commands));
        SceneChecks checks = new(setup.Facts, setup.Commands, options, shots, lights);
        DefinitionCatalog<SceneDefinition> definitions = setup.Content.AddDefinitions<SceneDefinition>(options.Folder, check: checks.Check);
        ConditionKind holds = rules.AddClaim(
            "narrative:in-scene", new ClaimOptions { IsExclusive = true, HoldsTarget = true, Orders = OrdersWhileHeld.Ended });
        ConditionKind camera = rules.AddClaim("narrative:camera", new ClaimOptions { IsExclusive = true });
        LevelScenes scenes = new(
            definitions, shots, lights, options, setup, checks.PlanOf, holds, camera,
            rules.States.AddList("narrative:scene-counts", 1, SceneForms.Default.SceneCount, isLasting: true),
            rules.States.AddList("narrative:stage-entries", 1, SceneForms.Default.StageEntry),
            rules.States.AddList("narrative:shown-steps", 1, SceneForms.Default.ShownStep),
            rules.States.AddList("narrative:scene-gifts", 1, SceneForms.Default.SceneGift));
        setup.AddTransient();
        options.Levels.AddNames(() => definitions.All.SelectMany(static scene => scene.Roles).Where(static role => role.Value.IsMade)
            .Select(static role => DefinitionId.TryCreate(role.Key, out DefinitionId id) ? id : default).Where(static id => id != default));
        setup.AddLastStep(() => checks.FindFaultsOfTimelines(setup.Content));
        setup.AddLastStep(() => SceneChecks.FindUnknownSlots(setup.Content));
        setup.AddLastStep(() => scenes.Prepare(setup.Content));
        rules.AddOperation("narrative:skip-scene", scenes.SkipOperation);
        rules.AddOperation("narrative:stop-scene", scenes.Stop);
        rules.AddOperation("narrative:count-scene", scenes.Counts);
        rules.AddOperation("narrative:steps-ended", scenes.TellStepsEnded);
        rules.AddOperation("narrative:person-lost", scenes.TellLost);
        rules.AddOperation("narrative:scene-waits", scenes.TellWaits);
        rules.AddOperation("narrative:step-done", scenes.TellStepDone);
        rules.AddOperation("narrative:line-ended", scenes.TellLineEnded);
        rules.AddOperation("narrative:step-attaches", scenes.TellAttaches);
        rules.AddOperation("narrative:round-begins", scenes.TellRound);
        rules.AddOperation("narrative:company-sets-out", scenes.TellSetsOut);
        rules.AddOperation("narrative:failed-in-round", scenes.TellFailedInRound);
        rules.AddOperation("narrative:show-step", scenes.Show);
        rules.AddOperation("narrative:show-again", scenes.ShowAgain);
        rules.AddOperation("narrative:keep-gift", scenes.KeepGift);
        rules.AddOperation("narrative:step-returns-camera", scenes.TellReturnsCamera);
        rules.AddOperation("narrative:camera-returned", scenes.TellCameraReturned);
        rules.AddOperation("narrative:moment-said", scenes.TellMomentSaid);
        rules.AddOperation("narrative:moment-came", scenes.TellMoment);
        rules.AddOperation("narrative:role-released", scenes.TellReleased);
        rules.AddOperation("narrative:role-wanted", scenes.TellWanted);
        rules.AddOperation("narrative:role-answered", scenes.TellAnswered);
        rules.AddOperation("narrative:signal-came", scenes.TellSignal);
        rules.AddOperation("narrative:do-afterwards", scenes.TellAfterwards);
        rules.AddOperation("narrative:stage-ready", scenes.TellStageReady);
        rules.AddOperation("narrative:stage-opens", scenes.TellStageOpens);
        rules.AddOperation("narrative:stage-open", scenes.TellStageOpen);
        rules.AddOperation("narrative:stage-closes", scenes.TellStageCloses);
        rules.AddOperation("narrative:set-stage-entries", scenes.SetStageEntries);
        rules.AddOperation("narrative:scene-ended", scenes.TellEnded);
        rules.AddRule("narrative:play-scene", 3, new PlaySceneRule(scenes), SceneForms.Default.PlayState);
        rules.AddRule("narrative:scene-stage", 1, new SceneStageRule(scenes), SceneForms.Default.StageState);
        rules.AddRule("narrative:run-scene", 7, new RunSceneRule(scenes), SceneForms.Default.RunState);
        rules.AddRule("narrative:in-scene", 1, new InSceneRule(scenes));
        rules.AddRule("narrative:scene-line", 3, new SceneLineRule(scenes), SceneForms.Default.LineState);
        rules.AddRule("narrative:end-scene", 1, new EndSceneRule(scenes));
        rules.AddRule("narrative:play-again", 2, new PlayAgainRule(scenes), SceneForms.Default.PlayAgainState);
        rules.AddSaveCheck(scenes.CheckSave);
        rules.AddToSave("narrative:scenes", SceneForms.Default.SavedScenes, scenes.TakeSaved, LevelScenes.GiveSaved);
        setup.Facts.AddFunction(GameFunction.Of<SceneDefinition>(
            "has_played", FormulaType.Flag, (scope, scene) => scenes.CountOf(scope.World, scene.Id) > 0 ? 1 : 0));
        setup.Content.AddNamesOf(
            definitions, SceneMoment.FindIn, static id => new SceneMoment(id), static id => $"No step of a scene says the moment '{id}'.");
        setup.Facts.AddFunction(GameFunction.Of<SceneMoment>(
            "moment", FormulaType.Flag, (scope, moment) => scenes.HasCome(scope, moment) ? 1 : 0, needs: LevelScenes.OwnScene));
        CommandParameter named = CommandParameter.Definition("scene", scenes.Find);
        setup.Commands.Add(
            "play",
            [named, CommandParameter.Somebody("activator").AsOptional(), CommandParameter.Place(Origin).AsOptional(), CommandParameter.Number(Facing).AsOptional()],
            call => new Attach(call.World.Entity, new PlayScene(call.GetDefinition<SceneDefinition>("scene").Id)
            {
                Activator = call.Has("activator") ? call["activator"] : FindActivator(call),
                Origin = call.Has(Origin) ? call.GetOrigin(Origin, Facing, call.GetDefinition<SceneDefinition>("scene").Origin?.Facing ?? 0) : null,
            }),
            waits: false,
            findFault: static read => read.ContainsKey(Facing) && !read.ContainsKey(Origin) ? "'facing' goes with 'origin'."
                : read.ContainsKey(Origin) && read.GetValueOrDefault("scene") is SceneDefinition { Origin: null } scene ? $"The scene '{scene.Id}' has no 'origin', so it cannot be moved." : null);
        setup.Commands.Add(
            "stop_scene",
            [named, CommandParameter.Somebody("activator").AsOptional()],
            scenes.Stop,
            static call => new StopScene(call.World.Entity, call.GetDefinition<SceneDefinition>("scene").Id, call.Has("activator") ? call["activator"] : default));
        setup.AddLastStep(() => setup.Content.FindAll<TriggerDefinition>().Where(static one => !one.Value.CanHaveActivator).SelectMany(FindPlaysWithoutActivator));
        return scenes;

        IEnumerable<ContentProblem> FindPlaysWithoutActivator(FoundValue<TriggerDefinition> trigger)
        {
            for (int index = 0; index < trigger.Value.Do.Count; index++)
            {
                GameAction action = trigger.Value.Do[index];
                if (action.Command == "play" && !action.Arguments.ContainsKey("activator")
                    && scenes.Find(new DefinitionId(action.Arguments["scene"].GetString()!)) is { } scene && scenes.NeedsActivator(scene.Id))
                {
                    yield return trigger.Problem(
                        $"The scene '{scene.Id}' needs an 'activator', and nobody sets this trigger off. Name one in 'play', or make the role optional.", $".do[{index}]");
                }
            }
        }

        IEnumerable<DefinitionFault> FindFaultsOfShot(Shot shot)
        {
            if (options.Levels.Find(shot.Id) is not null || setup.Facts.Roles.Any(role => shot.Id == new DefinitionId(role)))
            {
                yield return new("$.id", $"'{shot.Id}' is also a role or a thing of a level, so nobody would know which is meant.");
            }
            if (shot.From == shot.Look)
            {
                yield return new("$.look", "It looks at where it is.");
            }
            if (StepForms.FindFaultOfFieldOfView(shot.FieldOfView) is { } fault)
            {
                yield return new("$.fieldOfView", fault);
            }
            if (StepForms.FindFaultOfRoll(shot.Roll) is { } wrongRoll)
            {
                yield return new("$.roll", wrongRoll);
            }
            if (StepForms.FindFaultOfFocus(shot.Focus) is { } wrongFocus)
            {
                yield return new("$.focus", wrongFocus);
            }
        }

        EntityId FindActivator(CommandCall call)
        {
            foreach (string role in options.StartedBy ?? [LevelTriggers.Activator, Speaker])
            {
                if (call.TryGetRole(role, out EntityId who))
                {
                    return who;
                }
            }
            return default;
        }
    }
}

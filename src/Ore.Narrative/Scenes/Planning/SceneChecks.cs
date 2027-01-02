// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using Ore.Content;
using Ore.Narrative.Triggers;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Staging;
using Ore.Simulation.Things;

namespace Ore.Narrative.Scenes.Planning;

/// <summary>Checks scenes when content is read.</summary>
internal sealed class SceneChecks(FactNames names, GameCommands commands, SceneOptions options, DefinitionCatalog<Shot> shots, DefinitionCatalog<Lighting> lights)
{
    private const int MostAttached = 64;
    private const int MostMoments = 128;
    private const int MostRoles = 128;

    private readonly FactNames _names = names;
    private readonly GameCommands _commands = commands;
    private readonly SceneOptions _options = options;
    private readonly DefinitionCatalog<Shot> _shots = shots;
    private readonly DefinitionCatalog<Lighting> _lights = lights;

    // By the scene in which each was found, since several threads check scenes at once.
    private readonly ConcurrentDictionary<DefinitionId, List<(DefinitionId Timeline, string Path, string Message)>> _inTimelines = [];

    // To plan a scene is much of the work of its check, so the plans of the checks are kept.
    private readonly ConcurrentDictionary<DefinitionId, ScenePlan> _checked = [];

    /// <summary>The plan of a scene, which its check has made already.</summary>
    public ScenePlan PlanOf(SceneDefinition scene) => _checked.GetValueOrDefault(scene.Id) ?? Plan(scene);

    private static string? FindFaultOfWaiting(ScenePlan plan) =>
        plan.Scene.TakesControl is not null || plan.Scene.TakesCamera is not null || plan.Scene.EmptyStage is not null ? "A scene that waits has no 'takesControl', 'takesCamera' or 'emptyStage', or it would take the player by surprise as it goes on."
            : plan.Actors.Any(static actor => actor.At is not null) ? "A scene that waits has no role with 'what' and 'at', since whoever it makes keeps the region around them awake."
            : !plan.RequiredRoles.Any(role => !plan.IsActor(role)) ? "A scene that waits has a role that is not optional, or there is nobody to wait for."
            : null;

    private ScenePlan Plan(SceneDefinition scene) => new(scene, _names, _commands, _options.Levels, _shots);

    /// <summary>Finds what is wrong with a scene beyond its form.</summary>
    public IEnumerable<DefinitionFault> Check(SceneDefinition scene)
    {
        List<DefinitionFault> faults = [];
        foreach ((string role, SceneRole settings) in scene.Roles.Where(static role => role.Value is { What: not null } or { At: not null } or { Facing: not 0 } or { On: not null } or { StandsFor: not null } or { Of: not null }))
        {
            if (FindFaultOfActor(scene, role, settings) is { } wrong)
            {
                faults.Add(new($"$.roles.{role}", wrong));
            }
        }
        if (scene.EmptyStage is { } stage && (stage.At is null != stage.Within is null || stage.Within is { } within && !(within > 0 && float.IsFinite(within))))
        {
            faults.Add(new("$.emptyStage", "'at' and 'within' go together, and 'within' is above 0."));
        }
        foreach (string role in scene.Roles.Where(static role => !role.Value.IsMade).Select(static role => role.Key).Where(role => !CanFill(role)))
        {
            faults.Add(new("$.roles", $"'{role}' is not a thing of a level or somebody whom the game finds."));
        }
        foreach ((string path, string? role) in new[] { ("$.takesControl", scene.TakesControl), ("$.takesCamera", scene.TakesCamera) })
        {
            if (role is not null && scene.Roles.GetValueOrDefault(role) is not { Optional: false })
            {
                faults.Add(new(path, $"'{role}' has to be one of the roles, and not optional."));
            }
        }
        if (scene.Times <= 0 || (scene.Waits is { } waits && !StepForms.IsTime(waits)))
        {
            faults.Add(new("$", "'times' and 'waits' are above 0."));
        }
        if (scene.CameraReturns is { } returns && (scene.TakesCamera is null || !StepForms.IsTime(returns.Seconds) || returns.Points.Any() || StepForms.FindFaultOfZoom(returns) is not null))
        {
            faults.Add(new("$.cameraReturns", StepForms.FindFaultOfZoom(returns) ?? "It needs 'takesCamera' and 'seconds' above 0, and has no 'through' or 'start'."));
        }
        if (scene.Steps.Count == 0)
        {
            faults.Add(new("$.steps", "A scene needs steps."));
        }
        if (scene.Roles.Count > MostRoles)
        {
            faults.Add(new("$.roles", $"A scene has {MostRoles} roles at most."));
        }
        StepForms.Check(scene.Steps, "$." + ScenePlan.Main, scene.TakesCamera is not null, _commands, faults);
        if (faults.Count > 0)
        {
            return faults;
        }
        ScenePlan plan = _checked[scene.Id] = Plan(scene);
        faults.AddRange(plan.PropsAtStart.Where(static one => one.Bring.FindFault() is not null).Select(static one => new DefinitionFault($"$.roles.{one.Role}", one.Bring.FindFault()!)));
        // What cannot be read may be what brings it.
        if (plan.Actors.Any(static actor => actor.At is null) && !plan.Steps.Any(static step => step.Action?.Problem is not null))
        {
            HashSet<string> brought = [.. plan.PropsAtStart.Select(static one => one.Role), .. plan.Steps.Where(static step => step.Step.Command != "bring" || step.Step.To is not null).SelectMany(static step => step.Action?.Command?.Names ?? [])];
            faults.AddRange(plan.Actors.Where(actor => actor.At is null && !brought.Contains(actor.Name.Value))
                .Select(static actor => new DefinitionFault($"$.roles.{actor.Name}", $"Nothing ever brings the prop '{actor.Name}', so it is not seen.")));
        }
        if (plan.WaitsWhileAway && FindFaultOfWaiting(plan) is { } cannotWait)
        {
            faults.Add(new("$.whileAway", cannotWait));
        }
        SceneFlow flow = new(plan);
        if (plan.Attaching.Count > MostAttached)
        {
            faults.Add(new("$.steps", $"A scene attaches {MostAttached} rules at most."));
        }
        if (plan.Moments.Count > MostMoments)
        {
            faults.Add(new("$.steps", $"A scene has {MostMoments} moments at most."));
        }
        HashSet<string> said = [.. plan.Steps.Select(static step => step.Step.Moment).OfType<string>()];
        faults.AddRange(plan.Steps.Where(static step => step.IsInTimeline).SelectMany(static step => SceneMoment.FindAskedIn(step), static (step, _) => step.Place).Distinct()
            .Select(static place => new DefinitionFault("$." + place, "'moment(...)' is for steps outside of a timeline. The entries of one begin at their 'time'.")));
        (string Place, string Moment)[] asked = [.. plan.Steps.Where(static step => !step.IsInTimeline).SelectMany(static step => SceneMoment.FindAskedIn(step), static (step, moment) => (step.Place, moment)).Distinct()];
        HashSet<string> awaited = [.. plan.Steps.Where(static step => !step.IsInTimeline).Select(static step => step.Step.UntilMoment).OfType<string>().Concat(asked.Select(static one => one.Moment))];
        faults.AddRange(asked.Where(one => !said.Contains(one.Moment)).Select(static one => new DefinitionFault("$." + one.Place, $"No step says the moment '{one.Moment}'.")));
        faults.AddRange(flow.FindTooEarly().Select(static step =>
            new DefinitionFault("$." + step.Place, $"The moment '{step.Step.UntilMoment}' is said only behind this step, which waits for it.")));
        faults.AddRange(flow.FindNeverReached().Select(static step =>
            new DefinitionFault("$." + step.Place, "This step never has its turn, since a 'repeat' without 'while' stands before it.")));
        faults.AddRange(flow.FindNamedAfterLeaving().Select(static one =>
            new DefinitionFault("$." + one.Step.Place, $"'{one.Name}' is named after they were taken out of the world.")));
        (IReadOnlyList<PlannedStep> afterControl, IReadOnlyList<PlannedStep> afterCamera) = flow.FindAfterReturn();
        faults.AddRange(afterControl.Where(static step => step.Kind != StepKind.Action).Select(static step =>
            new DefinitionFault("$." + step.Place, "A step before this one has given the control back already.")));
        faults.AddRange(afterCamera.Select(static step =>
            new DefinitionFault("$." + step.Place, "A step before this one has given the camera back already.")));
        foreach (PlannedStep step in plan.Steps)
        {
            string path = "$." + step.Place;
            if (step.Kind == StepKind.Await)
            {
                if (step.Awaited is { } command && FindFaultOfEffectTime(command.LeastSecondsToEffect, step.CountsAt!.Value) is { } late)
                {
                    faults.Add(new(path + ".effectTime", $"'{step.Step.Command}' {late}"));
                }
                continue;
            }
            if (step.Kind is StepKind.Release or StepKind.Hold && FindFaultOfHold(step) is { } fault)
            {
                faults.Add(new(path, fault));
            }
            if (step.EndsAt is not null && !step.IsInTimeline && !said.Contains(step.Step.UntilMoment!))
            {
                faults.Add(new(path, $"No step says the moment '{step.Step.UntilMoment}'."));
            }
            if (step is { Kind: StepKind.Action, Step.NoReport: true, Limit: not null })
            {
                faults.Add(new(path, StepForms.NeedsNoLimit));
            }
            if (step.Kind == StepKind.Moment && !awaited.Contains(step.Step.Moment!))
            {
                faults.Add(new(path, $"No step waits for the moment '{step.Step.Moment}'."));
            }
            if (step is { Kind: StepKind.Attach, EndsAt: not null, Step.To: ScenePlan.Controlled })
            {
                faults.Add(new(path, $"'untilMoment' goes with one who gets the rule, and '{ScenePlan.Controlled}' can be several."));
            }
            if (step.Kind == StepKind.Signal && _options.Levels.Find(step.Step.Signal!.Value) is null)
            {
                faults.Add(new(path, $"There is no thing '{step.Step.Signal}'."));
            }
            if (step.Kind == StepKind.CameraReturns && scene.TakesCamera is null)
            {
                faults.Add(new(path, "Nobody gets the camera back, since the scene has no 'takesCamera'."));
            }
            if (step.Channel is SceneChannel.Fade or SceneChannel.Light && scene.TakesCamera is null)
            {
                faults.Add(new(path, "Nobody sees it, since the scene has no 'takesCamera'."));
            }
            if (step.Step.Light is { To: not Lighting.Usual } light)
            {
                if (!DefinitionId.TryCreate(light.To, out DefinitionId id) || !_lights.TryGet(id, out Lighting? lighting))
                {
                    faults.Add(new(path + ".light.to", $"There is no light '{light.To}'."));
                }
                else if (lighting.Hours is not null)
                {
                    faults.Add(new(path + ".light.to", $"'{light.To}' goes by the hour, which only the usual light does. Name one without 'hours', or '{Lighting.Usual}'."));
                }
            }
            if (step.Channel == SceneChannel.Camera)
            {
                if (scene.TakesCamera is null)
                {
                    faults.Add(new(path, "Nobody looks there, since the scene has no 'takesCamera'."));
                }
                if (step.FaultOfView is { } wrong)
                {
                    faults.Add(new(path, wrong));
                    continue;
                }
                foreach (string name in step.NamesInView.Where(name => !scene.Roles.ContainsKey(name) && FindThing(name) is null))
                {
                    faults.Add(new(path, $"'{name}' is not one of the roles, a thing of a level or a shot."));
                }
                if (IsShot(step.Step.Look!) && step.Step.From is not null)
                {
                    faults.Add(new(path, $"The shot '{step.Step.Look}' says itself from where it looks."));
                }
            }
            if (step.Channel is SceneChannel.Gaze or SceneChannel.Reach or SceneChannel.Lamp or SceneChannel.Audio)
            {
                string aimed = path + (step.Step.Gaze is not null ? ".gaze" : step.Step.ReachFor is not null ? ".reachFor" : step.Step.Lamp is not null ? ".lamp" : ".audio");
                IReadOnlyList<string> people = step.Step.Aim?.Who ?? [];
                if (step.FaultOfView is { } wrong)
                {
                    faults.Add(new(aimed + ".at", wrong));
                    continue;
                }
                foreach (string name in people.Where(name => !IsHeld(name)))
                {
                    faults.Add(new(aimed + ".who", $"'{name}' is not one of the roles that the scene holds."));
                }
                foreach (string name in step.NamesInView.Except(people).Where(name => !scene.Roles.ContainsKey(name) && FindThing(name) is null))
                {
                    faults.Add(new(aimed + ".at", $"'{name}' is not one of the roles or a thing of a level."));
                }
            }
            if (step.Step.Script is { } script)
            {
                if (step.FaultOfView is { } wrong)
                {
                    faults.Add(new(path + ".script.places", wrong));
                    continue;
                }
                if (!IsHeld(script.Who))
                {
                    faults.Add(new(path + ".script.who", $"'{script.Who}' is not one of the roles that the scene holds."));
                }
                foreach (string name in step.NamesInView.Where(name => name != script.Who && !scene.Roles.ContainsKey(name) && FindThing(name) is null))
                {
                    faults.Add(new(path + ".script.places", $"'{name}' is not one of the roles or a thing of a level."));
                }
                if (plan.Showing.Select(static one => one.Step.Script).OfType<StepScript>().First(one => one.Who == script.Who) is { } first && first.Name != script.Name)
                {
                    faults.Add(new(path + ".script.name", $"'{script.Who}' has the script '{first.Name}' in this scene, and nobody has two."));
                }
            }
            foreach (string name in (step.Channel is SceneChannel.Lamp or SceneChannel.Audio ? [] : step.Step.Script is { } own ? [own.Who] : step.Step.Aim?.Who ?? step.NamesInView).Concat([step.Step.Hold, step.Step.Release, step.Step.Attach is null ? null : step.Step.To]).OfType<string>().Where(plan.IsProp))
            {
                faults.Add(new(path, $"'{name}' is a prop, and has neither a body nor a part. For the camera, name who has it."));
            }
            CheckRoles(path, step.ConditionRoles.Where(static role => role != LevelScenes.OwnScene));
            if (step.Action is { } action)
            {
                CheckAction(path, action);
                if (step.Step.To == ScenePlan.Controlled && step.Kind == StepKind.Attach && scene.TakesControl is null)
                {
                    faults.Add(new(path, $"Nobody is '{ScenePlan.Controlled}', since the scene has no 'takesControl'."));
                }
                if (scene.TakesControl is { } controlled && action.Command?.Leaving.Contains(controlled) == true && !afterControl.Contains(step))
                {
                    faults.Add(new(path, $"'{controlled}' is not taken out of the world before a 'release' of them, since the scene has 'takesControl' over them."));
                }
                foreach (string actor in (action.Command?.Actors ?? []).Where(actor => !scene.Roles.ContainsKey(actor)))
                {
                    faults.Add(new(path, $"'{actor}' is given an order, and is not one of the roles."));
                }
            }
        }
        faults.AddRange(plan.Kept.Where(kept => !scene.Roles.ContainsKey(kept.Of) && FindThing(kept.Of) is null)
            .Select(static kept => new DefinitionFault("$." + kept.Step, $"'{kept.Of}' is not one of the roles or a thing of a level.")));
        foreach (PlannedTimeline timeline in plan.Timelines)
        {
            string path = $"$.{timeline.Place[..^".timeline".Length]}.cast";
            faults.AddRange(timeline.Unused.Select(name => new DefinitionFault(path, $"Nothing in the timeline is about '{name}'.")));
            faults.AddRange(timeline.Cast.Where(name => !scene.Roles.ContainsKey(name) && FindThing(name) is null).Select(name => new DefinitionFault(path, $"'{name}' is not one of the roles or a thing of a level.")));
        }
        for (int index = 0; index < plan.Afterwards.Count; index++)
        {
            string path = $"$.afterwards[{index}]";
            if (plan.Afterwards[index].Roles.Concat(plan.Afterwards[index].Command?.Names ?? []).Append(scene.Afterwards[index].To ?? "").FirstOrDefault(plan.IsActor) is { } actor)
            {
                faults.Add(new(path, $"'{actor}' is an actor of the scene, and gone when it is over."));
            }
            CheckAction(path, plan.Afterwards[index], isOver: true);
            if (scene.Afterwards[index] is { Attach: not null, To: ScenePlan.Controlled })
            {
                faults.Add(new(path, $"Nobody is '{ScenePlan.Controlled}' any more when the scene is over."));
            }
        }
        // What is wrong for each of several in the same way is told once.
        faults = [.. faults.DistinctBy(static fault => (fault.JsonPath.LastIndexOf($".{SceneStep.Who}[", StringComparison.Ordinal) is >= 0 and int at ? fault.JsonPath[..at] : fault.JsonPath, fault.Message))];
        foreach (DefinitionFault fault in faults.ToArray())
        {
            if (plan.FindTimelineOf(fault.JsonPath[2..]) is { } found)
            {
                _inTimelines.GetOrAdd(scene.Id, static _ => []).Add((found.Timeline.Id!.Value, found.Path, fault.Message));
                faults.Remove(fault);
            }
        }
        return faults;

        bool IsHeld(string role) => scene.Roles.TryGetValue(role, out SceneRole? settings) && (settings.Held || plan.HeldLater.Contains(role));

        static string? FindFaultOfEffectTime(float? least, float second) =>
            least is null ? "counts as it begins, so it has 'time'."
            : least > second ? FormattableString.Invariant($"takes at least {least} s until it counts, and would have to begin before second 0.")
            : null;

        string? FindFaultOfHold(PlannedStep step)
        {
            string role = step.Kind == StepKind.Release ? step.Step.Release! : step.Step.Hold!;
            return role == ScenePlan.Controlled ? $"'{ScenePlan.Controlled}' is held as a whole. 'release' and 'hold' take one of the roles, and 'release' of the role of 'takesControl' lets all of them go."
                : !scene.Roles.TryGetValue(role, out SceneRole? settings) ? $"'{role}' is not one of the roles."
                : role == scene.TakesControl ? step.Kind == StepKind.Hold ? $"'{role}' is not held by a step, since the scene has 'takesControl' over them." : null
                : step.Kind == StepKind.Hold ? settings.Held && !plan.Steps.Any(one => one.Step.Release == role) ? $"'{role}' is held from the start, and nothing lets them go." : null
                : !settings.Held && !plan.HeldLater.Contains(role) ? $"'{role}' is let go, and nothing holds them."
                : null;
        }

        void CheckAction(string path, PlannedAction action, bool isOver = false)
        {
            if (action.FindFault() is { } fault)
            {
                faults.Add(new(path, fault));
            }
            else
            {
                foreach (string name in (action.Command?.Names ?? []).Distinct().Where(name => !action.Command!.TakesAs(name, plan.IsProp(name))))
                {
                    faults.Add(new(path, plan.IsProp(name) ? $"'{name}' is a prop, which the command has no use for." : $"'{name}' is no prop of the scene: a role with 'what' that has no body, or with 'standsFor'."));
                }
                CheckRoles(path, isOver ? action.Roles : action.Roles.Where(static role => role != LevelScenes.OwnScene));
            }
        }

        void CheckRoles(string path, IEnumerable<string> roles)
        {
            if (roles.FirstOrDefault(role => !scene.Roles.ContainsKey(role)) is { } other)
            {
                faults.Add(new(path, other == LevelScenes.OwnScene ? "No moment is there any more when the scene is over." : $"'{other}' is not one of the roles."));
            }
        }
    }

    /// <summary>Gives what was wrong with the timelines of the scenes that were checked, where each is written, and once for all scenes that play it.</summary>
    public IEnumerable<ContentProblem> FindFaultsOfTimelines(ContentCatalog content)
    {
        if (_inTimelines.IsEmpty)
        {
            return [];
        }
        Dictionary<DefinitionId, FoundValue<TimelineDefinition>> timelines = content.FindAll<TimelineDefinition>().ToDictionary(static one => one.Value.Id);
        return [.. content.FindAll<SceneDefinition>().Select(static one => one.Value.Id)
            .SelectMany(scene => _inTimelines.GetValueOrDefault(scene) ?? [], static (scene, fault) => (Scene: scene, Fault: fault))
            .DistinctBy(static one => one.Fault)
            .Select(one => timelines[one.Fault.Timeline].Problem($"{one.Fault.Message} The scene '{one.Scene}' plays it.", one.Fault.Path[1..]))];
    }

    private string? FindFaultOfActor(SceneDefinition scene, string role, SceneRole settings) =>
        settings.StandsFor is not null || settings.Of is not null ? FindFaultOfName(scene, role) ?? FindFaultOfStandIn(scene, settings)
        : settings.What is null ? "An actor of the scene has 'what' and 'at'. 'facing' goes with them."
        : FindFaultOfName(scene, role) is { } fault ? fault
        : StagedProps.CanBeProp(settings.What.Definition) && _commands.Has("bring") ? FindFaultOfProp(settings)
        : settings.On is not null ? "Only a prop, which has no body, has 'on'."
        : settings.At is not { } at ? "An actor of the scene has 'what' and 'at'. 'facing' goes with them."
        : _options.Levels.FindFaultOf(new DefinitionId(role), settings.What.Definition, at);

    private static string? FindFaultOfProp(SceneRole settings) =>
        settings.On is not null && settings.At is not null ? "A prop has either 'at' or 'on', or neither."
        : settings.Facing != 0 || settings.Optional || !settings.Held ? "A prop has only 'what', or 'standsFor' and 'of', and with it 'at' or 'on'."
        : null;

    private string? FindFaultOfStandIn(SceneDefinition scene, SceneRole settings) =>
        settings.StandsFor is null || settings.Of is null || settings.What is not null ? "A prop has 'what', or else 'standsFor' and 'of'."
        : !_commands.Has("bring") ? "The game has no props."
        : !scene.Roles.TryGetValue(settings.Of, out SceneRole? wearer) || wearer.StandsFor is not null || (wearer.What is { } what && StagedProps.CanBeProp(what.Definition))
            ? $"'{settings.Of}' in 'of' is not one of the roles, or it is a prop."
        : FindFaultOfProp(settings);

    /// <summary>Finds the slots that no layout has, once all of them are loaded.</summary>
    public static IEnumerable<ContentProblem> FindUnknownSlots(ContentCatalog content)
    {
        foreach (FoundValue<SceneDefinition> scene in content.FindAll<SceneDefinition>().Where(static one => one.Value.Roles.Values.Any(static role => role.StandsFor is not null)))
        {
            HashSet<string> slots = [.. content.FindAll<EquipmentLayout>().SelectMany(static layout => layout.Value.Slots.Keys)];
            foreach ((string role, SceneRole settings) in scene.Value.Roles.Where(role => role.Value.StandsFor is { } slot && !slots.Contains(slot)))
            {
                yield return scene.Problem($"No layout has a slot '{settings.StandsFor}'.", $".roles.{role}.standsFor");
            }
        }
    }

    private string? FindFaultOfName(SceneDefinition scene, string role) =>
        role == LevelTriggers.Activator || !DefinitionId.TryCreate(role, out _) ? $"'{role}' is no name for an actor of the scene."
        : FindThing(role) is not null || IsShot(role) ? $"'{role}' is also a thing of a level or a shot, so nobody would know which is meant."
        : scene.PerActivator ? "A scene with actors of its own is on once at a time, so it has no 'perActivator'."
        : role == scene.TakesControl || role == scene.TakesCamera ? $"'{role}' is an actor of the scene, so no player has their camera or their orders."
        : null;

    private bool IsShot(string name) => DefinitionId.TryCreate(name, out DefinitionId id) && _shots.TryGet(id, out _);

    private bool CanFill(string role) => role == LevelTriggers.Activator || _options.Roles.ContainsKey(role)
        || FindThing(role) is not null;

    private PlacedThing? FindThing(string name) => DefinitionId.TryCreate(name, out DefinitionId id) ? _options.Levels.Find(id) : null;
}

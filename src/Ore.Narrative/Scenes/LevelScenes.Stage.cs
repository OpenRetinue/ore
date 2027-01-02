// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Staging;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Narrative.Scenes;

/// <content>What a scene needs for actors of its own and an empty stage.</content>
public sealed partial class LevelScenes
{
    internal static readonly Refusal NotReady = new("its stage is not ready") { Kind = new("scenes:not-ready") };

    /// <summary>Finds the middle of an empty stage, or gives null for everywhere.</summary>
    [NoAllocation]
    internal Vector3? FindMiddle(WorldView world, ScenePlan plan, PlaceOrigin? origin) => plan.Middle is { } middle ? FindPoint(world, middle, origin) : null;

    /// <summary>Finds a place of a stage, which is a point, since the stage is there before anybody has a role.</summary>
    [NoAllocation]
    internal Vector3 FindPoint(WorldView world, WrittenPlace place, PlaceOrigin? origin)
    {
        using FactScope scope = FactScope.Rent(Names, world);
        scope.Origin = origin;
        return place.Find(scope)?.Point ?? default;
    }

    /// <summary>Why the stage of a scene cannot be there while the party is where it is, or null.</summary>
    [IgnoreAllocation]
    internal Refusal? FindWhyApart(ScenePlan plan, WorldView world, PlaceOrigin? origin)
    {
        for (int index = 0; index < plan.StagePlaces.Count; index++)
        {
            if (WorldRegions.IsHeldApart(world, FindPoint(world, plan.StagePlaces[index], origin), out EntityId who))
            {
                return new Refusal("the scene '{Subject}' plays in a region that is never there together with that of the party") { Kind = new("scenes:stage-apart"), Subject = plan.Scene.Id.Value, About = who };
            }
        }
        return null;
    }

    /// <summary>Why somebody cannot stand where a scene has them after it was moved, or null. What is not loaded yet is passed over.</summary>
    /// <param name="world">The world.</param>
    /// <param name="plan">The scene.</param>
    /// <param name="activator">Who sets it off.</param>
    /// <param name="origin">As <see cref="ScenePlan.FindOrigin"/> gives it.</param>
    /// <param name="first">The first of <see cref="ScenePlan.StandingPlaces"/> that is looked at.</param>
    /// <param name="count">How many are.</param>
    [NoAllocation]
    internal Refusal? FindWhyNoGround(WorldView world, ScenePlan plan, EntityId activator, PlaceOrigin origin, int first, int count)
    {
        for (int index = first; index < Math.Min(first + count, plan.StandingPlaces.Count); index++)
        {
            StandingPlace place = plan.StandingPlaces[index];
            Vector3 at = FindPoint(world, place.At, origin);
            if (!WorldRegions.IsToBeLoaded(world, at)
                && !(place.What is { } what ? Levels.CanStand(world, what, at) : FindWho(world, place.Who, activator) is var who && (!world.Exists(who) || Levels.CanStand(world, who, at))))
            {
                return NoGround(plan, place, at);
            }
        }
        return null;
    }

    // Made when a scene does not fit where it is to be played.
    [IgnoreAllocation]
    private static Refusal NoGround(ScenePlan plan, StandingPlace place, Vector3 at) => new(string.Create(
        CultureInfo.InvariantCulture, $"in the scene '{{Subject}}' there is no ground for '{place.Who}' at [{at.X:0.##}, {at.Y:0.##}, {at.Z:0.##}], {(place.Step is { } step ? $"where '{step.Step.Command}' in {plan.SourceOf(step)} takes them" : "where they begin")}"))
    { Kind = new("scenes:no-ground"), Subject = plan.Scene.Id.Value };

    /// <summary>Why the actors of a scene cannot be made now, or null.</summary>
    [IgnoreAllocation]
    internal Refusal? FindWhyTaken(ScenePlan plan, WorldView world)
    {
        HashSet<DefinitionId> toCome = plan.Actors.Count == 0 ? [] : FindActorsToCome(world);
        foreach (PlannedActor actor in plan.Actors)
        {
            if (toCome.Contains(actor.Name) || world.TryFind(actor.Name, out _))
            {
                return new Refusal("'{Subject}' is in another scene") { Kind = new("scenes:busy"), Subject = actor.Name.Value };
            }
        }
        return null;
    }

    // The actors of a scene are made over several steps, and nobody else is to have their names meanwhile.
    private HashSet<DefinitionId> FindActorsToCome(WorldView world)
    {
        List<EntityId> stages = [];
        world.FindRules<SceneStage>(stages);
        return [.. stages.Where(stage => world.TryGetState(stage, out StageState state) && state.Phase == StagePhase.Preparing)
            .SelectMany(stage => GetPlan(((SceneStage)world.GetParameters(stage)).Scene)?.Actors ?? []).Select(static actor => actor.Name)];
    }

    private Refusal? FindWhyNotReady(WorldView world, ScenePlan plan, in PlayState state) =>
        !plan.NeedsStage || state.IsStageReady ? null : (state.Stage is null ? FindWhyTaken(plan, world) : null) ?? NotReady;

    internal NewEntity Make(WorldView world, PlannedActor actor, PlaceOrigin? origin) =>
        actor.What is not { } what ? new() { Name = actor.Name }
            : actor.At is { } at ? _options.Levels.Make(actor.Name, what, FindPoint(world, at, origin), WrittenPlace.FindFacing(actor.Facing, new FactScope(Names, world) { Origin = origin })) : _options.Levels.MakeProp(actor.Name, what);

    /// <summary>Puts the props of a scene where they are at the beginning, or where they were in one that goes on.</summary>
    internal void BringProps(RuleContext rule, ScenePlan plan, EntityId activator, PlaceOrigin? origin, ScenePlace? place)
    {
        WorldView world = rule.World;
        foreach ((string role, SceneRole settings) in plan.Scene.Roles.Where(static role => role.Value.StandsFor is not null))
        {
            if (world.TryFind(new(role), out EntityId prop))
            {
                rule.Attach(new Attach(prop, new StandsFor(FindWho(world, settings.Of!, activator, place), settings.StandsFor!)) { Lasts = Lasts.ByItself }, out _);
            }
        }
        IReadOnlyList<(string Role, PlannedAction Bring)> all = place is null ? plan.PropsAtStart : [.. place.Cast.Where(static one => one.To is not null).Select(one => (one.Role!, plan.BringBack(one.Role!, one.To!, one.Scale)))];
        if (all.Count == 0)
        {
            return;
        }
        FactScope scope = new(Names, world, [.. plan.Scene.Roles.Keys.Where(Names.Roles.Contains).Select(role => (role, FindWho(world, role, activator, place))).Where(one => world.Exists(one.Item2))]) { Origin = place is null ? origin : null };
        foreach ((string role, PlannedAction bring) in all)
        {
            string prop = role;
            ReportingGiver giver = new((rule, why) => rule.Inform($"The prop '{prop}' of the scene '{plan.Scene.Id}': {why.Reason}."));
            if (!bring.Start(rule, scope, default, giver))
            {
                giver.Report(rule, Refusal.Gone);
            }
        }
    }

    /// <summary>Whether a scene of at least this priority holds somebody.</summary>
    [NoAllocation]
    internal bool IsInAScene(WorldView world, EntityId who, int priority) => IsTaken(world, who, Holds, priority);

    /// <summary>About where the player looks as a scene begins, or null if nobody knows.</summary>
    internal Vector3? FindEye(WorldView world, ScenePlan plan, EntityId activator)
    {
        foreach (string? role in new[] { plan.Scene.TakesCamera, plan.Scene.TakesControl })
        {
            if (role is not null && world.TryGetPosition(FindWho(world, role, activator), out Vector3 at))
            {
                return at;
            }
        }
        return world.TryGetPosition(activator, out Vector3 own) ? own : null;
    }

    /// <summary>Whom and what a scene names in what it does afterwards.</summary>
    internal HashSet<EntityId> FindNamedAfterwards(WorldView world, DefinitionId scene, EntityId activator) => GetPlan(scene) is not { } plan ? []
        : [.. plan.Afterwards.SelectMany(static action => action.Command?.Names ?? []).Concat(plan.Scene.Afterwards.Select(static action => action.To).OfType<string>()).Select(name => FindWho(world, name, activator))];

    /// <summary>Says who and what is back in the step in which a scene ends: volumes, the party, and all whom the scene or one that it plays afterwards names.</summary>
    internal Func<EntityId, bool> FindWhoIsBackFirst(WorldView world, DefinitionId scene, EntityId activator)
    {
        HashSet<EntityId> first = [activator];
        HashSet<EntityId> groups = [];
        AddGroup(activator);
        if (GetPlan(scene) is { } plan)
        {
            first.UnionWith(plan.Scene.Roles.Keys.Where(role => !plan.IsActor(role)).Select(role => FindWho(world, role, activator)));
            foreach (string? role in new[] { plan.Scene.TakesCamera, plan.Scene.TakesControl })
            {
                AddGroup(role is null ? default : FindWho(world, role, activator));
            }
            // A scene that follows is refused if somebody is not back.
            foreach (SceneAfterwards action in plan.Scene.Afterwards.Where(static action => action.Command == "play"))
            {
                if (action.Arguments["scene"].GetString() is { } next && GetPlan(new DefinitionId(next)) is { } following)
                {
                    first.UnionWith(following.Scene.Roles.Keys.Where(role => !following.IsActor(role)).Select(role => FindWho(world, role, activator)));
                }
            }
            first.UnionWith(FindNamedAfterwards(world, scene, activator));
        }
        return who => world.IsVolume(who) || first.Contains(who) || WorldRegions.IsSource(world, who)
            || (world.TryGetGroup(who, out EntityId group) && groups.Contains(group));

        void AddGroup(EntityId of)
        {
            if (world.Exists(of) && world.TryGetGroup(of, out EntityId group))
            {
                groups.Add(group);
            }
        }
    }
}

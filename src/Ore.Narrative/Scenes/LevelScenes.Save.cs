// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Narrative.Triggers;
using Ore.Simulation;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>What a save keeps of the scenes that are on.</content>
public sealed partial class LevelScenes
{
    /// <summary>Why a save cannot be taken: a scene has somebody of the party or their camera, or needs somebody of them whom nobody could find again.</summary>
    internal Refusal? CheckSave(SaveScope scope)
    {
        WorldView world = scope.World;
        foreach (EntityId who in scope.Party)
        {
            ReadOnlySpan<HeldClaim> held = world.GetClaims(who, Holds);
            held = held.IsEmpty ? world.GetClaims(world.TryGetGroup(who, out EntityId group) ? group : who, Camera) : held;
            if (!held.IsEmpty)
            {
                return HasParty(((RunScene)world.GetParameters(held[0].Rule)).Scene, who);
            }
        }
        List<EntityId> stages = [];
        world.FindRules<SceneStage>(stages);
        foreach (EntityId stage in stages)
        {
            List<StageEntry> entries = [];
            world.GetList(stage, StageEntries, entries);
            if (scope.Party.FirstOrDefault(who => StageEntry.Has(entries, who, StagePart.SentOff) && world.IsAway(who)) is var gone && gone != default)
            {
                return HasParty(((SceneStage)world.GetParameters(stage)).Scene, gone);
            }
        }
        List<EntityId> plays = [];
        world.FindRules(world.Entity, plays);
        foreach (EntityId id in plays)
        {
            RuleParameters play = world.GetParameters(id);
            DefinitionId? scene = play is PlayScene { Scene: var one } ? one : play is PlayAgain { Scene: var other } ? other : null;
            if (scene is { } needs && WhoSetOff(world, id) is var activator && scope.Party.Contains(activator) && NeedsActivator(needs) && !world.TryGetName(activator, out _))
            {
                return HasParty(needs, activator);
            }
        }
        return null;
    }

    private static Refusal HasParty(DefinitionId scene, EntityId who) =>
        new("somebody of the party is in the scene '{Subject}'") { Kind = new("scenes:has-party"), Subject = scene.Value, About = who };

    /// <summary>Takes down the scenes that are on, to go on in a new world. One that <see cref="SceneAfterLoad.Ends"/> is left out, and so is one that needs an activator whom
    /// nobody could find again.</summary>
    internal SavedScenes? TakeSaved(SaveScope scope)
    {
        WorldView world = scope.World;
        // Only the world has them. To look for all of a kind goes over the rules of everybody, also of each trigger.
        List<EntityId> rules = [];
        world.FindRules(world.Entity, rules);
        List<SavedScene> on = [];
        foreach (EntityId id in rules)
        {
            // One that still waits since a load lasts by itself.
            if (world.GetParameters(id) is PlayAgain { IsOfSave: false } waiting && GetPlan(waiting.Scene) is { Scene.AfterLoad: not SceneAfterLoad.Ends } its)
            {
                ScenePlace? from = its.Scene.AfterLoad == SceneAfterLoad.GoesOn ? waiting.Place : null;
                if (waiting.Activator is not null || !NeedsActivator(waiting.Scene, from))
                {
                    on.Add(new(waiting.Scene, waiting.Activator, waiting.Origin, from));
                }
            }
            if (world.GetParameters(id) is not PlayScene play || GetPlan(play.Scene) is { Scene.AfterLoad: SceneAfterLoad.Ends })
            {
                continue;
            }
            DefinitionId? activator = world.Exists(play.Activator) && world.TryGetName(play.Activator, out DefinitionId name) ? name : null;
            ScenePlace? place = TakePlace(world, id);
            if (activator is not null || !NeedsActivator(play.Scene, place))
            {
                on.Add(new(play.Scene, activator, play.Origin, place));
            }
        }
        return on.Count == 0 ? null : new(on);
    }

    /// <summary>The name of somebody without whom a scene of a save cannot begin and who never comes, see <see cref="WorldRegions.IsGone"/>. Null if there is none.</summary>
    [IgnoreAllocation]
    internal DefinitionId? FindGone(ScenePlan plan, WorldView world, DefinitionId? activator, ScenePlace? place)
    {
        foreach (DefinitionId name in FindNamesNeeded(plan, activator, place))
        {
            if (WorldRegions.IsGone(world, name))
            {
                return name;
            }
        }
        return null;
    }

    private IEnumerable<DefinitionId> FindNamesNeeded(ScenePlan plan, DefinitionId? activator, ScenePlace? place)
    {
        foreach (string role in FindNeeded(plan, place))
        {
            if (role == LevelTriggers.Activator ? activator is not null : !plan.IsActor(role) && !_options.Roles.ContainsKey(role))
            {
                if (role == LevelTriggers.Activator)
                {
                    yield return activator!.Value;
                }
                else if (DefinitionId.TryCreate(role, out DefinitionId name))
                {
                    yield return name;
                }
            }
        }
    }

    /// <summary>Whether somebody who had a part is not there yet and can still come, so that the scene would go on without them or with somebody else.</summary>
    /// <param name="plan">The scene.</param>
    /// <param name="world">The world.</param>
    /// <param name="activator">The name of who set it off, or null.</param>
    /// <param name="place">Where it goes on.</param>
    /// <param name="isAnybodyThere">Whether somebody is there whom the scene held.</param>
    [IgnoreAllocation]
    internal bool IsSomebodyToCome(ScenePlan plan, WorldView world, DefinitionId? activator, ScenePlace place, out bool isAnybodyThere)
    {
        isAnybodyThere = place.Cast.Any(member => member.At is not null && FindNameOf(plan, member, activator) is { } name && IsThere(world, name));
        return FindNamesToCome(plan, world, activator, place).Any();
    }

    private IEnumerable<DefinitionId> FindNamesToCome(ScenePlan plan, WorldView world, DefinitionId? activator, ScenePlace? place) =>
        (place?.Cast ?? []).Where(member => member.Role is { } role && !place!.IsFree(plan, role)).Select(member => FindNameOf(plan, member, activator)).OfType<DefinitionId>()
            .Where(name => !IsThere(world, name) && !WorldRegions.IsGone(world, name));

    // Null for an actor or a prop, which the scene makes, and for somebody without a name.
    private DefinitionId? FindNameOf(ScenePlan plan, SavedMember member, DefinitionId? activator) => member.Role is not { } role || _options.Roles.ContainsKey(role) ? member.Name
        : role == LevelTriggers.Activator ? activator
        : plan.Scene.Roles[role].IsMade || !DefinitionId.TryCreate(role, out DefinitionId name) ? null : name;

    private static bool IsThere(WorldView world, DefinitionId name) => world.TryFind(name, out EntityId who) && !world.IsAway(who);

    /// <summary>What a scene of a save waits for that cannot begin yet.</summary>
    /// <returns>Whether somebody whom it needs is away or in a place that is not there yet, and a name that nobody has, if there is one.</returns>
    [IgnoreAllocation]
    internal (bool IsElsewhere, DefinitionId? Unknown) FindMissing(ScenePlan plan, WorldView world, DefinitionId? activator, ScenePlace? place)
    {
        bool isElsewhere = false;
        DefinitionId? unknown = null;
        if (activator is { } who)
        {
            Look(who);
        }
        foreach (DefinitionId name in FindNamesNeeded(plan, null, place).Concat(FindNamesToCome(plan, world, null, place)))
        {
            Look(name);
        }
        return (isElsewhere, unknown);

        void Look(DefinitionId name)
        {
            if (world.TryFind(name, out EntityId found))
            {
                isElsewhere |= world.IsAway(found);
            }
            else if (_places.TryFind(world, name, out _))
            {
                isElsewhere = true;
            }
            else if (_options.Levels.Find(name) is null && !world.WasNameGiven(name))
            {
                unknown ??= name;
            }
        }
    }

    internal static void GiveSaved(World world, SavedScenes saved)
    {
        foreach (SavedScene one in saved.On)
        {
            world.Attach(world.Entity, new PlayAgain(one.Scene, one.Activator, one.Origin, one.Place) { IsOfSave = true });
        }
    }
}

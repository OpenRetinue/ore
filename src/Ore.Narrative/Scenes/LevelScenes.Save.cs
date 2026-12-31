// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Narrative.Triggers;
using Ore.Simulation;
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
        world.FindRules<PlayScene>(plays);
        foreach (EntityId id in plays)
        {
            PlayScene play = (PlayScene)world.GetParameters(id);
            if (scope.Party.Contains(play.Activator) && NeedsActivator(play.Scene) && !world.TryGetName(play.Activator, out _))
            {
                return HasParty(play.Scene, play.Activator);
            }
        }
        return null;
    }

    private static Refusal HasParty(DefinitionId scene, EntityId who) =>
        new("somebody of the party is in the scene '{Subject}'") { Kind = new("scenes:has-party"), Subject = scene.Value, About = who };

    /// <summary>Takes down the scenes that are on, to begin again. One whose activator nobody could find again is left out.</summary>
    internal SavedScenes? TakeSaved(SaveScope scope)
    {
        WorldView world = scope.World;
        // Only the world has them. To look for all of a kind goes over the rules of everybody, also of each trigger.
        List<EntityId> rules = [];
        world.FindRules(world.Entity, rules);
        List<SavedScene> on = [];
        foreach (EntityId id in rules)
        {
            if (world.GetParameters(id) is not PlayScene play)
            {
                continue;
            }
            DefinitionId? activator = world.Exists(play.Activator) && world.TryGetName(play.Activator, out DefinitionId name) ? name : null;
            if (activator is not null || !NeedsActivator(play.Scene))
            {
                on.Add(new(play.Scene, activator, play.Origin));
            }
        }
        return on.Count == 0 ? null : new(on);
    }

    /// <summary>What a scene of a save waits for that cannot begin yet.</summary>
    /// <returns>Whether somebody whom it needs is away or in a place that is not there yet, and a name that nobody has, if there is one.</returns>
    [IgnoreAllocation]
    internal (bool IsElsewhere, DefinitionId? Unknown) FindMissing(ScenePlan plan, WorldView world, DefinitionId? activator)
    {
        bool isElsewhere = false;
        DefinitionId? unknown = null;
        if (activator is { } who)
        {
            Look(who);
        }
        foreach (string role in plan.RequiredRoles)
        {
            if (role != LevelTriggers.Activator && !plan.IsActor(role) && !_options.Roles.ContainsKey(role) && !plan.HeldLater.Contains(role) && DefinitionId.TryCreate(role, out DefinitionId name))
            {
                Look(name);
            }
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
            world.Attach(world.Entity, new PlayAgain(one.Scene, one.Activator, one.Origin));
        }
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Narrative.Triggers;
using Ore.Simulation;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>How a scene waits while its people are away, see <see cref="SceneWhileAway.Waits"/>.</content>
public sealed partial class LevelScenes
{
    /// <summary>Whether a scene waits, now that somebody with a role in it leaves. Whoever was let go is missed only by a step that is about them.</summary>
    [NoAllocation]
    internal bool WaitsWithout(WorldView world, EntityId run, string role)
    {
        if (PlanOf(world, run) is not { WaitsWhileAway: true } plan || plan.IsOptional(role))
        {
            return false;
        }
        if (!IsFree(world, run, plan, role))
        {
            return true;
        }
        List<EntityId> lines = SceneLists.Of(world).Lines;
        FindLines(world, run, lines);
        foreach (EntityId line in lines)
        {
            if (world.TryGetState(line, out LineState state) && plan.GetLine(((SceneLine)world.GetParameters(line)).Line) is { } steps && state.Index < steps.Count && steps[state.Index].IsAbout(role))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The role of somebody whom a step is about and for whom a scene waits: they are away, or are back and have no part any more, which only a "hold" gives them again. Null for nobody.</summary>
    /// <param name="world">The world.</param>
    /// <param name="run">The scene at work.</param>
    /// <param name="step">The step.</param>
    /// <param name="hasBegun">Whether it is on, so that its condition does not matter any more.</param>
    [NoAllocation]
    internal string? FindAwaited(WorldView world, EntityId run, PlannedStep step, bool hasBegun)
    {
        if (PlanOf(world, run) is not { WaitsWhileAway: true } plan)
        {
            return null;
        }
        for (int index = 0; index < plan.RequiredRoles.Count; index++)
        {
            string role = plan.RequiredRoles[index];
            if ((step.IsAbout(role) || step.IsLeftOutWithout(role)) && !plan.IsActor(role) && IsAwaited(world, run, plan, role, step.Kind == StepKind.Hold) && (hasBegun || MayApply(world, run, step, role)))
            {
                return role;
            }
        }
        return null;
    }

    // Whether the condition of a step holds, or reads somebody who is not there, so that nobody can say it.
    [IgnoreAllocation]
    private bool MayApply(WorldView world, EntityId run, PlannedStep step, string role)
    {
        if (step.Action is not { } action || step.Step.When is not { } when || Names.RolesIn(when).Contains(role))
        {
            return true;
        }
        try
        {
            return action.Applies(ScopeOf(world, run));
        }
        catch (Exception)
        {
            // The step tells it as it begins.
            return false;
        }
    }

    // Asked when a step begins that is about them.
    [IgnoreAllocation]
    private bool IsAwaited(WorldView world, EntityId run, ScenePlan plan, string role, bool isToBeHeld)
    {
        EntityId who = FindWhoHas(world, run, role);
        return !world.Exists(who) ? IsToBeMade(world, plan, role)
            : !world.IsDead(who) && (world.IsAway(who) || (!isToBeHeld && !HasPart(world, run, who, role) && CheckFree(world, role, who, isHeld: false, plan.Scene.Priority) is null));
    }

    // Also somebody who was made anew since they were let go.
    private EntityId FindWhoHas(WorldView world, EntityId run, string role) =>
        FindInScene(world, run, role) is var who && who != default ? who : FindWho(world, role, ActivatorOf(world, run));

    private bool IsToBeMade(WorldView world, ScenePlan plan, string role) =>
        role != LevelTriggers.Activator && !_options.Roles.ContainsKey(role) && WorldRegions.WillBeMade(world, plan.IdOf(role));

    /// <summary>Takes down where a scene is that is to wait for somebody, with whoever else has lost their part, so that they get it again. Null if its last step is done.</summary>
    /// <param name="world">The world.</param>
    /// <param name="run">The scene at work.</param>
    /// <param name="role">For whom it waits, also if they were let go.</param>
    // Once each time when a scene is put aside.
    [IgnoreAllocation]
    internal ScenePlace? TakePlaceToWait(WorldView world, EntityId run, string role)
    {
        if (PlanOf(world, run) is not { } plan || TakePlaceOf(world, run, plan) is not { } place)
        {
            return null;
        }
        return place with
        {
            Wanted = UInt128.One << plan.NumberOfRole(role),
            Cast = [.. place.Cast, .. plan.Scene.Roles.Where(one => !one.Value.IsMade && place.Find(one.Key) is null).Select(one => TakeWithoutPart(world, run, plan, place, one.Key)).OfType<SavedMember>()],
        };
    }

    private SavedMember? TakeWithoutPart(WorldView world, EntityId run, ScenePlan plan, ScenePlace place, string role)
    {
        EntityId who = FindWhoHas(world, run, role);
        if (world.Exists(who) ? world.IsDead(who) : !IsToBeMade(world, plan, role))
        {
            return null;
        }
        SavedMember member = NewMember(world, role, who);
        return IsHeldFrom(plan, role, place) && world.TryGetPosition(who, out Vector3 at) ? member with { At = at, Facing = world.GetFacing(who) } : member;
    }

    /// <summary>Whether a rule is a scene that waits in the world in which it was on, so that what it plays was on before whatever is on now.</summary>
    [NoAllocation]
    internal static bool IsToGoOn(WorldView world, EntityId rule) => world.Exists(rule) && world.GetParameters(rule) is PlayAgain { IsOfSave: false };

    /// <summary>Whether somebody is away or not free whom a scene needs to go on in the world in which it was on.</summary>
    /// <param name="plan">The scene.</param>
    /// <param name="world">The world.</param>
    /// <param name="waiting">The <see cref="PlayAgain"/>.</param>
    /// <param name="place">Where it goes on.</param>
    /// <param name="lost">The role of somebody who is dead or never comes back, or null.</param>
    // Asked twice a second for each that waits, so it reads only names.
    [NoAllocation]
    internal bool IsAnybodyMissing(ScenePlan plan, WorldView world, EntityId waiting, ScenePlace place, out string? lost)
    {
        lost = null;
        bool isMissing = false;
        for (int index = 0; index < place.Cast.Count; index++)
        {
            SavedMember member = place.Cast[index];
            if (member.Role is not { } role || plan.IsActor(role) || !IsNeeded(plan, role, place))
            {
                continue;
            }
            bool isActivator = role == LevelTriggers.Activator;
            DefinitionId? name = isActivator ? ((PlayAgain)world.GetParameters(waiting)).Activator : _options.Roles.ContainsKey(role) ? member.Name : plan.IdOf(role);
            EntityId who = isActivator ? WhoSetOff(world, waiting) : name is { } its && world.TryFind(its, out EntityId found) ? found : default;
            if (who != default ? world.IsDead(who) : name is { } gone ? !WorldRegions.WillBeMade(world, gone) : isActivator)
            {
                lost = role;
                return false;
            }
            isMissing |= who != default ? world.IsAway(who) || (IsHeldFrom(plan, role, place) && IsBusy(world, who, plan.Scene.Priority)) : name is not null;
        }
        return isMissing;
    }

    private bool IsBusy(WorldView world, EntityId who, int priority) => IsTaken(world, who, Holds, priority) || _options.Refuse?.Invoke(world, who) is not null;

    /// <summary>The same place, where only those are put where they stood who were made anew while the scene waited. The others stand where they fell asleep, or went where they wanted, and would be seen to jump.</summary>
    /// <param name="plan">The scene.</param>
    /// <param name="world">The world.</param>
    /// <param name="place">Where the scene goes on.</param>
    /// <param name="activator">Who set it off.</param>
    /// <param name="waiting">The rule that waits, which was there before whoever was made anew.</param>
    internal ScenePlace LeaveWhoStayed(ScenePlan plan, WorldView world, ScenePlace place, EntityId activator, EntityId waiting) => place with
    {
        Cast = [.. place.Cast.Select(member => member.Role is { } role && !plan.IsActor(role) && FindWho(world, role, activator, place).WasCreatedBefore(waiting) ? member with { At = null } : member)],
    };
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Narrative.Triggers;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>Who has which role of a scene, and whether they can take part.</content>
public sealed partial class LevelScenes
{
    private static readonly Refusal CameraTaken = new("another scene has the camera") { Kind = new("scenes:camera-taken") };

    /// <summary>What keeps somebody in a scene at work, with their roles.</summary>
    internal static List<(EntityId Part, string? Role)> FindParts(WorldView world, EntityId run, EntityId who)
    {
        List<(EntityId, string?)> parts = [];
        if (world.Exists(who))
        {
            List<EntityId> rules = [];
            world.FindRules(who, rules);
            foreach (EntityId rule in rules)
            {
                if (world.GetParameters(rule) is InScene part && part.Run == run)
                {
                    parts.Add((rule, part.Role));
                }
            }
        }
        return parts;
    }

    /// <summary>Who has a role in a cast, in which nobody shares one. Null for nobody.</summary>
    [NoAllocation]
    internal static SceneMember? FindMember(IReadOnlyList<SceneMember> cast, string? role)
    {
        for (int index = 0; index < cast.Count; index++)
        {
            if (cast[index].Role == role)
            {
                return cast[index];
            }
        }
        return null;
    }

    /// <summary>Whether somebody has a role in a scene, and cannot take part.</summary>
    [NoAllocation]
    internal bool IsMissing(WorldView world, EntityId run, string role)
    {
        if (PlanOf(world, run) is not { } plan || !plan.Scene.Roles.ContainsKey(role))
        {
            return false;
        }
        return !(FindMember(((RunScene)world.GetParameters(run)).Cast, role) is { } member && HasPart(world, run, member.Who, role))
            && FindLate(world, run, plan, role) == default;
    }

    /// <summary>Whether a scene at work reaches whoever has an optional role and takes no part, by a command that is no order.</summary>
    /// <param name="world">The world.</param>
    /// <param name="run">The scene at work.</param>
    /// <param name="role">The role.</param>
    /// <param name="who">Who it is, or the default for a thing of a level that is made for the command by its name.</param>
    internal bool CanReach(WorldView world, EntityId run, string role, out EntityId who)
    {
        who = default;
        return PlanOf(world, run) is { } plan && CanReach(world, plan, ((RunScene)world.GetParameters(run)).Cast, ActivatorOf(world, run), run, role, out who);
    }

    // Those who sleep where they are or are not in the world, and those who are back. Whoever is dead, on a journey or busy elsewhere is left alone.
    private bool CanReach(WorldView world, ScenePlan plan, IReadOnlyList<SceneMember> cast, EntityId activator, EntityId run, string role, out EntityId who)
    {
        who = default;
        if (!plan.IsOptional(role))
        {
            return false;
        }
        if (Names.Roles.Contains(role))
        {
            who = FindMember(cast, role)?.Who ?? FindWho(world, role, activator);
        }
        else if (DefinitionId.TryCreate(role, out DefinitionId name) && !world.TryFind(name, out who))
        {
            return _places.TryFind(world, name, out _);
        }
        return IsAsleep(world, who) ? !world.IsDead(who) : CheckFree(world, role, who, isHeld: true, plan.Scene.Priority, run) is null;
    }

    private static bool IsAsleep(WorldView world, EntityId who) => world.Exists(who) && world.IsAway(who) && world.StaysInVolumes(who);

    /// <summary>Whether whoever has an optional role is away when a scene has ended, and can be reached all the same.</summary>
    internal bool IsAbsent(WorldView world, ScenePlan plan, EndScene end, string role) =>
        CanReach(world, plan, end.Cast, end.Activator, default, role, out EntityId who) && (who == default || world.IsAway(who));

    /// <summary>The scope of an action with those of its roles added who take no part and are reached all the same, or null if there are none.</summary>
    // Made when a step of a scene starts, as its scope is.
    [IgnoreAllocation]
    internal FactScope? AddAbsent(WorldView world, EntityId run, PlannedAction action, FactScope scope) => PlanOf(world, run) is { } plan
        ? AddAbsent(world, plan, ((RunScene)world.GetParameters(run)).Cast, ActivatorOf(world, run), run, action, scope)
        : null;

    /// <summary>The same for what a scene does afterwards.</summary>
    internal FactScope? AddAbsent(WorldView world, ScenePlan plan, EndScene end, PlannedAction action, FactScope scope) =>
        AddAbsent(world, plan, end.Cast, end.Activator, default, action, scope);

    private FactScope? AddAbsent(WorldView world, ScenePlan plan, IReadOnlyList<SceneMember> cast, EntityId activator, EntityId run, PlannedAction action, FactScope scope)
    {
        List<(string Role, EntityId Who)> absent = [];
        foreach (string role in action.Roles.Distinct())
        {
            if (!scope.Has(role) && CanReach(world, plan, cast, activator, run, role, out EntityId who))
            {
                absent.Add((role, who));
            }
        }
        return absent.Count == 0 ? null
            : new FactScope(Names, world, [.. plan.Scene.Roles.Keys.Append(OwnScene).Where(scope.Has).Select(role => (role, scope[role])), .. absent]) { Origin = scope.Origin };
    }

    /// <summary>Everybody who has a role in a scene at work, also those who came to it later.</summary>
    internal void AddCast(WorldView world, EntityId run, List<SceneMember> cast)
    {
        IReadOnlyList<SceneMember> first = ((RunScene)world.GetParameters(run)).Cast;
        if (PlanOf(world, run) is not { HeldBySteps.Count: > 0 } plan)
        {
            cast.AddRange(first);
            return;
        }
        foreach (string role in plan.HeldBySteps)
        {
            if (FindLate(world, run, plan, role) is var late && late != default)
            {
                cast.Add(new SceneMember(role, late, IsHeld: true));
            }
        }
        cast.AddRange(first.Where(one => FindMember(cast, one.Role) is null));
    }

    /// <summary>Who has a role that a step holds, by the part that they have, since the cast has only those of the start. The default for nobody.</summary>
    [NoAllocation]
    private static EntityId FindLate(WorldView world, EntityId run, ScenePlan plan, string role)
    {
        for (int index = 0; index < plan.HeldBySteps.Count; index++)
        {
            if (plan.HeldBySteps[index] == role)
            {
                List<EntityId> parts = SceneLists.Of(world).Parts;
                world.FindRulesAttachedBy(run, parts);
                foreach (EntityId part in parts)
                {
                    if (world.GetParameters(part) is InScene at && at.Role == role)
                    {
                        return world.GetOwner(part);
                    }
                }
            }
        }
        return default;
    }

    /// <summary>Whom a step holds for a role, and why it cannot now.</summary>
    internal (EntityId Who, Refusal? Why) FindToHold(WorldView world, EntityId run, ScenePlan plan, string role)
    {
        EntityId who = FindWhoHas(world, run, role);
        return (who, CheckFree(world, role, who, isHeld: true, plan.Scene.Priority, run));
    }

    /// <summary>Whether somebody has the part that a role gives in a scene.</summary>
    [NoAllocation]
    internal static bool HasPart(WorldView world, EntityId run, EntityId who, string? role)
    {
        if (!world.Exists(who))
        {
            return false;
        }
        List<EntityId> rules = SceneLists.Of(world).Parts;
        world.FindRules(who, rules);
        for (int index = 0; index < rules.Count; index++)
        {
            if (world.GetParameters(rules[index]) is InScene part && part.Run == run && part.Role == role)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a scene has lost somebody without whom it does not go on, so that it is about to be broken off.</summary>
    [NoAllocation]
    internal bool LacksSomebody(WorldView world, EntityId run)
    {
        if (PlanOf(world, run) is not { } plan)
        {
            return false;
        }
        for (int index = 0; index < plan.RequiredRoles.Count; index++)
        {
            if (IsMissing(world, run, plan.RequiredRoles[index]) && !IsFree(world, run, plan, plan.RequiredRoles[index]))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Who has which role of the game in a scene at work, for reading conditions. Give it back with <see cref="FactScope.Return"/>.</summary>
    [NoAllocation]
    internal FactScope RentScopeOf(WorldView world, EntityId run)
    {
        int count = FillRoles(world, run);
        FactScope scope = FactScope.Rent(Names, world, SceneLists.Of(world).Roles.AsSpan(0, count));
        scope.Origin = OriginOf(world, run);
        return scope;
    }

    [NoAllocation]
    private static PlaceOrigin? OriginOf(WorldView world, EntityId run) => world.Exists(run) ? ((RunScene)world.GetParameters(run)).Origin : null;

    /// <summary>Who is meant by some names in what the camera shows, also those who have been let go. Give it back.</summary>
    [NoAllocation]
    private FactScope RentScopeOf(WorldView world, EntityId run, IReadOnlyList<string> names)
    {
        SceneLists lists = SceneLists.Of(world);
        if (lists.Roles.Length < names.Count)
        {
            GrowRoles(lists, names.Count);
        }
        int count = 0;
        for (int index = 0; index < names.Count; index++)
        {
            if (Names.Roles.Contains(names[index]) && FindInScene(world, run, names[index]) is var who && who != default)
            {
                lists.Roles[count++] = (names[index], who);
            }
        }
        FactScope scope = FactScope.Rent(Names, world, lists.Roles.AsSpan(0, count));
        scope.Origin = OriginOf(world, run);
        return scope;
    }

    /// <summary>As <see cref="RentScopeOf(WorldView, EntityId)"/>, for a command, which may keep the scope for its callbacks, so it is not given back.</summary>
    // Made when a step of a scene starts a command, not at each step.
    [IgnoreAllocation]
    internal FactScope ScopeOf(WorldView world, EntityId run)
    {
        int count = FillRoles(world, run);
        return new FactScope(Names, world, SceneLists.Of(world).Roles.AsSpan(0, count)) { Origin = OriginOf(world, run) };
    }

    [NoAllocation]
    private int FillRoles(WorldView world, EntityId run)
    {
        IReadOnlyList<SceneMember> cast = world.Exists(run) ? ((RunScene)world.GetParameters(run)).Cast : [];
        ScenePlan? plan = PlanOf(world, run);
        IReadOnlyList<string> later = plan?.HeldBySteps ?? [];
        SceneLists lists = SceneLists.Of(world);
        if (lists.Roles.Length < cast.Count + later.Count + 1)
        {
            GrowRoles(lists, cast.Count + later.Count + 1);
        }
        int count = 0;
        if (plan?.AsksForMoments == true)
        {
            lists.Roles[count++] = (OwnScene, run);
        }
        for (int index = 0; index < cast.Count; index++)
        {
            SceneMember one = cast[index];
            if (Names.Roles.Contains(one.Role) && HasPart(world, run, one.Who, one.Role))
            {
                lists.Roles[count++] = (one.Role, one.Who);
            }
        }
        int first = count;
        for (int index = 0; index < later.Count; index++)
        {
            if (Names.Roles.Contains(later[index]) && !HasRole(lists.Roles, first, later[index]) && FindLate(world, run, plan!, later[index]) is var late && late != default)
            {
                lists.Roles[count++] = (later[index], late);
            }
        }
        return count;

        static bool HasRole((string Role, EntityId)[] roles, int count, string role)
        {
            for (int index = 0; index < count; index++)
            {
                if (roles[index].Role == role)
                {
                    return true;
                }
            }
            return false;
        }
    }

    // Made when a scene has more people than any before.
    [IgnoreAllocation]
    private static void GrowRoles(SceneLists lists, int size) => lists.Roles = new (string, EntityId)[size];

    /// <summary>Finds who has the roles of a scene.</summary>
    /// <param name="plan">The scene.</param>
    /// <param name="world">The world.</param>
    /// <param name="activator">Who sets it off, or the default for nobody.</param>
    /// <param name="cast">Gets them. The actors of the scene are among them once they are on the stage.</param>
    /// <param name="isStageOpen">Whether those have left whom the stage does without. They keep a role that no step names.</param>
    /// <param name="place">Where it goes on, or null. Whoever had no part any more gets none then.</param>
    /// <returns>Why somebody who is needed cannot take part, or null.</returns>
    internal Refusal? FindCast(ScenePlan plan, WorldView world, EntityId activator, List<SceneMember> cast, bool isStageOpen = false, ScenePlace? place = null)
    {
        Refusal? missing = null;
        foreach ((string role, SceneRole settings) in plan.Scene.Roles)
        {
            bool isHeld = place is null ? settings.Held : IsHeldFrom(plan, role, place);
            if (place is not null && place.Find(role) is null)
            {
                continue;
            }
            if (settings.IsMade)
            {
                if (world.TryFind(new(role), out EntityId actor) && !world.IsAway(actor))
                {
                    cast.Add(new SceneMember(role, actor, isHeld));
                }
                continue;
            }
            EntityId who = FindWho(world, role, activator, place);
            if (isStageOpen && IsAsleep(world, who) && plan.OnlyWatches(role))
            {
                cast.Add(new SceneMember(role, who, IsHeld: false));
            }
            else if (CheckFree(world, role, who, isHeld, plan.Scene.Priority) is not { } why)
            {
                cast.Add(new SceneMember(role, who, isHeld));
            }
            else if (IsNeeded(plan, role, place))
            {
                missing ??= why;
            }
        }
        return missing is not null ? missing
            : place?.IsWithoutCamera != true && FindCamera(plan, world, cast) is var camera && camera != default && IsTaken(world, camera, Camera, plan.Scene.Priority)
            ? CameraTaken
            : null;
    }

    /// <summary>Whether a scene that goes on holds whoever has a role.</summary>
    private static bool IsHeldFrom(ScenePlan plan, string role, ScenePlace place) => !place.IsFree(plan, role) && (plan.Scene.Roles[role].Held || plan.HeldLater.Contains(role));

    /// <summary>Finds who has the roles of a scene that waits, also those who are away, for what it does afterwards.</summary>
    internal List<SceneMember> FindAllOf(ScenePlan plan, WorldView world, EntityId activator, ScenePlace place) =>
        [.. plan.Scene.Roles.Where(static role => !role.Value.IsMade).Select(role => new SceneMember(role.Key, FindWho(world, role.Key, activator, place), IsHeld: false)).Where(one => world.Exists(one.Who))];

    /// <summary>Whose camera a scene takes.</summary>
    internal static EntityId FindCamera(ScenePlan plan, WorldView world, List<SceneMember> cast)
    {
        EntityId who = FindMember(cast, plan.Scene.TakesCamera)?.Who ?? default;
        return who != default && world.TryGetGroup(who, out EntityId group) ? group : who;
    }

    /// <summary>Whether everybody whom a scene needs can take part now.</summary>
    // Asked for a scene of a save alone, a few times in each second until it begins.
    [IgnoreAllocation]
    internal bool CanFindCast(ScenePlan plan, WorldView world, EntityId activator, ScenePlace? place) => FindCast(plan, world, activator, [], place: place) is null;

    /// <summary>The roles without which a scene does not begin or, from a place in it, does not go on.</summary>
    private static IEnumerable<string> FindNeeded(ScenePlan plan, ScenePlace? place) => plan.Scene.Roles.Keys.Where(role => IsNeeded(plan, role, place));

    private static bool IsNeeded(ScenePlan plan, string role, ScenePlace? place) =>
        !plan.IsOptional(role) && (place is null ? !plan.HeldLater.Contains(role) : place.Needs(plan, role) && place.Find(role) is not null);

    /// <summary>Whether a scene cannot begin without an activator, or cannot go on from a place in it.</summary>
    internal bool NeedsActivator(DefinitionId scene, ScenePlace? place = null) =>
        GetPlan(scene) is { } plan && plan.Scene.Roles.ContainsKey(LevelTriggers.Activator) && IsNeeded(plan, LevelTriggers.Activator, place);

    internal EntityId FindWho(WorldView world, string role, EntityId activator) => role == LevelTriggers.Activator ? activator
        : _options.Roles.TryGetValue(role, out Func<WorldView, EntityId, EntityId>? find) ? find(world, activator)
        : DefinitionId.TryCreate(role, out DefinitionId id) && world.TryFind(id, out EntityId thing) ? thing
        : default;

    /// <summary>The same for a scene that goes on: whoever had a role that the game names, if they are there, or else whom the game names now.</summary>
    internal EntityId FindWho(WorldView world, string role, EntityId activator, ScenePlace? place) =>
        place?.Find(role)?.Name is { } name && world.TryFind(name, out EntityId who) && !world.IsAway(who) && !world.IsDead(who) ? who : FindWho(world, role, activator);

    /// <summary>Finds somebody or something by a role of the scene or a name of a level, or gives the default.</summary>
    internal EntityId FindInScene(WorldView world, EntityId run, string name)
    {
        if (PlanOf(world, run) is { } plan && FindLate(world, run, plan, name) is var late && late != default)
        {
            return late;
        }
        EntityId who = FindMember(((RunScene)world.GetParameters(run)).Cast, name)?.Who ?? FindWho(world, name, ActivatorOf(world, run));
        return world.Exists(who) ? who : default;
    }

    /// <summary>Whether a scene at work holds somebody.</summary>
    internal static bool IsHeldBy(WorldView world, EntityId who, ConditionKind holds, EntityId run)
    {
        foreach (HeldClaim claim in world.GetClaims(who, holds))
        {
            if (claim.Rule == run)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsTaken(WorldView world, EntityId who, ConditionKind kind, int priority, EntityId except = default)
    {
        foreach (HeldClaim claim in world.GetClaims(who, kind))
        {
            if (claim.Priority >= priority && (except == default || claim.Rule != except))
            {
                return true;
            }
        }
        return false;
    }

    private Refusal? CheckFree(WorldView world, string role, EntityId who, bool isHeld, int priority, EntityId run = default)
    {
        if (!world.Exists(who) || world.IsAway(who) || world.Check(new Attach(who, new InScene(default, role))) is not null)
        {
            return new Refusal($"'{role}' is not there") { Kind = Refusal.Gone.Kind };
        }
        if (!isHeld)
        {
            return null;
        }
        if (IsTaken(world, who, Holds, priority, run))
        {
            return new Refusal("'{Subject}' is in another scene") { Kind = new("scenes:busy"), Subject = role };
        }
        return _options.Refuse?.Invoke(world, who) is { } why ? new Refusal($"'{role}' is not free: {why.Reason}") { Kind = why.Kind == default ? new("scenes:not-free") : why.Kind } : null;
    }
}

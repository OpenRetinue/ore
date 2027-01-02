// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Commands;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Staging;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>Where a scene is, for a save at a waypoint or while it waits, and how it goes on from there.</content>
public sealed partial class LevelScenes
{
    /// <summary>Takes down where a scene is. One that waits for its people is still where the save before had it. Null for one that begins from its first step.</summary>
    private ScenePlace? TakePlace(WorldView world, EntityId play)
    {
        PlayScene its = (PlayScene)world.GetParameters(play);
        if (GetPlan(its.Scene) is not { Scene.AfterLoad: SceneAfterLoad.GoesOn } plan)
        {
            return null;
        }
        if (!world.TryGetState(play, out PlayState state) || state.Run is not { } running || !world.TryResolve(running, out EntityId run))
        {
            return its.Place;
        }
        return TakePlaceOf(world, run, plan) ?? its.Place;
    }

    // Null if the last step is done.
    private ScenePlace? TakePlaceOf(WorldView world, EntityId run, ScenePlan plan)
    {
        if (!world.TryGetState(run, out RunState at))
        {
            return null;
        }
        List<EntityId> attached = [];
        world.FindRulesAttachedBy(run, attached);
        EntityId main = attached.Find(rule => world.GetParameters(rule) is SceneLine);
        return main == default ? null : new(plan.Fingerprint, TakeLine(world, main))
        {
            Signals = at.Signals,
            Moments = at.Moments,
            Free = at.Free,
            Places = at.Places,
            IsCameraBack = at.IsCameraBack,
            IsCameraLost = plan.Scene.TakesCamera is not null && !IsHeldBy(world, ((RunScene)world.GetParameters(run)).Camera, Camera, run),
            Failures = at.Failures,
            Cast = [.. attached.Where(rule => world.GetParameters(rule) is InScene).Select(part => TakeMember(world, run, plan, part)), .. TakeThoseOffStage(world, run, plan)],
            Gifts = [.. TakeGifts(world, run, plan, at.Gifts, attached.Exists(rule => world.GetParameters(rule) is InScene { Role: null }))],
            Shown = [.. TakeShown(world, run)],
        };
    }

    /// <summary>Where a scene that waits goes on, or null for its first step. After a change of its steps nobody knows where it was.</summary>
    internal static ScenePlace? PlaceOf(ScenePlan plan, PlayAgain again) => again.Place?.Plan == plan.Fingerprint && (!again.IsOfSave || plan.Scene.AfterLoad == SceneAfterLoad.GoesOn) ? again.Place : null;

    private static SavedLine TakeLine(WorldView world, EntityId id)
    {
        List<EntityId> attached = [];
        world.FindRulesAttachedBy(id, attached);
        _ = world.TryGetState(id, out LineState state);
        string line = ((SceneLine)world.GetParameters(id)).Line;
        // The step counts as done, or the blow would come twice. What was still to come of it is left out.
        if (state.Order is { } order && world.TryResolve(order, out EntityId use) && Abilities.IsPastWindUp(world, use))
        {
            return new(line, state.Index + 1) { Signals = state.Signals };
        }
        return new(line, state.Index)
        {
            Seconds = world.GetSecondsOfTimer(id, LineTimer.Begin) is null ? SecondsSince(world, state.Since) : null,
            Signals = state.Signals,
            Heard = state.Heard,
            HasFailed = state.HasFailed,
            Next = state.Next,
            Lines = [.. attached.Where(rule => world.GetParameters(rule) is SceneLine).Select(line => TakeLine(world, line))],
        };
    }

    private SavedMember TakeMember(WorldView world, EntityId run, ScenePlan plan, EntityId part)
    {
        EntityId who = world.GetOwner(part);
        string? role = ((InScene)world.GetParameters(part)).Role;
        SavedMember member = NewMember(world, role, who);
        if (role is not null && plan.IsProp(role))
        {
            return member with { To = StagedProps.FindGoal(world, who) is { } goal ? WriteGoal(world, run, goal) : null, Scale = StagedProps.GetScale(world, who) };
        }
        return ((role is not null && plan.IsActor(role)) || IsHeldBy(world, who, Holds, run)) && world.TryGetPosition(who, out Vector3 at) ? member with { At = at, Facing = world.GetFacing(who) } : member;
    }

    private SavedMember NewMember(WorldView world, string? role, EntityId who) =>
        new(role, (role is null || _options.Roles.ContainsKey(role)) && world.TryGetName(who, out DefinitionId name) ? name : null);

    // They have a role without a part, and what comes afterwards can be about them.
    private IEnumerable<SavedMember> TakeThoseOffStage(WorldView world, EntityId run, ScenePlan plan) => plan.Scene.EmptyStage is null ? []
        : ((RunScene)world.GetParameters(run)).Cast.Where(one => plan.OnlyWatches(one.Role) && !HasPart(world, run, one.Who, one.Role) && IsAsleep(world, one.Who) && !world.IsDead(one.Who))
            .Select(one => NewMember(world, one.Role, one.Who));

    // While nobody is under control, what was attached to them is for whoever joins them later.
    private IEnumerable<SavedGift> TakeGifts(WorldView world, EntityId run, ScenePlan plan, ulong toControlled, bool isAnybodyControlled)
    {
        foreach (PlannedStep step in plan.Attaching.Where(step => (toControlled & 1ul << step.Number) != 0 && !isAnybodyControlled && !IsControlBack(world, run, plan)))
        {
            yield return new(step.Place, []);
        }
        List<SceneGift> gifts = [];
        world.GetList(run, Gifts, gifts);
        foreach (IGrouping<string, SceneGift> begun in gifts.GroupBy(static gift => gift.Step))
        {
            HashSet<EntityId> who = [.. begun.Select(gift => world.TryResolve(gift.Rule, out EntityId rule) ? world.GetOwner(rule) : default).Where(static one => one != default)];
            if (who.Count > 0 && plan.FindGiving(begun.Key) is { } step)
            {
                yield return new(begun.Key, [.. (step.Action?.Command?.Names ?? []).Where(name => who.Contains(FindInScene(world, run, name))).Distinct()]);
            }
        }
    }

    private IEnumerable<SavedShownStep> TakeShown(WorldView world, EntityId run)
    {
        List<ShownStep> shown = [];
        world.GetList(run, ShownSteps, shown);
        return shown.Select(one => new SavedShownStep(one.Number, SecondsSince(world, one.Since), one.At, one.From, SecondsSince(world, one.Began)));
    }

    /// <summary>What a scene shows that goes on, in the ticks of its new world.</summary>
    internal static ShownStep[] ShownOf(WorldView world, ScenePlace place) =>
        [.. place.Shown.Select(one => new ShownStep(one.Number, TickBefore(world, one.Seconds), one.At, one.From, TickBefore(world, one.SecondsSinceBegan)))];

    private static double SecondsSince(WorldView world, long tick) => (world.Tick - tick) / (double)world.TicksPerSecond;

    /// <summary>The tick that was so many seconds ago, which can be before the world began.</summary>
    internal static long TickBefore(WorldView world, double seconds) => world.Tick - (long)Math.Round(seconds * world.TicksPerSecond);

    /// <summary>Where those stood whom a scene held that goes on. Its actors are made where they stood.</summary>
    internal List<BodyPlacement> FindWhereTheyStood(WorldView world, ScenePlan plan, ScenePlace place, IReadOnlyList<SceneMember> cast)
    {
        List<BodyPlacement> all = [];
        foreach (SavedMember member in place.Cast)
        {
            EntityId who = member.Role is { } role ? plan.IsActor(role) ? default : FindMember(cast, role)?.Who ?? default
                : member.Name is { } name && world.TryFind(name, out EntityId found) ? found : default;
            // Somebody else may have a role that the game names.
            bool isOther = member.Role is { } its && _options.Roles.ContainsKey(its) && (member.Name is not { } then || !world.TryGetName(who, out DefinitionId now) || now != then);
            if (member.At is { } at && !isOther && !all.Exists(one => one.Body == who) && BodyPlacement.FindAt(world, who, at, member.Facing) is { } placement)
            {
                all.Add(placement);
            }
        }
        return all;
    }

    /// <summary>Whom a scene makes: those of its actors who were still there, where they stood, or all of them.</summary>
    internal static IReadOnlyList<PlannedActor> FindActors(ScenePlan plan, ScenePlace? place) => place is null ? plan.Actors
        : [.. plan.Actors.Select(actor => (Actor: actor, Was: place.Find(actor.Name.Value))).Where(static one => one.Was is not null)
            .Select(static one => one is { Actor.At: not null, Was.At: { } at } ? one.Actor with { At = WrittenPlace.FromPoint(at), Facing = one.Was.Facing } : one.Actor)];

    /// <summary>The points that have to be there before a scene can begin.</summary>
    internal IEnumerable<Vector3> FindStagePoints(WorldView world, ScenePlan plan, ScenePlace? place, PlaceOrigin? origin) => place is null
        ? plan.StagePlaces.Select(at => FindPoint(world, at, origin))
        : FindActors(plan, place).Select(static actor => actor.At).OfType<WrittenPlace>().Select(at => FindPoint(world, at, null)).Concat(FindMiddle(world, plan, origin) is { } middle ? [middle] : []);

    // As content writes the place of a prop, with the roles that they have now. Null if one of them has no name.
    private string? WriteGoal(WorldView world, EntityId run, PlaceOnBody goal)
    {
        object? first = goal.Point is { } point ? Write(point) : WriteEnd(goal.First);
        object? place = goal.Second is not { } second ? first : first is not null && WriteEnd(second) is { } other ? new { between = new[] { first, other }, share = goal.Share } : null;
        return place is null ? null : place as string ?? JsonSerializer.Serialize(place);

        object? WriteEnd(BodyAnchor end) => end.Point is { } at ? Write(at) : FindName(end.Of) is not { } of ? null
            : end.Bone is { } bone ? new { of, bone }
            : end.Offset is { } offset ? new { of, right = offset.Right, up = offset.Up, forward = offset.Ahead }
            : of;

        static float[] Write(Vector3 at) => [at.X, at.Y, at.Z];

        string? FindName(EntityId who)
        {
            List<SceneMember> cast = [];
            AddCast(world, run, cast);
            return cast.Find(one => one.Who == who)?.Role ?? (world.Exists(who) && world.TryGetName(who, out DefinitionId name) ? name.Value : null);
        }
    }

    /// <summary>Binds a rule that the command of a step begins to the scene: to the part of whoever gets it in the role that the step names, so that it ends also when the scene lets that one go, and to the round of the step.</summary>
    // The lists are made for a command that a scene gives once.
    [IgnoreAllocation]
    internal static Attach BindToScene(WorldView world, EntityId run, PlannedStep? step, in Attach attach)
    {
        IReadOnlyList<string> names = step?.Action?.Command?.Names ?? [];
        EntityId part = FindParts(world, run, attach.Owner).OrderByDescending(one => one.Role is { } role && names.Contains(role)).FirstOrDefault().Part;
        EntityId holder = part == default ? run : part;
        EntityId round = step is null ? default : FindRound(world, run, step);
        return attach with { BoundTo = round == default ? [holder] : [holder, round] };
    }
}

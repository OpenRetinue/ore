// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>Who joins and leaves a group such as the party, for groups with <see cref="RosterLimits"/>.</summary>
public sealed partial class Roster
{
    private static readonly Refusal NoRoster = new("they are in no group with a roster") { Kind = new("roster:none") };
    private static readonly Refusal IsMember = new("they are a member already") { Kind = new("ore:same-as-present") };
    private static readonly Refusal Gone = new("they are gone") { Kind = new("ore:gone") };
    private static readonly Refusal Dead = new("they are dead") { Kind = new("ore:dead") };
    private static readonly Refusal Away = new("they are away") { Kind = new("ore:away") };
    private static readonly Refusal NotUp = new("they are not up") { Kind = new("ore:not-up") };
    private static readonly Refusal Stays = new("they do not leave the group") { Kind = new("roster:stays") };
    private static readonly Refusal Last = new("nobody else in the group would be up") { Kind = new("roster:last") };
    private static readonly Refusal NoHome = new("no level has a place for them") { Kind = new("roster:no-home") };

    private readonly RosterOptions _options;
    private readonly ListKind<SavedReserveEntry> _reserve;
    private readonly ListKind<SavedNumber> _numbers;

    internal Roster(GameSetup setup, RosterOptions options, ListKind<SavedReserveEntry> reserve, ListKind<SavedNumber> numbers)
    {
        (Setup, _options, _reserve, _numbers) = (setup, options, reserve, numbers);
        Recruit = new RecruitOperation(this);
        Dismiss = new DismissOperation(this);
        Rejoin = new RejoinOperation(this);
        Enter = new EnterReserveOperation(this, reserve, numbers);
        Leave = new LeaveReserveOperation(reserve, numbers);
    }

    // What comes after the roster is not declared yet when it is made.
    internal GameSetup Setup { get; }

    /// <summary>Takes somebody into a group or its reserve. They belong to no level from then on, see <see cref="FreeFromLevels"/>, nor to the spawner that made them.</summary>
    public Operation<Recruit, Recruited> Recruit { get; }

    /// <summary>Lets a member leave.</summary>
    public Operation<Dismiss, LeaveDue> Dismiss { get; }

    /// <summary>Lets somebody come out of the reserve and join the group.</summary>
    public Operation<Rejoin, RejoinDue> Rejoin { get; }

    internal EnterReserveOperation Enter { get; }

    internal LeaveReserveOperation Leave { get; }

    internal TellOperation<Dismissed> TellDismissed { get; } = new(static told => told.Group);

    internal TellOperation<RejoinFailed> TellRejoinFailed { get; } = new(static told => told.Group);

    /// <summary>How many members a group can have now, or null for any number and for a group without a roster.</summary>
    public int? GetLimit(WorldView world, EntityId group)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Count(world, group, Find(world, group)?.Limit);
    }

    /// <summary>How many there can be in the reserve of a group now, or null for any number and for a group without a roster.</summary>
    public int? GetReserveLimit(WorldView world, EntityId group)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Count(world, group, Find(world, group)?.Reserve);
    }

    private int? Count(WorldView world, EntityId group, Formula? limit)
    {
        if (limit is null)
        {
            return null;
        }
        FactScope scope = FactScope.Rent(Setup.Facts, world, FactNames.Owner, group);
        double most = limit.Evaluate(scope);
        scope.Return();
        return double.IsNaN(most) ? 0 : (int)Math.Clamp(Math.Floor(most), 0, int.MaxValue);
    }

    /// <summary>Whether a member was dismissed, or somebody was recruited into the reserve, and goes as soon as nothing holds them.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who it is.</param>
    /// <param name="to">Where they will go.</param>
    public static bool TryGetLeaving(WorldView world, EntityId who, out LeavesTo to)
    {
        ArgumentNullException.ThrowIfNull(world);
        LeavesTo? found = FindLeaving(world, who, out _);
        to = found ?? default;
        return found is not null;
    }

    internal static LeavesTo? FindLeaving(WorldView world, EntityId who, out EntityId rule)
    {
        rule = default;
        if (!world.Exists(who))
        {
            return null;
        }
        using RentedList<EntityId> found = new();
        world.FindStack(who, LeavingRule.Stack, found.List);
        if (found.List.Count == 0)
        {
            return null;
        }
        rule = found.List[0];
        return ((Leaving)world.GetParameters(rule)).To;
    }

    internal Refusal? CheckJoining(WorldView world, EntityId group, EntityId who, RosterPlace to)
    {
        if (!world.Exists(who))
        {
            return Gone;
        }
        if (!world.TryGetBody(who, out _))
        {
            return Refusal.Mistake("only somebody with a body joins a group");
        }
        if (Find(world, group) is null)
        {
            return NoRoster;
        }
        if (world.TryGetGroup(who, out EntityId present) && present == group)
        {
            return to == RosterPlace.Reserve || FindLeaving(world, who, out _) is null ? IsMember : null;
        }
        if (world.IsDead(who))
        {
            return Dead;
        }
        if (world.IsAway(who) || world.IsAway(group))
        {
            return Away;
        }
        if (!world.IsUp(who))
        {
            return NotUp;
        }
        return (to == RosterPlace.Reserve ? CheckReserve(world, group, who) : CheckLimit(world, group))
            ?? _options.Needs(world, new RosterMove(group, who, Joins: true) { ToReserve = to == RosterPlace.Reserve });
    }

    private Refusal? CheckLimit(WorldView world, EntityId group) =>
        GetFreePlaces(world, group) == 0
            ? new Refusal("the group has all {Number} members that it can have") { Kind = new("roster:full"), Number = GetLimit(world, group) }
            : null;

    /// <summary>How many more members a group can have now, or null for any number and for a group without a roster.</summary>
    public int? GetFreePlaces(WorldView world, EntityId group)
    {
        if (GetLimit(world, group) is not { } limit)
        {
            return null;
        }
        using RentedList<EntityId> members = new();
        world.FindMembers(group, members.List);
        return Math.Max(0, limit - members.List.Count);
    }

    // Commands and functions name anybody in the group, or the group.
    internal static EntityId GroupOf(WorldView world, EntityId who) => world.TryGetGroup(who, out EntityId group) ? group : who;

    internal static bool HasRoster(WorldView world, EntityId group) => Find(world, group) is not null;

    internal Refusal? CheckLeaving(WorldView world, EntityId group, EntityId who, LeavesTo to)
    {
        if (!world.Exists(who))
        {
            return Gone;
        }
        if (!world.TryGetGroup(who, out EntityId present) || present != group || Find(world, group) is not { } limits)
        {
            return NoRoster;
        }
        if (limits.Stays is { } stays)
        {
            FactScope scope = FactScope.Rent(Setup.Facts, world, FactNames.Owner, who);
            bool isBound = stays.Holds(scope);
            scope.Return();
            if (isBound)
            {
                return Stays;
            }
        }
        if (IsLast(world, group, who))
        {
            return Last;
        }
        if (to == LeavesTo.Home)
        {
            if (!WorldRegions.HasHome(world, who))
            {
                return NoHome;
            }
            if (world.IsDead(who))
            {
                return Dead;
            }
            if (!Stands(world, who))
            {
                return NotUp;
            }
        }
        return (to == LeavesTo.Reserve ? CheckReserve(world, group, who) : null)
            ?? _options.Needs(world, new RosterMove(group, who, Joins: false) { ToReserve = to == LeavesTo.Reserve });
    }

    // Somebody who is down or dead can go as long as anybody stays.
    private static bool IsLast(WorldView world, EntityId group, EntityId who)
    {
        using RentedList<EntityId> members = new();
        world.FindMembers(group, members.List);
        bool isUp = Stands(world, who);
        foreach (EntityId member in members.List)
        {
            if (member != who && (!isUp || Stands(world, member)))
            {
                return false;
            }
        }
        return true;
    }

    // Whoever is away counts as up unless they are dead.
    private static bool Stands(WorldView world, EntityId who) => world.IsAway(who) ? !world.IsDead(who) : world.IsUp(who);

    private static RosterLimits? Find(WorldView world, EntityId group)
    {
        if (!world.Exists(group) || !world.IsGroup(group))
        {
            return null;
        }
        using RentedList<EntityId> found = new();
        world.FindStack(group, RosterLimitsRule.Stack, found.List);
        return found.List.Count == 0 ? null : (RosterLimits)world.GetParameters(found.List[0]);
    }
}

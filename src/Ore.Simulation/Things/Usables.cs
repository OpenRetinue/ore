// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things.Moving;
using Ore.Simulation.Things.Using;

namespace Ore.Simulation.Things;

/// <summary>The things of a game that somebody can use. <see cref="MechanismRules.AddUsables"/> creates it.</summary>
public sealed class Usables
{
    /// <summary>The role of whoever uses a thing, in what it needs.</summary>
    public const string User = "user";

    internal static readonly Refusal NotUsable = new("nobody can use it") { IsMistake = true };

    /// <summary>What <see cref="Cooldowns"/> calls the cooldown of a thing that somebody has used.</summary>
    public static readonly DefinitionId UseCooldown = new("things:use");

    /// <summary>The <see cref="ItemsChanged.Cause"/> when a thing has taken items.</summary>
    public static readonly DefinitionId UseCause = new("things:use");

    internal static readonly Refusal InUse = new("somebody uses it") { Kind = new("things:in-use") };

    private static readonly Refusal Locked = new("it is locked") { Kind = new("things:locked") };
    private static readonly Refusal UsedUp = new("it is used up") { Kind = new("things:used-up") };
    private static readonly Refusal InTheWay = new("somebody is in the way") { Kind = new("things:in-the-way") };

    private readonly Func<WorldView, EntityId, EntityId, FactScope> _getScope;
    private readonly StateKind<UsableState> _state;

    internal Usables(UsableOptions options, FactNames names, StateKind<UsableState> state)
    {
        Mechanisms = options.Mechanisms;
        _getScope = options.GetScope ?? ((world, user, _) => new FactScope(names, world, (User, user)));
        _state = state;
        Use = new UseThingOperation(this, state);
        Lock = new SetLockOperation(this, state);
    }

    /// <summary>Uses a thing at once. Give it to <see cref="World.Check{TRequest, TOutcome}(Operation{TRequest, TOutcome}, in TRequest)"/> to ask whether somebody could, such as for a button.</summary>
    public Operation<UseThing, Used> Use { get; }

    /// <summary>Locks or unlocks a thing, with no key asked for. It is refused for a thing without the rule <see cref="Usable"/>.</summary>
    public Operation<SetLock, LockSet> Lock { get; }

    /// <summary>The order of a player to go to a thing and use it, for <see cref="PlayerOrders"/>. What is locked is found out there: then the order is given up.</summary>
    public OrderKind<UseThingOrder> UseOrder => field ??= new UseThingOrders(this);

    internal Mechanisms Mechanisms { get; }

    /// <summary>Where a click sends a thing: to the position after the one where it is or goes, and from the last one to the first. It is null
    /// if it has no <see cref="Mechanism"/>.</summary>
    public string? GetNextPosition(WorldView world, EntityId thing) =>
        Mechanisms.TryGet(world, thing, out Mechanism? mechanism, out MechanismState state)
            ? mechanism.Positions[(state.Wanted + 1) % mechanism.Positions.Count]
            : null;

    /// <summary>Who stays at a thing with <see cref="Usable.StaysWithUser"/>, such as to show a window with what is in a chest.</summary>
    [NoAllocation]
    public static bool TryGetUser(WorldView world, EntityId thing, out EntityId user)
    {
        ArgumentNullException.ThrowIfNull(world);
        bool isThere = world.TryFindRule(thing, out EntityId rule, out Occupied? _);
        user = isThere ? world.GetSource(rule) : default;
        return isThere;
    }

    /// <summary>Whether a thing is locked, such as to show a lock.</summary>
    public bool IsLocked(WorldView world, EntityId thing) => GetState(world, thing).IsLocked;

    internal static Usable? Find(WorldView world, EntityId thing) => world.FindParameters<Usable>(thing);

    /// <summary>The same, but null while the condition of the rule fails, so that nobody can use the thing.</summary>
    internal static Usable? FindForUse(WorldView world, EntityId thing) => world.FindParameters<Usable>(thing, alsoIdle: false);

    internal static UsableState? FindLasting(WorldView world, EntityId thing, UsableState state) =>
        state == new UsableState(Find(world, thing)?.StartsLocked ?? false, 0) ? null : state;

    internal UsableState GetState(WorldView world, EntityId thing)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGet(thing, _state, out UsableState state) ? state : new(Find(world, thing)?.StartsLocked ?? false, 0);
    }

    /// <summary>Why a thing can never be used like this again, so that nobody needs to walk there.</summary>
    internal Refusal? CheckForGood(WorldView world, EntityId thing, string? position)
    {
        bool hasMechanism = Mechanisms.TryGet(world, thing, out Mechanism? mechanism, out _);
        return !world.Exists(thing) || world.IsAway(thing) ? Refusal.Gone
            : FindForUse(world, thing) is not { } usable ? NotUsable
            : hasMechanism != position is not null || (position is not null && mechanism!.IndexOf(position) < 0)
                ? new Refusal("it has no position '{Subject}'") { IsMistake = true, Subject = position }
            : GetState(world, thing).TimesUsed >= usable.Times ? UsedUp
            : null;
    }

    /// <summary>Why somebody cannot use it now.</summary>
    internal Refusal? CheckNow(WorldView world, in UseThing request)
    {
        Usable usable = Find(world, request.Thing)!;
        bool isLocked = GetState(world, request.Thing).IsLocked;
        if (TryGetUser(world, request.Thing, out EntityId user) && user != request.User)
        {
            return InUse;
        }
        if (Cooldowns.Check(world, request.Thing, UseCooldown) is { } waits)
        {
            return waits;
        }
        if (isLocked && usable.Needs.Count == 0 && usable.Takes.Count == 0)
        {
            return Locked;
        }
        if (usable.Needs.Count > 0 && (isLocked || !usable.StartsLocked))
        {
            FactScope scope = _getScope(world, request.User, request.Thing);
            if (usable.Needs.FirstOrDefault(need => !need.If.Holds(scope)) is { } missing)
            {
                return new Refusal("it needs {Subject}") { Kind = missing.Reason, Subject = missing.If };
            }
        }
        using RentedList<ItemTaken> taken = new();
        if (PlanTakes(world, request, usable, taken.List) is { } lacking)
        {
            return lacking;
        }
        return request.Position is { } position
            && Mechanisms.TryGet(world, request.Thing, out MechanismStatus status)
            && Mechanisms.IsHeldOpen(world, request.Thing, status.To, position) ? InTheWay : null;
    }

    internal IReadOnlyList<ItemTaken> FindTaken(WorldView world, in UseThing request)
    {
        if (Find(world, request.Thing) is not { Takes.Count: > 0 } usable)
        {
            return [];
        }
        List<ItemTaken> taken = [];
        PlanTakes(world, request, usable, taken);
        return taken;
    }

    // What was unlocked for good takes nothing more.
    private Refusal? PlanTakes(WorldView world, in UseThing request, Usable usable, List<ItemTaken> plan)
    {
        if (usable.Takes.Count == 0 || (usable.StartsLocked && !GetState(world, request.Thing).IsLocked))
        {
            return null;
        }
        FactScope scope = _getScope(world, request.User, request.Thing);
        using RentedList<ItemTake> takes = new();
        foreach (ItemCost cost in usable.Takes)
        {
            ItemTake take = cost.For(world, request.User, cost.Count.Evaluate(scope));
            if (take.Count > 0)
            {
                takes.List.Add(take);
            }
        }
        return world.PlanTake(takes.List, request.User, plan);
    }
}

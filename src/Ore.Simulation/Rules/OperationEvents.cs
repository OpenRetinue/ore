// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Tells the rules of those who take part in an operation what happened.</summary>
public readonly ref struct OperationEvents
{
    private readonly RuleRunner _runner;

    internal OperationEvents(RuleRunner runner) => _runner = runner;

    /// <summary>Tells something that happened to every target of the operation.</summary>
    public void Tell<TEvent>(in TEvent happened)
        where TEvent : struct => _runner.Tell(happened);

    internal void TellAimed(EntityId target, in ProjectileAimed happened)
    {
        if (_runner.Exists(target))
        {
            _runner.TellAimed(target, happened);
        }
    }

    /// <summary>Tells that somebody has stepped in to all who take part, and to the guard, who was not known before.</summary>
    public void TellIntercepted(in Intercepted told)
    {
        _runner.Tell(told);
        _runner.TellOwner(told.Guard, new EventCall<Intercepted>(told));
    }

    /// <summary>Tells the group of somebody, such as that of the source, which <see cref="Tell{TEvent}(in TEvent)"/> leaves out. A rule there hears it as
    /// <see cref="AsMember"/>.</summary>
    /// <param name="who">Who is in the group. Nothing is told if they are in none.</param>
    /// <param name="happened">What has happened.</param>
    public void TellGroupOf<TEvent>(EntityId who, in TEvent happened)
        where TEvent : struct
    {
        if (_runner.TryGetGroup(who, out EntityId group))
        {
            _runner.TellOwner(group, new RoleCall<TEvent, AsMember>(happened, new(who)));
        }
    }

    internal void EndMoversOf(EntityId body) => _runner.OnGround.EndMoversOf(body);

    internal void TellAttached(EntityId use)
    {
        if (_runner.TryGoOn(use))
        {
            return;
        }
        _runner.TellNewRule(use);
        _runner.NoteSleepFromTheStart(use);
    }

    /// <summary>Tells those whose items were used up, who need not take part otherwise.</summary>
    /// <param name="taken">What was used up.</param>
    /// <param name="by">Who did it.</param>
    /// <param name="cause">As in <see cref="MoveItems.Cause"/>.</param>
    /// <param name="usedOf">Who holds an item that was used and may be there still, or the default.</param>
    public void TellTaken(IReadOnlyList<ItemTaken> taken, EntityId by, DefinitionId cause, EntityId usedOf = default)
    {
        ArgumentNullException.ThrowIfNull(taken);
        using RentedList<EntityId> told = new();
        TellTaken(taken, by, cause, told.List);
        if (usedOf != default)
        {
            TellItemsChanged(usedOf, by, cause, told.List);
        }
    }

    // Those who were told already have heard that what they hold has changed.
    internal void TellTaken(IReadOnlyList<ItemTaken> taken, EntityId by, DefinitionId cause, List<EntityId> told)
    {
        for (int index = 0; index < taken.Count; index++)
        {
            _runner.TellWhoeverTakesPart(taken[index].From, taken[index]);
        }
        for (int index = 0; index < taken.Count; index++)
        {
            TellItemsChanged(taken[index].From, by, cause, told);
        }
    }

    // Once for each holder, who need not take part otherwise.
    internal void TellItemsChanged(EntityId holder, EntityId by, DefinitionId cause, List<EntityId> told)
    {
        if (!told.Contains(holder))
        {
            told.Add(holder);
            _runner.TellWhoeverTakesPart(holder, new ItemsChanged(holder, by, cause));
        }
    }

    /// <summary>Tells something that happened to one of those who take part. The source, the means and the place have the same
    /// part in it as in the operation.</summary>
    /// <exception cref="ArgumentException">It does not take part.</exception>
    public void Tell<TEvent>(EntityId target, in TEvent happened)
        where TEvent : struct => _runner.Tell(target, happened);
}

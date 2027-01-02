// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <content>Who is in the reserve, how they get there and how they come back.</content>
public sealed partial class Roster
{
    internal const string ReserveState = "roster:reserve";
    internal const int ReserveVersion = 1;

    private static readonly Refusal NotInReserve = new("nobody of that name is in the reserve") { Kind = new("roster:not-in-reserve") };

    /// <summary>Everybody in the reserve of a group with their things and numbers, in the order in which they went there. It reads the record of each, so ask for it when a screen opens and after
    /// <see cref="EnteredReserve"/> and <see cref="Rejoined"/>, and not in each frame.</summary>
    public IReadOnlyList<ReserveEntry> GetReserve(WorldView world, EntityId group)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<SavedReserveEntry> all = new();
        FindReserve(world, group, all.List);
        if (all.List.Count == 0)
        {
            return [];
        }
        List<SavedNumber> numbers = [];
        world.GetList(group, _numbers, numbers);
        ILookup<DefinitionId, SavedNumber> sheets = numbers.ToLookup(static number => number.Who);
        return [.. all.List.Select(entry => new ReserveEntry(entry.Name, entry.Record.Read(), ReadSheet(sheets[entry.Name])))];
    }

    private static ReserveSheet ReadSheet(IEnumerable<SavedNumber> numbers)
    {
        ILookup<SheetPart, SavedNumber> parts = numbers.ToLookup(static number => number.Part);
        return new ReserveSheet
        {
            Attributes = parts[SheetPart.Attribute].ToDictionary(static number => new DefinitionId(number.Name), static number => number.Is),
            Amounts = parts[SheetPart.Amount].ToDictionary(static number => number.Name, AmountOf, StringComparer.OrdinalIgnoreCase),
            Life = parts[SheetPart.Life].Select(static number => (SheetAmount?)AmountOf(number)).FirstOrDefault(),
        };

        static SheetAmount AmountOf(SavedNumber number) => new(number.Is, number.Most ?? number.Is);
    }

    internal List<SavedNumber> TakeNumbers(WorldView world, EntityId who, DefinitionId name, List<Exception> faults)
    {
        List<SavedNumber> numbers = [];
        foreach (AttributeDefinition attribute in Setup.Attributes?.All ?? [])
        {
            Add(SheetPart.Attribute, attribute.Id.Value, () => (Setup.Attributes!.Get(world, who, attribute), null));
        }
        foreach ((string id, Amount amount) in Setup.Amounts?.ByName ?? new Dictionary<string, Amount>())
        {
            AddAmount(SheetPart.Amount, id, amount);
        }
        if (Setup.Rules.Life is { } life)
        {
            AddAmount(SheetPart.Life, "", life);
        }
        return numbers;

        void AddAmount(SheetPart part, string id, Amount amount)
        {
            if (world.Has(who, amount))
            {
                Add(part, id, () => (world.Get(who, amount), world.GetMaximum(who, amount)));
            }
        }

        void Add(SheetPart part, string id, Func<(double Is, double? Most)> read)
        {
            try
            {
                (double present, double? most) = read();
                numbers.Add(new(name, part, id, present, most));
            }
            catch (QuestionException)
            {
                // A formula that has no answer for them is no reason to keep them out of the reserve.
            }
            catch (Exception error)
            {
                faults.Add(error);
            }
        }
    }

    /// <summary>Where somebody is of whom only the name is known, or null if they are neither in the group nor in its reserve. Whoever comes out of the reserve or back with their
    /// region is another entity than before, so keep the name of a person and not the <see cref="EntityId"/>.</summary>
    public RosterPlace? GetPlace(WorldView world, EntityId group, DefinitionId name)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryFind(name, out EntityId who) && world.TryGetGroup(who, out EntityId present) && present == group ? RosterPlace.Party
            : FindEntry(world, group, name) is not null ? RosterPlace.Reserve
            : null;
    }

    internal static bool IsInAnyParty(WorldView world, EntityId? who) => who is { } one && world.TryGetGroup(one, out EntityId group) && Find(world, group) is not null;

    internal bool IsInAnyReserve(WorldView world, DefinitionId name)
    {
        using RentedList<EntityId> groups = new();
        world.FindWith(_reserve, groups.List);
        foreach (EntityId group in groups.List)
        {
            if (FindEntry(world, group, name) is not null)
            {
                return true;
            }
        }
        return false;
    }

    private void FindReserve(WorldView world, EntityId group, List<SavedReserveEntry> found)
    {
        found.Clear();
        if (world.Exists(group))
        {
            world.GetList(group, _reserve, found);
        }
    }

    private SavedReserveEntry? FindEntry(WorldView world, EntityId group, DefinitionId name)
    {
        using RentedList<SavedReserveEntry> all = new();
        FindReserve(world, group, all.List);
        foreach (SavedReserveEntry entry in all.List)
        {
            if (entry.Name == name)
            {
                return entry;
            }
        }
        return null;
    }

    private Refusal? CheckReserve(WorldView world, EntityId group, EntityId who)
    {
        if (Setup.Entities?.TryGet(world, who, out EntityDefinition? _) != true)
        {
            return Refusal.Mistake("only somebody who was made from a definition can be in the reserve");
        }
        if (world.TryGetName(who, out DefinitionId name) && IsInAnyReserve(world, name))
        {
            return Refusal.Mistake("somebody in the reserve has the name '{Of}'", of: name);
        }
        using RentedList<SavedReserveEntry> all = new();
        FindReserve(world, group, all.List);
        return GetReserveLimit(world, group) is { } limit && all.List.Count >= limit
            ? new Refusal("the reserve has all {Number} that it can have") { Kind = new("roster:reserve-full"), Number = limit }
            : null;
    }

    internal Refusal? CheckRejoining(WorldView world, in Rejoin asked)
    {
        if (Find(world, asked.Group) is null)
        {
            return NoRoster;
        }
        if (FindEntry(world, asked.Group, asked.Name) is not { } entry)
        {
            return NotInReserve;
        }
        if (!world.Exists(asked.Beside))
        {
            return Gone;
        }
        if (world.IsAway(asked.Beside))
        {
            return Away;
        }
        if (!world.TryGetPlace(asked.Beside, out _) && !world.IsVolume(asked.Beside))
        {
            return Refusal.With("{About} is nowhere, so nobody can appear beside it", kind: new("ore:nowhere"), about: asked.Beside);
        }
        if (world.TryFind(asked.Name, out EntityId other))
        {
            return Refusal.Mistake("{About} in the world has the name '{Of}'", about: other, of: asked.Name);
        }
        DefinitionId what = entry.Record.Read().Definition;
        return Setup.Entities?.Find(what) is null ? Refusal.Mistake("there is no definition '{Of}' any more", of: what)
            : CheckLimit(world, asked.Group) ?? _options.Needs(world, new RosterMove(asked.Group, default, Joins: true) { Name = asked.Name });
    }

    /// <summary>Lets somebody belong to nobody but the roster: to no spawner and no level, and with a name.</summary>
    /// <param name="rule">The rule that asks for it.</param>
    /// <param name="who">Who it is.</param>
    /// <param name="isElsewhere">Whether they leave the world.</param>
    [IgnoreAllocation]
    internal void TakeOver(RuleContext rule, EntityId who, bool isElsewhere)
    {
        WorldView world = rule.World;
        if (Spawners.FindSpawned(world, who) is { } spawned)
        {
            rule.End(spawned);
        }
        DefinitionId? name = world.TryGetName(who, out DefinitionId present) ? present : null;
        if (name is null && FindFreeName(world, who) is { } free)
        {
            rule.GiveName(new GiveName(who, free));
            name = free;
        }
        if (name is { } known && Setup.Regions is { } regions)
        {
            rule.Request(regions.FreeFromLevels, new FreeFromLevels(world.Entity, [known]) { AreElsewhere = isElsewhere });
        }
    }

    // It follows from what a save has, so that a loaded world gives the same name as the one that went on.
    [IgnoreAllocation]
    private DefinitionId? FindFreeName(WorldView world, EntityId who)
    {
        if (Setup.Entities?.TryGet(world, who, out EntityDefinition? definition) != true)
        {
            return null;
        }
        for (int number = 1; ; number++)
        {
            DefinitionId name = new($"{definition!.Id}_{number}");
            if (!world.TryFind(name, out _) && !world.WasNameGiven(name) && Setup.Levels?.Find(name) is null && !WorldRegions.IsNameKept(world, name) && !IsInAnyReserve(world, name))
            {
                return name;
            }
        }
    }

    [IgnoreAllocation]
    internal void FreeReserve(RuleContext rule)
    {
        using RentedList<SavedReserveEntry> all = new();
        FindReserve(rule.World, rule.Owner, all.List);
        if (all.List.Count > 0 && Setup.Regions is { } regions)
        {
            rule.Request(regions.FreeFromLevels, new FreeFromLevels(rule.World.Entity, [.. all.List.Select(static entry => entry.Name)])
            {
                AreElsewhere = true,
                Things = [.. all.List.SelectMany(static entry => FindNamesOfHeld(entry.Record.Read()))],
            });
        }
    }

    private static IEnumerable<DefinitionId> FindNamesOfHeld(ThingRecord holder) =>
        (holder.Holds ?? []).SelectMany(static held => FindNamesOfHeld(held).Concat(held.Name is { } name ? [name] : []));

    /// <summary>The record of a group, in which nothing that somebody in its reserve holds has a name. They keep their own.</summary>
    /// <exception cref="JsonException">The reserve cannot be read.</exception>
    internal static ThingRecord WithoutNamesInReserve(ThingRecord group)
    {
        if (group.Record is not { } record || !record.States.TryGetValue(ReserveState, out RecordedValue? saved) || saved.Version != ReserveVersion || saved.Value.ValueKind != JsonValueKind.Array)
        {
            return group;
        }
        SavedReserveEntry[] entries = saved.Value.Deserialize(RosterForms.Default.SavedReserveEntryArray)!;
        entries = [.. entries.Select(static entry => entry with { Record = RecordText.Of(entry.Record.Read().WithoutNamesOfHeld()) })];
        Dictionary<string, RecordedValue> states = new(record.States, StringComparer.Ordinal)
        {
            [ReserveState] = new(JsonSerializer.SerializeToElement(entries, RosterForms.Default.SavedReserveEntryArray), ReserveVersion),
        };
        return group with { Record = record with { States = states } };
    }

    /// <summary>Puts the owner of a rule into the reserve of a group. What they are is noted before they are removed, and nothing else lands in between.</summary>
    [IgnoreAllocation]
    internal void PutInReserve(RuleContext rule, EntityId group, bool isMember)
    {
        EntityId who = rule.Owner;
        BringUp(rule, who);
        TakeOver(rule, who, isElsewhere: true);
        rule.Request(Enter, new EnterReserve(group, who))
            .Then((after, _) =>
            {
                after.Remove(who);
                if (isMember)
                {
                    after.Request(TellDismissed, new Dismissed(group, who, LeavesTo.Reserve));
                }
                after.End();
            })
            .IfRefused(static (after, why) => after.Fail(why));
    }

    // As they would come up in the world, so that all that belongs to the fallen ends.
    private void BringUp(RuleContext rule, EntityId who)
    {
        if (Setup.Rules.Life is not { } life)
        {
            return;
        }
        if (rule.World.IsDead(who))
        {
            rule.Request(life.Revive, new Revive(who, double.MaxValue)).MayBeRefused();
        }
        else if (life.CheckThatItLives(rule.World, who) is null && life.GetCondition(rule.World, who) == LifeCondition.Down)
        {
            rule.Request(life.SetLife, new SetLife(who, double.MaxValue) { Wakes = true }).MayBeRefused();
        }
    }

    internal ThingRecord TakeRecord(WorldView world, EntityId group, EntityId who) =>
        Setup.Entities!.TakeRecord(world, who, withAmounts: Find(world, group)?.Restores != true);

    /// <summary>Makes somebody of the reserve again. They stand nowhere until there is room, and only then get what they hold, or part of it would lie there if there is none.</summary>
    [IgnoreAllocation]
    internal void BringBack(RuleContext rule, RejoinDue due)
    {
        NewEntity made = Setup.Entities!.Make(FindEntry(rule.World, due.Group, due.Name)!.Value.Record.Read());
        RuleParameters[] holds = [.. made.Rules.Where(static one => one is HoldAtStart or HoldAgain)];
        (NavigationPlace place, float facing) = EntityMaker.PlaceAt(rule.World, due.Beside);
        EntityId who = rule.Create(made with { Rules = [.. made.Rules.Where(static one => one is not (HoldAtStart or HoldAgain))] }, Lasts.ByItself);
        rule.PutBodies([new BodyPlacement(who, place, facing)], _options.RejoinWithin)
            .Then((after, _) =>
            {
                foreach (RuleParameters hold in holds)
                {
                    after.Attach(who, hold, Lasts.ByItself);
                }
                after.Attach(new Attach(who, new Member(due.Group)), out EntityId _);
                after.Request(Leave, new LeaveReserve(due.Group, due.Name, who));
            })
            .IfRefused((after, why) =>
            {
                after.Remove(who);
                after.Request(TellRejoinFailed, new RejoinFailed(due.Group, due.Name, why));
            });
    }
}

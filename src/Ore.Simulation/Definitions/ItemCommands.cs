// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>The commands that give and take items, and what formulas ask about the items of a whole group.</summary>
internal sealed class ItemCommands(EntityDefinitions definitions)
{
    private static readonly Refusal Away = new("they are away") { Kind = new("ore:away") };

    private readonly EntityDefinitions _definitions = definitions;

    public void AddTo(GameSetup setup)
    {
        setup.Commands.Add(
            "give_item",
            [
                CommandParameter.Somebody("who").AsPresent(),
                CommandParameter.Definition("item", id => _definitions.Find(id) is { IsItem: true, Projectile: null } found ? found : null, "an item"),
                CommandParameter.Formula("count", least: 1).AsOptional(),
                CommandParameter.Flag("dropsIfFull").AsOptional(),
            ],
            Give,
            findFault: static read => read.GetValueOrDefault("count") is float count && read.GetValueOrDefault("item") is EntityDefinition item && Whole(count) > item.Stack
                ? $"'give_item' gives one pile, and one of '{item.Id}' has at most {item.Stack}."
                : null);
        setup.Commands.Add(
            "take_item",
            [
                CommandParameter.Somebody("who").AsPresent(),
                CommandParameter.Known("item", "an item or a mark of one", IsItemName),
                CommandParameter.Formula("count", least: 1).AsOptional(),
                CommandParameter.Flag("fromGroup").AsOptional(),
                CommandParameter.Flag("leavesWorn").AsOptional(),
            ],
            Take);
        // What the others of a group have changes without a word to the owner.
        setup.Facts.AddFunction(ActorFunction.Of<ItemName>("group_holds", FormulaType.Flag, (world, who, item) => GroupHolds(world, who, item.Id) ? 1 : 0, isSteady: false));
        setup.Facts.AddFunction(ActorFunction.Of<ItemName>(
            "group_item_count", FormulaType.Number, static (world, who, item) => world.CountForTake(new(item.Id, 0, GroupOf(world, who)) { TakesWorn = true }, who), isSteady: false));
        setup.Facts.AddFunction(ActorFunction.Of<ItemName>(
            "group_unworn_count", FormulaType.Number, static (world, who, item) => world.CountForTake(new(item.Id, 0, GroupOf(world, who)), who), isSteady: false));
    }

    private void Give(RuleContext rule, CommandCall call, ICommandGiver giver)
    {
        EntityId who = call["who"];
        if (rule.World.IsAway(who))
        {
            giver.Follow(rule.Refused(Away));
            return;
        }
        int count = CountOf(call);
        NewEntity item = _definitions.Make(call.GetDefinition<EntityDefinition>("item"));
        Request<Created> made = rule.Create(item with { Item = new NewItem(who) { Count = count, Joins = true } }, Lasts.ByItself, out _);
        if (!IsSet(call, "dropsIfFull"))
        {
            giver.Follow(made);
            return;
        }
        // Whoever gives the command goes on only with a request that they follow, and which one that is shows with the answer.
        made.Then((rule, created) => giver.Follow(rule.AnswerAgain(created))).IfRefused((rule, why) =>
        {
            if ((why.Kind == ItemRefusals.NoRoom || why.Kind == ItemRefusals.AmountFull) && LootScatter.TryFindFreeBeside(rule.World, who, out NavigationPlace place))
            {
                giver.Follow(rule.Create(item with { Item = new NewItem(place) { Count = count } }, Lasts.ByItself, out _));
            }
            else
            {
                giver.Follow(rule.Refused(why));
            }
        });
    }

    private static void Take(RuleContext rule, CommandCall call, ICommandGiver giver)
    {
        EntityId who = call["who"];
        ItemTake take = new(new DefinitionId(call.GetText("item")), CountOf(call), IsSet(call, "fromGroup") ? GroupOf(rule.World, who) : who)
        {
            TakesWorn = !IsSet(call, "leavesWorn"),
            WornLast = true,
        };
        giver.Follow(rule.MoveItems(new MoveItems([]) { By = who, Takes = [take] }));
    }

    private bool IsItemName(string name) =>
        DefinitionId.TryCreate(name, out DefinitionId id) && _definitions.All.Any(one => one.IsItem && (one.Id == id || one.Marks.Contains(id)));

    private bool GroupHolds(WorldView world, EntityId who, DefinitionId item)
    {
        EntityId group = GroupOf(world, who);
        if (!world.IsGroup(group))
        {
            return _definitions.Holds(world, who, item);
        }
        using RentedList<EntityId> members = new();
        world.FindMembers(group, members.List);
        foreach (EntityId member in members.List)
        {
            if (!world.IsAway(member) && _definitions.Holds(world, member, item))
            {
                return true;
            }
        }
        return false;
    }

    // Whoever is in no group stands for themselves.
    private static EntityId GroupOf(WorldView world, EntityId who) => world.TryGetGroup(who, out EntityId group) ? group : who;

    private static bool IsSet(CommandCall call, string flag) => call.Has(flag) && call.GetFlag(flag);

    private static int CountOf(CommandCall call) => call.FindNumber("count") is { } count ? Whole(count) : 1;

    private static int Whole(float count) => (int)MathF.Round(count);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

// What a game can add with nothing but the public parts of the engine.
public sealed partial class AbilityChoiceTests
{
    // The page about brains shows this one.
    private sealed record WaitsForThePack(int Count, float Within) : ChoiceSettings;

    private sealed class WaitsForThePackChoice : Choice<WaitsForThePack>
    {
        protected override Chosen Choose(in DecisionContext context, WaitsForThePack settings) =>
            DecisionContext.No("it only holds back the choices after it");

        protected override string? FindObjection(in DecisionContext context, WaitsForThePack settings, RuleParameters order) =>
            order is UseAbility { Target.Who: var enemy } && enemy != context.Target && context.IsEnemy(enemy)
                && CountNear(context.World, context.Actor, settings.Within) < settings.Count
                ? "the others are not there yet" : null;

        private static int CountNear(WorldView world, EntityId actor, float within)
        {
            List<EntityId> members = [];
            if (world.TryGetGroup(actor, out EntityId group))
            {
                world.FindMembers(group, members);
            }
            Vector3 own = world.GetPlace(actor).Position;
            return members.Count(one => one != actor && world.TryGetPlace(one, out NavigationPlace place) && Vector3.Distance(own, place.Position) <= within);
        }
    }

    private sealed record Drinks(double Below, BetweenOrders Between) : ChoiceSettings;

    private sealed class DrinksChoice(Abilities abilities, Life life) : Choice<Drinks>
    {
        protected override bool ComesBetweenOrders(WorldView world, EntityId actor, Drinks settings) => world.Get(actor, life) < settings.Below;

        protected override Chosen Choose(in DecisionContext context, Drinks settings)
        {
            if (context.World.Get(context.Actor, life) >= settings.Below)
            {
                return DecisionContext.No("they are well");
            }
            if (!context.CanComeBetween(settings.Between))
            {
                return DecisionContext.No("the order under way does not wait now");
            }
            AbilityDefinition potion = abilities.Find(new("potion"))!;
            return abilities.Check(context.World, context.Actor, potion, new(context.Actor), context.Rule) is { } why
                ? DecisionContext.No(why.Reason)
                : DecisionContext.Order(Abilities.MakeOrder(potion, new(context.Actor)) with { IsAutocast = true, InPlace = true });
        }
    }

    [TestMethod]
    public void AChoiceOfAGameHoldsBackTheAttackOfALaterOneAndBreaksNoBlowOff()
    {
        Start(Jab);
        EntityId wolf = Create(0, 0, [.. MakeRules(new UseAbilities(), "jab")[..^1], new Brain([new WaitsForThePack(1, 4), new UseAbilities()])]);
        EntityId other = Create(-12);
        Join([wolf, other]);
        CreateEnemy(5);
        Run(2);
        Assert.AreEqual(0, _world.View.GetPlace(wolf).Position.X, 0.01f);
        Assert.AreEqual("the others are not there yet", _brains.Explain(_world.View, wolf)!.Answers[0].Why);

        _world.PutBodies([new(other, new NavigationPlace(new Vector3(-2, 0, 0)))]);
        RunUntilUsing(wolf, "jab");
        _world.PutBodies([new(other, new NavigationPlace(new Vector3(-12, 0, 0)))]);
        Run(1);
        Assert.AreEqual(EndReason.Finished, Assert.ContainsSingle(_ended));
        _used.Clear();
        Run(2);
        Assert.IsEmpty(_used);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChoiceOfAGameComesBetweenTheOrdersOfAPlayerIfTheyWait(bool walkWaits)
    {
        Start(""" "id": "potion", "targets": "self", "windUp": 0.3, "recovery": 0.2, "cooldown": { "seconds": 60 }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        EntityId hero = Create(-10, 0, [.. MakeRules(new UseAbilities(), "potion")[..^1], new Brain([new Drinks(34, new() { Walk = walkWaits })])]);
        _world.Attach(hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(10, 0, 0)), 4)));
        Run(1);
        Assert.IsEmpty(_used);
        _world.Request(_life.Harm, new Harm(hero, 80));
        Run(1.5f);
        Assert.HasCount(walkWaits ? 1 : 0, _used);
        Run(4);
        Assert.AreEqual(10, _world.View.GetPlace(hero).Position.X, 0.1f);
    }
}

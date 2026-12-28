// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Amounts;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

/// <summary>Brains that change to another set of weapons for an ability.</summary>
public sealed partial class AbilityChoiceTests
{
    private const string Shoot = """
        "id": "shoot", "targets": "enemy", "range": { "most": 12 }, "windUp": 0.2, "repeats": true, "cooldown": { "seconds": 2 }, "ai": { "if": "target.meters > 3" },
        "do": [{ "attach": { "rule": "note" }, "to": "target" }]
        """;

    private const string Stab = """
        "id": "stab", "targets": "enemy", "range": { "most": 2 }, "windUp": 0.2, "repeats": true, "ai": { "if": "target.meters < 5" }, "do": [{ "attach": { "rule": "note" }, "to": "target" }]
        """;

    private const string Kick = """
        "id": "kick", "targets": "enemy", "range": { "most": 2 }, "windUp": 0.1, "do": [{ "attach": { "rule": "note" }, "to": "target" }]
        """;

    private static readonly EquipmentLayout Layout = new(new DefinitionId("human"))
    {
        Slots = new() { ["hand"] = new("weapon"), ["other_hand"] = new("weapon"), ["third_hand"] = new("weapon") },
        Sets = [["hand"], ["other_hand"], ["third_hand"]],
    };

    private readonly record struct FullMana(EntityId Of);

    private sealed class Fifty : Value<FullMana>
    {
        protected override void Describe(in FullMana question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullMana question, WorldView world) => 50;
    }

    private sealed record ByDistance(float Near, float Far) : ChoiceSettings;

    // Written with what ORE shows to a game, to change by distance alone.
    private sealed class ByDistanceChoice(Abilities abilities) : Choice<ByDistance>
    {
        protected override Chosen Choose(in DecisionContext context, ByDistance settings)
        {
            (WorldView world, EntityId actor) = (context.World, context.Actor);
            if (context.Present is UseAbility present && (Abilities.IsUnderWay(world, actor) || world.TryGetSetSwitch(actor, out _)))
            {
                return DecisionContext.Order(present, context.Target);
            }
            List<KnownOther> known = [];
            context.Options.Awareness.FindKnown(world, actor, known);
            if (known.Count == 0)
            {
                return DecisionContext.No("nobody is there");
            }
            EntityId enemy = known[0].Other;
            int chosen = world.GetChosenSet(actor);
            float meters = MetersBetween(world, actor, enemy);
            int set = meters < settings.Near ? 1 : meters > settings.Far ? 0 : chosen;
            List<AbilityDefinition> abilitiesThere = world.AsIf(new AsIf { Sets = [new(actor, set)] }, view =>
            {
                List<AbilityDefinition> found = [];
                Abilities.FindKnown(view, actor, found);
                return found;
            });
            return abilities.Check(world, actor, abilitiesThere[0], new(enemy), context.Rule, set) is { } why
                ? DecisionContext.No(why.Reason)
                : MakeOrder(context, Abilities.MakeOrder(abilitiesThere[0], new(enemy), set: set), enemy);
        }
    }

    private static Chosen MakeOrder(in DecisionContext context, UseAbility order, EntityId enemy) =>
        DecisionContext.Order(order, enemy, isRenewed: !order.Equals(context.Present));

    private readonly List<string> _sets = [];
    private Amount _mana = null!;
    private float _switchSeconds = 0.5f;

    private static float MetersBetween(WorldView world, EntityId one, EntityId other) =>
        Vector3.Distance(world.GetPlace(one).Position, world.GetPlace(other).Position);

    private EntityId CreateRanger(ChoiceSettings choice, string first = "shoot", string second = "stab", string? own = null)
    {
        EntityId ranger = Create(0, 0, [new Sight(30), .. own is null ? (RuleParameters[])[] : [Knows(own)], new Brain([choice])]);
        _world.Create(new NewEntity { Item = new NewItem(ranger, SlotSet.Of(0)), Rules = [Knows(first)] });
        _world.Create(new NewEntity { Item = new NewItem(ranger, SlotSet.Of(1)), Rules = [Knows(second)] });
        _world.Events.Listen<SetChosen>(told => _sets.Add($"{told.Event.After}"));
        return ranger;
    }

    private KnownAbilities Knows(string name) => new([new(_abilities.Find(new(name))!)]);

    private void Put(EntityId ranger, EntityId enemy, float meters) => _world.PutBodies(
        [new BodyPlacement(ranger, new NavigationPlace(Vector3.Zero)), new BodyPlacement(enemy, new NavigationPlace(new Vector3(meters, 0, 0)))]);

    [TestMethod]
    [DataRow("other sets", "0 0 1 1 0")]
    [DataRow("by distance", "0 0 1 1 0")]
    [DataRow("no setting", "0 0 0 0 0")]
    public void ARangerTurnsToDaggersWhenAnEnemyIsNearAndKeepsWhatIsInHandInBetween(string how, string sets)
    {
        Start(Shoot, Stab);
        EntityId ranger = CreateRanger(how == "by distance" ? new ByDistance(3, 5) : new UseAbilities { OtherSets = how == "no setting" ? null : new() });
        EntityId enemy = CreateEnemy(8);
        List<int> chosen = [];
        foreach (float meters in (float[])[8, 4, 2, 4, 8])
        {
            for (int step = 0; step < 100; step++)
            {
                Put(ranger, enemy, meters);
                Run(0.05f);
            }
            chosen.Add(_world.View.GetChosenSet(ranger));
        }
        Assert.AreEqual(sets, string.Join(' ', chosen));
        Assert.HasCount(how == "no setting" ? 0 : 2, _sets, "Between two shots they do not change.");
        Assert.AreEqual(how != "no setting", _used.Exists(static use => use.Ability == "stab"));
    }

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(4, false)]
    public void ASetStaysInHandForTheLeastTime(float leastSeconds, bool isOften)
    {
        Start(Shoot, Stab);
        EntityId ranger = CreateRanger(new UseAbilities { OtherSets = new() { LeastSeconds = leastSeconds } });
        EntityId enemy = CreateEnemy(8);
        for (int turn = 0; turn < 12; turn++)
        {
            Put(ranger, enemy, turn % 2 == 0 ? 8 : 2);
            Run(1.5f);
        }
        Assert.AreEqual(isOften, _sets.Count > 6, $"{_sets.Count} changes in 18 s");
        Assert.IsGreaterThan(1, _sets.Count);
    }

    [TestMethod]
    public void WhoeverIsStruckInEverySecondDoesNotBeginTheChangeAgainAndAgain()
    {
        _switchSeconds = 1.5f;
        Start(Shoot, Stab, Kick);
        EntityId ranger = CreateRanger(new UseAbilities { OtherSets = new() }, own: "kick");
        EntityId enemy = CreateEnemy(8);
        Run(1);
        Put(ranger, enemy, 1.5f);
        int begun = 0;
        for (int second = 0; second < 12; second++)
        {
            _world.Attach(ranger, new Hold { Condition = "stunned", Seconds = 0.2f });
            bool was = false;
            for (int step = 0; step < 20; step++)
            {
                Run(0.05f);
                bool isChanging = _world.View.TryGetSetSwitch(ranger, out _);
                begun += isChanging && !was ? 1 : 0;
                was = isChanging;
            }
        }
        Assert.IsTrue(begun is 1 or 2 or 3, $"{begun} changes were begun");
        Assert.IsEmpty(_sets);
        Assert.IsGreaterThan(5, _used.Count(static use => use.Ability == "kick"), "They fight with what they have.");
        Run(8);
        Assert.AreEqual("1", string.Join(' ', _sets), "Once nobody strikes any more they change.");
    }

    [TestMethod]
    public void WhoeverHasNoManaTakesTheOtherSetAndComesBackWithIt()
    {
        Start("""
            "id": "bolt", "targets": "enemy", "range": { "most": 8 }, "costs": { "mana": 25 }, "cooldown": { "seconds": 0.2 }, "ai": { "weight": 2 }, "do": [{ "attach": { "rule": "note" }, "to": "target" }]
            """,
            """
            "id": "slash", "targets": "enemy", "range": { "most": 2 }, "windUp": 0.2, "do": [{ "attach": { "rule": "note" }, "to": "target" }]
            """);
        EntityId mage = CreateRanger(new UseAbilities { OtherSets = new() }, "bolt", "slash");
        CreateEnemy(5);
        Run(8);
        Assert.AreEqual("1", string.Join(' ', _sets));
        Assert.AreEqual("bolt bolt slash", string.Join(' ', _used.Take(3).Select(static use => use.Ability)));

        _used.Clear();
        _world.ChangeAmount(new(mage, _mana, 50));
        Run(3);
        Assert.AreEqual("1 0", string.Join(' ', _sets.Take(2)));
        Assert.Contains("bolt", _used.Select(static use => use.Ability));
    }
}

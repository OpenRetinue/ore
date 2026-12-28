// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

// An ability that takes the place of the next use of one that repeats.
public sealed partial class AbilityTests
{
    private const string Smite = """
        "id": "smite", "targets": "enemy", "range": { "most": 1 }, "costs": { "mana": 20 }, "windUp": 0.3, "recovery": 0.3,
        "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 30 }] } }]
        """;

    private const string OnlyOnTheWet = """, "needs": [{ "if": "target.is_wet", "reason": "dry" }]""";

    private const string Crush = """
        "id": "crush", "targets": "enemy", "range": { "most": 1 }, "windUp": 0.3, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 5 }] } }]
        """;

    /// <summary>Gives an order in the way of a brain.</summary>
    private sealed record Commands(UseAbility Order) : RuleParameters;

    private sealed class CommandsRule : Rule<Commands>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened) => rule.Attach(new Attach(rule.Owner, Parameters(rule).Order), out _);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AStrikeOnTheNextSwingLeavesTheAttackAsItWas(bool isInTheMiddleOfASwing)
    {
        Start(enemyAt: 5, Blow, Smite);
        Assert.IsNull(Use("blow"));
        if (isInTheMiddleOfASwing)
        {
            RunUntil("started blow");
        }
        else
        {
            Run(2);
        }
        EntityId order = FindOnUser<UseAbility>();
        EntityId approach = FindOnUser<Approach>();
        Assert.IsNull(_abilities.ReplaceNextUse(_world, _user, Find("smite")));
        RunUntil("used smite");

        Assert.AreEqual(isInTheMiddleOfASwing ? 1 : 0, _told.Count(static told => told == "used blow"));
        Assert.IsNull(Simulation.Abilities.Abilities.FindNextUse(View, _user));
        Assert.AreEqual(30, Mana);
        _told.Clear();
        RunUntil("used blow");
        AssertTold("ended smite: Finished", "started blow", "used blow", "harmed by blow");
        Assert.AreEqual((order, approach), (FindOnUser<UseAbility>(), FindOnUser<Approach>()));
    }

    [TestMethod]
    public void UsesThatAreAlikeShareTheirParameters()
    {
        Start(enemyAt: 2, Blow);
        HashSet<RuleParameters> made = new(ReferenceEqualityComparer.Instance);
        Assert.IsNull(Use("blow"));
        for (int step = 0; step < 100; step++)
        {
            _world.Step();
            _world.Events.Deliver();
            made.UnionWith(((RuleParameters?[])[View.FindParameters<AbilityAction>(_user), View.FindParameters<Face>(_user)]).OfType<RuleParameters>());
        }

        Assert.IsGreaterThan(1, _told.Count(static told => told == "used blow"));
        Assert.HasCount(1, made.OfType<AbilityAction>());
        Assert.HasCount(1, made.OfType<Face>());
    }

    [TestMethod]
    public void WhatCannotBeUsedOnTheTargetWaitsUntilItIsTakenBack()
    {
        Start(enemyAt: 2, Blow, Smite + OnlyOnTheWet);
        Assert.IsNull(Use("blow"));
        Assert.IsNull(_abilities.ReplaceNextUse(_world, _user, Find("smite")));
        Run(30);

        Assert.IsGreaterThan(1, _told.Count(static told => told == "used blow"));
        Assert.IsFalse(_told.Exists(static told => told.Contains("smite", StringComparison.Ordinal) || told.StartsWith("refused", StringComparison.Ordinal)), string.Join(", ", _told));
        Assert.AreEqual("smite", Simulation.Abilities.Abilities.FindNextUse(View, _user)!.Ability.Id.Value);
        Simulation.Abilities.Abilities.TakeBackNextUse(_world, _user);
        Assert.IsNull(Simulation.Abilities.Abilities.FindNextUse(View, _user));
    }

    [TestMethod]
    public void AStrikeThatFailsAtItsEffectCostsNeitherItselfNorTheAttack()
    {
        Start(enemyAt: 2, Blow, Smite);
        Assert.IsNull(Use("blow"));
        Assert.IsNull(_abilities.ReplaceNextUse(_world, _user, Find("smite")));
        RunUntil("started smite");
        _world.ChangeAmount(new(_user, _mana, -50));
        RunUntil("used blow");

        AssertTold("started smite", "ended smite: Failed", "started blow", "used blow", "harmed by blow");
        Assert.IsNotNull(Simulation.Abilities.Abilities.FindNextUse(View, _user));
    }

    [TestMethod]
    [DataRow(false, "hand", true)]
    [DataRow(false, "shot", false)]
    [DataRow(true, "hand", false)]
    public void ItTakesThePlaceOnlyOfWhatItIsFor(bool isOrderedByARule, string of, bool isUsed)
    {
        Start(enemyAt: 2, Blow + """, "marks": ["hand"]""", Smite);
        Assert.IsNull(_abilities.ReplaceNextUse(_world, _user, Find("smite"), [new(of)], onlyOrdered: true));
        if (isOrderedByARule)
        {
            _world.Attach(_user, new Commands(Simulation.Abilities.Abilities.MakeOrder(Find("blow"), new(_enemy))));
        }
        else
        {
            Assert.IsNull(Use("blow"));
        }
        RunUntil("used blow");

        Assert.AreEqual(isUsed, _told.Contains("used smite"));
        Assert.AreEqual(isUsed, Simulation.Abilities.Abilities.FindNextUse(View, _user) is null);
    }

    [TestMethod]
    public void TheNewestWaitsForAnAttackAlsoFromAKeyInContent()
    {
        Start(enemyAt: 2, Blow, Smite, Crush, """
            "id": "crush_key", "targets": "self", "isImmediate": true, "do": [{ "attach": { "rule": "abilities:replaces-next-use", "ability": "crush" }, "to": "user" }]
            """);
        Assert.IsNull(_abilities.ReplaceNextUse(_world, _user, Find("smite")));
        Assert.AreEqual("ore:same-as-present", _abilities.ReplaceNextUse(_world, _user, Find("smite"))!.Kind.Value);
        Assert.IsTrue(_abilities.ReplaceNextUse(_world, _user, Find("crush_key"))!.IsMistake);
        Assert.IsNull(_abilities.Use(_world, _user, Find("crush_key"), new(_user)));
        Run(5);
        Assert.IsNull(Use("blow"));
        RunUntil("used blow");

        Assert.Contains("used crush", _told);
        Assert.DoesNotContain("used smite", _told);
    }

    private EntityId FindOnUser<TParameters>()
        where TParameters : RuleParameters
    {
        List<EntityId> rules = [];
        View.FindRules(_user, rules);
        return rules.Single(one => View.GetParameters(one) is TParameters);
    }
}

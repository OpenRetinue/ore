// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    // The user stands at their place when the target is moved to 0.2 m beyond their reach, which is still near enough to the place.
    [TestMethod]
    [DataRow(0.1f, 1f, "")]
    [DataRow(0f, 1f, "")]
    [DataRow(0f, 0.2f, "")]
    [DataRow(0.8f, 1f, ", \"spare\": 0")]
    public void WhoeverIsNearEnoughToBeginIsNearEnoughToFinish(float spareRange, float reach, string spare)
    {
        _spareRange = spareRange;
        Start(enemyAt: 3, Blow.Replace("\"most\": 1", $"\"most\": {reach.ToString(System.Globalization.CultureInfo.InvariantCulture)}{spare}", StringComparison.Ordinal));
        Assert.IsNull(Use("blow"));
        RunUntil("ended blow: Finished");
        _told.Clear();
        _world.PutBodies([new(_enemy, new NavigationPlace(View.GetPlace(_user).Position + new Vector3(reach + 1, 0, 0)))]);
        RunUntil("used blow");

        Assert.IsLessThanOrEqualTo(1, _told.Count(static told => told == "ended blow: Failed"), string.Join(", ", _told));
    }

    [TestMethod]
    public void ALeastRangeThatAFormulaBringsBelowZeroIsZero()
    {
        Start(enemyAt: 3, Blow.Replace("\"most\": 1", "\"least\": \"user.level - 9\", \"most\": 1", StringComparison.Ordinal));
        Assert.IsNull(Use("blow"));
        RunUntil("used blow");
        Assert.AreEqual(90, EnemyLife);
    }

    // The bodies are 5.8 m apart by the effect with 6.6 m from middle to middle.
    [TestMethod]
    [DataRow("", 0f, 6.5f, true)]
    [DataRow("", 0f, 6.7f, false)]
    [DataRow("", 0.1f, 7f, true)]
    [DataRow(", \"spare\": \"user.level\"", 0f, 7.7f, true)]
    [DataRow(", \"spare\": 0.2", 0.1f, 6.1f, false)]
    public void AnAbilitySaysHowFarTheTargetMayGetAndOtherwiseTheGame(string spare, float share, float enemyAt, bool isStruck)
    {
        _spareShare = share;
        Start(enemyAt: 5, LongDraw.Replace("\"most\": 5", $"\"most\": 5{spare}", StringComparison.Ordinal));
        Use("arrow", isOnce: true);
        RunUntil("started arrow");
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(enemyAt, 0, 0)))]);
        Run(10);

        Assert.AreEqual(isStruck, _told.Contains("used arrow"));
    }

    // The bodies have radii of 0.4 m and of what the row says.
    [TestMethod]
    [DataRow("middles", 0f, 0.4f, 4f)]
    [DataRow("middles", 0f, 1.5f, 4f)]
    [DataRow("edges", 1f, 0.4f, 6f)]
    [DataRow("edges", 1f, 1.5f, 6f)]
    public void ARangeIsMeasuredFromTheMiddlesOrLessTheWidthsThatTheGameGives(string from, float halfWidth, float radius, float reaches)
    {
        _halfWidth = halfWidth;
        Start(enemyAt: 18, $$"""
            "id": "dart", "targets": "enemy", "range": { "most": 4, "spare": 0.5, "from": "{{from}}" }, "windUp": 0.5,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
            """);
        _enemy = CreateWide(10, radius);
        Run(1);
        Assert.AreEqual(AbilityReasons.TooFar, UseInPlaceFrom(reaches + 0.6f)?.Kind);
        Assert.IsNull(UseInPlaceFrom(reaches + 0.4f));
        RunUntil("used dart");

        _told.Clear();
        PutEnemy(10);
        Assert.IsNull(Use("dart"));
        RunUntil("started dart");
        Assert.AreEqual(reaches, MetersToEnemy, 0.15f);
        PutEnemy(reaches + 0.6f);
        RunUntil("ended dart: Failed");
        Assert.DoesNotContain("used dart", _told);
    }

    [TestMethod]
    [DataRow("\"from\": \"middles\", \"most\": 0.3", null)]
    [DataRow("\"most\": 0.2", 0f)]
    public void WhoeverTouchesTheTargetIsNearEnoughForARangeThatIsShorterThanTheBodies(string range, float? halfWidth)
    {
        _halfWidth = halfWidth;
        Start(enemyAt: 18, Blow.Replace("\"most\": 1", range, StringComparison.Ordinal));
        _enemy = CreateWide(6, radius: 1.5f);
        Run(1);
        Assert.IsNull(Use("blow"));
        RunUntil("used blow");

        Assert.AreEqual(1.9f, MetersToEnemy, 0.3f);
        Assert.DoesNotContain("ended blow: Failed", _told);
    }

    // The bodies touch at 1.9 m.
    [TestMethod]
    [DataRow(2.9f, "abilities:too_near")]
    [DataRow(3.1f, null)]
    [DataRow(8.4f, null)]
    [DataRow(8.6f, "abilities:too_far")]
    public void AWeighingMeasuresARangeAsAnOrderDoes(float enemyAt, string? why)
    {
        Start(enemyAt: 18, """ "id": "dart", "targets": "enemy", "range": { "least": 3, "most": 8, "spare": 0.5, "from": "middles" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        _enemy = CreateWide(10, radius: 1.5f);
        Run(1);
        PutEnemy(enemyAt);
        using (AbilityWeighing weighing = _abilities.WeighTargets(View, _user, Find("dart")))
        {
            weighing.InPlace = true;
            Assert.AreEqual(why, weighing.Check(new(_enemy))?.Kind.Value);
        }
        Assert.AreEqual(why, UseInPlaceFrom(enemyAt)?.Kind.Value);
    }

    // The bodies touch at 0.8 m.
    [TestMethod]
    public void WhoeverIsTooNearForTheNextBlowGoesOutToTheirPlaceFirst()
    {
        Start(enemyAt: 1.6f, Blow.Replace("\"most\": 1", "\"least\": 0.5, \"most\": 1", StringComparison.Ordinal));
        Assert.IsNull(Use("blow"));
        RunUntil("started blow");
        Assert.AreEqual(1.6f, MetersToEnemy, 0.001f);
        PutEnemy(1.1f);
        Run(20);

        Assert.IsGreaterThan(2, _told.Count(static told => told == "used blow"), string.Join(", ", _told));
    }

    private float MetersToEnemy => Vector3.Distance(View.GetPlace(_user).Position, View.GetPlace(_enemy).Position);

    private EntityId CreateWide(float x, float radius) => _world.Create(new NewEntity
    {
        States = [_life.WithFull(), _mana.WithFull()],
        Body = new CylinderShape(radius, 1.8f),
        Place = new(new Vector3(x, 0, 0)),
    });

    private void PutEnemy(float meters)
    {
        _world.PutBodies([new(_enemy, new NavigationPlace(View.GetPlace(_user).Position + new Vector3(meters, 0, 0)))]);
        _world.Land();
    }

    private Refusal? UseInPlaceFrom(float meters)
    {
        PutEnemy(meters);
        return _abilities.UseOrder.Give(_world, _user, new AbilityOrder(Find("dart"), new(_enemy)) { InPlace = true }, out _);
    }

    [TestMethod]
    public void WithoutASpareRangeSomebodyWhoWalksAwaySlowlyIsStillFollowedAndStruck()
    {
        _spareRange = 0;
        Start(enemyAt: 3, Blow);
        _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(18, 0, 0)), 0.5f)));
        Assert.IsNull(Use("blow"));
        Run(150);

        int begun = _told.Count(static told => told == "started blow");
        Assert.IsLessThan(70, EnemyLife, string.Join(", ", _told));
        Assert.IsGreaterThanOrEqualTo(begun / 2, _told.Count(static told => told == "used blow"), string.Join(", ", _told));
    }

    [TestMethod]
    public void AnAttemptThatIsTooFarLetsTheNextOrderGoFirst()
    {
        Start(enemyAt: 1.8f, Blow, Sip.Replace("\"isImmediate\": true", "\"windUp\": 0.1", StringComparison.Ordinal));
        Assert.IsNull(Use("blow"));
        RunUntil("started blow");
        _world.Attach(new Attach(_user, Simulation.Abilities.Abilities.MakeOrder(Find("sip"), new(_user))) { Placing = Placing.AtEnd });
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(6, 0, 0)))]);
        RunUntil("used sip");

        AssertTold("started blow", "ended blow: Failed", "refused blow: abilities:too_far", "started sip", "used sip");
    }

    [TestMethod]
    public void AnAbilityThatIsOnlySeenIsUsedLikeAnyOther()
    {
        Start(enemyAt: 8, """ "id": "salute", "targets": "enemy", "range": { "most": 3 }, "costs": { "mana": 20 }, "windUp": 0.3, "recovery": 0.2, "isCosmetic": true """);
        Assert.IsNull(Use("salute"));
        RunUntil("ended salute: Finished");
        Assert.AreSequenceEqual(["started salute", "used salute", "ended salute: Finished"], _told);
        Assert.AreEqual(30, Mana);
    }

    [TestMethod]
    public void WhatAnAttackCountsForDecidesWhoWaitsAndWhoeverCountsNothingNeverDoes()
    {
        const string Rest = "\"targets\": \"enemy\", \"windUp\": 0.3, \"recovery\": 0.3, \"repeats\": true, \"isCosmetic\": true";
        _attackLimit = 3;
        Start(
            enemyAt: 6,
            $"\"id\": \"slash\", \"range\": {{ \"most\": 1 }}, \"takesPlace\": true, {Rest}",
            $"\"id\": \"cleave\", \"range\": {{ \"most\": 1 }}, \"takesPlace\": true, \"attackWeight\": \"user.level\", {Rest}",
            $"\"id\": \"shot\", \"range\": {{ \"most\": 8 }}, \"attackWeight\": 0, {Rest}");
        (EntityId second, EntityId large, EntityId archer) = (Create(12), Create(16), Create(-14));
        Run(1);
        Assert.IsNull(Use("slash"));
        Assert.IsNull(_abilities.Use(_world, second, Find("slash"), new(_enemy)));
        Run(1);
        Assert.IsNull(_abilities.Use(_world, large, Find("cleave"), new(_enemy)));
        Run(60);
        Assert.DoesNotContain("started cleave", _told);

        // The two who strike are above the limit now.
        _attackLimit = 1;
        Assert.IsNull(_abilities.Use(_world, archer, Find("shot"), new(_enemy)));
        RunUntil("started shot");

        _attackLimit = 3;
        _world.Remove(second);
        RunUntil("started cleave");
    }

    [TestMethod]
    [DataRow(true, 6, "used arrow")]
    [DataRow(false, 6, "used arrow")]
    [DataRow(true, 2, "refused arrow: abilities:no_way")]
    public void WhoeverHasNoWayToTheTargetGoesAsNearAsTheyCan(bool needsSight, int range, string told)
    {
        Start(enemyAt: 26, $$"""
            "id": "arrow", "targets": "enemy", "needsSight": {{(needsSight ? "true" : "false")}}, "range": { "most": {{range}} },
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
            """);
        Use("arrow");
        RunUntil(told);
        Assert.IsGreaterThan(18, View.GetPlace(_user).Position.X);
    }

    [TestMethod]
    public void WhoeverCannotGetThereIsToldSo()
    {
        Start(enemyAt: 14, Bolt);
        Use("bolt");
        Run(2);
        _world.Attach(_user, new Steer(0, 2));
        Run(2);
        AssertTold("refused bolt: abilities:no_way");
    }

    [TestMethod]
    public void UserWalksIntoRangeAndPaysWithTheEffect()
    {
        Start(enemyAt: 14, Bolt);
        Assert.IsNull(Use("bolt"));
        RunUntil("started bolt");
        Assert.AreEqual(14 - 12 - 0.8f, View.GetPlace(_user).Position.X, 0.35f);
        Assert.AreEqual(50, Mana);
        Run(4);
        Assert.AreEqual(50, Mana);
        Run(2);
        Assert.AreEqual(30, Mana);
        Assert.AreEqual(80, EnemyLife);
        Assert.IsTrue(Has(_enemy, typeof(Note)));
        Run(6);
        AssertTold("started bolt", "used bolt", "harmed by bolt", "ended bolt: Finished");
        Assert.IsFalse(Has(_user, typeof(UseAbility)));
    }

    [TestMethod]
    public void TargetThatLeavesTheRangeIsFollowedAndCostsNothingYet()
    {
        Start(enemyAt: 5, Bolt);
        Use("bolt");
        Run(3);
        _world.PutBodies([new BodyPlacement(_enemy, new(new Vector3(17, 0, 0)))]);
        Run(4);
        AssertTold("started bolt", "ended bolt: Failed");
        Assert.AreEqual(50, Mana);
        RunUntil("used bolt");
        Assert.AreEqual(30, Mana);
    }
}

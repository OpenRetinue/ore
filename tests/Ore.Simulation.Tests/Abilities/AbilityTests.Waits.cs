// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Waiting;

namespace Ore.Simulation.Tests.Abilities;

// Steps that wait for somebody else. The user is the one who is waited for, and another one waits.
public sealed partial class AbilityTests
{
    private const string Frozen = """{ "id": "frozen", "kind": "cold", "seconds": 1, "gives": { "held": { "rule": "ore:hold", "condition": "stunned" } } }, """;

    private const string Frost = """
        "id": "frost", "targets": "enemy", "range": { "most": 15 }, "windUp": 0.2, "recovery": 2, "do": [{ "shoot": { "what": "ball" } }],
        "onHit": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }, { "attach": { "rule": "statuses:active", "status": "frozen" }, "to": "target" }]
        """;

    private const string Graze = """
        "id": "graze", "targets": "enemy", "range": { "most": 15 }, "windUp": 0.2, "recovery": 2, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }], "hitChance": 0 } }]
        """;

    private static readonly string LostBall = Frost.Replace("frost", "lost_ball", StringComparison.Ordinal).Replace("\"least\": 1 }]", "\"least\": 1 }], \"hitChance\": 0", StringComparison.Ordinal);

    private readonly Dictionary<EntityId, Ended> _ends = [];
    private WaitOrders _waits = null!;
    private EntityId _waiter;

    [TestMethod]
    [DataRow("frost", 0, false)]
    [DataRow("bolt", 0, false)]
    [DataRow("frost", 15, false)]
    [DataRow("frost", 0, true)]
    public void AWaitIsOverOnceTheStepOfAnotherHasHitAndNotWhenTheyHaveRecovered(string ability, float walks, bool isStunned)
    {
        StartWithWaiter(Frost, Bolt, Sip);
        Give(new AbilityOrder(Find(ability), new(_enemy)));
        EntityId awaited = LastStepOf(_user);
        if (walks > 0)
        {
            GiveTo(_waiter, _abilities.Options.Orders.Walk, new WalkOrder(new(new(walks, 0, 5)), 5, Within: 0));
        }
        EntityId wait = Wait(new(WaitFor.Step(awaited)));
        EntityId stun = isStunned ? _world.Attach(_waiter, new Holds("stunned")) : default;
        RunUntil($"harmed by {ability}");
        Assert.IsTrue(WaitOrders.TryGet(View, wait, out PresentWait present));
        Assert.AreEqual((awaited, _user, _enemy), (present.Order, present.Of, present.Target));
        Assert.AreEqual(walks > 0, present.SecondsSoFar is null);
        Run(3);
        Assert.AreEqual(walks == 0 && !isStunned, _told.Contains("used sip"));
        if (isStunned)
        {
            _world.End(stun);
            Run(2);
        }
        else if (walks > 0)
        {
            Assert.IsTrue(WaitOrders.TryGet(View, wait, out present) && present.IsDone);
        }
        RunUntil("used sip");
        Assert.AreEqual(EndReason.Finished, _ends[wait].Reason);
        Assert.IsEmpty(RulesOf<Awaits>());
        Assert.AreEqual(walks > 0, _told.Contains($"ended {ability}: Finished"));
    }

    [TestMethod]
    [DataRow("frost", "is taken out", "ore:awaited-failed")]
    [DataRow("frost", "leaves", "ore:awaited-gone")]
    [DataRow("frost", "is late", "ore:waited-too-long")]
    [DataRow("frost", "is resisted", "ore:awaited-lacks-state")]
    [DataRow("frost", "strikes and is not late", null)]
    [DataRow("graze", "misses", "ore:awaited-missed")]
    [DataRow("lost_ball", "misses", "ore:awaited-missed")]
    public void AWaitFailsWithTheStepOfAnotherAndEndsTheStepsAfterIt(string ability, string what, string? why)
    {
        StartWithWaiter(Frost, Graze, LostBall, Sip);
        GiveWalk(what == "is late" ? -15 : -2);
        Give(new AbilityOrder(Find(ability), new(_enemy)) { IsAdded = true });
        if (what == "is resisted")
        {
            _world.Attach(_enemy, new Resists());
        }
        EntityId awaited = LastStepOf(_user);
        EntityId wait = Wait(new(WaitFor.Step(awaited) with { TargetHas = ability == "graze" ? null : NamedState.Status(new("frozen")) }) { MostSeconds = 2 });
        Run(2);
        if (what == "is taken out")
        {
            Assert.IsNull(TakeOut(awaited).Refusal);
        }
        else if (what == "leaves")
        {
            _world.Leave(_user);
        }
        Run(25);

        Assert.AreEqual(why, _ends[wait].Why?.Kind.Value);
        Assert.AreEqual(why is null, _told.Contains("used sip"));
        Assert.IsEmpty(RulesOf<Awaits>());
    }

    [TestMethod]
    [DataRow("""{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }""", "")]
    [DataRow("""{ "shoot": { "what": "ball" } }""", """, "onHit": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }]""")]
    public void AWaitForAnImmediateAbilityIsOverOnceItHasHit(string effect, string onHit)
    {
        StartWithWaiter($$""" "id": "dart", "targets": "enemy", "range": { "most": 15 }, "isImmediate": true, "do": [{{effect}}]{{onHit}} """, Sip);
        GiveWalk(-2);
        Give(new AbilityOrder(Find("dart"), new(_enemy)) { IsAdded = true });
        EntityId wait = Wait(new(WaitFor.Step(LastStepOf(_user))));
        Run(25);

        Assert.AreEqual((EndReason.Finished, null), (_ends[wait].Reason, _ends[wait].Why?.Kind.Value));
        Assert.IsGreaterThan(_told.IndexOf("harmed by dart"), _told.IndexOf("used sip"));
        Assert.IsEmpty(RulesOf<Awaits>());
    }

    [TestMethod]
    public void AWaitForAStepWhoseTargetHasDiedIsLeftOut()
    {
        StartWithWaiter(Finish, Frost, Sip);
        Give(new AbilityOrder(Find("finish"), new(_enemy)));
        Give(new AbilityOrder(Find("frost"), new(_enemy)) { IsAdded = true });
        EntityId wait = Wait(new(WaitFor.Step(LastStepOf(_user))));
        RunUntil("used sip");
        Assert.AreEqual(Refusal.Gone.Kind, _ends[wait].Why?.Kind);
    }

    [TestMethod]
    public void SomebodyWaitsForAStepThatIsAimedAtTheDead()
    {
        StartWithWaiter(""" "id": "burn", "targets": ["enemy", "dead"], "range": { "most": 15 }, "windUp": 0.2, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }] """, Sip);
        _world.Request(_life.Kill, new Kill(_enemy));
        Run(1);
        Give(new AbilityOrder(Find("burn"), new(_enemy)));
        WaitOrder order = new(WaitFor.Step(LastStepOf(_user)));

        using PlayerOrders orders = new();
        orders.Begin(_world);

        Assert.IsNull(orders.Check(_waits.Wait, _waiter, order));
        EntityId wait = Wait(order);
        RunUntil("used sip");
        Assert.AreEqual(EndReason.Finished, _ends[wait].Reason);
    }

    [TestMethod]
    [DataRow("status")]
    [DataRow("kind")]
    [DataRow("condition")]
    [DataRow("time")]
    public void SomebodyWaitsForAStateOrATime(string what)
    {
        StartWithWaiter(Frost, Sip);
        Wait(new(what switch
        {
            "status" => WaitFor.Status(_enemy, new("frozen")),
            "kind" => WaitFor.Status(_enemy, new("cold")),
            "condition" => WaitFor.Condition(_enemy, "stunned"),
            _ => WaitFor.Seconds(1),
        }));
        Run(8);
        Assert.DoesNotContain("used sip", _told);
        if (what != "time")
        {
            Give(new AbilityOrder(Find("frost"), new(_enemy)));
            RunUntil("harmed by frost");
        }
        Run(4);
        Assert.Contains("used sip", _told);
    }

    [TestMethod]
    public void AWaitThatHasBegunCanBeTakenOutAndTheStepAfterItBegins()
    {
        StartWithWaiter(Frost, Sip);
        GiveWalk(-15);
        EntityId wait = Wait(new(WaitFor.Step(LastStepOf(_user))));
        Run(3);
        Assert.IsFalse(View.IsWaitingStep(wait));

        Assert.IsNull(GiveTo(_waiter, _abilities.Options.Orders.TakeOut, new TakeOutOrder(wait)).Refusal);
        Run(4);

        Assert.AreEqual(EndReason.Finished, _ends[wait].Reason);
        Assert.Contains("used sip", _told);
        Assert.IsEmpty(RulesOf<Awaits>());
    }

    [TestMethod]
    public void NobodyWaitsForThemselvesOrInACircle()
    {
        StartWithWaiter(Frost, Sip);
        GiveTo(_waiter, _abilities.Options.Orders.Walk, new WalkOrder(new(new(8, 0, 5)), 5));
        EntityId walk = LastStepOf(_waiter);
        Assert.AreEqual("ore:nothing-to-wait-for", GiveTo(_waiter, _waits.Wait, new WaitOrder(WaitFor.Step(walk)) { IsAdded = true }).Refusal?.Kind.Value);
        Assert.IsNull(GiveTo(_user, _waits.Wait, new WaitOrder(WaitFor.Step(walk))).Refusal);
        Give(new AbilityOrder(Find("frost"), new(_enemy)) { IsAdded = true });
        WaitOrder back = new(WaitFor.Step(LastStepOf(_user)));

        Assert.AreEqual("ore:waits-in-circle", GiveTo(_waiter, _waits.Wait, back).Refusal?.Kind.Value);
        Assert.IsNull(GiveTo(_waiter, _waits.Wait, back with { IsAdded = true }).Refusal);
    }

    [TestMethod]
    [DataRow(6, null)]
    [DataRow(1.5f, "ore:waited-too-long")]
    public void AWaitIsForeseenWithTheWholeLineOfTheOther(float most, string? why)
    {
        StartWithWaiter(Frost, Sip);
        GiveWalk(-8);
        Give(new AbilityOrder(Find("frost"), new(_enemy)) { InPlace = true, IsAdded = true });
        GiveWalk(4, isAdded: true);
        Give(new AbilityOrder(Find("frost"), new(_enemy)) { IsAdded = true });
        View.FindStack(_user, _abilities.Options.Orders.Line, _line);
        EntityId wait = Wait(new(WaitFor.Step(_line[1])) { MostSeconds = most });
        LinePreview preview = new(_world, _abilities.Options.Orders);
        while (preview.Update(_waiter) && !preview.IsComplete)
        {
        }

        StepPreview step = preview.Steps[0];
        Assert.AreEqual(wait, step.Order);
        Assert.AreEqual(Unforeseen.WaitsForOther, step.Unforeseen);
        Assert.AreEqual(1.8, step.Seconds!.Value, 0.15);
        Assert.AreEqual(why, step.Refusal?.Kind.Value);
        Assert.AreEqual(why is null ? 1.8 : 0, preview.Steps[1].BeginsIn!.Value, 0.15);
    }

    [TestMethod]
    public void AnAbilitySaysWhichStatesItCanLeaveOnItsTarget()
    {
        StartWithWaiter(Frost, Bolt, """
            "id": "hush", "targets": "enemy", "range": { "most": 15 }, "do": [{ "attach": { "rule": "ore:hold", "condition": "stunned", "seconds": 1 }, "to": "target" },
              { "command": "give_status", "who": "target", "status": "frozen" }, { "attach": { "rule": "statuses:active", "status": "blessing" }, "to": "user" },
              { "delayed": { "after": 1, "do": [{ "attach": { "rule": "statuses:active", "status": "blessing" }, "to": "target" }] } }]
            """);
        Assert.AreSequenceEqual([NamedState.Status(new("frozen"))], _abilities.FindStatesOnTarget(Find("frost")));
        Assert.IsEmpty(_abilities.FindStatesOnTarget(Find("bolt")));
        Assert.AreSequenceEqual([NamedState.Condition("stunned"), NamedState.Status(new("frozen"))], _abilities.FindStatesOnTarget(Find("hush")));
    }

    private readonly List<EntityId> _line = [];

    private void StartWithWaiter(params string[] abilities)
    {
        _moreStatuses = Frozen;
        Start(enemyAt: 6, abilities);
        _waiter = Create(0, z: 5);
        Run(1);
    }

    // The wait, with a drink as the step after it.
    private EntityId Wait(WaitOrder order)
    {
        Assert.IsNull(GiveTo(_waiter, _waits.Wait, order with { IsAdded = true }).Refusal);
        EntityId wait = LastStepOf(_waiter);
        Assert.IsNull(GiveTo(_waiter, _abilities.UseOrder, new AbilityOrder(Find("sip"), new(_waiter)) { IsAdded = true }).Refusal);
        return wait;
    }

    private OrderReply GiveTo<TOrder>(EntityId who, OrderKind<TOrder> kind, TOrder order)
        where TOrder : struct
    {
        using PlayerOrders orders = new();
        orders.Begin(_world);
        return orders.Give(kind, who, order);
    }

    private EntityId LastStepOf(EntityId who)
    {
        View.FindStack(who, _abilities.Options.Orders.Line, _line);
        return _line[^1];
    }

    private List<EntityId> RulesOf<TParameters>()
        where TParameters : RuleParameters
    {
        List<EntityId> found = [];
        View.FindRules<TParameters>(found);
        return found;
    }
}

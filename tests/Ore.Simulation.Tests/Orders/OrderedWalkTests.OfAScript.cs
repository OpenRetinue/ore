// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Content;
using Ore.Simulation.Formations;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Orders;

/// <content>Steps that a script plays by orders.</content>
public sealed partial class OrderedWalkTests
{
    [TestMethod]
    public void AScriptPlaysItsStepsAndSaysWhyOneFailed()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin(new() { NameOf = static (_, _) => new DefinitionId("hero") });
        ScriptedStep To(string name, float x, int mostCalls) => new(name, mostCalls, (_, orders) => orders.Give(_orders.Walk, body, new WalkOrder(At(x, 0), 3)))
        {
            IsReached = world => MathF.Abs(world.GetPlace(body).Position.X - x) < 0.2f,
        };
        using ScriptedPlayer player = new(orders, [To("near", 2, 100), To("outside", 40, 1000), To("far", -8, 5), new("anything", 100, To("", 1, 0).Order)]);

        List<ScriptedStepEnd> ends = Play(player, () => _world.Step());

        Assert.AreSequenceEqual([ScriptedStepEnd.Done, ScriptedStepEnd.Stuck, ScriptedStepEnd.Limit, ScriptedStepEnd.Done], ends);
        ScriptedStepResult outside = player.Results[1];
        Assert.AreEqual(10, Assert.ContainsSingle(outside.Reasons).Value);
        Assert.IsInRange(90, 110, outside.Calls);
        Assert.AreEqual("outside", outside.Lines[0].Text);
        Assert.StartsWith("far: limit after 5 calls, under way: ", player.Results[2].ToString());
        Assert.AreEqual("ore:walk", player.Results[2].UnderWay?.Kind.ToString());
        using StringWriter text = new(CultureInfo.InvariantCulture);
        player.WriteTo(text);
        Assert.Contains("ore:no-place 10", text.ToString());
    }

    [TestMethod]
    public void AScriptGoesOnInAnotherWorldAndBesideAnotherOrder()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin();
        LookOrders look = new();
        ScriptedStep walk = new("there", 200, (_, orders) => orders.Give(_orders.Walk, body, new WalkOrder(At(5, 0), 3)))
        {
            IsReached = world => world.GetPlace(body).Position.X > 4.8f,
        };
        using ScriptedPlayer player = new(orders, [walk], new()
        {
            GiveMeanwhile = (_, orders) => look.Given == 0 ? orders.Give(look, body, new Look(At(0, 1).Position)) : default,
        });

        int steps = 0;
        List<ScriptedStepEnd> ends = Play(player, () =>
        {
            Run(1f / TicksPerSecond, isLoaded: ++steps == 20);
            if (steps == 20)
            {
                orders.Begin(_world);
            }
        });

        Assert.AreEqual(ScriptedStepEnd.Done, Assert.ContainsSingle(ends));
        Assert.AreEqual(1, look.Given);
        List<OrderEntry> lines = [];
        orders.CopyTo(lines);
        Assert.HasCount(2, lines.FindAll(static line => line.Kind.ToString() == "ore:walk"));
    }

    [TestMethod]
    public void AnOrderOfAStepThatMadeRoomForAnotherIsGivenAnewAndHasNotFailed()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin();
        OrderReply Walk(float x, float z) => orders.Give(_orders.Walk, body, new WalkOrder(At(x, z), 3));
        bool hasTurned = false;
        using ScriptedPlayer player = new(orders, [new("there", 200, (_, _) => Walk(5, 0))], new()
        {
            GiveMeanwhile = (_, _) =>
            {
                bool turns = !hasTurned && PositionOf(body).X > 1;
                hasTurned |= turns;
                return turns ? Walk(2, 2) : default;
            },
        });

        Play(player, () => _world.Step());

        ScriptedStepResult result = Assert.ContainsSingle(player.Results);
        Assert.AreEqual((ScriptedStepEnd.Done, 0), (result.End, result.Reasons.Count));
        Assert.IsGreaterThan(4.5f, PositionOf(body).X);
        List<OrderEntry> lines = [];
        orders.CopyTo(lines);
        Assert.HasCount(3, lines.FindAll(static line => line.Kind.ToString() == "ore:walk"));
    }

    [TestMethod]
    public void AnOrderToSeveralIsOverForAScriptOnceItIsForAllAndFailsWithTheFirstReason()
    {
        EntityId[] bodies = [CreateAt(0, 0), CreateAt(0, 1)];
        _world.Step();
        PlayerOrders orders = Begin();
        ScriptedStep walk = new("together", 200, (_, orders) => orders.Give(FormationOrders.Walk, bodies, new FormationWalkOrder(At(6, 0), 3, Wedge)));
        using ScriptedPlayer player = new(orders, [walk]);

        int steps = 0;
        Play(player, () =>
        {
            if (++steps == 5)
            {
                _world.PutBodies([new(bodies[1], At(0, 5))]);
            }
            _world.Step();
        });

        ScriptedStepResult result = Assert.ContainsSingle(player.Results);
        Assert.AreEqual(new("ore:put-elsewhere", 1), Assert.ContainsSingle(result.Reasons));
        Assert.IsGreaterThan(4.5f, PositionOf(bodies[0]).X, "the other one has arrived");
    }

    private List<ScriptedStepEnd> Play(ScriptedPlayer player, Action step)
    {
        List<ScriptedStepEnd> ends = [];
        for (int call = 0; !player.IsOver && call < 2000; call++)
        {
            step();
            _world.Events.Deliver();
            if (player.Update() is { } ended)
            {
                ends.Add(ended.End);
            }
        }
        Assert.IsTrue(player.IsOver);
        return ends;
    }
}

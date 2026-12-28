// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Formations;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Orders;

/// <content>Orders that a player gives, and their list.</content>
public sealed partial class OrderedWalkTests
{
    private static readonly OrderGiving ByPointer = new(new DefinitionId("pointer"));
    private static readonly OrderGiving Held = ByPointer with { Press = OrderPress.Held };

    [TestMethod]
    public void TheListSaysWhatAWalkHasStartedAndWhyAnotherWasRefused()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin(new() { NameOf = static (_, _) => new DefinitionId("hero") });

        OrderReply walk = orders.Give(_orders.Walk, body, new WalkOrder(At(3, 0), 3), ByPointer);
        OrderReply again = orders.Give(_orders.Walk, body, new WalkOrder(At(3, 0), 3), ByPointer);
        WalkOrder outside = new(At(40, 0), 3);
        Assert.AreEqual("ore:no-place", orders.Check(_orders.Walk, body, outside)?.Kind.ToString());
        OrderReply refused = orders.Give(_orders.Walk, body, outside, ByPointer);

        Assert.AreEqual((walk.Number, null, true), (again.Number, again.Refusal, again.IsRepeated));
        Assert.IsTrue(orders.TryFind(walk.Number, out OrderEntry entry));
        Assert.AreEqual((body, 2, OrderAnswer.Taken), (entry.Who, entry.Times, entry.Answer));
        Assert.IsInstanceOfType<MoveTo>(_world.View.GetParameters(entry.Started));
        Assert.AreEqual("ore:no-place", refused.Refusal?.Kind.ToString());
        using StringWriter text = new(CultureInfo.InvariantCulture) { NewLine = "\n" };
        orders.WriteTo(text);
        Assert.AreEqual(
            """
            1 a world begins
            1 pointer: hero ore:walk to 3.0 0.0 0.0: taken
            1 pointer: hero ore:walk to 40.0 0.0 0.0: refused, nobody can stand there (ore:no-place)

            """,
            text.ToString());
    }

    [TestMethod]
    public void AWalkToTheNearestPlaceThatCanBeReachedArrivesWhereTheListSaysItEnds()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin(new());

        Assert.IsTrue(_world.View.TryFindNearestReachable(body, At(15, 0), 10, out NavigationPlace edge));
        OrderReply walk = orders.Give(_orders.Walk, body, new WalkOrder(edge, 3), ByPointer);
        Run(5);

        Assert.AreEqual(9.6f, edge.Position.X, 0.2f);
        Assert.IsNull(walk.Refusal);
        Assert.AreEqual(edge.Position.X, PositionOf(body).X, 0.1f);
        Assert.IsFalse(_world.View.TryFindNearestReachable(body, At(15, 0), 3, out _));
    }

    [TestMethod]
    public void AWayLeadsToSomebodyBesideTheGroundOnlyWithinADistance()
    {
        EntityId body = CreateAt(0, 0);
        EntityId other = CreateAt(15, 0);

        Assert.IsTrue(_world.View.CanWalkTo(body, At(5, 0), 0));
        Assert.IsTrue(_world.View.CanWalkTo(body, other, 6));
        Assert.IsFalse(_world.View.CanWalkTo(body, other, 3));
    }

    [TestMethod]
    public void AButtonThatStaysPressedAsksSeldomAndIsOneLineForEachAnswer()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin();
        OrderReply Hold(float x) => orders.Give(_orders.Walk, body, new WalkOrder(At(x, 0), 3), Held);

        OrderReply outside = Hold(40);
        for (int step = 0; step < TicksPerSecond; step++)
        {
            _world.Step();
            Assert.AreEqual(outside with { IsRepeated = true }, Hold(40));
        }
        Assert.IsTrue(orders.TryFind(outside.Number, out OrderEntry entry));
        Assert.AreEqual((3, (long)TicksPerSecond), (entry.Times, entry.LastStep - entry.FirstStep));

        Run(0.1f);
        OrderReply inside = Hold(5);
        for (int step = 1; step <= 10; step++)
        {
            _world.Step();
            Hold(5 + (step * 0.1f));
        }
        Assert.IsTrue(orders.TryFind(inside.Number, out entry));
        Assert.AreEqual((3, 4, OrderAnswer.Taken), (orders.Count, entry.Times, entry.Answer));
        Assert.IsTrue(_world.Exists(entry.Started));
        Assert.AreEqual(0, Allocations.WhenWarm(() => Hold(6)));
    }

    [TestMethod]
    public void TwoButtonsThatStayPressedAreOneLineEach()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin();
        LookOrders look = new();

        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            orders.Give(_orders.Walk, body, new WalkOrder(At(5, 0), 3), Held);
            orders.Give(look, body, new Look(At(0, step * 0.1f).Position), Held);
            _world.Step();
        }

        Assert.AreEqual(3, orders.Count);
        Assert.IsInRange(10, 20, look.Given);
    }

    [TestMethod]
    public void LettingGoInAPauseSendsThemWhereThePointerIsAndElseDoesNothing()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin();
        OrderReply Walk(float x, OrderPress press) => orders.Give(_orders.Walk, body, new WalkOrder(At(x, 0), 3), ByPointer with { Press = press });
        Assert.AreEqual(default, Walk(2, OrderPress.LetGo));

        long number = Walk(2, OrderPress.Pressed).Number;
        Walk(4, OrderPress.Held);
        Assert.IsTrue(orders.TryFind(number, out OrderEntry entry));
        Assert.AreEqual((2, 1), (entry.Note.Place!.Value.X, entry.Times));
        Assert.AreEqual(number, Walk(4, OrderPress.LetGo).Number);
        Walk(4, OrderPress.LetGo);

        Assert.IsTrue(orders.TryFind(number, out entry));
        Assert.AreEqual((4, 2, 2), (entry.Note.Place!.Value.X, entry.Times, orders.Count));
        Run(3);
        Assert.AreEqual(4, PositionOf(body).X, 0.1f);
    }

    [TestMethod]
    public void TheListSaysHowEachOrderEnded()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        PlayerOrders orders = Begin();
        long Walk(float x) => orders.Give(_orders.Walk, body, new WalkOrder(At(x, 0), 3), ByPointer).Number;
        (EndReason?, string) EndOf(long number)
        {
            _world.Events.Deliver();
            Assert.IsTrue(orders.TryFind(number, out OrderEntry entry));
            Assert.AreEqual(entry.End is null, entry.EndStep == 0);
            return (entry.End, entry.WhyKind.ToString() ?? "");
        }

        long done = Walk(1);
        Assert.AreEqual((null, ""), EndOf(done));
        Run(1);
        Assert.AreEqual((EndReason.Finished, ""), EndOf(done));
        long again = Walk(1);
        Assert.AreNotEqual(done, again);

        long replaced = Walk(5);
        long givenUp = Walk(6);
        Assert.AreEqual((EndReason.Replaced, ""), EndOf(replaced));
        _world.Attach(body, new Steer(0, 2));
        Run(0.2f);
        Assert.AreEqual((EndReason.Failed, "ore:moved"), EndOf(givenUp));
        Assert.IsTrue(orders.TryFind(givenUp, out OrderEntry entry));
        Assert.EndsWith($": taken, broken off at {entry.EndStep}, something else moves them (ore:moved)", entry.ToString());

        long stopped = Walk(5);
        long stops = orders.Give(_orders.Stop, body, default).Number;
        Assert.AreEqual((EndReason.Cancelled, ""), EndOf(stopped));
        Assert.AreNotEqual(stops, orders.Give(_orders.Stop, body, default).Number, "a stop is done at once");
    }

    [TestMethod]
    public void SeveralSentTogetherAreALineEachAndNobodyGoesWithoutRoomForAll()
    {
        // A cell in which one can stand.
        (_navigator, _world) = CreateWorld([(-8.4f, -8.4f, -5.6f, -8), (-8.4f, -6, -5.6f, -5.6f), (-8.4f, -8.4f, -8, -5.6f), (-6, -8.4f, -5.6f, -5.6f)]);
        EntityId[] bodies = [CreateAt(0, 0), CreateAt(0, 1), CreateAt(0, 2)];
        _world.Request(_life.Kill, new Kill(bodies[1]));
        _world.Step();
        PlayerOrders orders = Begin();
        List<OrderEntry> lines = [];
        OrderReply Send(float x, float z, OrderPress press) =>
            orders.Give(FormationOrders.Walk, bodies, new FormationWalkOrder(At(x, z), 3, Wedge), ByPointer with { Press = press });

        Assert.AreEqual("ore:no-room-for-all", Send(-7, -7, OrderPress.Pressed).Refusal?.Kind.ToString());
        Assert.AreEqual(2, orders.Count);

        OrderReply sent = Send(4, 0, OrderPress.Pressed);
        Assert.IsNull(sent.Refusal);
        for (int step = 1; step <= 10; step++)
        {
            _world.Step();
            Assert.AreEqual(sent with { IsRepeated = true }, Send(4 + (step * 0.05f), 0, OrderPress.Held));
        }
        orders.FindWith(sent.Number, lines);
        Assert.AreSequenceEqual(bodies, lines.Select(static line => line.Who));
        Assert.AreSequenceEqual([OrderAnswer.Taken, OrderAnswer.Refused, OrderAnswer.Taken], lines.Select(static line => line.Answer));
        Assert.IsTrue(lines.TrueForAll(line => line.Times is > 1 and < 5 && line.LastStep == _world.Tick));

        Run(3);
        _world.Events.Deliver();
        orders.FindWith(sent.Number, lines);
        Assert.AreSequenceEqual([EndReason.Finished, null, EndReason.Finished], lines.Select(static line => line.End));
        Assert.IsGreaterThan(0.85f, System.Numerics.Vector3.Distance(PositionOf(bodies[0]), PositionOf(bodies[2])));
    }

    [TestMethod]
    public void AFormationIsTurnedTheWayFromWhereItsLeaderWillBeAndAsTheLeaderLooksWithoutAWay()
    {
        EntityId leader = CreateAt(0, 0);
        EntityId other = CreateAt(-1, 0);
        _world.Attach(leader, new Face(facing: MathF.PI / 2));
        _world.Step();
        PlayerOrders orders = Begin();
        void Send(float x, float z, bool isAdded) =>
            Assert.IsNull(orders.Give(FormationOrders.Walk, [leader, other], new FormationWalkOrder(At(x, z), 3, [new(0, 1)]) { IsAdded = isAdded }).Refusal);

        Send(0, 0, isAdded: false);
        Run(3);
        Assert.IsLessThan(0.3f, System.Numerics.Vector3.Distance(new(-1, 0, 0), PositionOf(other)), "The leader looks along X.");

        Send(6, 0, isAdded: false);
        Send(6, 6, isAdded: true);
        Run(8);
        Assert.IsLessThan(0.3f, new[] { leader, other }.Min(who => System.Numerics.Vector3.Distance(new(6, 0, 5), PositionOf(who))), "The last way goes along Z.");
    }

    [TestMethod]
    public void AStickIsOneLineAndEndsTheOrdersOfARuleUntilItIsLetGo()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        Refusal? scene = null;
        PlayerOrders orders = Begin(new() { CheckAny = (_, _) => scene });
        OrderReply Steer(float direction, OrderPress press) => orders.Give(_orders.Steer, body, new SteerOrder(direction, 3), ByPointer with { Press = press });
        void AssertThatItStands()
        {
            System.Numerics.Vector3 before = PositionOf(body);
            Run(0.5f);
            Assert.AreEqual(before, PositionOf(body));
        }

        Give(body, new MoveTo(new Walk(At(-8, 0), 3)));
        Run(0.5f);
        long number = Steer(0, OrderPress.Pressed).Number;
        for (int step = 1; step <= TicksPerSecond; step++)
        {
            if (step == 10)
            {
                Give(body, new MoveTo(new Walk(At(-8, 0), 3)));
            }
            _world.Step();
            Assert.AreEqual(number, Steer(step * 0.05f, OrderPress.Held).Number);
        }
        Assert.IsGreaterThan(2, PositionOf(body).Z);
        Assert.AreEqual(0, Allocations.WhenWarm(() => Steer(1, OrderPress.Held)));

        Steer(1, OrderPress.LetGo);
        AssertThatItStands();
        _world.Events.Deliver();
        Assert.IsTrue(orders.TryFind(number, out OrderEntry entry));
        Assert.AreEqual(EndReason.Cancelled, entry.End);

        Steer(0, OrderPress.Pressed);
        Run(0.2f);
        scene = new Refusal("a scene is on");
        Assert.AreEqual(scene, Steer(0, OrderPress.Held).Refusal);
        AssertThatItStands();
    }

    [TestMethod]
    public void StopEndsWhatThePlayerOrderedForWhomItNamesAndNothingElse()
    {
        EntityId told = CreateAt(0, 0);
        EntityId other = CreateAt(0, 3);
        EntityId steered = CreateAt(0, 6);
        EntityId ofARule = CreateAt(0, -3);
        _world.Step();
        PlayerOrders orders = Begin();
        foreach (EntityId body in new[] { told, other })
        {
            orders.Give(_orders.Walk, body, new WalkOrder(At(8, 0), 3));
        }
        _world.Attach(steered, new Steer(0, 2));
        Give(ofARule, new MoveTo(new Walk(At(8, -3), 3)));
        Run(0.2f);

        foreach (EntityId body in new[] { told, steered, ofARule })
        {
            Assert.IsNull(orders.Give(_orders.Stop, body, default).Refusal);
        }

        Dictionary<EntityId, float> before = _bodies.ToDictionary(static body => body, body => PositionOf(body).Length());
        Run(0.5f);
        Assert.AreSequenceEqual([other, ofARule], _bodies.Where(body => MathF.Abs(PositionOf(body).Length() - before[body]) > 0.1f));
    }

    [TestMethod]
    public void TheOldestLinesGoFirstAndTheNumbersGoOnInTheNextWorld()
    {
        EntityId body = CreateAt(0, 0);
        PlayerOrders orders = Begin(new() { Capacity = 3 });
        long first = orders.Give(_orders.Walk, body, new WalkOrder(At(3, 0), 3)).Number;
        orders.Note("the map was opened");
        Assert.IsTrue(orders.TryFind(first, out _));

        orders.Begin(_world);
        long second = orders.Give(_orders.Walk, body, new WalkOrder(At(3, 0), 3)).Number;

        List<OrderEntry> found = [];
        orders.CopyTo(found);
        Assert.IsFalse(orders.TryFind(first, out _));
        Assert.AreSequenceEqual([second - 2, second - 1, second], found.Select(static entry => entry.Number));
        Assert.AreEqual("the map was opened", found[0].Text);
    }

    private readonly record struct Look(System.Numerics.Vector3 To);

    // An order of a game that starts nothing.
    private sealed class LookOrders() : OrderKind<Look>(new("game:look"))
    {
        public int Given { get; private set; }

        protected internal override Refusal? Check(WorldView world, EntityId who, in Look order) => null;

        protected internal override Refusal? Give(World world, EntityId who, in Look order, out EntityId started)
        {
            started = default;
            Given++;
            return null;
        }

        protected internal override OrderNote Describe(WorldView world, in Look order) => new(Place: order.To);
    }

    private PlayerOrders Begin(PlayerOrdersOptions? options = null)
    {
        PlayerOrders orders = new(options);
        orders.Begin(_world);
        return orders;
    }
}

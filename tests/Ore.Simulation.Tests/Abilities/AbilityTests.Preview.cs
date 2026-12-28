// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

// What a screen is told of the orders that wait.
public sealed partial class AbilityTests
{
    private const string Flare = """
        "id": "flare", "targets": "enemy", "range": { "most": 8 }, "costs": { "mana": 30 }, "windUp": 0.5, "recovery": 0.5,
        "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1, "most": 9 }] } }]
        """;

    private double? _manaPerSecond;

    private sealed class ManaRate(double perSecond) : Value<Regain>
    {
        private readonly double _perSecond = perSecond;

        protected internal override void Describe(in Regain question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in Regain question, WorldView world) => _perSecond;
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(0d)]
    [DataRow(2d)]
    public void EachStepIsForeseenFromWhereThoseBeforeItLeaveThemAndOneCanBeTakenOut(double? manaPerSecond)
    {
        _manaPerSecond = manaPerSecond;
        Start(enemyAt: 18, Flare);
        // Nothing comes back for a while after a fall, but it will.
        _world.ChangeAmount(new(_user, _mana, -5));
        _world.ChangeAmount(new(_user, _mana, 5));
        AbilityOrder flare = new(Find("flare"), new(_enemy)) { InPlace = true, IsAdded = true };
        LinePreview preview = new(_world, _abilities.Options.Orders);
        GiveWalk(12);
        Give(flare);
        Give(flare);
        GiveWalk(2, isAdded: true);

        Assert.IsTrue(preview.Update(_user));
        Assert.IsFalse(preview.Update(_user));
        Assert.IsTrue(preview.IsComplete);
        StepPreview[] steps = [.. preview.Steps];
        Assert.AreSequenceEqual([true, false, false, false], steps.Select(static step => step.IsUnderWay));
        Assert.AreSequenceEqual([0f, 12, 12, 12], steps.Select(static step => step.From!.Value.Position.X), Near);
        Assert.AreSequenceEqual([12f, 12, 12, 2], steps.Select(static step => step.To!.Value.Position.X), Near);
        Assert.AreSequenceEqual([0, 2.4f, 3.4f, 3.4f], steps.Select(static step => (float)step.BeginsIn!.Value), Near);
        Assert.AreEqual(12, steps[0].Path![^1].Position.X, 0.1f);
        Assert.IsNull(steps[1].Path);
        Assert.AreEqual(new StepCost(_mana, _user, 30) { Left = 20 }, steps[1].Costs.Single());
        Assert.IsNull(steps[1].Refusal);
        Assert.AreEqual(AbilityReasons.TooExpensive, steps[2].Refusal?.Kind);
        Assert.AreEqual(manaPerSecond > 0 ? Unforeseen.AmountReturns : Unforeseen.None, steps[2].Unforeseen);

        Assert.AreEqual(new DefinitionId("ore:no-waiting-step"), TakeOut(steps[0].Order).Refusal?.Kind);
        Assert.IsNull(TakeOut(steps[1].Order).Refusal);
        Assert.IsTrue(preview.Update(_user));
        Assert.AreSequenceEqual([steps[0].Order, steps[2].Order, steps[3].Order], preview.Steps.Select(static step => step.Order));
        Assert.IsNull(preview.Steps[1].Refusal);
    }

    [TestMethod]
    public void AUseIsForeseenAboutWhereAndWhenItHappens()
    {
        Start(enemyAt: 18, Flare, Bolt);
        LinePreview preview = new(_world, _abilities.Options.Orders);
        GiveWalk(3);
        Give(new AbilityOrder(Find("bolt"), new(_enemy)) { IsAdded = true });
        Give(new AbilityOrder(Find("bolt"), new(_enemy)) { IsAdded = true });
        preview.Update(_user);
        StepPreview bolt = preview.Steps[1];
        Assert.AreEqual(Unforeseen.None, bolt.Unforeseen);
        Assert.AreEqual(Unforeseen.CoolsDown, preview.Steps[2].Unforeseen);

        long before = _world.Tick;
        RunUntil("ended bolt: Finished");
        Assert.AreEqual(bolt.To!.Value.Position.X, View.GetPlace(_user).Position.X, 0.5f);
        Assert.AreEqual(bolt.BeginsIn!.Value + bolt.Seconds!.Value, (_world.Tick - before) / 10.0, 0.6);
    }

    [TestMethod]
    public void AWayThatIsStillSearchedOrDoesNotExistIsSaid()
    {
        Start(enemyAt: 30, Flare);
        LinePreview preview = new(_world, _abilities.Options.Orders) { PathNodesPerCall = 1 };
        GiveWalk(3);
        GiveWalk(-3, isAdded: true);
        Give(new AbilityOrder(Find("flare"), new(_enemy)) { IsAdded = true });
        _world.Attach(new Attach(_user, new MoveTo(new Walk(new NavigationPlace(new(22, 0, 0)), 5)) { NearEnough = 3 }) { Placing = Placing.AsStep });
        _world.Land();
        preview.Update(_user);
        Assert.IsFalse(preview.IsComplete);
        Assert.AreEqual(Unforeseen.PathPending, preview.Steps[1].Unforeseen);
        Assert.IsNull(preview.Steps[1].Path);

        for (int calls = 0; !preview.IsComplete; calls++)
        {
            Assert.IsLessThan(10, calls);
            preview.Update(_user);
        }
        Assert.IsNotNull(preview.Steps[1].Path);
        Assert.AreEqual(WalkFailure.NoWay, preview.Steps[2].Refusal);
        Assert.IsNull(preview.Steps[3].Refusal);
        Assert.IsInRange(19, 20, preview.Steps[3].To!.Value.Position.X);
    }

    [TestMethod]
    public void APreviewChangesNothing()
    {
        Assert.AreEqual(Play(isAsked: false), Play(isAsked: true));

        string Play(bool isAsked)
        {
            Start(enemyAt: 18, Flare, Blow, Sip);
            LinePreview preview = new(_world, _abilities.Options.Orders) { PathNodesPerCall = 1 };
            for (int step = 0; step < 300; step++)
            {
                if (step % 60 == 0)
                {
                    GiveWalk(step % 120 == 0 ? -5 : 4);
                    Give(new AbilityOrder(Find("flare"), new(_enemy)) { IsAdded = true });
                    Give(new AbilityOrder(Find("sip"), new(_user)) { IsAdded = true });
                    Give(new AbilityOrder(Find("blow"), new(_enemy)) { IsAdded = true });
                }
                for (int calls = isAsked ? 3 : 0; calls > 0; calls--)
                {
                    preview.Update(_user);
                }
                StepOnly(1);
            }
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            return Encoding.UTF8.GetString(json.ToArray());
        }
    }

    private static readonly IEqualityComparer<float> Near = EqualityComparer<float>.Create(static (one, other) => Math.Abs(one - other) < 0.11f, static _ => 0);

    private OrderReply TakeOut(EntityId step)
    {
        using PlayerOrders orders = new();
        orders.Begin(_world);
        return orders.Give(_abilities.Options.Orders.TakeOut, _user, new TakeOutOrder(step));
    }
}

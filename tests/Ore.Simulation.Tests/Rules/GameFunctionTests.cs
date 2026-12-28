// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

/// <summary>Functions of the game that fail while the rules of an owner fall asleep, end or wake.</summary>
[TestClass]
public sealed class GameFunctionTests
{
    private sealed record Order : RuleParameters;

    // It is stopped by nothing, once it can say so.
    private sealed class OrderRule(GameFunctionTests test) : Rule<Order>
    {
        private readonly GameFunctionTests _test = test;

        protected internal override StackId? GetStack(Order parameters) => new("orders") { IsLine = true };

        protected internal override IEnumerable<ClaimKind> GetStoppedBy(Order parameters) => _test.Answer("stopped", (ClaimKind[])[]);
    }

    private sealed record Stun : RuleParameters;

    private sealed class StunRule(ConditionKind stunned) : Rule<Stun>
    {
        private readonly ConditionKind _stunned = stunned;

        protected internal override IEnumerable<Claim> GetClaims(Stun parameters, EntityId owner) => [_stunned.On(owner)];
    }

    private sealed class Hundred(GameFunctionTests test) : Value<FullLife>
    {
        private readonly GameFunctionTests _test = test;

        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => _test.Answer("maximum", 100);
    }

    private string _fails = "";

    [TestMethod]
    [DataRow("passes")]
    [DataRow("stopped")]
    [DataRow("maximum")]
    public void StepGoesOnAndReportsTheFailure(string what)
    {
        RuleSchemaBuilder rules = new();
        Life life = rules.AddLife(new Hundred(this));
        ConditionKind stunned = rules.AddClaim(
            "stunned", new ClaimOptions { HoldsTarget = true, MayPass = (in Attach _, WorldView _) => Answer("passes", false) });
        rules.AddRule("order", 1, new OrderRule(this));
        rules.AddRule("stun", 1, new StunRule(stunned));
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId actor = world.Create(new NewEntity { States = [life.WithValue(50)] });
        EntityId order = world.Attach(actor, new Order());
        world.Step();
        Assert.IsEmpty(world.Errors);

        _fails = what;
        EntityId stun = world.Attach(actor, new Stun());
        world.Step();
        Assert.IsNotEmpty(world.Errors);
        Assert.IsFalse(world.View.IsAwake(order));
        world.End(stun);
        world.Create(new NewEntity { States = [life.WithValue(50)] });
        world.Step();
        _fails = "";
        world.Step();
        Assert.IsTrue(world.View.IsAwake(order));
        Assert.AreEqual(50, world.View.Get(actor, life));
    }

    private readonly record struct FullMana(EntityId Of);

    private sealed class Ten(GameFunctionTests test) : Value<FullMana>
    {
        private readonly GameFunctionTests _test = test;

        protected internal override void Describe(in FullMana question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullMana question, WorldView world) => _test.Answer("full mana", 10);
    }

    private sealed class Rate(GameFunctionTests test) : Value<Regain>
    {
        private readonly GameFunctionTests _test = test;

        protected internal override void Describe(in Regain question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in Regain question, WorldView world) => _test.Answer("rate", 1);
    }

    private sealed class Needs(GameFunctionTests test) : IItemNeeds
    {
        private readonly GameFunctionTests _test = test;

        public bool HasNeeds(WorldView world, EntityId item) => true;

        public IReadOnlyList<DefinitionId> FindUnmet(WorldView world, EntityId wearer, EntityId item) => _test.Answer<IReadOnlyList<DefinitionId>>("need", []);
    }

    [TestMethod]
    [DataRow("full mana")]
    [DataRow("rate")]
    [DataRow("need")]
    [DataRow("room")]
    public void NoFunctionOfTheGameStopsTheWorldByFailing(string what)
    {
        RuleSchemaBuilder rules = new();
        Life life = rules.AddLife(new Hundred(this));
        Amount mana = rules.AddAmount("mana", new Ten(this), static who => new FullMana(who));
        rules.AddRegaining(mana, new Rate(this));
        rules.AddItems(new ItemOptions { RoomOf = (_, _) => Answer<ItemRoom?>("room", null) });
        rules.ItemNeeds = new Needs(this);
        rules.AddRule("stun", 1, new StunRule(rules.AddClaim("stunned")));
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId actor = world.Create(new NewEntity { States = [life.WithValue(50), mana.WithValue(5)] });
        EntityId ring = world.Create(new NewEntity { Item = new NewItem(actor, SlotSet.Of(0)), Rules = [new Stun()] });
        world.Step();
        Assert.IsEmpty(world.Errors);
        Assert.IsTrue(world.View.TryGetWearer(ring, out _));

        _fails = what;
        world.ChangeAmount(new ChangeAmount(actor, mana, 2));
        world.Create(new NewEntity { Item = new NewItem(actor, SlotSet.Of(1)) });
        EntityId dead = world.Create(new NewEntity { States = [life.WithValue(0), life.WithCondition(LifeCondition.Dead), mana.WithValue(3)] });
        int errors = 0;
        for (int step = 0; step < 11; step++)
        {
            world.Step();
            errors += world.Errors.Count;
        }
        Assert.IsGreaterThan(0, errors);

        _fails = "";
        Assert.IsGreaterThanOrEqualTo(5, world.View.Get(actor, mana));
        Assert.AreEqual(3, world.View.Get(dead, mana));
        world.ChangeAmount(new ChangeAmount(actor, mana, 20));
        world.Step();
        Assert.IsEmpty(world.Errors);
        Assert.AreEqual(10, world.View.Get(actor, mana));
        world.CopyTo(world.CreateSnapshot());
    }

    private sealed record Fragile(bool Attaches) : RuleParameters;

    // Gives up what it has asked for a moment before, and fails.
    private sealed class FragileRule(List<EntityId> made) : Rule<Fragile>, IReactTo<Harmed>, IReactTo<Died>
    {
        private readonly List<EntityId> _made = made;

        public void React(RuleContext rule, in Harmed happened) =>
            _made.Add(Parameters(rule).Attaches ? rule.Attach(rule.World.Entity, new Order(), Lasts.ByItself) : rule.Create(new NewEntity { Rules = [new Order()] }, Lasts.ByItself));

        public void React(RuleContext rule, in Died happened)
        {
            if (Parameters(rule).Attaches)
            {
                rule.End(_made[0]);
            }
            else
            {
                rule.Remove(_made[0]);
            }
            throw new InvalidOperationException("on purpose");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARuleThatFailsAfterItGaveUpWhatHasNotLandedStopsNothing(bool attaches)
    {
        List<EntityId> made = [];
        RuleSchemaBuilder rules = new();
        Life life = rules.AddLife(new Hundred(this));
        rules.AddRule("order", 1, new OrderRule(this));
        rules.AddRule("fragile", 1, new FragileRule(made));
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId actor = world.Create(new NewEntity { States = [life.WithValue(50)], Rules = [new Fragile(attaches)] });
        world.Step();
        world.Request(life.Harm, new Harm(actor, 100));
        world.Step();
        Assert.HasCount(1, world.Errors);
        Assert.IsTrue(world.Exists(made[0]));
        world.Step();
        world.CopyTo(world.CreateSnapshot());
    }

    private sealed record Broken : RuleParameters;

    private sealed class BrokenRule(ConditionKind stunned) : Rule<Broken>
    {
        private readonly ConditionKind _stunned = stunned;

        protected internal override IEnumerable<Claim> GetClaims(Broken parameters, EntityId owner)
        {
            yield return _stunned.On(owner);
            throw new InvalidOperationException("on purpose");
        }
    }

    private sealed record Grips : RuleParameters;

    private sealed class GripsRule(GameFunctionTests test, ConditionKind stunned) : Rule<Grips>
    {
        private readonly GameFunctionTests _test = test;
        private readonly ConditionKind _stunned = stunned;

        protected internal override IEnumerable<Claim> GetClaims(Grips parameters, EntityId owner) => _test.Answer<Claim[]>("claims", [_stunned.On(owner)]);
    }

    [TestMethod]
    public void AnItemWhoseClaimsFailForItsNewWearerClaimsNothing()
    {
        RuleSchemaBuilder rules = new();
        ConditionKind stunned = rules.AddClaim("stunned");
        rules.AddItems(new ItemOptions());
        rules.AddRule("grips", 1, new GripsRule(this, stunned));
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId actor = world.Create(new NewEntity());
        EntityId ring = world.Create(new NewEntity { Item = new NewItem(actor), Rules = [new Grips()] });
        world.Step();
        _fails = "claims";
        world.MoveItems(new MoveItems([new ItemMove(ring, actor, actor) { Slots = SlotSet.Of(0) }]));
        world.Step();
        Assert.HasCount(1, world.Errors);
        Assert.IsTrue(world.View.TryGetWearer(ring, out _));
        Assert.IsFalse(world.View.Has(actor, stunned));
        world.Step();
        world.CopyTo(world.CreateSnapshot());
    }

    [TestMethod]
    public void ClaimsOfARuleThatFailsAreNotThoseOfTheNextOne()
    {
        RuleSchemaBuilder rules = new();
        ConditionKind stunned = rules.AddClaim("stunned");
        rules.AddRule("order", 1, new OrderRule(this));
        rules.AddRule("broken", 1, new BrokenRule(stunned));
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        (EntityId first, EntityId second) = (world.Create(new NewEntity()), world.Create(new NewEntity()));
        world.Step();
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Attach(first, new Broken()));
        world.Attach(second, new Order());
        world.Step();
        Assert.IsFalse(world.View.Has(first, stunned));
    }

    private T Answer<T>(string what, T answer) => _fails == what ? throw new InvalidOperationException("on purpose") : answer;
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Items;

/// <summary>The rules of an item act for whoever wears it.</summary>
[TestClass]
public sealed class WornItemTests
{
    private static readonly SlotSet Hand = SlotSet.Of(0);
    private static readonly SlotSet OtherHand = SlotSet.Of(3);
    private static readonly SlotSet Finger = SlotSet.Of(1);
    private static readonly SlotSet OtherFinger = SlotSet.Of(2);

    // The slots get their numbers in this order.
    private static readonly EquipmentLayout Layout = new(new DefinitionId("human"))
    {
        Slots = new() { ["hand"] = new("weapon"), ["finger"] = new("ring"), ["other_finger"] = new("ring"), ["other_hand"] = new("weapon") },
        Sets = [["hand"], ["other_hand"]],
    };

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Effect(string Name) : RuleParameters
    {
        public double Life { get; init; }

        // For each other item that its wearer wears.
        public double LifeForEachOther { get; init; }

        public bool Claims { get; init; }

        // A rule that it attaches to its wearer while it lasts.
        public Effect? Gives { get; init; }

        public float? Every { get; init; }

        public bool RefusesHealing { get; init; }

        public bool RestsWhileHeld { get; init; }
    }

    private sealed record Stun : RuleParameters;

    private sealed record KeepSet : RuleParameters;

    private sealed class KeepSetRule : Rule<KeepSet>, IRefuse<ChooseSet>
    {
        public Refusal? Refuse(RuleAnswer rule, in ChooseSet request, Role role) => new("it keeps its set");
    }

    private sealed class StunRule(ConditionKind stunned) : Rule<Stun>
    {
        private readonly ConditionKind _stunned = stunned;

        protected internal override IEnumerable<Claim> GetClaims(Stun parameters, EntityId owner) => [_stunned.On(owner)];
    }

    private sealed record Order : RuleParameters;

    private sealed class OrderRule : Rule<Order>
    {
        protected internal override StackId? GetStack(Order parameters) => new StackId("orders") { IsLine = true };
    }

    private sealed record Swing : RuleParameters;

    private sealed class SwingRule : Rule<Swing>, IAction;

    private enum EffectTimer
    {
        Beat,
    }

    private sealed class EffectRule(List<string> told, ConditionKind marked) : Rule<Effect>, IContribute<FullLife>, IRefuse<Heal>,
        IReactTo<Attached>, IReactTo<Awoke>, IReactTo<FellAsleep>, IReactTo<Ended>, IReactTo<LifeChanged>, IReactTo<Attacked>,
        IReactInRole<Attacked, AsSource>, IReactInRole<Attacked, AsMeans>, IReactToTimer<EffectTimer>
    {
        private readonly List<string> _told = told;
        private readonly ConditionKind _marked = marked;

        protected internal override IEnumerable<Claim> GetClaims(Effect parameters, EntityId owner) =>
            parameters.Claims ? [_marked.On(owner)] : [];

        protected internal override bool SleepsWhileHeld(Effect parameters) => parameters.RestsWhileHeld;

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions contributions)
        {
            Effect effect = Parameters(rule);
            contributions.Add(effect.Life);
            if (effect.LifeForEachOther != 0)
            {
                List<EntityId> worn = [];
                rule.World.FindWorn(rule.Wearer, worn);
                contributions.Add(effect.LifeForEachOther * (worn.Count - 1));
            }
        }

        public Refusal? Refuse(RuleAnswer rule, in Heal request, Role role) =>
            Parameters(rule).RefusesHealing && role is { IsTarget: true, IsWorn: true } ? new Refusal("cursed") : null;

        public void React(RuleContext rule, in Attached happened)
        {
            Tell(rule, "attached");
            Begin(rule);
            if (Parameters(rule).Every is { } seconds)
            {
                rule.StartTimer(EffectTimer.Beat, seconds, repeat: true);
            }
        }

        public void React(RuleContext rule, in Awoke happened)
        {
            Tell(rule, $"awake {happened.Reasons}");
            Begin(rule);
        }

        public void React(RuleContext rule, in FellAsleep happened) => Tell(rule, $"asleep {happened.Reasons}");

        public void React(RuleContext rule, in Ended happened) => Tell(rule, "ended");

        public void React(RuleContext rule, in LifeChanged happened) => Tell(rule, $"life {happened.Before} to {happened.After}");

        public void React(RuleContext rule, in Attacked happened) => Tell(rule, "attacked");

        public void ReactInRole(RuleContext rule, in Attacked happened, AsSource role) => Tell(rule, "attacks");

        public void ReactInRole(RuleContext rule, in Attacked happened, AsMeans role) => Tell(rule, "is the weapon");

        public void ReactToTimer(RuleContext rule, EffectTimer timer, int times) => Tell(rule, $"beat x{times}");

        private static void Begin(RuleContext rule)
        {
            if (Parameters(rule).Gives is { } given && rule.Wearer != rule.Owner)
            {
                rule.Attach(rule.Wearer, given, Lasts.WithRule);
            }
        }

        private void Tell(RuleContext rule, string what) => _told.Add($"{Parameters(rule).Name} {what}");
    }

    private readonly List<string> _told = [];
    private readonly Full _full = new();
    private readonly Life _life;
    private readonly ConditionKind _marked;
    private readonly RuleSchema _schema;
    private World _world;
    private float _switchSeconds;

    public WornItemTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(_full);
        _marked = rules.AddClaim("marked");
        rules.AddRule("stun", 1, new StunRule(rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true })));
        rules.AddRule("swing", 1, new SwingRule());
        rules.AddRule("order", 1, new OrderRule());
        rules.AddRule("keep-set", 1, new KeepSetRule());
        rules.AddItems(new ItemOptions { LayoutOf = static (_, _) => Layout, SwitchSeconds = (_, _) => _switchSeconds });
        rules.AddVolumes(new VolumeOptions());
        rules.AddRule("takes-off", 1, new TakesOffRule());
        rules.AddRule("effect", 1, new EffectRule(_told, _marked));
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    public void ARuleActsForTheWearerOnlyWhileTheItemIsWorn()
    {
        EntityId hero = CreateActor();
        EntityId enemy = CreateActor();
        EntityId sword = CreateItem(new NewItem(hero), new Effect("sword") { Life = 10, RefusesHealing = true });
        EntityId ring = CreateItem(new NewItem(hero, Finger), new Effect("ring"));
        _world.Step();
        AssertTold("ring attached");
        Assert.AreEqual(100, _world.View.GetMaximum(hero, _life));
        Assert.IsFalse(_world.View.TryGetWearer(sword, out _));

        Wear(sword, hero, hero, Hand);
        AssertTold("sword attached");
        Assert.AreEqual(110, _world.View.GetMaximum(hero, _life));
        Assert.IsNotNull(_world.Check(_life.Heal, new Heal(hero, 1)));
        Assert.IsNull(_world.Check(_life.Heal, new Heal(enemy, 1)));

        _world.Request(_life.Strike, new Strike(enemy, hero, new BlowNumbers()) { Means = sword });
        _world.Request(_life.Strike, new Strike(hero, enemy, new BlowNumbers()));
        _world.Step();
        AssertTold("sword attacks", "ring attacks", "sword is the weapon", "sword attacked", "ring attacked");

        Wear(sword, hero, hero, default);
        AssertTold("sword asleep NotInUse");
        Assert.AreEqual(100, _world.View.GetMaximum(hero, _life));
    }

    [TestMethod]
    public void EachChangeRaisesTheNumberOfItsAspectAlone()
    {
        ChangeAspects aspects = _schema.ChangeAspects;
        EntityId hero = CreateActor();
        EntityId sword = CreateItem(new NewItem(hero), new Effect("sword") { Life = 10 });
        _world.Step();
        uint[] Read() => [.. aspects.All.Select(aspect => _world.View.GetRevision(hero, aspect))];
        string Raised(Action change)
        {
            uint[] before = Read();
            change();
            _world.Step();
            uint[] after = Read();
            return string.Join(' ', aspects.All.Where(aspect => after[aspect.Index] != before[aspect.Index]).Select(aspect => aspect.Name));
        }

        Assert.AreEqual("ore:values ore:items ore:wearing", Raised(() => Wear(sword, hero, hero, Hand)));
        Assert.AreEqual("ore:amounts", Raised(() => _world.Request(_life.Harm, new Harm(hero, 5))));
        Assert.AreEqual("ore:rules ore:claims", Raised(() => _world.Attach(hero, new Stun())));
        Assert.AreEqual("ore:values ore:items", Raised(() => CreateItem(new NewItem(hero))));
        Assert.AreEqual(0u, _world.View.GetRevision(sword, aspects.Items));
    }

    [TestMethod]
    public void LifeIsCutOnceAfterTheWholeChange()
    {
        EntityId hero = CreateActor();
        EntityId big = CreateItem(new NewItem(hero, Finger), new Effect("big") { Life = 50 });
        EntityId small = CreateItem(new NewItem(hero), new Effect("small") { Life = 30 });
        EntityId set = CreateItem(new NewItem(hero, OtherFinger), new Effect("set") { LifeForEachOther = 5 });
        _world.Step();
        _world.Request(_life.SetLife, new SetLife(hero, 155));
        _world.Step();
        _told.Clear();
        MoveItems([new(small, hero, hero) { Slots = Finger }, new(big, hero, hero)]);
        AssertTold("big asleep NotInUse", "small attached", "small life 155 to 135", "set life 155 to 135");

        // The bonus of the set shrinks too. What was cut does not come back.
        Wear(small, hero, hero, default);
        Assert.AreEqual(100, _world.View.Get(hero, _life));
        Wear(small, hero, hero, Finger);
        Assert.AreEqual(100, _world.View.Get(hero, _life));
        Assert.AreEqual(135, _world.View.GetMaximum(hero, _life));

        _world.Request(_life.SetLife, new SetLife(hero, 135));
        _world.Step();
        _world.Remove(small);
        _world.Step();
        Assert.AreEqual(100, _world.View.Get(hero, _life));
        CreateItem(new NewItem(hero, Hand), new Effect("heavy") { Life = -20 });
        _world.Step();
        Assert.AreEqual(85, _world.View.Get(hero, _life));
    }

    [TestMethod]
    public void WhatARuleClaimsAndGivesGoesToTheNewWearer()
    {
        EntityId first = CreateActor();
        EntityId second = CreateActor();
        EntityId ring = CreateItem(new NewItem(first, Finger), new Effect("ring") { Claims = true, Gives = new Effect("gift") });
        _world.Step();
        _world.Step();
        AssertMarked(first);
        AssertTold("ring attached", "gift attached");

        // From hand to hand, without a moment in which nobody wears it.
        Wear(ring, first, second, Finger);
        AssertMarked(second);
        AssertTold("ring asleep NotInUse", "ring awake NotInUse", "gift attached", "gift ended");
        Assert.HasCount(0, RulesOf(first));
        Assert.HasCount(1, RulesOf(second));

        Wear(ring, second, second, default);
        AssertMarked(default);
        AssertTold("ring asleep NotInUse", "gift ended");
        Wear(ring, second, first, default);
        Wear(ring, first, first, Finger);
        AssertMarked(first);

        void AssertMarked(EntityId expected)
        {
            foreach (EntityId one in new[] { first, second, ring })
            {
                Assert.AreEqual(one == expected, _world.View.Has(one, _marked));
            }
        }
    }

    [TestMethod]
    public void ARuleSleepsWithItsWearerAndCountsForWhatTheyCanHave()
    {
        EntityId hero = CreateActor();
        CreateItem(new NewItem(hero, Finger), new Effect("ring") { Life = 50 });
        _world.Step();
        _world.Request(_life.SetLife, new SetLife(hero, 150));
        _world.Leave(hero);
        _world.Step();
        Assert.AreEqual(150, _world.View.GetMaximum(hero, _life));
        _world = World.Load(_schema, Save());
        _world.Return(hero);
        _world.Step();
        Assert.AreEqual(150, _world.View.Get(hero, _life));
        AssertTold("ring attached", "ring life 100 to 150", "ring asleep OwnerAway", "ring awake OwnerAway");

        _world.Request(_life.Kill, new Kill(hero));
        _world.Step();
        AssertTold("ring life 150 to 0", "ring asleep OwnerDead");
        Assert.AreEqual(150, _world.View.GetMaximum(hero, _life));
        _world.Request(_life.Revive, new Revive(hero, 150));
        _world.Step();
        Assert.AreEqual(150, _world.View.Get(hero, _life));
    }

    [TestMethod]
    public void TimeStandsStillInTheBagAndAGemSharesTheFateOfItsSword()
    {
        EntityId hero = CreateActor();
        EntityId sword = CreateItem(new NewItem(hero, Hand));
        CreateItem(new NewItem(sword, Finger), new Effect("gem") { Every = 0.3f, Life = 10 });
        _world.Step();
        _world.Step();
        Assert.AreEqual(110, _world.View.GetMaximum(hero, _life));
        Wear(sword, hero, hero, default);
        Assert.AreEqual(100, _world.View.GetMaximum(hero, _life));
        AssertTold("gem attached", "gem asleep NotInUse");
        Run(10);
        _world = World.Load(_schema, Save());
        Wear(sword, hero, hero, Hand);
        Run(3);
        AssertTold("gem awake NotInUse", "gem beat x1");
    }

    [TestMethod]
    public void AHoldOnTheWearerCountsForWhatTheyWear()
    {
        EntityId hero = CreateActor();
        EntityId staff = CreateItem(new NewItem(hero, Hand), new Effect("staff") { RestsWhileHeld = true });
        EntityId carried = CreateItem(new NewItem(hero));
        EntityId swing = _world.Attach(staff, new Swing()), own = _world.Attach(hero, new Swing());
        _world.Step();
        EntityId stun = _world.Attach(hero, new Stun());
        _world.Step();
        AssertTold("staff attached", "staff asleep OwnerHeld");
        Assert.IsFalse(_world.Exists(own));
        Assert.IsFalse(_world.Exists(swing));
        Assert.IsNotNull(_world.Check(new Attach(staff, new Swing())));
        Assert.IsNull(_world.Check(new Attach(carried, new Swing())));
        _world.End(stun);
        _world.Step();
        AssertTold("staff awake OwnerHeld");
    }

    [TestMethod]
    public void AnItemThatWouldBeTakenFromSomebodyAwayCountsAsHere()
    {
        EntityId hero = CreateActor();
        EntityId away = CreateActor();
        EntityId ring = CreateItem(new NewItem(away, Finger), new Effect("ring") { Life = 50 });
        _world.Leave(away);
        _world.Step();
        ItemMove[] moves = [new(ring, away, hero) { Slots = Finger }];
        Assert.AreEqual(150, GetAsIf(moves, hero));
        MoveItems(moves);
        Assert.AreEqual(150, _world.View.GetMaximum(hero, _life));
    }

    [TestMethod]
    public void OnlyTheChosenSetIsInUse()
    {
        EntityId hero = CreateActor();
        EntityId enemy = CreateActor();
        EntityId staff = CreateItem(new NewItem(hero, Hand), new Effect("staff") { Life = 50, Gives = new Effect("wolf") });
        EntityId bow = CreateItem(new NewItem(hero, OtherHand), new Effect("bow") { Life = 30 });
        _world.Step();
        _world.Request(_life.SetLife, new SetLife(hero, 150));
        _world.Step();
        _told.Clear();
        Strike shot = new(enemy, hero, new BlowNumbers()) { Means = bow };
        Assert.AreEqual(ItemRefusals.NotInUse, _world.Check(_life.Strike, shot)?.Kind);
        Assert.IsNull(_world.Check(_life.Strike, shot with { HasLeft = true }));

        _world.ChooseSet(new(hero, 1));
        _world.Step();
        AssertTold("staff asleep NotInUse", "bow attached", "wolf life 150 to 130", "bow life 150 to 130", "wolf ended");
        Assert.IsNull(_world.Check(_life.Strike, shot));
        Assert.AreEqual(OtherHand, _world.View.GetSlots(bow));

        _world = World.Load(_schema, Save());
        Assert.IsTrue(_world.View.TryGetWearer(bow, out _));
        Assert.IsFalse(_world.View.TryGetWearer(staff, out _));
        Assert.IsNotNull(_world.Check(new ChooseSet(hero, 1)));
        Assert.IsNotNull(_world.Check(new ChooseSet(hero, 2)));
    }

    [TestMethod]
    public void SwitchingSetsTakesTimeWithNeitherInUse()
    {
        _switchSeconds = 1;
        EntityId hero = CreateActor();
        EntityId staff = CreateItem(new NewItem(hero, Hand));
        EntityId bow = CreateItem(new NewItem(hero, OtherHand));
        _world.Step();

        _world.ChooseSet(new(hero, 1));
        _world.Step();
        Assert.AreEqual((false, false), (_world.View.TryGetWearer(staff, out _), _world.View.TryGetWearer(bow, out _)));
        Assert.IsTrue(_world.View.TryGetSetSwitch(hero, out SetSwitch switching));
        Assert.AreEqual((1, 1f), (switching.To, switching.Seconds));
        Assert.AreEqual(new DefinitionId("ore:switching-set"), _world.Check(new ChooseSet(hero, 0))?.Kind);

        _world = World.Load(_schema, Save());
        Assert.IsFalse(_world.View.TryGetWearer(staff, out _));
        for (int step = 0; step < 10; step++)
        {
            _world.Step();
        }

        Assert.AreEqual((false, true, 1), (_world.View.TryGetWearer(staff, out _), _world.View.TryGetWearer(bow, out _), _world.View.GetChosenSet(hero)));
        Assert.IsFalse(_world.View.TryGetSetSwitch(hero, out _));
    }

    [TestMethod]
    public void AWorldSavedWhileSetsSwitchLoadsWithWhatElseIsWorn()
    {
        _switchSeconds = 1;
        EntityId hero = CreateActor();
        EntityId staff = CreateItem(new NewItem(hero, Hand));
        EntityId ring = CreateItem(new NewItem(hero, Finger), new Effect("ring") { Life = 10 });
        _world.Step();
        _world.ChooseSet(new(hero, 1));
        _world.Step();

        _world = World.Load(_schema, Save());
        _world.Step();

        Assert.IsTrue(_world.View.TryGetWearer(ring, out _));
        Assert.IsFalse(_world.View.TryGetWearer(staff, out _));
        Assert.AreEqual(110, _world.View.GetMaximum(hero, _life));
    }

    [TestMethod]
    public void ASetComesBackIntoUseWhenTheChoiceAtTheEndOfASwitchIsRefused()
    {
        _switchSeconds = 1;
        EntityId hero = CreateActor();
        EntityId staff = CreateItem(new NewItem(hero, Hand));
        _world.Step();
        _world.ChooseSet(new(hero, 1));
        _world.Step();
        _world.Attach(hero, new KeepSet());

        for (int step = 0; step < 12; step++)
        {
            _world.Step();
        }

        Assert.AreEqual(0, _world.View.GetChosenSet(hero));
        Assert.IsTrue(_world.View.TryGetWearer(staff, out _));
    }

    [TestMethod]
    public void SeveralWhoKeepTheirSetsAtOnceGetThemBack()
    {
        _switchSeconds = 5;
        EntityId[] heroes = [CreateActor(), CreateActor(), CreateActor()];
        EntityId[] staffs = [.. heroes.Select(hero => CreateItem(new NewItem(hero, Hand)))];
        _world.Step();
        foreach (EntityId hero in heroes)
        {
            _world.ChooseSet(new(hero, 1));
        }
        _world.Step();
        foreach (EntityId hero in heroes)
        {
            _world.Attach(hero, new KeepSet());
        }
        _world.Step();
        List<EntityId> switches = [];
        _world.View.FindRules<SwitchingSet>(switches);
        Assert.HasCount(3, switches);
        foreach (EntityId one in switches)
        {
            _world.End(one, EndReason.Finished);
        }
        _world.Step();
        Assert.IsTrue(staffs.All(staff => _world.View.TryGetWearer(staff, out _)));
    }

    [TestMethod]
    public void SomebodyHeldCannotBeginToSwitchSets()
    {
        _switchSeconds = 1;
        EntityId hero = CreateActor();
        CreateItem(new NewItem(hero, Hand));
        CreateItem(new NewItem(hero, OtherHand));
        _world.Attach(hero, new Stun());
        _world.Step();

        Refusal? refusal = _world.Check(new ChooseSet(hero, 1));
        _world.ChooseSet(new(hero, 1));
        _world.Step();

        Assert.IsNotNull(refusal);
        Assert.AreEqual(refusal, _world.View.Check(new ChooseSet(hero, 1)));
        Assert.IsFalse(_world.View.TryGetSetSwitch(hero, out _));
    }

    [TestMethod]
    public void AnOrderInterruptsSwitchingSets()
    {
        _switchSeconds = 1;
        EntityId hero = CreateActor();
        EntityId staff = CreateItem(new NewItem(hero, Hand));
        _world.Step();
        _world.ChooseSet(new(hero, 1));
        _world.Step();

        _world.Attach(hero, new Order());
        _world.Step();

        Assert.AreEqual((true, 0), (_world.View.TryGetWearer(staff, out _), _world.View.GetChosenSet(hero)));
        Assert.IsFalse(_world.View.TryGetSetSwitch(hero, out _));
    }

    [TestMethod]
    public void AValueAsIfItemsHadMovedIsTheOneAfterwards()
    {
        EntityId hero = CreateActor();
        EntityId other = CreateActor();
        EntityId ring = CreateItem(new NewItem(hero, Finger), new Effect("ring") { Life = 50 });
        EntityId sword = CreateItem(new NewItem(At(0)), new Effect("sword") { Life = 7 });
        CreateItem(new NewItem(sword, Finger), new Effect("gem") { Life = 3 });
        EntityId set = CreateItem(new NewItem(hero, OtherFinger), new Effect("set") { LifeForEachOther = 10 });
        _world.Step();
        _told.Clear();
        (double OfHero, double OfOther, ItemMove[] Moves)[] changes =
        [
            (180, 100, [new(sword, default, hero) { Slots = Hand }]),
            (160, 100, [new(sword, default, hero)]),
            (120, 100, [new(ring, hero, hero), new(sword, default, hero) { Slots = Hand }]),
            (100, 150, [new(ring, hero, other) { Slots = Finger }, new(set, hero, default) { Place = At(0) }]),
        ];
        byte[] save = Save();
        foreach ((double ofHero, double ofOther, ItemMove[] moves) in changes)
        {
            _world = World.Load(_schema, save);
            Assert.AreEqual(ofHero, GetAsIf(moves, hero));
            Assert.AreEqual(ofOther, GetAsIf(moves, other));
            Assert.AreEqual(160, Get(hero), "Nothing has changed.");
            Assert.IsEmpty(_told);
            MoveItems(moves);
            Assert.AreEqual(ofHero, Get(hero));
            Assert.AreEqual(ofOther, Get(other));
            _told.Clear();
        }
        Assert.ThrowsExactly<ArgumentException>(() => GetAsIf([new(ring, hero, hero)], hero));

        double Get(EntityId who) => _world.View.Get(_full, new FullLife(who));
    }

    [TestMethod]
    public void AValueAsIfAnotherSetWasChosenIsTheOneAfterwards()
    {
        _switchSeconds = 1;
        EntityId hero = CreateActor();
        CreateItem(new NewItem(hero, Hand), new Effect("staff") { Life = 50 });
        CreateItem(new NewItem(hero, OtherHand), new Effect("bow") { Life = 30 });
        CreateItem(new NewItem(hero, Finger), new Effect("ring") { Life = 7 });
        _world.Step();
        Assert.AreEqual((157, 137, 1), (Get(_world.View), With(1), _world.View.GetSwitchSeconds(hero)));

        _world.ChooseSet(new(hero, 1));
        _world.Step();
        Assert.AreEqual((107, 157, 137), (Get(_world.View), With(0), With(1)), "Neither is in use during the change.");
        for (int step = 0; step < 10; step++)
        {
            _world.Step();
        }
        Assert.AreEqual((137, 157, 1), (Get(_world.View), With(0), _world.View.GetChosenSet(hero)));
        Assert.ThrowsExactly<ArgumentException>(() => With(2));

        double With(int number) => _world.View.AsIf(new AsIf { Sets = [new(hero, number)] }, Get);

        double Get(WorldView world) => world.Get(_full, new FullLife(hero));
    }

    private double GetAsIf(ItemMove[] moves, EntityId who) =>
        _world.View.AsIf(new AsIf { Moves = moves }, world => world.Get(_full, new FullLife(who)));

    private sealed record TakesOff : RuleParameters;

    private sealed class TakesOffRule : Rule<TakesOff>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened)
        {
            rule.MoveItems(new MoveItems([new(rule.Owner, rule.Wearer, rule.Wearer)]));
            rule.World.TryGetWearer(rule.Owner, out _);
        }
    }

    [TestMethod]
    public void RuleCannotAskWhoWearsWhatItHasAskedToMove()
    {
        CreateItem(new NewItem(CreateActor(), Finger), new TakesOff());

        Assert.ThrowsExactly<QuestionException>(_world.Step);
    }

    [TestMethod]
    public void VolumeCanHoldItemsAndWearsNone()
    {
        EntityId chest = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(1), Vector3.Zero) });
        EntityId ring = CreateItem(new NewItem(At(0)), new Effect("ring"));
        _world.Step();

        Assert.IsNull(_world.Check(new MoveItems([new(ring, default, chest)])));
        Assert.IsNotNull(_world.Check(new MoveItems([new(ring, default, chest) { Slots = Finger }])));
    }

    private static NavigationPlace At(float x) => new(new Vector3(x, 0, 0));

    private EntityId CreateActor() => _world.Create(new NewEntity { States = [_life.WithValue(100)] });

    private EntityId CreateItem(NewItem where, params RuleParameters[] rules) =>
        _world.Create(new NewEntity { Item = where, Rules = rules });

    private void Wear(EntityId item, EntityId from, EntityId to, SlotSet slots) => MoveItems([new(item, from, to) { Slots = slots }]);

    private void MoveItems(ItemMove[] moves)
    {
        Assert.IsNull(_world.Check(new MoveItems(moves)));
        _world.MoveItems(new MoveItems(moves));
        _world.Step();
    }

    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            _world.Step();
        }
    }

    private List<EntityId> RulesOf(EntityId owner)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(owner, rules);
        return rules;
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    private byte[] Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }
}

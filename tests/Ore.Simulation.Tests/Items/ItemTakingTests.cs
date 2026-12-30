// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using GameAbilities = Ore.Simulation.Abilities.Abilities;

namespace Ore.Simulation.Tests.Items;

[TestClass]
public sealed class ItemTakingTests
{
    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly record struct FullMana(EntityId Of);

    private sealed class HundredMana : Value<FullMana>
    {
        protected internal override void Describe(in FullMana question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullMana question, WorldView world) => 100;
    }

    // Nobody may charge it.
    private sealed record Sealed : RuleParameters;

    private sealed class SealedRule : Rule<Sealed>, IRefuse<ChargeItem>
    {
        protected internal override SleepReasons GetStaysAwakeWhile(Sealed parameters) => SleepReasons.NotInUse;

        public Refusal? Refuse(RuleAnswer rule, in ChargeItem request, Role role) => new("it is sealed") { Kind = new("test:sealed") };
    }

    private sealed record Blessing : RuleParameters;

    // Heals and restores half as much again.
    private sealed class BlessingRule : Rule<Blessing>, IContribute<Heal>, IContribute<ChangeAmount>
    {
        public void Contribute(RuleAnswer rule, in Heal question, Role role, Contributions to) => to.Add(question.Amount / 2);

        public void Contribute(RuleAnswer rule, in ChangeAmount question, Role role, Contributions to) => to.Add(Math.Max(0, question.By / 2));
    }

    private sealed record Gives(string Words) : RuleParameters;

    // Gives a command as a talk does, which goes on only with the answer that it follows.
    private sealed class GivesRule(ItemTakingTests test) : Rule<Gives>, IReactTo<Attached>, ICommandGiver
    {
        private readonly ItemTakingTests _test = test;

        protected internal override SleepReasons GetStaysAwakeWhile(Gives parameters) => SleepReasons.OwnerAway;

        public void React(RuleContext rule, in Attached happened)
        {
            string[] words = Parameters(rule).Words.Split(' ');
            Assert.IsTrue(_test._setup.Commands.TryRead(words[0], words[1..], out PreparedCommand? command, out string? problem), problem);
            command.Start(rule, new FactScope(_test._setup.Facts, rule.World, ("user", rule.Owner)), this);
        }

        public void Follow<TOutcome>(Request<TOutcome> request)
            where TOutcome : struct =>
            request.Then((_, _) => _test._answers.Add("done")).IfRefused((_, why) => _test._answers.Add($"{why.Kind}"));

        public void FollowRule(RuleContext rule, in Attach attach) => throw new NotSupportedException();
    }

    private sealed class Room(int most) : ItemRoom
    {
        private readonly int _most = most;

        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing) =>
            change.After.Length > _most ? new Refusal("it is full") : null;
    }

    private const string Shoot = """{ "id": "shoot", "targets": "self", "takes": [{ "what": "arrow", "worn": true, "of": "group" }], "do": [{ "attach": { "rule": "ore:invulnerable" }, "to": "user" }] }""";

    // It repeats, harm ends it, and the effect comes in the third step.
    private const string Throw = """{ "id": "throw", "targets": "self", "windUp": 0.3, "harmEnds": true, "repeats": true, "do": [{ "attach": { "rule": "ore:heal-over-time", "amount": 1, "seconds": 1 }, "to": "user" }] }""";

    // Each effect comes in the third step.
    private const string Drinks = """
        { "id": "drink", "targets": "self", "windUp": 0.3, "do": [{ "gives": { "life": "item.offered" }, "to": "user" }, { "command": "play_sound", "sound": "gulp" }] },
        { "id": "quaff", "targets": "self", "isImmediate": true, "do": [{ "gives": { "life": "item.offered" }, "to": "user" }] },
        { "id": "drink_both", "targets": "self", "windUp": 0.3, "do": [{ "gives": { "life": "item.offered", "mana": "item.offered" }, "to": "user" }] },
        { "id": "drink_cure", "targets": "self", "windUp": 0.3, "do": [{ "gives": { "life": "item.offered" }, "to": "user" }, { "attach": { "rule": "ore:invulnerable" }, "to": "user" }] },
        { "id": "drink_round", "targets": "self", "windUp": 0.3, "do": [{ "area": { "sphere": 5, "counts": ["self", "ally"], "do": [{ "gives": { "life": "item.offered" }, "to": "target" }] } }] },
        { "id": "sip", "targets": "self", "windUp": 0.3, "do": [{ "gives": { "life": "item.offered" }, "to": "user", "over": "item.offered / 13" }] },
        { "id": "sip_fast", "targets": "self", "do": [{ "gives": { "life": "item.offered" }, "to": "user", "over": "item.offered / 10", "every": 0.5, "beatsAtStart": true }, { "gives": { "life": "item.offered" }, "to": "user", "over": 10 }] },
        { "id": "sip_twice", "targets": "self", "do": [{ "gives": { "life": "item.offered / 2" }, "to": "user", "over": 2 }, { "gives": { "life": "item.offered / 2" }, "to": "user", "over": 2 }] },
        { "id": "draw", "targets": "self", "do": [{ "gives": { "life": 20 }, "to": "user", "over": 2, "again": "extends" }] },
        { "id": "chew", "targets": "self", "do": [{ "gives": { "life": 40 }, "to": "user", "over": 4 }] },
        { "id": "sip_and_wake", "targets": "self", "do": [{ "gives": { "life": "item.offered / 4" }, "to": "user", "over": 2 }, { "when": "user.life_coming > 0", "gives": { "mana": "item.offered" }, "to": "user" }] },
        { "id": "swallow", "targets": "self", "do": [{ "gives": { "life": 40, "mana": 10 }, "to": "user" }] },
        { "id": "sip_both", "targets": "self", "windUp": 0.3, "do": [{ "gives": { "life": "item.offered", "mana": "item.offered" }, "to": "user", "over": 2.5 }] },
        { "id": "gulp", "targets": "self", "do": [{ "gives": { "life": 20 }, "to": "user" }, { "gives": { "life": "item.offered" }, "to": "user", "over": 2.5 }] },
        { "id": "rest", "targets": "self", "needs": [{ "if": "user.life_coming == 0", "reason": "test:rests" }], "do": [{ "gives": { "life": 40 }, "to": "user", "over": 3.35 }] },
        { "id": "nibble", "targets": "self", "windUp": 0.3, "paysAt": "start", "do": [{ "gives": { "life": 40 }, "to": "user" }] },
        { "id": "dress", "targets": ["self", "ally"], "range": { "most": 5 }, "windUp": 0.3, "do": [{ "gives": { "life": 40 }, "to": "target" }] },
        { "id": "rally", "targets": "self", "isImmediate": true, "spends": "mana", "do": [{ "gives": { "life": 40 }, "to": "user" }] },
        { "id": "drink_all", "targets": "self", "windUp": 0.3, "repeats": true, "cooldown": { "seconds": 0.5 }, "do": [{ "gives": { "life": "item.offered / 2" }, "to": "user" }] }
        """;

    private const string Flasks = """
        { "id": "flask", "isItem": true, "stack": 5, "use": { "ability": "drink", "holds": 100 } },
        { "id": "small", "inherits": "flask", "use": { "holds": 40 } },
        { "id": "mixed", "inherits": "flask", "use": { "ability": "drink_both", "holds": 10 } },
        { "id": "dram", "inherits": "flask", "use": { "ability": "quaff", "holds": 40 } },
        { "id": "phial", "isItem": true, "use": { "ability": "drink", "holds": 40, "pours": "healing" } },
        { "id": "vials", "isItem": true, "stack": 5, "use": { "ability": "drink", "holds": 50, "pours": "healing" } },
        { "id": "keg", "isItem": true, "use": { "ability": "drink", "holds": 100, "pours": "healing", "stays": true } },
        { "id": "both", "isItem": true, "use": { "ability": "drink_both", "holds": 100 } },
        { "id": "cure", "isItem": true, "use": { "ability": "drink_cure", "holds": 100 } },
        { "id": "round", "isItem": true, "use": { "ability": "drink_round", "holds": 100 } },
        { "id": "brew", "isItem": true, "use": { "ability": "sip", "holds": 100 } },
        { "id": "elixir", "isItem": true, "use": { "ability": "sip_fast", "holds": 100 } },
        { "id": "spirits", "isItem": true, "use": { "ability": "gulp", "holds": 100 } },
        { "id": "dregs", "isItem": true, "use": { "ability": "sip_twice", "holds": 100 } },
        { "id": "bread", "isItem": true, "use": { "ability": "chew", "uses": 2 } },
        { "id": "pill", "isItem": true, "use": { "ability": "swallow" } },
        { "id": "wafer", "isItem": true, "stack": 5, "use": { "ability": "nibble" } },
        { "id": "bandage", "isItem": true, "stack": 5, "use": { "ability": "dress" } },
        { "id": "horn", "isItem": true, "stack": 5, "use": { "ability": "rally" } },
        { "id": "tonic", "isItem": true, "use": { "ability": "sip_both", "holds": 100 } },
        { "id": "coffee", "isItem": true, "use": { "ability": "sip_and_wake", "holds": 100 } },
        { "id": "slow", "isItem": true, "stack": 5, "use": { "ability": "drink_all", "holds": 40 } },
        { "id": "two", "isItem": true, "stack": 5, "use": { "ability": "drink", "holds": 30, "most": 2 } },
        { "id": "all", "isItem": true, "stack": 5, "use": { "ability": "drink", "holds": 30, "most": "all" } }
        """;

    private const string Bomb = """{ "ability": "throw", "uses": 3 }""";

    private readonly List<string> _told = [];
    private readonly List<string> _answers = [];
    private readonly HashSet<EntityId> _locked = [];
    private GameAbilities _abilities = null!;
    private Usables _usables = null!;
    private Life _life = null!;
    private Amount _mana = null!;
    private EntityDefinitions _entities = null!;
    private GameSetup _setup = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private EntityId _hero;
    private EntityId _friend;
    private EntityId _group;
    private int _room = 99;
    private Func<WorldView, ItemChoice, ItemChoice, int>? _compare;

    private string[] Load(string ability = Shoot, string takes = """{ "what": "key" }""", string bomb = Bomb)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = $"[{ability}, {Throw}, {Drinks}]",
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "hand": "arm" } }]""",
            ["entities/all.json"] = $$"""
                [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human" },
                 { "id": "door", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "use": { "rule": "things:usable", "startsLocked": true, "takes": [{{takes}}] } } },
                 { "id": "bag", "isItem": true, "marks": ["leather"] }, { "id": "key", "isItem": true }, { "id": "sword", "isItem": true },
                 { "id": "bomb", "isItem": true, "stack": 5, "use": {{bomb}} },
                 { "id": "wand", "isItem": true, "use": { "ability": "throw", "stays": true } },
                 { "id": "arrow", "isItem": true, "stack": 20, "takes": { "arm": 1 } },
                 { "id": "a", "isItem": true, "stack": 9, "marks": ["m"] }, { "id": "b", "isItem": true, "stack": 9, "marks": ["m", "n"] },
                 { "id": "c", "isItem": true, "stack": 9, "marks": ["n", "o"] }, { "id": "d", "isItem": true, "marks": ["o", "m"] },
                 {{Flasks}}]
                """,
        });
        _setup = setup;
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddItems(new ItemOptions { RoomOf = (_, _) => new Room(_room), CanTake = (_, item, _) => !_locked.Contains(item) });
        rules.AddProjectiles(new ProjectileOptions());
        BodyMovement movement = rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [],
        });
        rules.AddGroups(new GroupOptions());
        _life = rules.AddLife(new Hundred());
        _mana = rules.AddAmount("mana", new HundredMana(), static who => new FullMana(who));
        rules.AddRule("test:blessing", 1, new BlessingRule());
        rules.AddRule("test:sealed", 1, new SealedRule());
        rules.AddRule("test:gives", 1, new GivesRule(this));
        setup.AddSounds();
        setup.AddClocks();
        setup.AddLifeEffects(_life);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull(), _mana.WithFull()] });
        setup.AddEquipment(_entities);
        _usables = setup.AddUsables(new UsableOptions { Mechanisms = setup.AddMechanisms(), Movement = movement, Orders = orders });
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            CompareItems = _compare,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["ally"] = static (_, user, target) => user != target },
            Amounts = new Dictionary<string, Amount> { ["life"] = _life, ["mana"] = _mana },
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _world.Events.Listen<ItemTaken>(told => _told.Add($"{told.Event.Count} of {NameOf(told.Event.From)}"));
        _world.Events.Listen<AbilityRefused>(told => _told.Add($"{told.Event.Why.Kind}"));
        _world.Events.Listen<ItemsChanged>(told => _told.Add($"changed {NameOf(told.Event.Holder)} {told.Event.Cause}"));
        _group = _world.Create(new NewEntity { IsGroup = true });
        (_friend, _hero) = (Create("hero"), Create("hero"));
        // The friend was there first.
        _world.Attach(_friend, new Member(_group));
        _world.Step();
        _world.Attach(_hero, new Member(_group));
        _world.Step();
        return [];
    }

    [TestMethod]
    public void ThePlanFindsWhatEveryChoiceTogetherWouldAndLandsAsItSays()
    {
        Random random = new(5);
        string[] kinds = ["a", "b", "c", "d"];
        string[] names = ["a", "b", "c", "d", "m", "n", "o"];
        int met = 0;
        const int Rounds = 400;
        Assert.IsEmpty(Load());
        EntityId chest = Create("hero");
        EntityId[] holders = [_hero, _friend, chest];
        for (int round = 0; round < Rounds; round++)
        {
            List<(EntityId Item, string Kind, EntityId Holder)> all = [];
            for (int index = random.Next(2, 6); index > 0; index--)
            {
                (string kind, EntityId holder) = (kinds[random.Next(kinds.Length)], holders[random.Next(holders.Length)]);
                all.Add((Give(kind, holder, kind == "d" ? 1 : random.Next(1, 4)), kind, holder));
            }
            ItemTake[] takes = new ItemTake[random.Next(1, 4)];
            for (int index = 0; index < takes.Length; index++)
            {
                takes[index] = new(new(names[random.Next(names.Length)]), random.Next(1, 4), ((EntityId[])[_hero, _group, chest])[random.Next(3)]);
            }
            int[] counts = [.. all.Select(one => _world.View.GetCount(one.Item))];
            int asked = takes.Sum(static take => take.Count);

            List<ItemTaken> plan = [];
            Refusal? refusal = _world.View.PlanTake(takes, _hero, plan);

            int most = MostMet(takes, 0, counts, all);
            Assert.AreEqual(most == asked, refusal is null);
            Assert.AreEqual(asked - most, (refusal?.Subject as MissingItems)?.Takes.Sum(static take => take.Count) ?? 0);
            _world.MoveItems(new MoveItems([]) { By = _hero, Takes = takes });
            _world.Step();
            int[] taken = [.. all.Select(one => plan.Where(planned => planned.Item == one.Item).Sum(static planned => planned.Count))];
            Assert.AreEqual(refusal is null ? asked : 0, taken.Sum());
            if (refusal is null)
            {
                met++;
                // What was planned meets everything without the rest.
                Assert.AreEqual(asked, MostMet(takes, 0, taken, all));
            }
            for (int index = 0; index < all.Count; index++)
            {
                Assert.AreEqual(counts[index] - taken[index], _world.Exists(all[index].Item) ? _world.View.GetCount(all[index].Item) : 0);
                if (_world.Exists(all[index].Item))
                {
                    _world.Remove(all[index].Item);
                }
            }
            _world.Step();
        }
        Assert.IsTrue(met is > Rounds / 10 and < Rounds * 9 / 10, $"{met} of {Rounds} were met");
    }

    // Tries every way to give the first item that is asked for, or to go without it.
    private int MostMet(ItemTake[] takes, int index, int[] counts, List<(EntityId Item, string Kind, EntityId Holder)> all)
    {
        if (index == takes.Length)
        {
            return 0;
        }
        ItemTake take = takes[index];
        if (take.Count == 0)
        {
            return MostMet(takes, index + 1, counts, all);
        }
        ItemTake[] rest = [.. takes];
        rest[index] = take with { Count = take.Count - 1 };
        int most = MostMet([.. takes.Select((one, at) => at == index ? one with { Count = 0 } : one)], index + 1, counts, all);
        for (int pile = 0; pile < all.Count; pile++)
        {
            (_, string kind, EntityId holder) = all[pile];
            string marks = kind switch { "a" => "m", "b" => "mn", "c" => "no", _ => "om" };
            string what = take.What.ToString();
            bool isTheirs = holder == take.From || (take.From == _group && (holder == _hero || holder == _friend));
            if (counts[pile] > 0 && isTheirs && (what == kind || marks.Contains(what, StringComparison.Ordinal)))
            {
                counts[pile]--;
                most = Math.Max(most, 1 + MostMet(rest, index, counts, all));
                counts[pile]++;
            }
        }
        return most;
    }

    [TestMethod]
    public void TheUserGivesFirstAndTheirSmallestPileBeforeTheOthers()
    {
        Assert.IsEmpty(Load());
        (EntityId theirs, EntityId large, EntityId small) = (Give("a", _friend), Give("a", _hero, 5), Give("a", _hero, 2));

        List<ItemTaken> plan = [];
        Assert.IsNull(_world.View.PlanTake([new(new("a"), 8, _group)], _hero, plan));
        Assert.AreSequenceEqual([new(small, _hero, 2), new(large, _hero, 5), new(theirs, _friend, 1)], plan);
        Assert.IsNull(_world.View.PlanTake([new(new("a"), 3, _group)], _hero, plan));
        Assert.AreSequenceEqual([new(small, _hero, 2), new(large, _hero, 1)], plan);
    }

    [TestMethod]
    public void ATakeGivesUpOnlyWhatItHas()
    {
        Assert.IsEmpty(Load());
        Give("a", _hero);
        Give("b", _hero, 9);

        // The first gives up its one for something else, and two are missing still.
        Refusal? refusal = _world.View.PlanTake([new(new("m"), 1, _hero), new(new("a"), 3, _hero)], _hero, []);

        Assert.AreEqual("there are not enough items: 2 a missing", refusal?.Reason);
    }

    [TestMethod]
    public void OfAGroupTheDeadGiveAndTheAwayDoNot()
    {
        Assert.IsEmpty(Load());
        NewEntity made = _entities.Make(new DefinitionId("hero"), new NavigationPlace(default));
        EntityId dead = _world.Create(made with { States = [.. made.States, _life.WithCondition(LifeCondition.Dead)] });
        _world.Attach(dead, new Member(_group));
        _world.Step();
        EntityId theirs = Give("a", dead);
        ItemTake[] takes = [new(new("a"), 1, _group)];
        List<ItemTaken> plan = [];
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(_world.View, dead));
        Assert.IsNull(_world.View.PlanTake(takes, _hero, plan));
        Assert.AreSequenceEqual([new(theirs, dead, 1)], plan);

        _world.Leave(dead);
        _world.Step();

        Assert.AreEqual(ItemRefusals.NotEnoughItems, _world.View.PlanTake(takes, _hero, plan)?.Kind);
    }

    [TestMethod]
    public void ACraftsmanTakesAndGivesAtOnceAndNamesAllThatIsMissing()
    {
        _room = 2;
        Assert.IsEmpty(Load());
        EntityId smith = Create("hero");
        (EntityId sword, _, EntityId wood) = (Give("sword", smith), Give("a", _hero, 2), Give("c", _hero, 4));
        _world.Events.Deliver();
        _told.Clear();
        MoveItems order = new([new ItemMove(sword, smith, _hero)]) { By = _hero, Cause = new("craft") };
        Assert.AreEqual(ItemRefusals.NoRoom, _world.Check(order)?.Kind);

        Refusal? refusal = _world.Check(order with { Takes = [new(new("a"), 3, _hero), new(new("c"), 1, _hero), new(new("key"), 2, _hero)] });
        Assert.AreEqual(ItemRefusals.NotEnoughItems, refusal?.Kind);
        Assert.AreEqual("there are not enough items: 1 a, 2 key missing", refusal?.Reason);

        // Whatever moves is not used up in the same request.
        Assert.AreEqual(ItemRefusals.NotEnoughItems, _world.Check(order with { Takes = [new(new("sword"), 1, smith)] })?.Kind);

        // The pile that is used up makes the room.
        _world.MoveItems(order with { Takes = [new(new("a"), 2, _hero), new(new("c"), 1, _hero)] });
        _world.Step();
        _world.Events.Deliver();
        Assert.IsTrue(_world.View.TryGetHolder(sword, out EntityId holder) && holder == _hero);
        Assert.AreEqual(3, _world.View.GetCount(wood));
        Assert.AreEqual("changed other craft, changed hero craft, 2 of hero, 1 of hero", string.Join(", ", _told));
    }

    [TestMethod]
    public void WhatHoldsSomethingIsLockedOrWornIsNotTaken()
    {
        Assert.IsEmpty(Load());
        EntityId bag = Give("bag", _hero);
        EntityId inside = Give("a", bag);
        EntityId locked = Give("a", _hero);
        _locked.Add(locked);
        _world.Create(_entities.Make(new DefinitionId("arrow")) with { Item = new NewItem(_hero, new SlotSet(1)) });
        _world.Step();

        List<ItemTaken> plan = [];
        Assert.IsNotNull(_world.View.PlanTake([new(new("leather"), 1, _hero)], _hero, plan));
        Assert.IsNotNull(_world.View.PlanTake([new(new("a"), 2, _hero)], _hero, plan));
        Assert.IsNotNull(_world.View.PlanTake([new(new("arrow"), 1, _hero)], _hero, plan));
        Assert.IsNull(_world.View.PlanTake([new(new("a"), 1, _hero), new(new("arrow"), 1, _hero) { TakesWorn = true }], _hero, plan));
        Assert.AreEqual(new ItemTaken(inside, bag, 1), plan[0]);
    }

    [TestMethod]
    public void TheLastArrowLeavesTheSlotEmptyAndOnlyOneOfTwoShoots()
    {
        Assert.IsEmpty(Load());
        EntityId arrows = _world.Create(_entities.Make(new DefinitionId("arrow")) with { Item = new NewItem(_hero, new SlotSet(1)) { Count = 2 } });
        _world.Step();
        AbilityDefinition shoot = _abilities.Find(new("shoot"))!;
        Assert.IsNull(_abilities.Check(_world.View, _hero, shoot));
        _abilities.Use(_world, _hero, shoot, new AbilityTarget(_hero));
        Step(3);
        Assert.AreEqual(1, _world.View.GetCount(arrows));
        _told.Clear();

        _abilities.Use(_world, _hero, shoot, new AbilityTarget(_hero));
        _abilities.Use(_world, _friend, shoot, new AbilityTarget(_friend));
        Step(3);

        Assert.IsFalse(_world.Exists(arrows));
        Assert.AreEqual("1 of hero, changed hero shoot, ore:not-enough-items", string.Join(", ", _told));
        Assert.AreEqual(ItemRefusals.NotEnoughItems, _abilities.Check(_world.View, _hero, shoot)?.Kind);
    }

    [TestMethod]
    public void ALockedThingTakesItsKeyOnce()
    {
        Assert.IsEmpty(Load());
        EntityId door = Create("door");
        UseThing use = new(_hero, door, null);
        Assert.AreEqual(ItemRefusals.NotEnoughItems, _world.Check(_usables.Use, use)?.Kind);
        (EntityId key, EntityId spare) = (Give("key", _hero), Give("key", _hero));

        _world.Request(_usables.Use, use);
        _world.Request(_usables.Use, use);
        _world.Step();

        Assert.IsFalse(_world.Exists(key));
        Assert.IsTrue(_world.Exists(spare));
        Assert.IsFalse(_usables.IsLocked(_world.View, door));
    }

    [TestMethod]
    [DataRow("""{ "what": "axe" }""", "No item is 'axe' or has the mark 'axe'")]
    [DataRow("""{ "what": "key", "count": "target.holds(key) ? 2 : 1" }""", "only the 'user'")]
    public void WhatNobodyCanGiveIsAProblem(string take, string message)
    {
        string ability = Shoot.Replace("""{ "what": "arrow", "worn": true, "of": "group" }""", take, StringComparison.Ordinal);

        Assert.Contains(message, string.Join('\n', Load(ability: ability)));
        Assert.Contains(message, string.Join('\n', Load(takes: take)));
    }

    [TestMethod]
    public void TwoBombsWithThreeUsesEachLastForSix()
    {
        Assert.IsEmpty(Load());
        EntityId bombs = Give("bomb", _hero, 2);
        Assert.AreEqual(6, _world.View.GetLeft(bombs));

        // Harm ends the first before it is paid for.
        Use(_hero, bombs);
        Step(1);
        _world.Request(_life.Harm, new Harm(_hero, 5, default));
        Step(9);
        Assert.AreEqual(6, _world.View.GetLeft(bombs));

        foreach ((int left, int count) in ((int, int)[])[(5, 2), (4, 2), (3, 1), (2, 1), (1, 1)])
        {
            _told.Clear();
            Use(_hero, bombs);
            Step(9);
            Assert.AreEqual((left, count), (_world.View.GetLeft(bombs), _world.View.GetCount(bombs)));
            Assert.AreEqual("changed hero throw", string.Join(", ", _told));
        }
        Use(_hero, bombs);
        Step(9);
        Assert.IsFalse(_world.Exists(bombs));
        Assert.AreEqual(ItemRefusals.Gone, _abilities.UseItem(_world, _hero, bombs, new(_hero))?.Kind);
    }

    [TestMethod]
    public void AnOrderThatRepeatsEndsWithTheItemAndGoesOnAfterALoad()
    {
        Assert.IsEmpty(Load());
        EntityId bomb = Give("bomb", _hero);
        Assert.IsNull(_abilities.UseItem(_world, _hero, bomb, new(_hero)));
        Step(5);
        Assert.AreEqual(2, _world.View.GetLeft(bomb));

        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray());
        _world.Events.Listen<AbilityRefused>(told => _told.Add($"{told.Event.Why.Kind}"));
        _told.Clear();
        Step(30);

        Assert.IsFalse(_world.Exists(bomb));
        Assert.IsEmpty(_told);
        Assert.IsFalse(GameAbilities.IsUnderWay(_world.View, _hero));
    }

    [TestMethod]
    public void WhatIsSoldInTheWindUpOrUsedUpByAnotherIsGone()
    {
        Assert.IsEmpty(Load());
        EntityId stranger = Create("hero");
        EntityId sold = Give("bomb", _hero);
        Use(_hero, sold);
        Step(1);
        _world.MoveItems(new([new ItemMove(sold, _hero, stranger)]));
        Step(9);
        Assert.Contains("ore:item-gone", _told);
        Assert.AreEqual(3, _world.View.GetLeft(sold));
        Assert.AreEqual(ItemRefusals.Gone, _abilities.CheckItem(_world.View, _hero, sold)?.Kind);

        // Another of the group may use it, unless the game says no, and only one of them gets the last.
        EntityId last = Give("bomb", Give("bag", _friend));
        _locked.Add(last);
        Assert.AreEqual(ItemRefusals.Gone, _abilities.CheckItem(_world.View, _hero, last)?.Kind);
        Assert.IsNull(_abilities.CheckItem(_world.View, _friend, last));
        _locked.Clear();
        Use(_hero, last);
        Step(9);
        Use(_friend, last);
        Step(9);
        Assert.AreEqual(1, _world.View.GetLeft(last));
        _told.Clear();
        Use(_hero, last);
        Use(_friend, last);
        Step(9);
        Assert.IsFalse(_world.Exists(last));
        Assert.HasCount(1, _told.FindAll(static told => told == "ore:item-gone"));
    }

    [TestMethod]
    public void TheOpenedOneStaysPoursAndIsTakenFirst()
    {
        Assert.IsEmpty(Load());
        EntityId bombs = Give("bomb", _hero, 3);
        Use(_hero, bombs);
        Step(9);
        Assert.AreEqual(8, _world.View.GetLeft(bombs));

        _world.MoveItems(new([new ItemMove(bombs, _hero, _friend) { Count = 2 }]));
        Step(1);
        EntityId full = FindHeld(_friend).Single();
        Assert.AreEqual((2, 6), (_world.View.GetLeft(bombs), _world.View.GetLeft(full)));

        // Together they are not more than before, and what is left over is poured into one.
        Use(_friend, full);
        Step(9);
        _world.MoveItems(new([new ItemMove(bombs, _hero, _friend) { Joins = true }]));
        Step(1);
        Assert.AreEqual((7, 3), (_world.View.GetLeft(full), _world.View.GetCount(full)));

        EntityId smaller = Give("bomb", _friend, 1);
        _world.MoveItems(new([]) { By = _friend, Takes = [new(new("bomb"), 1, _friend)] });
        Step(1);
        Assert.AreEqual((6, 3), (_world.View.GetLeft(full), _world.View.GetLeft(smaller)));
    }

    [TestMethod]
    public void AnEmptyWandStaysAndCanBeMoved()
    {
        Assert.IsEmpty(Load());
        EntityId wand = Give("wand", _hero);
        Use(_hero, wand);
        Step(9);
        Assert.AreEqual((0, 1), (_world.View.GetLeft(wand), _world.View.GetCount(wand)));
        Assert.AreEqual(ItemRefusals.Empty, _abilities.UseItem(_world, _hero, wand, new(_hero))?.Kind);

        _world.MoveItems(new([new ItemMove(wand, _hero, _friend) { Joins = true }]));
        Step(1);

        Assert.AreEqual(wand, FindHeld(_friend).Single());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnItemIsChargedUpToWhatItHoldsAlsoOnTheGround(bool isOnGround)
    {
        Assert.IsEmpty(Load());
        EntityId brew = Give("brew", _hero);
        Lose(_hero, 90, 0);
        Use(_hero, brew);
        Step(5);
        if (isOnGround)
        {
            _world.MoveItems(new([new ItemMove(brew, _hero, default) { Place = new NavigationPlace(default) }]));
            Step(1);
        }
        _told.Clear();
        List<ItemCharged> charged = [];
        _world.Events.Listen<ItemCharged>(told => charged.Add(told.Event));

        _world.ChargeItem(new(brew, 40) { Cause = new("shrine") });
        Step(1);
        Assert.AreEqual(50, _world.View.GetLeft(brew), 1e-3);
        Assert.AreEqual((isOnGround ? default : _hero, new DefinitionId("shrine")), (charged.Single().Holder, charged.Single().Cause));
        Assert.AreEqual(isOnGround ? "" : "changed hero shrine", string.Join(", ", _told));

        _world.ChargeItem(new(brew, 70));
        Step(1);
        Assert.AreEqual((100.0, 50.0), (_world.View.GetLeft(brew), Math.Round(charged[^1].Added, 3)));
        Assert.AreEqual(ItemRefusals.Full, _world.Check(new ChargeItem(brew))?.Kind);
    }

    [TestMethod]
    public void WhatIsPouredFillsWhatIsThereAndAnEmptyBottleIsUsedUpUnlessItStays()
    {
        Assert.IsEmpty(Load());
        (EntityId phial, EntityId keg, EntityId vials) = (Give("phial", _hero), Give("keg", Give("bag", _hero)), Give("vials", _hero, 2));
        List<ItemPoured> poured = [];
        _world.Events.Listen<ItemPoured>(told => poured.Add(told.Event));
        Assert.AreEqual(ItemRefusals.Full, _world.Check(new PourItem(phial, keg))?.Kind);
        Lose(_hero, 70, 0);
        Use(_hero, keg);
        Step(9);

        _world.PourItem(new(phial, keg) { By = _hero });
        Step(1);
        Assert.AreEqual((40.0, 0.0), (poured.Single().Amount, poured.Single().Left));
        Assert.IsFalse(_world.Exists(phial));
        _world.PourItem(new(vials, keg) { By = _hero });
        Step(1);
        Assert.AreEqual((100.0, 70.0, 2), (_world.View.GetLeft(keg), _world.View.GetLeft(vials), _world.View.GetCount(vials)));

        _world.PourItem(new(keg, vials) { By = _hero });
        Step(1);
        Assert.AreEqual((70.0, 100.0, 2), (_world.View.GetLeft(keg), _world.View.GetLeft(vials), _world.View.GetCount(vials)));
        Lose(_hero, 70, 0);
        Use(_hero, keg);
        Step(9);
        Assert.AreEqual(ItemRefusals.Empty, _world.Check(new PourItem(keg, vials))?.Kind);
    }

    [TestMethod]
    public void OnlyTheSameIsPouredByWhoeverCarriesBothAndNotWhileItIsDrunk()
    {
        Assert.IsEmpty(Load());
        (EntityId vials, EntityId keg, EntityId theirs) = (Give("vials", _hero), Give("keg", Give("bag", _hero)), Give("phial", _friend));
        Lose(_hero, 70, 0);
        Use(_hero, keg);
        Step(9);
        Lose(_hero, 20, 0);
        Use(_hero, vials);
        Step(9);
        Assert.AreEqual(ItemRefusals.DoesNotJoin, _world.Check(new PourItem(Give("flask", _hero), keg))?.Kind);
        Assert.AreEqual(ItemRefusals.Elsewhere, _world.Check(new PourItem(theirs, keg))?.Kind);

        Lose(_hero, 10, 0);
        Use(_hero, keg);
        Step(2);
        Assert.AreEqual(ItemRefusals.InUse, _world.Check(new PourItem(keg, vials))?.Kind);
        Assert.IsNull(_world.Check(new PourItem(vials, keg)));
        Step(9);
        Assert.AreEqual(20, _world.View.GetLeft(keg), 1e-3);
        Assert.IsNull(_world.Check(new PourItem(keg, vials)));
    }

    [TestMethod]
    public void ARuleRefusesToChargeAndWithoutAUseNothingIsCharged()
    {
        Assert.IsEmpty(Load());
        EntityId wand = Give("wand", _hero);
        Use(_hero, wand);
        Step(9);
        _world.Attach(wand, new Sealed());
        Step(1);
        Assert.AreEqual(new DefinitionId("test:sealed"), _world.Check(new ChargeItem(wand))?.Kind);

        _world.Remove(FindRule(wand));
        Step(1);
        _world.ChargeItem(new(wand));
        Step(1);
        Assert.AreEqual(1, _world.View.GetLeft(wand));
        Assert.AreEqual(ItemRefusals.NoUse, _world.Check(new ChargeItem(Give("key", _hero)))?.Kind);

        EntityId FindRule(EntityId owner)
        {
            List<EntityId> found = [];
            _world.View.FindRules(owner, found);
            return found.Single(rule => _world.View.GetParameters(rule) is Sealed);
        }
    }

    [TestMethod]
    [DataRow("flask", 1, 40, 0, 60, DisplayName = "What is missing is taken")]
    [DataRow("flask", 2, 40, 0, 160, DisplayName = "One of a pile is on offer")]
    [DataRow("two", 3, 75, 0, 30, DisplayName = "Two of a pile are on offer")]
    [DataRow("all", 3, 75, 0, 15, DisplayName = "All of a pile are on offer")]
    [DataRow("both", 1, 40, 70, 30, DisplayName = "The larger share counts")]
    [DataRow("both", 1, 0, 70, 30, DisplayName = "One of two is missing")]
    [DataRow("cure", 1, 40, 0, 0, DisplayName = "Another effect takes all")]
    [DataRow("round", 1, 40, 0, 30, DisplayName = "In an area the one who needs most counts")]
    public void OnlyWhatWasOfUseIsTaken(string what, int count, double life, double mana, double left)
    {
        Assert.IsEmpty(Load());
        EntityId item = Give(what, _hero, count);
        Lose(_hero, life, mana);
        Lose(_friend, 70, 0);
        double offered = Math.Min(what is "two" ? 60 : 100, _world.View.GetLeft(item));

        Use(_hero, item);
        Step(9);

        Assert.AreEqual(100 - life + Math.Min(life, offered), _world.View.Get(_hero, _life), 1e-3);
        Assert.AreEqual(100, _world.View.Get(_hero, _mana), 1e-3);
        Assert.AreEqual(left > 0, _world.Exists(item));
        Assert.AreEqual(left, left > 0 ? _world.View.GetLeft(item) : 0, 1e-3);
    }

    [TestMethod]
    [DataRow("flask", 60, 0)]
    [DataRow("both", 0, 60)]
    public void ABonusMakesItLastLonger(string what, double life, double mana)
    {
        Assert.IsEmpty(Load());
        EntityId item = Give(what, _hero);
        _world.Attach(_hero, new Blessing());
        Lose(_hero, life, mana);

        Use(_hero, item);
        Step(9);

        Assert.AreEqual((100.0, 100.0), (_world.View.Get(_hero, _life), _world.View.Get(_hero, _mana)));
        Assert.AreEqual(60, _world.View.GetLeft(item), 1e-3);
    }

    [TestMethod]
    public void WhereNothingIsMissingNothingIsTaken()
    {
        Assert.IsEmpty(Load());
        EntityId flask = Give("flask", _hero);
        Assert.AreEqual(ItemRefusals.NothingMissing, _abilities.UseItem(_world, _hero, flask, new(_hero))?.Kind);
        Assert.IsNull(_abilities.CheckItem(_world.View, _hero, Give("round", _hero), new(_hero)));
        Assert.IsNull(_abilities.CheckItem(_world.View, _hero, Give("cure", _hero), new(_hero)));

        // Healed in the wind-up.
        Lose(_hero, 40, 0);
        Use(_hero, flask);
        Step(1);
        _world.Request(_life.Heal, new Heal(_hero, 40));
        Step(9);
        Assert.Contains("ore:nothing-missing", _told);
        Assert.AreEqual(100, _world.View.GetLeft(flask));

        // Two drink from one in the same step, and one that repeats goes on until nothing is missing.
        Lose(_hero, 40, 0);
        Lose(_friend, 30, 0);
        Use(_hero, flask);
        Use(_friend, flask);
        Step(9);
        Assert.AreEqual((100.0, 100.0, 30.0), (_world.View.Get(_hero, _life), _world.View.Get(_friend, _life), _world.View.GetLeft(flask)));
        EntityId slow = Give("slow", _hero, 5);
        Lose(_hero, 50, 0);
        _told.Clear();
        Assert.IsNull(_abilities.UseItem(_world, _hero, slow, new(_hero)));
        Step(30);
        Assert.AreEqual((100.0, 100.0), (_world.View.Get(_hero, _life), _world.View.GetLeft(slow)));
        Assert.DoesNotContain("ore:nothing-missing", _told);
    }

    [TestMethod]
    public void OverTimeASecondPotionGivesOnlyWhatIsNotComingYet()
    {
        Assert.IsEmpty(Load());
        EntityId brew = Give("brew", _hero);
        Lose(_hero, 40, 0);
        Use(_hero, brew);
        Step(5);
        Assert.AreEqual((60, 60, 40), Read());
        Assert.AreEqual(ItemRefusals.NothingMissing, _abilities.CheckItem(_world.View, _hero, brew, new(_hero))?.Kind);

        Lose(_hero, 10, 0);
        Use(_hero, brew);
        Step(5);
        Assert.AreEqual(50, _world.View.GetLeft(brew), 1e-3);
        Step(40);
        Assert.AreEqual((50, 100, 0), Read());
        Assert.AreEqual(ItemRefusals.NothingMissing, _abilities.CheckItem(_world.View, _hero, brew, new(_hero))?.Kind);

        (double Left, double Life, double Coming) Read() =>
            (Math.Round(_world.View.GetLeft(brew), 3), Math.Round(_world.View.Get(_hero, _life), 3), Math.Round(_world.View.GetComing(_hero, _life), 3));
    }

    [TestMethod]
    [DataRow(60, 70, false, 30, DisplayName = "The larger share counts")]
    [DataRow(60, 0, true, 60, DisplayName = "A bonus makes it last longer")]
    [DataRow(0, 60, true, 60, DisplayName = "A bonus on another amount too")]
    public void OverTimeWhatIsMissingIsSettledAtTheStart(double life, double mana, bool isBlessed, double left)
    {
        Assert.IsEmpty(Load());
        EntityId tonic = Give("tonic", _hero);
        if (isBlessed)
        {
            _world.Attach(_hero, new Blessing());
        }
        Lose(_hero, life, mana);
        Use(_hero, tonic);
        Step(5);
        Assert.AreEqual(left, _world.View.GetLeft(tonic), 1e-3);
        Assert.AreEqual(100, _world.View.Get(_hero, _life) + _world.View.GetComing(_hero, _life), 1e-3);
        Assert.AreEqual(100, _world.View.Get(_hero, _mana) + _world.View.GetComing(_hero, _mana), 1e-3);

        Step(40);
        Assert.AreEqual(100, _world.View.Get(_hero, _life), 1e-3);
        Assert.AreEqual(100, _world.View.Get(_hero, _mana), 1e-3);
        Assert.AreEqual(left, _world.View.GetLeft(tonic), 1e-3);
    }

    [TestMethod]
    public void AShareGoesAtThePaceOfTheWholeAndSoDoesTheRest()
    {
        Assert.IsEmpty(Load());
        EntityId brew = Give("brew", _hero);
        Lose(_hero, 39, 0);
        Use(_hero, brew);
        Assert.AreSequenceEqual([74, 87, 100, 100], Read(4));

        Lose(_hero, 26, 0);
        Use(_hero, brew);
        Assert.AreSequenceEqual([87, 100, 100], Read(3));
        Assert.AreEqual(35, _world.View.GetLeft(brew), 1e-3);

        // Less than a step at that pace.
        Lose(_hero, 0.1, 0);
        Use(_hero, brew);
        Assert.AreSequenceEqual([100], Read(1));

        // The life half a second after each beat.
        double[] Read(int beats)
        {
            Step(15);
            double[] read = new double[beats];
            for (int beat = 0; beat < beats; beat++)
            {
                read[beat] = Math.Round(_world.View.Get(_hero, _life), 3);
                Step(10);
            }
            return read;
        }
    }

    [TestMethod]
    public void AShareWithItsBeatsAtTheStartBeginsAtOnceAndLeavesNothingForTheNextGift()
    {
        Assert.IsEmpty(Load());
        EntityId elixir = Give("elixir", _hero);
        Lose(_hero, 20, 0);
        Use(_hero, elixir);
        Step(4);
        // 20 of 100 in 10 seconds: 4 beats in 2 seconds.
        Assert.AreEqual((85, 15), Read());
        Step(5);
        Assert.AreEqual((90, 10), Read());
        Step(10);
        Assert.AreEqual((100, 0), Read());
        Assert.AreEqual(80, _world.View.GetLeft(elixir), 1e-3);

        (double Life, double Coming) Read() => (Math.Round(_world.View.Get(_hero, _life), 3), Math.Round(_world.View.GetComing(_hero, _life), 3));
    }

    [TestMethod]
    public void AGiftThatExtendsAddsWhatIsLeftAndKeepsItsPace()
    {
        Assert.IsEmpty(Load());
        AbilityDefinition draw = _abilities.Find(new("draw"))!;
        Lose(_hero, 90, 0);
        _abilities.Use(_world, _hero, draw, new(_hero));
        Step(15);
        Assert.AreEqual((20, 10), Read());

        _abilities.Use(_world, _hero, draw, new(_hero));
        Step(15);
        Assert.AreEqual((30, 20), Read());
        Step(30);
        Assert.AreEqual((50, 0), Read());

        (double Life, double Coming) Read() => (Math.Round(_world.View.Get(_hero, _life), 3), Math.Round(_world.View.GetComing(_hero, _life), 3));
    }

    [TestMethod]
    public void AUseIsNotLostWhereNothingIsMissing()
    {
        Assert.IsEmpty(Load());
        Assert.AreEqual(ItemRefusals.NothingMissing, _abilities.CheckItem(_world.View, _hero, Give("pill", _hero), new(_hero))?.Kind);

        EntityId bread = Give("bread", _hero);
        Lose(_hero, 10, 0);
        Use(_hero, bread);
        Step(5);
        Assert.AreEqual((1, 40), (_world.View.GetLeft(bread), _world.View.GetComing(_hero, _life)));
        Assert.AreEqual(ItemRefusals.NothingMissing, _abilities.CheckItem(_world.View, _hero, bread, new(_hero))?.Kind);
    }

    [TestMethod]
    public void TwoGiftsOverTimeOfOneUseBringNoMoreThanIsMissing()
    {
        Assert.IsEmpty(Load());
        EntityId dregs = Give("dregs", _hero);
        Lose(_hero, 50, 0);
        Use(_hero, dregs);
        Step(5);
        Assert.AreEqual(50, _world.View.GetComing(_hero, _life), 1e-3);

        // One of content does not take their place.
        _world.Attach(_hero, new HealOverTime(Formula.FromNumber(1)) { Seconds = 1 });
        Step(1);
        Assert.AreEqual(51, _world.View.GetComing(_hero, _life), 1e-3);
    }

    [TestMethod]
    public void WhatArrivesAtOnceIsNoLongerMissingOverTime()
    {
        Assert.IsEmpty(Load());
        EntityId spirits = Give("spirits", _hero);
        Lose(_hero, 60, 0);
        Use(_hero, spirits);
        Step(5);
        Assert.AreEqual((60, 40), (Math.Round(_world.View.Get(_hero, _life), 3), Math.Round(_world.View.GetComing(_hero, _life), 3)));
    }

    [TestMethod]
    public void AnEffectThatReadsOneBeforeItStillCountsForHowMuchIsLeft()
    {
        Assert.IsEmpty(Load());
        EntityId coffee = Give("coffee", _hero);
        Lose(_hero, 10, 60);
        Use(_hero, coffee);
        Step(5);
        Assert.AreEqual(100, _world.View.Get(_hero, _mana), 1e-3);
        Assert.AreEqual(40, _world.View.GetLeft(coffee), 1e-3);
    }

    [TestMethod]
    public void AnAbilityWithoutAnItemGivesAllOverTime()
    {
        Assert.IsEmpty(Load());
        AbilityDefinition rest = _abilities.Find(new("rest"))!;
        Lose(_hero, 50, 0);
        Assert.IsNull(_abilities.Use(_world, _hero, rest, new(_hero)));
        Step(5);
        Assert.AreEqual(40, _world.View.GetComing(_hero, _life), 1e-3);
        Assert.AreEqual(new DefinitionId("test:rests"), _abilities.Check(_world.View, _hero, rest)?.Kind);
        Step(50);
        Assert.AreEqual(90, _world.View.Get(_hero, _life), 1e-3);
        Assert.IsNull(_abilities.Check(_world.View, _hero, rest));
    }

    [TestMethod]
    [DataRow("""{ "id": "shoot", "targets": "self", "do": [{ "gives": { "life": 1 }, "to": "user", "over": 0 }] }""", "'over'")]
    [DataRow("""{ "id": "shoot", "targets": "self", "do": [{ "attach": { "rule": "ore:invulnerable" }, "to": "user", "over": 3 }] }""", "'over'")]
    [DataRow("""{ "id": "shoot", "targets": "self", "do": [{ "gives": { "life": 1 }, "to": "user", "over": 2, "again": "renews" }] }""", "'over'")]
    [DataRow("""{ "id": "shoot", "targets": "self", "do": [{ "gives": { "life": 1 }, "to": "user", "over": 2, "every": 3 }] }""", "'every' is longer than 'over'")]
    [DataRow("""{ "id": "shoot", "targets": "self", "do": [{ "gives": { "life": 1 }, "to": "user", "over": 2, "every": 0 }] }""", "'every' is above 0")]
    [DataRow("""{ "id": "shoot", "targets": "self", "do": [{ "gives": { "life": 1 }, "to": "user", "beatsAtStart": true }] }""", "go with 'over'")]
    [DataRow("""{ "id": "shoot", "targets": "self", "paysAt": "start", "do": [{ "gives": { "life": 1 }, "to": "user", "over": "item.left" }] }""", "item")]
    public void OnlyAGiftGoesOverSomeTime(string ability, string message) => Assert.Contains(message, string.Join('\n', Load(ability)));

    [TestMethod]
    public void OneInUseFollowsIntoThePileItIsPouredInto()
    {
        Assert.IsEmpty(Load());
        (EntityId pile, EntityId bomb) = (Give("bomb", _hero, 2), Give("bomb", _hero));
        Assert.IsNull(_abilities.UseItem(_world, _hero, bomb, new(_hero)));
        Step(1);
        _world.MoveItems(new([new ItemMove(bomb, _hero, _hero) { Into = pile }]));
        Step(9);
        Assert.IsFalse(_world.Exists(bomb));
        Assert.IsLessThan(8, _world.View.GetLeft(pile));

        // The order goes on with the pile until that is used up.
        Step(60);
        Assert.IsFalse(_world.Exists(pile));
        Assert.DoesNotContain("ore:item-gone", _told);

        // Also while it waits for the cooldown.
        (EntityId slow, EntityId one) = (Give("slow", _hero, 2), Give("slow", _hero, 2));
        Lose(_hero, 90, 0);
        Assert.IsNull(_abilities.UseItem(_world, _hero, one, new(_hero)));
        Step(5);
        _world.MoveItems(new([new ItemMove(one, _hero, _hero) { Into = slow }]));
        Step(30);
        Assert.IsFalse(_world.Exists(slow));
    }

    [TestMethod]
    public void OddSharesLeaveNoTraceInAPile()
    {
        Assert.IsEmpty(Load());
        EntityId flasks = Give("flask", _hero, 2);
        foreach (double missing in (double[])[4.1, 95.9, 4.1, 95.9])
        {
            Assert.AreEqual(_world.View.GetLeft(flasks) > 100.1 ? 2 : 1, _world.View.GetCount(flasks));
            Lose(_hero, missing, 0);
            Use(_hero, flasks);
            Step(9);
        }
        Assert.IsFalse(_world.Exists(flasks));

        (EntityId flask, EntityId other) = (Give("flask", _hero), Give("flask", _hero));
        Lose(_hero, 25.3, 0);
        Use(_hero, flask);
        Step(9);
        Lose(_hero, 74.7, 0);
        Use(_hero, other);
        Step(9);
        _world.MoveItems(new([new ItemMove(flask, _hero, _hero) { Into = other }]));
        Step(1);
        Assert.AreEqual(1, _world.View.GetCount(other));
    }

    [TestMethod]
    [DataRow("""{ "id": "shoot", "targets": "self", "paysAt": "start", "do": [{ "gives": { "life": "item.left" }, "to": "user" }] }""")]
    [DataRow("""{ "id": "shoot", "targets": "self", "on": ["struck"], "do": [{ "gives": { "life": "item.left" }, "to": "user" }] }""")]
    [DataRow("""{ "id": "shoot", "targets": "self", "cooldown": { "seconds": "item.left" }, "do": [{ "gives": { "life": 1 }, "to": "user" }] }""")]
    public void OnlyWhatIsDoneAtTheEffectReadsTheItem(string ability) => Assert.IsNotEmpty(Load(ability));

    [TestMethod]
    [DataRow("""{ "ability": "throw", "holds": 0 }""", "'holds' above 0")]
    [DataRow("""{ "ability": "throw", "holds": 5, "uses": 2 }""", "'holds' above 0")]
    [DataRow("""{ "ability": "throw", "most": 2 }""", "'holds' above 0")]
    [DataRow("""{ "ability": "throw", "pours": "fire" }""", "can be poured")]
    [DataRow("""{ "ability": "throw", "uses": 0 }""", "at least once")]
    [DataRow("""{ "ability": "throw", "stays": true }""", "does not stack")]
    [DataRow("""{ "ability": "thro" }""", "thro")]
    public void WrongUseIsAProblem(string use, string message) => Assert.Contains(message, string.Join('\n', Load(bomb: use)));

    [TestMethod]
    public void AnItemWhoseAbilityTakesOneOfItsKindIsAProblem() =>
        Assert.Contains("twice", string.Join('\n', Load(Shoot.Replace("arrow", "bomb", StringComparison.Ordinal), bomb: """{ "ability": "shoot" }""")));

    [TestMethod]
    public void AnItemTellsWhatItWouldGiveAndHowMuchOfItIsMissing()
    {
        Assert.IsEmpty(Load());
        (EntityId pill, EntityId brew) = (Give("pill", _friend), Give("brew", _friend));
        _world.Attach(_hero, new Blessing());
        Lose(_hero, 90, 0);
        List<ItemGift> gifts = [];

        _abilities.FindGifts(_world.View, _hero, pill, gifts);
        Assert.AreSequenceEqual([new ItemGift(_hero, _life, 60, 90, 0), new ItemGift(_hero, _mana, 15, 0, 0)], gifts);
        Assert.AreSequenceEqual([60, 0], gifts.Select(static gift => gift.OfUse));

        // For what comes over time, what is still coming is no longer missing.
        _world.Attach(_hero, new HealOverTime(Formula.FromNumber(10)) { Seconds = 4 });
        Step(1);
        double coming = _world.View.GetComing(_hero, _life);
        Assert.IsGreaterThan(0, coming);
        _abilities.FindGifts(_world.View, _hero, brew, gifts);
        Assert.AreEqual(150, gifts.Single().Arrives, 1e-3);
        Assert.AreEqual(100 - _world.View.Get(_hero, _life) - coming, gifts.Single().Missing, 1e-3);
        Assert.AreEqual(100f / 13, gifts.Single().Seconds, 1e-3f);
    }

    [TestMethod]
    public void OfAKindTheLeastThatHelpsIsNextAndAllAreCounted()
    {
        Assert.IsEmpty(Load());
        (EntityId pile, EntityId pair, EntityId mixed) = (Give("flask", _hero, 3), Give("flask", _hero, 2), Give("mixed", _hero));
        EntityId small = Give("small", Give("bag", _hero));
        Give("flask", _friend);
        Give("pill", _hero);
        DefinitionId kind = new("flask");
        Lose(_hero, 60, 30);

        Assert.AreEqual(new ItemSupply(small, 7, 40, 40), _abilities.FindSupply(_world.View, _hero, kind));
        Assert.AreEqual(new ItemSupply(small, 1, 40, 40), _abilities.FindSupply(_world.View, _hero, new("small")));
        Assert.AreEqual(default, _abilities.FindSupply(_world.View, _hero, new("nothing")));

        long before = GC.GetAllocatedBytesForCurrentThread();
        _abilities.FindSupply(_world.View, _hero, kind);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        _world.Remove(small);
        Step(1);
        Assert.AreEqual(new ItemSupply(pair, 6, 100, 100), _abilities.FindSupply(_world.View, _hero, kind));
        Use(_hero, pair);
        Step(5);
        Assert.AreEqual(100, _world.View.Get(_hero, _life));
        // Nobody lacks life any more, so only the one that also gives mana helps.
        Assert.AreEqual(new ItemSupply(mixed, 6, 10, 10), _abilities.FindSupply(_world.View, _hero, kind));
        Lose(_hero, 50, 0);
        Assert.AreEqual(new ItemSupply(pair, 6, 40, 100), _abilities.FindSupply(_world.View, _hero, kind));

        _compare = static (_, first, second) => second.Capacity.CompareTo(first.Capacity);
        Assert.IsEmpty(Load());
        (_, pile) = (Give("small", _hero), Give("flask", _hero, 3));
        Assert.AreEqual(pile, _abilities.FindSupply(_world.View, _hero, kind).Next);
    }

    [TestMethod]
    public void AGroupPlansWhoeverLacksMostFirstAndNoTwoCountOnTheSameUse()
    {
        Assert.IsEmpty(Load());
        EntityId flask = Give("flask", _hero);
        Lose(_hero, 30, 0);
        Lose(_friend, 60, 0);
        List<PlannedGift> plan = [];

        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.AreSequenceEqual([new PlannedGift(_friend, flask, 60), new PlannedGift(_hero, flask, 30)], plan);
        Assert.AreEqual(1, _abilities.Give(_world, [plan[0]]));
        Step(1);
        // The friend is drinking, so only the hero is left to plan for.
        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.AreSequenceEqual([new PlannedGift(_hero, flask, 30)], plan);
        Assert.AreEqual(1, _abilities.Give(_world, plan));

        Step(10);
        Assert.AreEqual(100, _world.View.Get(_friend, _life), 1e-3);
        Assert.AreEqual(100, _world.View.Get(_hero, _life), 1e-3);
        Assert.AreEqual(10, _world.View.GetLeft(flask), 1e-3);
        _locked.Add(flask);
        Lose(_friend, 60, 0);
        Lose(_hero, 5, 0);
        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.AreSequenceEqual([new PlannedGift(_hero, flask, 5)], plan);
    }

    [TestMethod]
    public void AMemberGetsSeveralItemsAtOnceOnlyIfTheirUseIsImmediate()
    {
        Assert.IsEmpty(Load());
        EntityId drams = Give("dram", _hero, 4);
        Lose(_hero, 70, 0);
        Lose(_friend, 20, 0);
        List<PlannedGift> plan = [];

        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.AreSequenceEqual([new PlannedGift(_hero, drams, 40), new PlannedGift(_hero, drams, 30), new PlannedGift(_friend, drams, 10), new PlannedGift(_friend, drams, 10)], plan);
        Assert.AreEqual(4, _abilities.Give(_world, plan));
        Step(2);
        Assert.AreEqual(100, _world.View.Get(_hero, _life), 1e-3);
        Assert.AreEqual(100, _world.View.Get(_friend, _life), 1e-3);
        Assert.AreEqual(160 - 90, _world.View.GetLeft(drams), 1e-3);

        _world.Remove(drams);
        EntityId small = Give("small", _hero, 4);
        Lose(_hero, 70, 0);
        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.AreSequenceEqual([new PlannedGift(_hero, small, 40)], plan);
    }

    [TestMethod]
    public void AUseThatIsPaidForAlreadyStillComesAndTakesNoMoreOfItsItem()
    {
        Assert.IsEmpty(Load());
        EntityId wafers = Give("wafer", _hero, 2);
        Lose(_hero, 40, 0);
        Lose(_friend, 40, 0);
        List<PlannedGift> plan = [];

        Use(_hero, wafers);
        Step(2);
        Assert.AreEqual(1, _world.View.GetCount(wafers));
        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.AreSequenceEqual([new PlannedGift(_friend, wafers, 40)], plan);
        Assert.AreEqual(1, _abilities.Give(_world, plan));
        Step(2);
        Assert.IsFalse(_world.Exists(wafers));
        Give("flask", _hero);
        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.IsEmpty(plan);
        Step(10);
        Assert.AreEqual((100d, 100d), (_world.View.Get(_hero, _life), _world.View.Get(_friend, _life)));
    }

    [TestMethod]
    public void WhatOneGivesAnotherCountsForThatOne()
    {
        Assert.IsEmpty(Load());
        EntityId bandage = Give("bandage", _hero);
        Give("flask", _hero);
        Lose(_hero, 40, 0);
        Lose(_friend, 40, 0);
        List<PlannedGift> plan = [];

        Assert.IsNull(_abilities.UseItem(_world, _hero, bandage, new(_friend), isOnce: true));
        Step(1);
        // The hero is at work, and the friend gets all that they lack.
        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.IsEmpty(plan);
    }

    [TestMethod]
    public void WhatSpendsAnAmountIsPlannedOnce()
    {
        Assert.IsEmpty(Load());
        EntityId horns = Give("horn", _hero, 4);
        Lose(_hero, 70, 0);
        List<PlannedGift> plan = [];

        _abilities.PlanGiving(_world.View, _life, _group, plan);
        Assert.AreSequenceEqual([new PlannedGift(_hero, horns, 40)], plan);
    }

    [TestMethod]
    public void AGiftJoinsAPileAndLiesBesideWhoHasNoRoomOnlyIfItMay()
    {
        Assert.IsEmpty(Load());
        Assert.AreEqual("done", Command(_hero, "give_item user a 3"));
        Assert.AreEqual("done", Command(_hero, "give_item user a 2 true"));
        Assert.AreEqual(5, _world.View.GetCount(FindHeld(_hero).Single()));

        _room = 1;
        Assert.AreEqual("ore:no-room", Command(_hero, "give_item user sword"));
        List<EntityId> near = [];
        _world.View.FindItemsNear(default, 5, near);
        Assert.IsEmpty(near);
        Assert.AreEqual("done", Command(_hero, "give_item user sword 1 true"));
        _world.View.FindItemsNear(default, 5, near);
        Assert.HasCount(1, near);

        _world.Leave(_friend);
        _world.Step();
        Assert.AreEqual("ore:away", Command(_friend, "give_item user key 1 true"));
        Assert.Contains("at most 9", _setup.Commands.Check("give_item", ["user", "a", "10"]) ?? "");
        Assert.Contains("a mark of one", _setup.Commands.Check("take_item", ["user", "axe"]) ?? "");
    }

    [TestMethod]
    public void AGroupGivesWhatIsWornLastAndCountsWhatItWouldGive()
    {
        Assert.IsEmpty(Load());
        _world.Create(_entities.Make(new DefinitionId("arrow")) with { Item = new NewItem(_hero, new SlotSet(1)) });
        _world.Step();
        EntityId theirs = Give("arrow", _friend, 2);
        Assert.AreEqual((1, 3, 2), Ask());

        Assert.AreEqual("ore:not-enough-items", Command(_hero, "take_item user arrow 3 true true"));
        Assert.AreEqual("done", Command(_hero, "take_item user arrow 1 true"));
        Assert.AreEqual(1, _world.View.GetCount(theirs));
        Assert.AreEqual((1, 2, 1), Ask());

        Assert.AreEqual("done", Command(_hero, "take_item user arrow 2 true"));
        Assert.AreEqual((0, 0, 0), Ask());

        (float, float, float) Ask() => (Read("group_holds"), Read("group_item_count"), Read("group_unworn_count"));

        float Read(string function) => new FactScope(_setup.Facts, _world.View, ("user", _hero)).Ask($"user.{function}", new ItemName(new("arrow")));
    }

    private string Command(EntityId who, string words)
    {
        _answers.Clear();
        _world.Attach(who, new Gives(words));
        Step(2);
        return string.Join(", ", _answers);
    }

    private void Lose(EntityId who, double life, double mana)
    {
        _world.Request(_life.Harm, new Harm(who, life));
        _world.ChangeAmount(new(who, _mana, -mana));
        Step(1);
    }

    private void Use(EntityId who, EntityId item) => Assert.IsNull(_abilities.UseItem(_world, who, item, new(who), isOnce: true));

    private List<EntityId> FindHeld(EntityId holder)
    {
        List<EntityId> held = [];
        _world.View.FindHeld(holder, held);
        return held;
    }

    private void Step(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private string NameOf(EntityId who) => who == _hero ? "hero" : who == _friend ? "friend" : "other";

    private EntityId Create(string what)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));
        _world.Step();
        return made;
    }

    private EntityId Give(string what, EntityId holder, int count = 1)
    {
        EntityId item = _world.Create(_entities.Make(new DefinitionId(what)) with { Item = new NewItem(holder) { Count = count } });
        _world.Step();
        return item;
    }
}

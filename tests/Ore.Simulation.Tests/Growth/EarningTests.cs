// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Growth;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Growth;

[TestClass]
public sealed class EarningTests
{
    private const string Attributes = """
        [
          { "id": "by_use", "is": 1, "grows": { "experience": [0, 1000] } },
          { "id": "level", "inherits": "by_use" }, { "id": "melee", "inherits": "by_use" }, { "id": "swords", "inherits": "by_use" },
          { "id": "heavy", "inherits": "by_use" }, { "id": "light", "inherits": "by_use" }, { "id": "mending", "inherits": "by_use" },
          { "id": "conjuring", "inherits": "by_use" }, { "id": "bows", "inherits": "by_use" },
          { "id": "whirling", "is": 0, "buy": {}, "gives": [{ "rule": "abilities:known", "abilities": ["cleave"] }] },
          { "id": "max_life", "is": 100 }
        ]
        """;

    private const string Entities = """
        [
          { "id": "body", "body": { "radius": 0.4, "height": 1.8 } },
          { "id": "hero", "equipment": "human", "inherits": "body", "learns": true },
          { "id": "knight", "inherits": "hero", "holds": [
            { "item": "plate", "worn": true }, { "item": "boots", "worn": true }, { "item": "hood", "worn": true }] },
          { "id": "guard", "inherits": "body" },
          { "id": "wolf", "inherits": "body", "attributes": { "level": 2 }, "worth": "50 * level", "drops": [{ "item": "ring" }] },
          { "id": "ring", "isItem": true, "takes": { "chest": 1 }, "rules": { "a": { "rule": "attributes:change", "of": "whirling", "add": 1 } } },
          { "id": "sword", "isItem": true, "trains": "swords" }, { "id": "bow", "isItem": true, "trains": "bows" },
          { "id": "ball", "projectile": { "speed": 20, "seconds": 2, "radius": 0.2 } },
          { "id": "plate", "isItem": true, "takes": { "chest": 1 }, "trainsWhenHarmed": "heavy" }, { "id": "boots", "isItem": true, "takes": { "feet": 1 }, "trainsWhenHarmed": "heavy" },
          { "id": "hood", "isItem": true, "takes": { "head": 1 }, "trainsWhenHarmed": "light" }
        ]
        """;

    private const string Abilities = """
        [
          { "id": "cleave", "targets": "self", "trains": "melee", "do": [{ "gives": { "life": 1 }, "to": "user" }] },
          { "id": "mend", "inherits": "cleave", "trains": "mending" },
          { "id": "summon", "inherits": "cleave", "trains": "conjuring" },
          { "id": "pray", "inherits": "mend", "do": [{ "command": "heal", "who": "user", "amount": 1, "source": "user" }] },
          { "id": "hallow", "inherits": "mend", "do": [{ "command": "give_status", "who": "user", "status": "blessed" }] },
          { "id": "soothe", "inherits": "mend", "do": [{ "attach": { "rule": "ore:heal-over-time", "amount": 2, "seconds": 5 }, "to": "user" }] },
          { "id": "bless", "inherits": "mend", "do": [{ "attach": { "rule": "statuses:active", "status": "blessed" }, "to": "user" }] },
          { "id": "call", "inherits": "cleave", "leaves": { "create": "wolf", "until": "user" } },
          { "id": "gash", "targets": "anybody", "range": { "most": 15 }, "trains": "melee", "do": [{ "harms": { "amount": 20 }, "to": "target", "over": 2 }] },
          { "id": "loose", "targets": "point", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": {} }] }
        ]
        """;

    private sealed class Room : ItemRoom
    {
        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing) => null;
    }

    private Life _life = null!;
    private GameCommands _commands = null!;
    private GameAttributes _attributes = null!;
    private EntityDefinitions _entities = null!;
    private Simulation.Abilities.Abilities _abilities = null!;
    private GameStatuses _statuses = null!;
    private World _world = null!;
    private EntityId _bow;

    private string[] Load(string abilities = Abilities, string entities = Entities)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/a.json"] = Attributes,
            ["entities/a.json"] = entities,
            ["equipment/a.json"] = """[{ "id": "human", "slots": { "body": "chest", "legs": "feet", "top": "head" } }]""",
            ["abilities/a.json"] = abilities,
            ["statuses/a.json"] = """[{ "id": "blessed", "seconds": 5, "gives": { "heal": { "rule": "ore:heal-over-time", "amount": 2 } } }]""",
        });
        RuleSchemaBuilder rules = setup.Rules;
        _commands = setup.Commands;
        setup.Facts.AddRole("hero");
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddGroups(new GroupOptions());
        rules.AddControl();
        Room room = new();
        rules.AddItems(new ItemOptions { RoomOf = (_, _) => room });
        rules.AddMovement(new MovementOptions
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
        setup.AddClocks();
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        setup.AddEquipment(_entities);
        _attributes = setup.AddAttributes();
        _life = rules.AddLife(_attributes.AsValue<FullLife>("max_life", static question => question.Of));
        setup.AddLifeEffects(_life);
        _statuses = setup.AddStatuses();
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            Amounts = new Dictionary<string, Amount> { ["life"] = _life },
            GetWeapon = (_, _, index) => index == 0 ? new WeaponBlow(_bow, new BlowNumbers([new HarmRange(default, 10, 10)])) : null,
        });
        setup.AddTransient();
        setup.AddEarning(_attributes, new EarningOptions { Life = _life, Abilities = _abilities, Entities = _entities });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        _world.Attach(_world.Entity, new EarnExperience());
        return [];
    }

    private void LoadWell()
    {
        string[] problems = Load();
        Assert.IsEmpty(problems, string.Join('\n', problems));
    }

    private EntityId Create(string what, float x = 0, EntityId group = default, params RuleParameters[] rules)
    {
        NewEntity made = _entities.Make(new DefinitionId(what), new NavigationPlace(new Vector3(x, 0, 0)));
        EntityId who = _world.Create(made with { Rules = [.. made.Rules, .. rules] });
        if (group != default)
        {
            _world.Attach(who, new Member(group));
        }
        _world.Step();
        return who;
    }

    private void Harm(EntityId target, EntityId source, double amount, string? ability = null, EntityId means = default)
    {
        _world.Request(_life.Harm, new Harm(target, amount) { Source = source, Ability = ability is null ? default : new(ability), Means = means });
        _world.Step();
    }

    private void Heal(EntityId target, EntityId source, double amount)
    {
        _world.Request(_life.Heal, new Heal(target, amount) { Source = source, Ability = new("mend") });
        _world.Step();
    }

    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            _world.Step();
        }
    }

    private double Gained(EntityId who, string attribute) =>
        Math.Round(_attributes.GetProgress(_world.View, who, _attributes[new(attribute)]).Experience, 6);

    [TestMethod]
    [DataRow(false, 100)]
    [DataRow(true, 0)]
    public void WhoIsTransientIsWorthNothingDropsNothingAndPassesItOnToAllThatIsTheirs(bool isTransient, double worth)
    {
        LoadWell();
        EntityId hero = Create("hero");
        EntityId actor = Create("wolf", 4, default, isTransient ? [new Transient()] : []);
        EntityId bow = _world.Create(_entities.Make(new DefinitionId("bow")) with { Item = new NewItem(actor) });
        EntityId sword = _world.Create(_entities.Make(new DefinitionId("sword")) with { Item = new NewItem(actor) });
        _world.Step();
        Assert.IsNull(_abilities.Use(_world, actor, _abilities.Find(new("call"))!, new AbilityTarget(actor)));
        Run(2);
        Assert.IsNull(_abilities.Use(_world, actor, _abilities.Find(new("loose"))!, new(new NavigationPlace(new Vector3(18, 0, 0)))));
        Run(2);
        _world.MoveItems(new MoveItems([new ItemMove(bow, actor, default) { Place = new NavigationPlace(new Vector3(5, 0, 0)) }, new ItemMove(sword, actor, hero)]) { By = actor });
        _world.Step();

        List<EntityId> found = [];
        Transience.FindAllOf(_world.View, [new WeakId(actor)], found);
        string all = string.Join(' ', found.Select(one => _entities.TryGet(_world.View, one, out EntityDefinition? of) ? of.Id.Value : "").Order());
        Assert.AreEqual(isTransient ? "ball bow wolf" : "ball", all);

        Harm(actor, hero, 1000);
        Run(2);
        Assert.AreEqual(worth, Gained(hero, "level"));
        List<EntityId> lying = [];
        _world.View.FindItemsNear(new Vector3(4, 0, 0), 3, lying);
        Assert.HasCount(isTransient ? 1 : 2, lying);
    }

    [TestMethod]
    [DataRow("gain_experience", "-5")]
    [DataRow("share_experience", "-5")]
    public void NoCommandTakesAwayExperience(string command, string amount)
    {
        LoadWell();

        string? problem = _commands.Check(command, ["hero", "melee", amount]);

        Assert.IsNotNull(problem);
        Assert.Contains("at least 0", problem);
        Assert.IsNull(_commands.Check(command, ["hero", "melee", "5"]));
        Assert.IsNull(_commands.Check(command, ["hero", "melee", "20 * 5"]));
    }

    [TestMethod]
    [DataRow("melee", "-5", "0 or more")]
    [DataRow("max_life", "5", "'max_life' does not grow")]
    public void WrongExperienceToShareIsAProblem(string attribute, string amount, string message)
    {
        string[] problems = Load(entities: Entities.Replace(
            "{ \"id\": \"guard\", \"inherits\": \"body\" }",
            $$"""{ "id": "guard", "inherits": "body", "rules": { "s": { "rule": "growth:share", "attribute": "{{attribute}}", "amount": {{amount}} } } }""",
            StringComparison.Ordinal));

        Assert.Contains(message, Assert.ContainsSingle(problems));
    }

    [TestMethod]
    public void RuleThatAnAbilityAttachesIsCheckedToo()
    {
        string[] problems = Load(Abilities.Replace(
            "\"do\": [{ \"gives\": { \"life\": 1 }, \"to\": \"user\" }]",
            "\"do\": [{ \"attach\": { \"rule\": \"growth:share\", \"attribute\": \"melee\", \"amount\": -5 }, \"to\": \"user\" }]",
            StringComparison.Ordinal));

        Assert.Contains("0 or more", Assert.ContainsSingle(problems));
    }

    [TestMethod]
    [DataRow("gain_experience")]
    [DataRow("share_experience")]
    public void OnlyWhatGrowsGainsExperienceByCommand(string command)
    {
        LoadWell();

        string? problem = _commands.Check(command, ["hero", "max_life", "5"]);

        Assert.IsNotNull(problem);
        Assert.Contains("an attribute that grows", problem);
    }

    [TestMethod]
    public void SkillGivesItsAbilityWhileThereIsARank()
    {
        LoadWell();
        (EntityId hero, EntityId ring) = (Create("hero"), Create("ring"));
        WorldView now = _world.View;
        DefinitionId whirling = new("whirling");
        AsIf worn = new() { Moves = [new ItemMove(ring, default, hero) { Slots = SlotSet.Of(0) }] };

        Assert.AreEqual("0 1 1", $"{CountKnown(now)} {now.AsIf(worn, CountKnown)} "
            + $"{now.AsIf(_attributes.AsIfBought(now, hero, new Dictionary<DefinitionId, int> { [whirling] = 1 }), CountKnown)}");
        _world.MoveItems(new MoveItems(worn.Moves));
        _world.Step();
        Assert.AreEqual(1, CountKnown(now));
        _world.MoveItems(new MoveItems([new ItemMove(ring, hero, default) { Place = new NavigationPlace(default) }]));
        _world.Step();
        Assert.AreEqual(0, CountKnown(now));
        _world.Request(_attributes.Buy, new BuyRanks(hero, [whirling]));
        _world.Step();
        Assert.AreEqual(1, CountKnown(now));

        int CountKnown(WorldView world)
        {
            List<AbilityDefinition> found = [];
            Simulation.Abilities.Abilities.FindKnown(world, hero, found);
            return found.Count;
        }
    }

    [TestMethod]
    public void FoeTrainsByItsHarmAndAtMostOnce()
    {
        LoadWell();
        (EntityId hero, EntityId wolf, EntityId sword) = (Create("hero"), Create("wolf"), Create("sword"));

        Harm(wolf, hero, 30, "cleave");
        Harm(wolf, hero, 10, means: sword);
        Assert.AreEqual("30 10", string.Join(' ', Gained(hero, "melee"), Gained(hero, "swords")));
        Heal(wolf, wolf, 40);
        Harm(wolf, hero, 90, "cleave");

        Assert.AreEqual("90 10", string.Join(' ', Gained(hero, "melee"), Gained(hero, "swords")));
    }

    [TestMethod]
    public void HarmThatAHelperTakesTrainsTheWeaponToo()
    {
        LoadWell();
        (EntityId hero, EntityId wolf, EntityId other, EntityId sword) = (Create("hero"), Create("wolf"), Create("wolf"), Create("sword"));
        _world.Attach(new Attach(wolf, new SharesHarm(Formula.FromNumber(0.5f))) { Source = other });

        Harm(wolf, hero, 20, means: sword);

        Assert.AreEqual(20, Gained(hero, "swords"));
    }

    [TestMethod]
    public void KillIsSharedByHarmAndAmongThoseWhoAreNear()
    {
        LoadWell();
        EntityId party = _world.Create(new NewEntity { IsGroup = true });
        (EntityId first, EntityId second, EntityId far, EntityId dead) =
            (Create("hero", 0, party), Create("hero", 10, party), Create("hero", 100, party), Create("hero", 5, party));
        (EntityId other, EntityId guard, EntityId wolf) = (Create("hero", 3), Create("guard", 4), Create("wolf", 2));
        _world.Request(_life.Kill, new Kill(dead));

        Harm(wolf, first, 45);
        Harm(wolf, other, 15);
        Harm(wolf, guard, 200);

        Assert.AreEqual("37.5 37.5 0 0 25", string.Join(' ', new[] { first, second, far, dead, other }.Select(who => Gained(who, "level"))));
    }

    [TestMethod]
    public void ArmourAndHealingTrainByWhatAFoeHasHarmed()
    {
        LoadWell();
        (EntityId knight, EntityId healer, EntityId wolf) = (Create("knight"), Create("hero"), Create("wolf"));

        Heal(knight, healer, 50);
        Harm(knight, healer, 10);
        Heal(knight, healer, 10);
        Assert.AreEqual(0, Gained(healer, "mending"));
        Harm(knight, wolf, 60);
        Heal(knight, healer, 20);
        Heal(knight, healer, 100);
        Heal(knight, healer, 100);

        Assert.AreEqual("40 20 60", string.Join(' ', Gained(knight, "heavy"), Gained(knight, "light"), Gained(healer, "mending")));
    }

    [TestMethod]
    [DataRow("soothe")]
    [DataRow("bless")]
    [DataRow("hallow")]
    public void HealingOverTimeTrainsWhatTheAbilityTrainsThatGaveIt(string ability)
    {
        LoadWell();
        (EntityId hero, EntityId other, EntityId wolf) = (Create("hero"), Create("hero"), Create("wolf"));
        Harm(hero, wolf, 60);

        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new(ability))!, new(hero)));
        for (int step = 0; step < 25; step++)
        {
            _world.Step();
        }
        Assert.AreEqual((44.0, 4.0), (_world.View.Get(hero, _life), Gained(hero, "mending")));

        // The same again without an ability, by somebody else.
        RuleParameters again = ability != "soothe" ? new ActiveStatus(new(_statuses[new("blessed")])) : new HealOverTime(Formula.FromNumber(2)) { Seconds = 5 };
        _world.Attach(new Attach(hero, again) { Source = other });
        for (int step = 0; step < 10; step++)
        {
            _world.Step();
        }
        Assert.AreEqual((46.0, 4.0, 0.0), (_world.View.Get(hero, _life), Gained(hero, "mending"), Gained(other, "mending")));
    }

    [TestMethod]
    public void AWoundTrainsWhatTheAbilityTrainsThatMadeIt()
    {
        LoadWell();
        (EntityId hero, EntityId wolf) = (Create("hero"), Create("wolf", 2));

        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("gash"))!, new(wolf)));
        for (int step = 0; step < 30; step++)
        {
            _world.Step();
        }
        Assert.AreEqual((80.0, 20.0), (_world.View.Get(wolf, _life), Gained(hero, "melee")));
    }

    [TestMethod]
    public void OwnHarmTrainsNothing()
    {
        Assert.IsEmpty(Load(entities: Entities.Replace("\"learns\": true", "\"learns\": true, \"worth\": 100", StringComparison.Ordinal)));
        (EntityId knight, EntityId healer) = (Create("knight"), Create("hero"));

        Harm(knight, knight, 50, "cleave");
        Heal(knight, healer, 50);

        Assert.AreEqual("0 0 0", string.Join(' ', Gained(knight, "melee"), Gained(knight, "heavy"), Gained(healer, "mending")));
    }

    [TestMethod]
    public void HarmByAFoeWhoseWorthIsGivenDoesNotThinTheCreditOfHealing()
    {
        LoadWell();
        (EntityId knight, EntityId healer, EntityId wolf, EntityId other) = (Create("knight"), Create("hero"), Create("wolf"), Create("wolf"));
        Harm(knight, wolf, 60);
        Heal(knight, healer, 60);
        Harm(knight, wolf, 40);
        Heal(knight, healer, 40);

        Harm(knight, wolf, 30);
        Harm(knight, other, 30);
        Heal(knight, healer, 30);

        Assert.AreEqual(130, Gained(healer, "mending"));
    }

    [TestMethod]
    [DataRow("mend")]
    [DataRow("pray")]
    public void AbilityThatGivesLifeHealsAndTrains(string ability)
    {
        LoadWell();
        (EntityId hero, EntityId wolf) = (Create("hero"), Create("wolf"));
        Harm(hero, wolf, 60);

        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new(ability))!, new(hero)));
        for (int step = 0; step < 3; step++)
        {
            _world.Step();
        }

        Assert.AreEqual((41.0, 1.0), (_world.View.Get(hero, _life), Gained(hero, "mending")));
    }

    [TestMethod]
    public void WhatASummonedCreatureDoesCountsForItsOwner()
    {
        LoadWell();
        EntityId hero = Create("hero");
        AbilityMade made = new(new("summon"), hero, IsReaction: false, Seconds: null);
        (EntityId spirit, EntityId wolf) = (Create("wolf", 0, default, made), Create("wolf"));

        Harm(wolf, spirit, 100);
        Harm(spirit, hero, 100, "cleave");

        Assert.AreEqual("100 100 0", string.Join(' ', Gained(hero, "conjuring"), Gained(hero, "level"), Gained(hero, "melee")));
    }

    [TestMethod]
    public void HarmByWhomAFoeSummonedIsWorthWhatTheFoeIs()
    {
        LoadWell();
        (EntityId knight, EntityId wolf) = (Create("knight"), Create("wolf"));
        EntityId spirit = Create("guard", 0, default, new AbilityMade(new("summon"), wolf, IsReaction: false, Seconds: null));
        Harm(knight, spirit, 30);
        Assert.AreEqual("20 10", string.Join(' ', Gained(knight, "heavy"), Gained(knight, "light")));
    }

    [TestMethod]
    public void HarmByAFoeWhomAHeroControlsIsWorthNothing()
    {
        LoadWell();
        (EntityId knight, EntityId hero, EntityId wolf) = (Create("knight"), Create("hero"), Create("wolf"));
        _world.Attach(new Attach(wolf, new Controlled()) { Source = hero });
        _world.Step();

        Harm(knight, wolf, 30);

        Assert.AreEqual("0 0", string.Join(' ', Gained(knight, "heavy"), Gained(knight, "light")));
    }

    [TestMethod]
    public void WhoLearnsAndHasNoLifeGainsToo()
    {
        Assert.IsEmpty(Load(entities: Entities.Replace("{ \"id\": \"guard\"", "{ \"id\": \"ghost\", \"learns\": true }, { \"id\": \"guard\"", StringComparison.Ordinal)));
        EntityId party = _world.Create(new NewEntity { IsGroup = true });
        (EntityId hero, EntityId ghost) = (Create("hero", 0, party), Create("ghost", 0, party));

        _world.Attach(hero, new ShareExperience(new(_attributes[new("level")]), 30));
        _world.Step();

        Assert.AreEqual("15 15", string.Join(' ', Gained(hero, "level"), Gained(ghost, "level")));
    }

    [TestMethod]
    public void WhatSomebodyControlledKillsCountsForWhoeverControlsThem()
    {
        LoadWell();
        EntityId hero = Create("hero");
        (EntityId wolf, EntityId victim) = (Create("wolf"), Create("wolf"));
        _world.Attach(new Attach(wolf, new Controlled()) { Source = hero });
        _world.Step();

        Harm(victim, wolf, 100);

        Assert.AreEqual(100, Gained(hero, "level"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoLeavesAndComesBackKeepsTheirPetAndWhomTheyControlOnlyIfTheyLeaveWithTheirBonds(bool keepsBonds)
    {
        LoadWell();
        EntityId hero = Create("hero");
        EntityId wolf = Create("wolf", 3);
        _world.Attach(new Attach(wolf, new Controlled()) { Source = hero });
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("call"))!, new AbilityTarget(hero)));
        Run(2);
        List<EntityId> pets = [];
        Simulation.Abilities.AbilityOrigins.FindMade(_world.View, pets);
        EntityId pet = Assert.ContainsSingle(pets);

        // The controlled one comes back first.
        Array.ForEach([pet, wolf, hero], one => _world.Leave(one, staysInVolumes: true, keepsBonds));
        Run(3);
        Array.ForEach([pet, wolf], one => _world.Return(one));
        Run(1);
        _world.Return(hero);
        Run(2);

        Assert.AreEqual((keepsBonds, keepsBonds ? hero : wolf), (_world.Exists(pet), _world.View.GetSideOf(wolf)));
        _world.Leave(hero);
        Run(2);
        Assert.AreEqual((false, wolf), (_world.Exists(pet), _world.View.GetSideOf(wolf)));
    }

    [TestMethod]
    public void ASummonedCreatureIsWorthNothingAlsoOnceItHasDiedAndComeBack()
    {
        LoadWell();
        EntityId hero = Create("hero");
        NewEntity summoned = _entities.Make(new DefinitionId("wolf"), new NavigationPlace(Vector3.Zero));
        EntityId spirit = _world.Create(summoned with
        {
            States = [.. summoned.States, _abilities.MadeBy.WithValue(new(new("summon"), new WeakId(hero), IsReaction: false))],
        });
        EntityId wolf = Create("wolf");
        Harm(spirit, wolf, 100);

        _world.Request(_life.Revive, new Revive(spirit, 100));
        _world.Step();
        Harm(spirit, hero, 100, "cleave");

        Assert.AreEqual(0, Gained(hero, "level"));
    }

    [TestMethod]
    public void AnArrowTrainsWhatItsBowTrains()
    {
        LoadWell();
        (EntityId hero, EntityId wolf) = (Create("hero"), Create("wolf", 5));
        _bow = Create("bow");

        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("loose"))!, new(new NavigationPlace(new Vector3(5, 0, 0)))));
        for (int step = 0; step < 20; step++)
        {
            _world.Step();
        }

        Assert.AreEqual((90.0, 10.0), (_world.View.Get(wolf, _life), Gained(hero, "bows")));
    }

    [TestMethod]
    public void SharedExperienceIsSplitAmongTheLivingOfTheGroup()
    {
        LoadWell();
        EntityId party = _world.Create(new NewEntity { IsGroup = true });
        (EntityId first, EntityId second, EntityId dead, EntityId other) = (Create("hero", 0, party), Create("hero", 50, party), Create("hero", 0, party), Create("hero"));
        _world.Request(_life.Kill, new Kill(dead));
        _world.Step();

        _world.Attach(first, new ShareExperience(new(_attributes[new("level")]), 30));
        _world.Step();

        Assert.AreEqual("15 15 0 0", string.Join(' ', new[] { first, second, dead, other }.Select(who => Gained(who, "level"))));
    }

    [TestMethod]
    public void ExperienceSharedThroughADeadMemberGoesToTheLiving()
    {
        LoadWell();
        EntityId party = _world.Create(new NewEntity { IsGroup = true });
        (EntityId living, EntityId dead) = (Create("hero", 0, party), Create("hero", 0, party));
        _world.Request(_life.Kill, new Kill(dead));
        _world.Step();

        _world.Attach(dead, new ShareExperience(new(_attributes[new("level")]), 30));
        _world.Step();

        Assert.AreEqual("30 0", string.Join(' ', new[] { living, dead }.Select(who => Gained(who, "level"))));
    }

    [TestMethod]
    public void OnlyWhatGrowsCanBeTrained()
    {
        string[] problems = Load(Abilities.Replace("\"trains\": \"melee\"", "\"trains\": \"max_life\""));

        Assert.Contains(problem => problem.Contains("'max_life' does not grow"), problems, string.Join('\n', problems));
    }

    [TestMethod]
    public void HealingWhatNoFoeDidTakesNothingFromLaterHealing()
    {
        LoadWell();
        (EntityId knight, EntityId healer, EntityId wolf) = (Create("knight"), Create("hero"), Create("wolf"));
        Harm(knight, default, 60);
        Heal(knight, healer, 60);
        Assert.AreEqual(0, Gained(healer, "mending"));

        Harm(knight, wolf, 50);
        Heal(knight, healer, 50);

        Assert.AreEqual(50, Gained(healer, "mending"));
    }
}

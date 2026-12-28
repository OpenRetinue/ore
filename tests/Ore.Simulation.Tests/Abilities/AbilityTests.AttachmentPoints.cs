// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Items;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Mage = """
        { "id": "mage", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "staff", "slots": ["main"] }, { "item": "ward", "slots": ["off"] }],
          "attachmentPoints": { "main": { "ahead": 0.3, "right": 0.3, "up": 1.2 }, "off": { "ahead": 0.3, "right": -0.3, "up": 1.2 } } },
        { "id": "staff", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"], "weapon": { "harm": [{ "kind": "steel", "least": 10 }] }, "attachmentPoints": { "tip": { "ahead": 0.5, "up": 0.5 } }, "attachmentPoint": "tip" },
        { "id": "ward", "isItem": true, "takes": { "hand": 1 }, "marks": ["shield"], "attachmentPoints": { "rim": { "ahead": 0.1 } } },
        { "id": "dragon", "body": { "radius": 0.4, "height": 1.8 }, "attachmentPoints": { "mouth": { "ahead": 1, "up": 1.5 } } },
        """;

    private const string Spark = """
        "id": "spark", "targets": ["enemy", "direction"], "range": { "most": 15 }, MEMBERS "do": [{ "shoot": { "what": "ball" SHOOT } }], "onHit": [{ "strike": { STRIKE } }]
        """;

    private const string OwnHarm = "\"harm\": [{ \"kind\": \"steel\", \"least\": 10 }]";

    private static string SparkWith(string shoot = "", string strike = OwnHarm, string members = "") =>
        Spark.Replace("MEMBERS", members, StringComparison.Ordinal).Replace("SHOOT", shoot, StringComparison.Ordinal).Replace("STRIKE", strike, StringComparison.Ordinal);

    // Stands at the start and looks along Z, with the enemy to the left along X.
    private void StartMage(float enemyAt, params string[] abilities)
    {
        _moreEntities += Mage;
        Start(enemyAt, abilities);
        _world.Remove(_user);
        _user = _world.Create(_entities.Make(new DefinitionId("mage"), new NavigationPlace(default)));
        Run(3);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) => Assert.IsLessThan(1e-3f, Vector3.Distance(expected, actual), $"{expected} and not {actual}");

    private Vector3 FindStartOf(string ability, EntityId item = default)
    {
        AbilityDefinition found = Find(ability);
        return _abilities.FindShotStart(View, found, _abilities.PlanOf(found).FromUser!, _user, item, _enemy, default);
    }

    [TestMethod]
    [DataRow(", \"attachmentPoint\": \"tip\"", OwnHarm, false, "tip", 0.8f, 1.7f, 0.3f)]
    [DataRow(", \"attachmentPoint\": \"off\"", OwnHarm, false, "off", 0.3f, 1.2f, -0.3f)]
    [DataRow(", \"attachmentPoint\": \"rim\"", OwnHarm, false, "rim", 0.4f, 1.2f, -0.3f)]
    [DataRow(", \"attachmentPoint\": \"mouth\"", OwnHarm, false, null, 0, 1.35f, 0)]
    [DataRow("", OwnHarm, false, null, 0, 1.35f, 0)]
    [DataRow("", OwnHarm, true, "tip", 0.8f, 1.7f, 0.3f)]
    [DataRow("", "", false, "tip", 0.8f, 1.7f, 0.3f)]
    public void AShotLeavesFromTheAttachmentPointOfItsAbilityOrOfTheItemThatGivesItOrStrikes(string shoot, string strike, bool isGiven, string? name, float x, float y, float z)
    {
        StartMage(enemyAt: 8, SparkWith(shoot, strike));
        if (isGiven)
        {
            List<EntityId> held = [];
            View.FindWorn(_user, held);
            _world.Attach(held.Single(item => _entities.TryGet(View, item, out Simulation.Definitions.EntityDefinition? kind) && kind.Id.Value == "staff"), new KnownAbilities([new(Find("spark"))]));
            Run(1);
        }

        Assert.AreEqual(name, _abilities.FindAttachmentPoint(View, _user, Find("spark"))?.Name);
        AssertNear(new(x, y, z), FindStartOf("spark"));
        Assert.IsNull(Use("spark", isOnce: true));
        RunUntil("used spark");
        Assert.AreEqual(name, _startedAt);
        for (int steps = 0; EnemyLife == 100 && steps < 10; steps++)
        {
            Run(1);
        }
        Assert.IsLessThan(100, EnemyLife);
    }

    [TestMethod]
    [DataRow(false, "", "off")]
    [DataRow(true, "", "off")]
    [DataRow(true, ", \"attachmentPoint\": \"tip\"", "tip")]
    public void AnAbilityIsDoneAtItsAttachmentPointAndItsShotsLeaveFromThereUnlessTheyHaveTheirOwn(bool shoots, string shoot, string name)
    {
        StartMage(enemyAt: 8, shoots ? SparkWith(shoot, members: "\"attachmentPoint\": \"off\",") : """
            "id": "spark", "targets": "enemy", "range": { "most": 15 }, "attachmentPoint": "off", "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """);

        Assert.AreEqual(name, _abilities.FindAttachmentPoint(View, _user, Find("spark"))?.Name);
        if (shoots)
        {
            AssertNear(name == "off" ? new(0.3f, 1.2f, -0.3f) : new(0.8f, 1.7f, 0.3f), FindStartOf("spark"));
        }
        Assert.IsNull(Use("spark", isOnce: true));
        RunUntil("used spark");
        Assert.AreEqual(name, _startedAt);
    }

    // The wand has a tip of its own, and the staff in the other hand too. In a bag it is not in the way of the shot.
    [TestMethod]
    [DataRow(true, "\"needsSight\": true,", "", 0.7f, 1.3f, -0.3f)]
    [DataRow(true, "\"needsSight\": true, \"windUp\": 0.2,", ", \"count\": 2, \"every\": 0.2", 0.7f, 1.3f, -0.3f)]
    [DataRow(true, "\"needsSight\": true, \"windUp\": 0.2, \"paysAt\": \"start\",", ", \"count\": 2, \"every\": 0.2", 0.7f, 1.3f, -0.3f)]
    [DataRow(false, "\"needsSight\": true,", "", 0, 1.35f, 0)]
    public void AShotOfAnItemThatIsUsedLeavesFromThatIfItIsInHand(bool isInHand, string members, string shoot, float x, float y, float z)
    {
        _moreEntities = """
            { "id": "wand", "isItem": true, "takes": { "hand": 1 }, "use": { "ability": "spark", "uses": 5, "stays": true }, "attachmentPoints": { "tip": { "ahead": 0.4, "up": 0.1 } }, "attachmentPoint": "tip" },
            """;
        StartMage(enemyAt: 8, SparkWith(shoot, members: members));
        List<EntityId> held = [];
        View.FindWorn(_user, held);
        _world.Remove(held.Single(item => _entities.TryGet(View, item, out Simulation.Definitions.EntityDefinition? kind) && kind.Id.Value == "ward"));
        Run(1);
        EntityId wand = _world.Create(_entities.Make(new DefinitionId("wand")) with { Item = isInHand ? new NewItem(_user, SlotSet.Of(1)) : new NewItem(_user) });
        Run(1);

        AssertNear(new(x, y, z), FindStartOf("spark", wand));
        Assert.IsNull(_abilities.UseItem(_world, _user, wand, new(_enemy), isOnce: true));
        List<EntityId> flying = [];
        HashSet<EntityId> seen = [];
        for (int steps = 0; steps < 12; steps++)
        {
            Run(1);
            View.FindProjectiles(default, 100, flying);
            foreach (Projectile shot in flying.Where(seen.Add).Select(View.GetProjectile))
            {
                AssertNear(new(x, y, z), shot.Position - (shot.Velocity * ((shot.Position.X - x) / shot.Velocity.X)));
            }
        }
        Assert.AreEqual(isInHand ? "tip" : null, _startedAt);
        Assert.HasCount(shoot.Length == 0 ? 1 : 2, seen);
    }

    // The tip is 1.5 m ahead, and the bodies touch.
    [TestMethod]
    public void AShotDoesNotBeginBehindATargetWhoStandsNearerThanItsAttachmentPoint()
    {
        ShotStart start = new(new BodyOffset { Ahead = 1.5f, Up = 1 }, Radius: 0.2f);
        StartMage(enemyAt: 0.85f, SparkWith(", \"attachmentPoint\": \"tip\""));

        AssertNear(new(0.45f, 1, 0), start.GetPoint(View, _user, default, _enemy, default));
        Assert.IsNull(Use("spark", isOnce: true));
        RunUntil("harmed by spark");
        Assert.AreEqual(90, EnemyLife);
    }

    // The wall reaches from the axis of the user to the side on which they hold the staff. The other stands at the same spot.
    [TestMethod]
    [DataRow(true, 0, 1.62f, 0)]
    [DataRow(false, 0.8f, 1.7f, 0.3f)]
    public void AShotLeavesFromTheAxisIfAWallIsBeforeItsAttachmentPointButNotForSomebodyThere(bool isWall, float x, float y, float z)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        StartMage(enemyAt: 8, SparkWith(", \"attachmentPoint\": \"tip\""));
        if (isWall)
        {
            solids.Set(7, new BoxShape(new(4, 20, 0.02f), Quaternion.Identity), new(0, 0, 0.15f));
        }
        else
        {
            Create(0.4f, z: 0.15f);
            Run(1);
        }

        AssertNear(new(x, y, z), FindStartOf("spark"));
    }

    // From the eyes the way passes the pillar on the one side, and from the tip it does not.
    [TestMethod]
    [DataRow("", 1.6f, null)]
    [DataRow(", \"attachmentPoint\": \"tip\"", 1.6f, "abilities:no_sight")]
    [DataRow("", -1.45f, "abilities:no_sight")]
    [DataRow(", \"attachmentPoint\": \"tip\"", -1.45f, null)]
    public void SightIsAskedFromWhereTheShotLeaves(string shoot, float pillarAt, string? refused)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 20, 3), Quaternion.Identity), new(4, 0, pillarAt));
        StartMage(enemyAt: 8, SparkWith(shoot, members: "\"needsSight\": true, \"isImmediate\": true,"));

        Assert.AreEqual(refused, Use("spark", isOnce: true)?.Kind.Value);
    }

    // The tip of the wand is on the other side than that of the staff.
    [TestMethod]
    [DataRow(1.45f, null)]
    [DataRow(-1.6f, "abilities:no_sight")]
    public void AnItemIsAskedForSightFromWhereItsOwnShotLeaves(float pillarAt, string? refused)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 20, 3), Quaternion.Identity), new(4, 0, pillarAt));
        _moreEntities = """
            { "id": "wand", "isItem": true, "takes": { "hand": 1 }, "use": { "ability": "spark", "uses": 5, "stays": true }, "attachmentPoints": { "tip": { "ahead": 0.4, "up": 0.1 } }, "attachmentPoint": "tip" },
            """;
        StartMage(enemyAt: 8, SparkWith(members: "\"needsSight\": true, \"isImmediate\": true,"));
        List<EntityId> held = [];
        View.FindWorn(_user, held);
        _world.Remove(held.Single(item => _entities.TryGet(View, item, out Simulation.Definitions.EntityDefinition? kind) && kind.Id.Value == "ward"));
        Run(1);
        EntityId wand = _world.Create(_entities.Make(new DefinitionId("wand")) with { Item = new NewItem(_user, SlotSet.Of(1)) });
        Run(1);

        Assert.AreEqual(refused, _abilities.UseItem(_world, _user, wand, new(_enemy), isOnce: true)?.Kind.Value);
    }

    // The hand is at 1.2 m and the eyes are at 1.62 m, and between them both is the top of the wall 2 m away. On the ground there is a way through it.
    [TestMethod]
    [DataRow("", true)]
    [DataRow("\"seenFrom\": \"eyes\",", false)]
    public void LowCoverSheltersFromWhoeverLooksFromTheEyes(string members, bool isStruck)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 1.35f, 3), Quaternion.Identity), new(2, 0.675f, 0));
        StartMage(enemyAt: 8, SparkWith(", \"attachmentPoint\": \"main\"", members: $"\"needsSight\": true, {members}"));
        Assert.IsNull(Use("spark", isOnce: true));
        RunUntil("used spark");
        Run(10);

        Assert.AreEqual(isStruck, EnemyLife < 100);
        Assert.AreEqual(isStruck, View.GetPlace(_user).Position.X > 1);
    }

    [TestMethod]
    public void OneAbilityCanNeedSightForSomeOfItsUsersOnly()
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 20, 3), Quaternion.Identity), new(4, 0, 0));
        StartMage(enemyAt: 8, SparkWith(members: "\"needsSight\": \"user.wears(staff) and not user.is_led\", \"seenFrom\": \"eyes\", \"isImmediate\": true,"));
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("mage"), new NavigationPlace(new Vector3(0, 0, 1))));
        _led.Add(hero);
        Run(1);

        Assert.AreEqual(AbilityReasons.NoSight, _abilities.Check(View, _user, Find("spark"), new(_enemy))?.Kind);
        Assert.IsNull(_abilities.Check(View, hero, Find("spark"), new(_enemy)));
    }

    // Behind the wall 4 m away nobody can be struck. The hero shoots into it, and walks round it once nobody leads them: between two uses, or on the way to where the first would begin.
    [TestMethod]
    [DataRow(15, false)]
    [DataRow(5, true)]
    public void WhoeverIsNoLongerLedWalksUntilTheySeeTheTarget(int range, bool isOnTheWay)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 20, 3), Quaternion.Identity), new(4, 0, 0));
        StartMage(enemyAt: 8, SparkWith(members: "\"needsSight\": \"not user.is_led\", \"windUp\": 0.3, \"repeats\": true,").Replace("\"most\": 15", $"\"most\": {range}", StringComparison.Ordinal));
        _led.Add(_user);
        Assert.IsNull(Use("spark"));
        if (isOnTheWay)
        {
            Run(3);
            Assert.DoesNotContain("started spark", _told);
        }
        else
        {
            RunUntil("used spark");
            Run(8);
            Assert.AreEqual(100, EnemyLife);
            Assert.AreEqual(0, View.GetPlace(_user).Position.X, 0.01f);
        }
        _led.Clear();
        int before = _told.Count(static told => told == "ended spark: Failed");
        RunUntil("harmed by spark");

        Assert.AreEqual(before, _told.Count(static told => told == "ended spark: Failed"), string.Join(", ", _told));
        Assert.AreNotEqual(0, View.GetPlace(_user).Position.X, 0.5f);
    }

    // At 5 m from the target the way from the eyes, or from the tip, comes past the pillar only once they have passed it. Whoever stopped before would be refused again and again.
    [TestMethod]
    [DataRow(1.6f, false)]
    [DataRow(-1.45f, true)]
    public void WhoeverWalksToTheTargetStopsWhereTheShotSeesItAlsoIfTheStaffIsGoneByThen(float pillarAt, bool losesStaff)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 20, 3), Quaternion.Identity), new(4, 0, pillarAt));
        StartMage(enemyAt: 8, SparkWith(", \"attachmentPoint\": \"tip\"", members: "\"needsSight\": true, \"windUp\": 0.3,").Replace("\"most\": 15", "\"most\": 5", StringComparison.Ordinal));
        Assert.IsNull(Use("spark", isOnce: true));
        Run(3);
        if (losesStaff)
        {
            List<EntityId> held = [];
            View.FindWorn(_user, held);
            _world.Remove(held.Single(item => _entities.TryGet(View, item, out Simulation.Definitions.EntityDefinition? kind) && kind.Id.Value == "staff"));
        }
        RunUntil("harmed by spark");

        Assert.ContainsSingle(_told.Where(static told => told == "started spark"));
        Assert.IsGreaterThan(3, View.GetPlace(_user).Position.X);
    }

    // They face along Z there, so their right is on the other side than for a shot at them.
    [TestMethod]
    public void AShotThatBeginsAtItsTargetLeavesFromTheAttachmentPointOfThat()
    {
        StartMage(enemyAt: 5, """
            "id": "burst", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball", "from": "target", "to": "nearest", "within": 9, "attachmentPoint": "off" } }],
            "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
            """);
        _world.Remove(_enemy);
        _enemy = _world.Create(_entities.Make(new DefinitionId("mage"), new NavigationPlace(new Vector3(5, 0, 0))));
        Create(5, z: 8);
        Run(3);
        Assert.IsNull(Use("burst"));
        List<EntityId> flying = [];
        for (int steps = 0; flying.Count == 0 && steps < 5; steps++)
        {
            Run(1);
            View.FindProjectiles(default, 100, flying);
        }
        Projectile shot = View.GetProjectile(Assert.ContainsSingle(flying));
        // Back along its way to 0.3 m before the middle of whom it began at.
        Vector3 from = shot.Position - (shot.Velocity * ((shot.Position.Z - 0.3f) / shot.Velocity.Z));
        AssertNear(new(5.3f, 1.2f, 0.3f), from);
    }

    [TestMethod]
    public void AShotInADirectionFliesAheadAlsoIfThePointIsNearerThanItsAttachmentPoint()
    {
        StartMage(enemyAt: 8, SparkWith(", \"attachmentPoint\": \"tip\""));
        Assert.IsNull(_abilities.Use(_world, _user, Find("spark"), new(new NavigationPlace(new Vector3(0.5f, 0, 0))), isOnce: true));
        (_, List<Vector3> ways) = WatchShots(3);
        Vector3 way = Assert.ContainsSingle(ways);

        Assert.IsGreaterThan(0.9f, way.X);
        Assert.AreEqual(0, way.Y, 1e-3f);
    }
}

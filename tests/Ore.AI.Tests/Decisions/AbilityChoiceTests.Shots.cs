// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.AI.Tests.Decisions;

public sealed partial class AbilityChoiceTests
{
    // Each shot is 9.6 metres away and flies at 10 metres per second, so that it is half a second away after 0.46 s.
    [TestMethod]
    [DataRow(true, 0f, -10f, 0f, 0f, false, 1, DisplayName = "on a line to them")]
    [DataRow(false, 0f, -10f, 0f, 0f, false, 0, DisplayName = "of a friend")]
    [DataRow(true, 3f, -10f, 0f, 0f, false, 0, DisplayName = "past them")]
    [DataRow(true, 3f, -10f, 0f, 0f, true, 1, DisplayName = "past them, but aimed at them")]
    [DataRow(true, 0f, 10f, 0f, 0f, true, 0, DisplayName = "away from them")]
    [DataRow(true, 0f, -10f, 4.7f, 9.81f, false, 1, DisplayName = "on an arc to them")]
    [DataRow(true, 0f, -10f, 4.7f, 0f, false, 0, DisplayName = "above them")]
    public void ShotThatComesIsAnsweredShortlyBeforeItArrives(bool isOfEnemy, float z, float speed, float up, float gravity, bool isAimed, int times)
    {
        Start(""" "id": "ward", "targets": "self", "cooldown": { "seconds": 60 }, "ai": { "if": "user.seconds_to_shot < 0.5" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        EntityId user = Create(0, "ward");
        EntityId shooter = isOfEnemy ? CreateEnemy(18) : Create(18);
        Run(0.5f);
        _world.Create(new NewEntity
        {
            Projectile = new Projectile(new(10, 1, z), new(speed, up, 0), seconds: 5) { Shooter = shooter, Target = isAimed ? user : default, Gravity = gravity },
        });
        Run(0.4f);
        Assert.IsEmpty(_used);

        Run(0.5f);
        Assert.HasCount(times, _used);
    }

    // All of it happens in one step, in which who has asked before keeps the shots for the next.
    [TestMethod]
    public void TheSecondsToAShotFollowEachChangeWithinAStep()
    {
        Start(Bolt);
        (EntityId user, EntityId shooter) = (Create(0), CreateEnemy(18));
        EntityId shot = Shoot(speed: 10);
        float alone = Ask();
        Assert.IsTrue(float.IsFinite(alone));

        _world.ChangeProjectile(new ChangeProjectile(shot, new(-20, 0, 0)));
        Assert.AreEqual(alone / 2, Ask(), 1e-3f);
        Shoot(speed: 40);
        Assert.AreEqual(alone / 4, Ask(), 1e-3f);

        _world.PutBodies([new BodyPlacement(user, new NavigationPlace(new(0, 0, 5)))]);
        Assert.AreEqual(float.PositiveInfinity, Ask());
        _world.PutBodies([new BodyPlacement(user, new NavigationPlace(default))]);
        _enemies.Remove(shooter);
        Assert.AreEqual(float.PositiveInfinity, Ask());
        _enemies.Add(shooter);

        _world.Remove(shot);
        Assert.AreEqual(alone / 4, Ask(), 1e-3f);

        EntityId Shoot(float speed) => _world.Create(new NewEntity { Projectile = new Projectile(new(10, 1, 0), new(-speed, 0, 0), seconds: 5) { Shooter = shooter } });

        float Ask()
        {
            _world.Land();
            return new FactScope(_names, _world.View, ("user", user)).Read("user.seconds_to_shot");
        }
    }

    // None of them decides by the period within the test.
    [TestMethod]
    [DataRow("user.seconds_to_shot < 1", true, 0f, 1)]
    [DataRow("user.seconds_to_shot < 1", true, 0.3f, 0, DisplayName = "the reaction time passes first")]
    [DataRow("user.seconds_to_shot < 1", false, 0f, 0, DisplayName = "not aimed at them")]
    [DataRow("1 > 0", true, 0f, 0, DisplayName = "no answer to a shot")]
    [DataRow("user.seconds_to_shot < 1", true, 0f, 0, BrainWarnings.Telegraphs, DisplayName = "not warned of shots")]
    [DataRow("user.seconds_to_shot < 1", true, 0f, 1, BrainWarnings.Shots, 1f, 50f, 100f, DisplayName = "it speeds up")]
    [DataRow("user.seconds_to_shot < 1", true, 0f, 0, BrainWarnings.Shots, 10f, 20f, 0f, DisplayName = "it stops before them")]
    public void ShotAimedAtThemLetsThemDecideBeforeThePeriod(
        string when, bool isAimed, float reaction, int times, BrainWarnings warnings = BrainWarnings.Shots, float speed = 10, float rate = 0, float final = 0)
    {
        _warnings = warnings;
        Start($$""" "id": "ward", "targets": "self", "cooldown": { "seconds": 60 }, "ai": { "if": "{{when}}" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        EntityId user = Create(0, 0, [new KnownAbilities([new(_abilities.Find(new("ward"))!)]), new Brain([new UseAbilities()]) { Period = 1000, ReactionSeconds = reaction }]);
        EntityId shooter = CreateEnemy(18);
        Run(0.5f);
        Projectile shot = new(new(5, 1, 0), new(-speed, 0, 0), seconds: 5) { Shooter = shooter, Target = isAimed ? user : default, Acceleration = new(rate, final) };
        _world.Create(new NewEntity { Projectile = shot });
        Run(0.2f);

        Assert.HasCount(times, _used);
    }

    // They decide by no period within the test.
    [TestMethod]
    [DataRow("target.seconds_to_shot < 1", "group", 1)]
    [DataRow("target.seconds_to_shot < 1", "guard", 1)]
    [DataRow("target.seconds_to_shot < 1", "nobody", 0)]
    [DataRow("target.life_share <= 1", "group", 0, DisplayName = "no answer to a shot")]
    [DataRow("target.seconds_to_shot < 1", "group", 0, BrainWarnings.Telegraphs, DisplayName = "not warned of shots")]
    public void AShotAimedAtSomebodyLetsThoseDecideWhoCouldHelp(string when, string helper, int times, BrainWarnings warnings = BrainWarnings.Shots)
    {
        _warnings = warnings;
        Start($$""" "id": "ward", "targets": "friend", "range": { "most": 8 }, "cooldown": { "seconds": 60 }, "ai": { "if": "{{when}}" }, "do": [{ "attach": { "rule": "note" }, "to": "target" }] """);
        EntityId user = Create(0, 0, [new KnownAbilities([new(_abilities.Find(new("ward"))!)]), new Brain([new UseAbilities()]) { Period = 1000 }]);
        (EntityId friend, EntityId shooter) = (Create(3), CreateEnemy(18));
        if (helper == "group")
        {
            Join([user, friend]);
        }
        else if (helper == "guard")
        {
            _world.Attach(new Attach(friend, new Guarded(5)) { Source = user });
        }
        Run(0.5f);
        _used.Clear();
        _world.Create(new NewEntity { Projectile = new Projectile(new(8, 1, 0), new(-10, 0, 0), seconds: 5) { Shooter = shooter, Target = friend } });
        Run(0.2f);

        Assert.HasCount(times, _used);
    }

    [TestMethod]
    [DataRow(""" "source": "maker", """, 1)]
    [DataRow("", 0)]
    public void AShotOfAFriendIsAnsweredIfItIsTheDeedOfAnEnemy(string source, int times)
    {
        _moreFiles.Add(("entities/arrow.json", """[{ "id": "arrow", "projectile": { "speed": 10, "seconds": 5, "radius": 0.2 } }]"""));
        Start(
            """ "id": "ward", "targets": "self", "cooldown": { "seconds": 60 }, "ai": { "if": "user.seconds_to_shot < 1" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """,
            $$""" "id": "zap", {{source}} "targets": "anybody", "range": { "most": 15 }, "do": [{ "shoot": { "what": "arrow" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "target" }] """,
            """ "id": "curse", "targets": "anybody", "range": { "most": 15 }, "do": [{ "attach": { "rule": "abilities:known", "abilities": ["zap"] }, "to": "target" }] """);
        EntityId user = Create(0, 0, [new KnownAbilities([new(_abilities.Find(new("ward"))!)]), new Brain([new UseAbilities()]) { Period = 1000 }]);
        (EntityId friend, EntityId enemy) = (Create(5), CreateEnemy(8));
        Run(0.1f);
        Assert.IsNull(_abilities.Use(_world, enemy, _abilities.Find(new("curse"))!, new(friend), isOnce: true));
        Run(0.5f);

        Assert.IsNull(_abilities.Use(_world, friend, _abilities.Find(new("zap"))!, new(user), isOnce: true));
        Run(0.4f);
        Assert.HasCount(times, _used.Where(static one => one.Ability == "ward"));
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.AI.Decisions;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

/// <summary>Healers who help whoever is near and no enemy.</summary>
public sealed partial class AbilityChoiceTests
{
    private const string Raise = """
        "id": "raise", "targets": ["friend", "dead"], "range": { "most": 8 }, "cooldown": { "seconds": 60 }, "ai": { "if": "user.life_share > 0" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }]
        """;

    private static readonly UseAbilities HelpsAll = new() { Friends = AbilityFriends.InSight, Within = 10 };

    private readonly HashSet<EntityId> _neutral = [];
    private readonly WallAt _wallAt = new();

    [TestMethod]
    [DataRow(5, true, DisplayName = "in sight")]
    [DataRow(-5, true, DisplayName = "behind the healer")]
    [DataRow(12, false, DisplayName = "too far away")]
    [DataRow(5, false, "group", DisplayName = "only the group counts")]
    [DataRow(5, false, "wall", DisplayName = "behind a wall")]
    [DataRow(5, false, "hostile", DisplayName = "hostile")]
    [DataRow(5, false, "neutral", DisplayName = "whom the targets leave out")]
    public void AHealerHelpsWhoeverOfAnotherGroupItSees(float at, bool helps, string why = "")
    {
        Start(Heal);
        OpenWithWall(why == "wall" ? 2 : null);
        EntityId healer = Create(0, 0, MakeRules(why == "group" ? HelpsAll with { Friends = AbilityFriends.Group } : HelpsAll, "heal"));
        EntityId wounded = Create(at);
        Join([healer, Create(-1)]);
        Join([wounded, Create(at, 2, [])]);
        if (why == "hostile")
        {
            _enemies.Add(wounded);
        }
        else if (why == "neutral")
        {
            _neutral.Add(wounded);
        }
        _world.Request(_life.Harm, new Harm(wounded, 50));
        Run(2);

        Assert.AreEqual(helps, _used.Count > 0);
        Assert.IsTrue(_used.TrueForAll(use => use.Target.Who == wounded));
    }

    [TestMethod]
    public void OfThoseWhoNeedItAsMuchTheirOwnComesFirstAndWhoeverIsHiddenByAWallIsPassedOver()
    {
        Start(Heal);
        OpenWithWall(6);
        EntityId healer = Create(0, 0, MakeRules(HelpsAll, "heal"));
        EntityId own = Create(5);
        Join([healer, own]);
        EntityId near = Create(2);
        EntityId hidden = Create(7);
        _world.Request(_life.Harm, new Harm(own, 50));
        _world.Request(_life.Harm, new Harm(near, 50));
        _world.Request(_life.Harm, new Harm(hidden, 80));
        Run(0.6f);
        Assert.AreEqual(own, _used[0].Target.Who);

        _world.Request(_life.Harm, new Harm(near, 10));
        _used.Clear();
        Run(2);
        Assert.AreEqual(near, _used[^1].Target.Who);
        Assert.DoesNotContain(use => use.Target.Who == hidden, _used);
    }

    [TestMethod]
    public void WhoeverFellNearIsRaisedWhateverTheirGroup()
    {
        Start(Raise);
        Create(0, 0, [.. MakeRules(HelpsAll, "raise")[..^1], ReadBrain("""{ "choice": "ai:abilities", "friends": "inSight", "within": 10 }""")]);
        Create(2);
        EntityId fallen = Create(4);
        _world.Request(_life.Kill, new Kill(fallen));
        Run(1);

        Assert.AreEqual(fallen, Assert.ContainsSingle(_used).Target.Who);
    }

    [TestMethod]
    public void HealersOfTwoGroupsDoNotBothHelpTheSameOne()
    {
        Start(Heal.Replace("\"marks\"", "\"windUp\": 1, \"marks\"", StringComparison.Ordinal).Replace("\"ai\": {", "\"ai\": { \"apart\": 0,", StringComparison.Ordinal));
        EntityId[] healers = [Create(0, 0, MakeRules(HelpsAll, "heal")), Create(8, 0, MakeRules(HelpsAll, "heal"))];
        Join([healers[0], Create(-1)]);
        EntityId wounded = Create(4);
        _world.Request(_life.Harm, new Harm(wounded, 50));
        int started = 0;
        _world.Events.Listen<AbilityStarted>(_ => started++);
        Run(0.9f);

        Assert.AreEqual(1, started);
    }

    [TestMethod]
    [DataRow("\"friends\": \"inSight\"", "'friends' with 'inSight' needs a 'within'")]
    [DataRow("\"marks\": [\"heels\"]", "No ability has the mark 'heels'")]
    public void AWrongChoiceOfAbilitiesIsAProblem(string member, string message)
    {
        _moreFiles.Add(("entities/healers.json", $$"""[{ "id": "healer", "rules": { "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities", {{member}} }] } } }]"""));
        AssertFailedException problem = Assert.ThrowsExactly<AssertFailedException>(() => Start(Heal));
        Assert.Contains(message, problem.Message);
    }

    private Brain ReadBrain(string choice) => _reader.Read<Brain>(JsonDocument.Parse($$"""{ "choices": [{{choice}}] }""").RootElement, "brain");

    private void OpenWithWall(float? x)
    {
        _wallAt.X = x;
        Open(new World(_schema, ticksPerSecond: 20, seed: 1, navigator: new DotRecastNavigator(Floor), physics: new WorldPhysics(_wallAt)));
    }

    // Hides everything on its other side.
    private sealed class WallAt : ISolidGround
    {
        public float? X { get; set; }

        public bool IsClear(Vector3 start, Vector3 target) => X is not { } x || (start.X < x) == (target.X < x);

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground)
        {
            ground = default;
            return false;
        }

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            hit = default;
            return false;
        }
    }
}

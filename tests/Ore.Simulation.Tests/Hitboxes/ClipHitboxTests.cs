// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Hitboxes;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Hitboxes;

[TestClass]
public sealed class ClipHitboxTests
{
    private const string Necks = """
        [{ "id": "neck", "clips": {
           "duck": { "seconds": 3, "boxes": [{ "size": [1, 1.8, 1] }, { "at": 0.5, "size": [1, 0.6, 1] }, { "at": 1, "size": [1, 1.8, 1] }] },
           "lunge": { "seconds": 1, "boxes": [{ "size": [1, 1, 2], "offset": { "ahead": 4 } }] },
           "roar": { "seconds": 1 } } }]
        """;

    private const string Kinds = """
        [{ "id": "neck", "body": { "radius": 0.4, "height": 1.8 }, "hitbox": { "size": [1, 1.8, 1] }, "clipHitboxes": "neck" },
         { "id": "large", "inherits": "neck", "clipHitboxes": { "scale": 2 } },
         { "id": "round", "inherits": "neck", "boundingRadius": 3 }]
        """;

    private RuleSchema _schema = null!;
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private readonly List<string> _told = [];
    private ClipMoment? _always;
    private bool _isUnsure;

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed class Warnings(List<string> found) : ILogger<World>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                found.Add(formatter(state, exception));
            }
        }
    }

    private sealed record AsksAsIfHurt : RuleParameters;

    private sealed class AsksAsIfHurtRule(Life life, List<string> told) : Rule<AsksAsIfHurt>, IReactTo<Attached>
    {
        private readonly Life _life = life;
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Attached happened)
        {
            EntityId who = rule.Owner;
            AsIf hurt = new() { Amounts = [new(who, _life, 1)] };
            _told.Add(rule.World.AsIf(hurt, world => HeightOf(world, who)));
            _told.Add(HeightOf(rule.World, who));
            _told.Add(rule.World.AsIf(hurt, world => HeightOf(world, who)));
        }

        private static string HeightOf(WorldView world, EntityId who) => world.TryGetHitbox(who, out Hitbox hitbox) ? $"{hitbox.Size!.Value.Y:0.0}" : "none";
    }

    private sealed record HarmsAndSearches : RuleParameters;

    // Harms its owner, searches at the height of their head and at that of their feet, and reads their life.
    private sealed class HarmsAndSearchesRule(Life life, List<string> told) : Rule<HarmsAndSearches>, IReactTo<Attached>
    {
        private readonly Life _life = life;
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.Request(_life.Harm, new Harm(rule.Owner, 10));
            _told.Add($"head {CountAt(rule.World, new(0, 1.4f, 0))}, feet {CountAt(rule.World, new(0, 0.3f, 0))}");
            try
            {
                _told.Add($"life {rule.World.Get(rule.Owner, _life)}");
            }
            catch (InvalidOperationException)
            {
                _told.Add("refused");
            }
        }
    }

    [TestInitialize]
    public void Build() => Assert.IsTrue(TryBuild(Necks, Kinds, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));

    private bool TryBuild(string hitboxes, string kinds, out IReadOnlyList<ContentProblem> problems)
    {
        GameSetup setup = new(new MemoryContentFiles { ["hitboxes/all.json"] = hitboxes, ["entities/all.json"] = kinds });
        _life = setup.Rules.AddLife(new Hundred());
        setup.Rules.AddMovement(new MovementOptions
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
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        setup.Rules.AddProjectiles(new ProjectileOptions());
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        setup.AddOrderCommands(setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }));
        setup.Rules.AddRule("harms", 1, new HarmsAndSearchesRule(_life, _told));
        setup.Rules.AddRule("asks", 1, new AsksAsIfHurtRule(_life, _told));
        setup.AddClipHitboxes(FindClip);
        return setup.TryBuild(out _schema!, out problems);
    }

    // Reads the life first, as a reader of what a body does would. Whoever is hurt ducks.
    private ClipMoment? FindClip(WorldView world, EntityId who, IClipLengths lengths)
    {
        double life = world.Get(who, _life);
        Assert.IsGreaterThan(0, life);
        return life < 50 ? new ClipMoment("duck", 1.5f, 1, Repeats: false)
            : _isUnsure ? throw new InvalidOperationException("The game does not know.")
            : _always is not null ? _always
            : world.TryGetClip(who, out CurrentClip clip) && lengths.GetSeconds(clip.Name) is { } seconds ? new ClipMoment(clip.Name, clip.Elapsed / clip.Seconds * seconds, 1, Repeats: false)
            : null;
    }

    [TestMethod]
    [DataRow(2, true)]
    [DataRow(10, false)]
    [DataRow(18, true)]
    public void AShotAndAnAreaPassOverSomebodyWhoDucksAndReachThemBeforeAndAfterAlsoOverASave(int steps, bool isStruck)
    {
        World world = Create("neck", out EntityId neck);
        world.Attach(neck, new Animate("duck", 2));
        Run(world, steps);
        world = Load(world);
        Assert.IsTrue(world.View.TryGetClip(neck, out CurrentClip clip));
        Assert.IsTrue(world.View.TryGetHitbox(neck, out Hitbox hitbox));
        Assert.AreEqual(1.8f - (1.2f * (1 - MathF.Abs(clip.Elapsed - 1))), hitbox.Size!.Value.Y, 1e-3f);
        Assert.IsTrue(world.View.TryGetAim(neck, out TargetShape aim));
        Assert.AreEqual(hitbox.Size.Value.Y / 2, aim.Middle.Y, 1e-3f);
        Assert.AreEqual(isStruck ? 1 : 0, CountAt(world.View, new(0, 1.4f, 0)));

        EntityId arrow = world.Create(new NewEntity { Projectile = new Projectile(new(-5, 1.35f, 0), new(100, 0, 0), seconds: 5) });
        world.Step();

        Assert.AreEqual(isStruck, !world.View.Exists(arrow));
    }

    // The one box of the clip is ahead of them, by the scale, and the ball is around its middle. They are found there although nobody has moved them in the index.
    [TestMethod]
    [DataRow("neck", 0f, 4.8f)]
    [DataRow("neck", MathF.PI / 2, 4.8f)]
    [DataRow("large", MathF.PI, 9.6f)]
    [DataRow("round", 0f, 6.8f)]
    public void WhoeverLungesIsFoundWhereTheirClipTakesThemAndALookBeforeChangesNothing(string kind, float facing, float ahead)
    {
        World world = Create(kind, out EntityId neck, facing);
        world.Step();
        Vector3 there = new(MathF.Sin(facing) * ahead, 0.5f, MathF.Cos(facing) * ahead);
        Assert.AreEqual(0, CountAt(world.View, there));

        world.Attach(neck, new Animate("lunge", 1));
        world.Land();

        Assert.AreEqual(1, CountAt(world.View, there));
        Assert.IsGreaterThan(ahead, world.View.GetReachOf(neck));
    }

    [TestMethod]
    [DataRow(false, "head 0, feet 1")]
    [DataRow(true, "head 1, feet 1")]
    public void ARuleFindsWhomItHasAskedToHarmByTheBoxOfTheMomentAndStillMayNotReadTheirLife(bool isUnsure, string found)
    {
        World world = Create("neck", out EntityId neck);
        _always = new ClipMoment("duck", 1.5f, 1, Repeats: false);
        _isUnsure = isUnsure;

        world.Attach(neck, new HarmsAndSearches());
        world.Step();

        Assert.AreSequenceEqual([found, "refused"], _told);
        _isUnsure = false;
        Assert.AreEqual(90, world.View.Get(neck, _life));
    }

    [TestMethod]
    public void WhatIsAskedAsIfHasABoxOfItsOwn()
    {
        World world = Create("neck", out EntityId neck);

        world.Attach(neck, new AsksAsIfHurt());
        world.Step();

        Assert.AreSequenceEqual(["0.6", "1.8", "0.6"], _told);
    }

    [TestMethod]
    public void TheBoxOfTheKindHoldsInAClipWithoutBoxesAndForTheDeadAndAMissingClipIsLoggedOnce()
    {
        List<string> warnings = [];
        World world = new(_schema, ticksPerSecond: 10, seed: 1, new Warnings(warnings));
        EntityId neck = world.Create(_entities.Make(new DefinitionId("neck"), new NavigationPlace(Vector3.Zero)));
        world.Step();
        foreach (string clip in (string[])["roar", "swim", "swim"])
        {
            _always = new ClipMoment(clip, 0.5f, 1, Repeats: false);
            Assert.AreEqual(1.8f, HeightOf());
        }
        Assert.Contains("'swim'", Assert.ContainsSingle(warnings));

        _always = new ClipMoment("duck", 1.5f, 1, Repeats: false);
        Assert.AreEqual(0.6f, HeightOf(), 1e-3f);
        world.Request(_life.Kill, new Kill(neck));
        world.Step();
        Assert.AreEqual(1.8f, HeightOf());

        float HeightOf() => world.View.TryGetHitbox(neck, out Hitbox hitbox) ? hitbox.Size!.Value.Y : 0;
    }

    [TestMethod]
    [DataRow(""" "seconds": 0 """, "", "more than 0 seconds")]
    [DataRow(""" "seconds": 1, "boxes": [{ "at": 1.5, "size": [1, 1, 1] }] """, "", "later than the one before")]
    [DataRow(""" "seconds": 1, "boxes": [{ "at": 0.5, "size": [1, 1, 1] }, { "at": 0.5, "size": [1, 1, 1] }] """, "", "later than the one before")]
    [DataRow(""" "seconds": 1, "boxes": [{ "size": [1, 0, 1] }] """, "", "Each side")]
    [DataRow(""" "seconds": 1 """, """, "clipHitboxes": "neck" """, "need a 'hitbox' with a 'size'")]
    [DataRow(""" "seconds": 1 """, """, "hitbox": { "size": [1, 1, 1] }, "clipHitboxes": { "what": "neck", "scale": 0 } """, "above 0")]
    public void WhatCannotBeIsFoundAtLoad(string clip, string kind, string message)
    {
        Assert.IsFalse(TryBuild(
            $$"""[{ "id": "neck", "clips": { "duck": { {{clip}} } } }]""",
            $$"""[{ "id": "neck", "body": { "radius": 0.4, "height": 1.8 }{{kind}} }]""",
            out IReadOnlyList<ContentProblem> problems));

        Assert.Contains(message, Assert.ContainsSingle(problems).Message);
    }

    private World Create(string kind, out EntityId neck, float facing = 0)
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        neck = world.Create(_entities.Make(new DefinitionId(kind), new NavigationPlace(Vector3.Zero), facing));
        world.Land();
        return world;
    }

    private World Load(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return World.Load(_schema, json.ToArray());
    }

    private static void Run(World world, int steps)
    {
        for (; steps > 0; steps--)
        {
            world.Step();
        }
    }

    private static int CountAt(WorldView world, Vector3 point)
    {
        List<EntityId> found = [];
        world.FindTargets(point, 0.05f, found);
        return found.Count;
    }
}

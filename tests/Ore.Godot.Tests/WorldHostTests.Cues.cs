// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Physics.Shapes;
using Ore.Presentation.Cues;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Godot.Tests;

public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public void TheHostTellsWhatAppearsMovesAndGoesWithTheNodeStillInTheTree()
    {
        List<string> told = [];
        EntityId body = CreateAt(0);
        _host.BodyAppeared += (id, node) => told.Add($"appeared {id == body}");
        _host.BodyGone += (id, node) => told.Add($"went {id == body} {node.IsInsideTree()}");
        _host.Stepped += world => told.Add("stepped");
        Show(_world);

        Tick();
        _world.PutBodies([new(body, At(5))]);
        Tick();
        _world.Remove(body);
        Tick();

        Assert.AreEqual("appeared True", told[0]);
        Assert.AreEqual("went True True", told[^2]);
        Assert.AreEqual("stepped", told[^1]);
    }

    [GodotTestMethod]
    public void WhatLastsBeginsWhenItHoldsOfBodiesShownAndEndsWithThemOrWithTheWorld()
    {
        List<string> told = [];
        Holding holding = new();
        EntityId body = CreateAt(0);
        using CuePlayer player = new(_host, new Cues([new CueDefinition { Id = new DefinitionId("glow"), While = "held", Effect = new CueChannel("glow") }]), [holding], effects: new Writing(told));
        Show(_world);
        holding.Who = body;

        Tick();
        Tick();
        _world.Remove(body);
        Tick();
        _host.Show(new World(_schema, StepsPerSecond, seed: 2), _ => new Node3D());

        Assert.AreSequenceEqual(["begin glow True", "finish glow"], told);
    }

    [GodotTestMethod]
    public async Task WhatLastsBeginsAnewOnTheNodeOfSomebodyWhoWasAwayDuringAFastForward()
    {
        List<string> told = [];
        EntityId body = CreateAt(0);
        using CuePlayer player = new(_host, Glow, [new Holding { Who = body }], effects: new Writing(told));
        Show(_world);
        _host.SetPhysicsProcess(false);
        Tick();
        long began = _world.Tick;
        _host.FastForward(
            world =>
            {
                if (world.Tick == began + 1)
                {
                    world.Leave(body);
                }
                if (world.Tick == began + 3)
                {
                    world.Return(body);
                }
                return world.Tick < began + 6 ? FastForwardPace.Fast : FastForwardPace.Stop;
            },
            TimeSpan.FromHours(1));
        Tick();
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        Tick();

        Assert.AreSequenceEqual(["begin glow True", "finish glow", "begin glow True"], told);
    }

    [GodotTestMethod]
    public void WhatAPartOrASourceThrowsKeepsNothingElseFromBeingShownAndIsWrittenOnce()
    {
        List<string> told = [];
        EntityId body = CreateAt(0);
        Holding holding = new() { Who = body, Throws = CreateAt(3) };
        using CuePlayer player = new(_host, Glow, [holding], sounds: new Failing(), effects: new Writing(told), kindOf: (_, _) => throw new InvalidOperationException("Expected in this test."));
        Show(_world);
        Tick();
        Tick();
        Assert.HasCount(2, TestHost.Exceptions.TakeAll());

        _world = Load();
        holding.Who = default;
        Show(_world);
        _world.Request(_life.Kill, new Kill(body));
        Tick();
        TestHost.Exceptions.TakeAll();

        Assert.AreSequenceEqual(["begin glow True", "finish glow", "play smoke 0"], told);
    }

    [GodotTestMethod]
    public void TheCuePlayerFollowsEachWorldThatTheHostShowsBeforeItsBodiesAppear()
    {
        List<string> told = [];
        using CuePlayer player = new(_host, new Cues([]), []);
        CueEvents? before = null;
        player.Attached += (world, events) =>
        {
            told.Add(world == _world ? "attached first" : "attached other");
            before ??= events;
        };
        _host.BodyAppeared += (_, _) => told.Add("appeared");
        CreateAt(0);

        Show(_world);
        Tick();
        World other = new(_schema, StepsPerSecond, seed: 2);
        other.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = At(0), States = [_life.WithFull()] });
        other.Step();
        _host.Show(other, _ => new Node3D());

        Assert.AreSequenceEqual(["attached first", "appeared", "attached other", "appeared"], told);
        Assert.AreNotSame(before, player.Events);
    }

    [GodotTestMethod]
    public void AHandlerThatFreesOrKeepsTheNodeOfAGoneBodyLeavesTheRemovalWhole()
    {
        EntityId kept = CreateAt(0), freed = CreateAt(1);
        Node3D? taken = null;
        _host.BodyGone += (id, node) =>
        {
            if (id == kept)
            {
                node.GetParent().RemoveChild(node);
                _tree.Root.AddChild(taken = node);
            }
            else
            {
                node.Free();
            }
        };
        Show(_world);
        Tick();

        _world.Remove(kept);
        _world.Remove(freed);
        Tick();

        Assert.IsTrue(GodotObject.IsInstanceValid(taken));
        Assert.IsFalse(taken!.IsQueuedForDeletion());
        Assert.AreSame(_tree.Root, taken.GetParent());
        taken.Free();
    }

    [GodotTestMethod]
    public void ABodyWhoseNodeTheGameFreedItselfIsNotFoundAsShown()
    {
        EntityId body = CreateAt(0);
        Show(_world);
        Tick();
        Assert.IsTrue(_host.TryGetNode(body, out Node3D? node));
        node.Free();
        List<EntityId> found = [];

        _host.FindShown(found);

        Assert.AreEqual(0, found.Count);
    }

    [GodotTestMethod]
    public void ShowingAWorldFromAHandlerOfAGoneBodyIsRefusedAndTheHostGoesOnWithItsWorld()
    {
        InvalidOperationException? refused = null;
        EntityId body = CreateAt(0);
        _host.BodyGone += (_, _) =>
        {
            try
            {
                _host.Show(new World(_schema, StepsPerSecond, seed: 2), _ => new Node3D());
            }
            catch (InvalidOperationException error)
            {
                refused = error;
            }
        };
        Show(_world);
        Tick();

        _world.Remove(body);
        Tick();

        Assert.IsNotNull(refused);
        Assert.AreSame(_world, _host.World);
    }

    [GodotTestMethod]
    public void AHandlerThatThrowsKeepsNothingFromTheOthers()
    {
        List<string> told = [];
        CreateAt(0);
        _host.BodyAppeared += (_, _) => throw new InvalidOperationException("Expected in this test.");
        _host.BodyAppeared += (_, _) => told.Add("appeared");
        _host.Stepped += _ => throw new InvalidOperationException("Expected in this test.");
        _host.Stepped += _ => told.Add("stepped");

        Show(_world);
        Tick();

        Assert.HasCount(2, TestHost.Exceptions.TakeAll());
        Assert.AreSequenceEqual(["appeared", "stepped"], told);
    }

    [GodotTestMethod]
    public void OnceAHandlerOfAStepShowsAnotherWorldTheOthersAreNotToldOfTheOldOne()
    {
        World other = new(_schema, StepsPerSecond, seed: 2);
        List<World> told = [];
        _host.Stepped += world =>
        {
            if (world == _world)
            {
                Show(other);
            }
        };
        _host.Stepped += told.Add;
        Show(_world);

        Tick();
        Assert.IsEmpty(told);

        Tick();
        Assert.AreSame(other, Assert.ContainsSingle(told));
    }

    [GodotTestMethod]
    public void AMomentOfABodyWithoutANodeHasItsPlace()
    {
        List<string> told = [];
        using CuePlayer player = new(_host, new Cues([new CueDefinition { Id = new DefinitionId("death"), On = "died", Effect = new CueChannel("smoke") }]), [], effects: new Writing(told));
        EntityId body = CreateAt(3);
        _host.Show(_world, _ => null);
        _tree.Root.AddChild(_host);
        Tick();

        _world.Request(_life.Kill, new Kill(body));
        Tick();

        Assert.AreEqual("play smoke 3", Assert.ContainsSingle(told));
    }

    [GodotTestMethod]
    public void ACueOfAPlaceIsShownWithoutANodeAndLeavesAtOnceWhenItIsTooFarAway()
    {
        List<string> told = [];
        GameSetup setup = new(new MemoryContentFiles());
        setup.AddPlacedCues();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        World world = new(schema!, StepsPerSecond, seed: 1);
        world.Create(new NewEntity
        {
            Body = new CylinderShape(0.4f, 1.8f),
            Place = At(3),
            Rules = [new PlacedCue { What = "torch", Within = 10, Values = new Dictionary<string, JsonElement> { ["height"] = JsonSerializer.SerializeToElement(2) } }],
        });
        System.Numerics.Vector3 middle = default;
        CueDefinition torch = new() { Id = new DefinitionId("torch"), While = "placed:torch", Effect = new CueChannel("flames", Ends: CueEnd.Fades) };
        using CuePlayer player = new(_host, new Cues([torch]), [], effects: new Writing(told), findMiddle: _ => middle);
        _host.Show(world, _ => null);
        _tree.Root.AddChild(_host);
        Tick();

        middle = new(50, 0, 0);
        for (int step = 0; step < StepsPerSecond; step++)
        {
            Tick();
        }

        Assert.AreSequenceEqual(["begin flames False 2 at 3", "finish flames"], told);
    }

    private static Cues Glow => new([
        new CueDefinition { Id = new DefinitionId("glow"), While = "held", Sound = new CueChannel("hum"), Effect = new CueChannel("glow") },
        new CueDefinition { Id = new DefinitionId("death"), On = "died", Sound = new CueChannel("sigh"), Effect = new CueChannel("smoke") }]);

    private sealed class Failing : ICuePart
    {
        public void Play(in CueTarget target, CueChannel channel) => throw new InvalidOperationException("Expected in this test.");

        public void Begin(in CueTarget target, DefinitionId cue, CueChannel channel) => throw new InvalidOperationException("Expected in this test.");

        public void Finish(EntityId who, DefinitionId cue, CueChannel channel) => throw new InvalidOperationException("Expected in this test.");
    }

    private sealed class Holding : ICueSource
    {
        public EntityId Who { get; set; }

        public EntityId Throws { get; set; }

        public void Collect(WorldView view, EntityId who, List<string> names)
        {
            if (who == Throws && Throws != default)
            {
                throw new InvalidOperationException("Expected in this test.");
            }
            if (who == Who)
            {
                names.Add("held");
            }
        }
    }

    private sealed class Writing(List<string> told) : ICuePart
    {
        public void Play(in CueTarget target, CueChannel channel) => told.Add($"play {channel.Name} {target.Place?.X}");

        public void Begin(in CueTarget target, DefinitionId cue, CueChannel channel) =>
            told.Add($"begin {channel.Name} {target.Node is not null}{(target.Values is { } values ? $" {values["height"]} at {target.Place?.X}" : "")}");

        public void Finish(EntityId who, DefinitionId cue, CueChannel channel) =>
            told.Add($"finish {channel.Name}{(channel.Ends == CueEnd.Fades ? " fades" : "")}");
    }
}

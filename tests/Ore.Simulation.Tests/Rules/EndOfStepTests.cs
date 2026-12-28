// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Rules;

/// <summary>What a change in a group leads to at the end of a step is done in that step, and ends.</summary>
[TestClass]
public sealed class EndOfStepTests
{
    private sealed record Listens : RuleParameters;

    private sealed class ListensRule(List<string> told) : Rule<Listens>, IReactTo<EnteredVolume>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in EnteredVolume happened) => _told.Add("entered");
    }

    private sealed record Door : RuleParameters;

    private sealed class DoorRule(Func<Blocking> getBlocking) : Rule<Door>, IBlock
    {
        private readonly Func<Blocking> _getBlocking = getBlocking;

        public Blocking GetBlocking(RuleAnswer rule) => _getBlocking();
    }

    private sealed record Leads(string Does) : RuleParameters;

    private sealed class LeadsRule(EndOfStepTests test) : Rule<Leads>, IReactTo<LeaderChanged>, IReactInRole<EnteredVolume, AsMember>
    {
        private readonly EndOfStepTests _test = test;

        public void React(RuleContext rule, in LeaderChanged happened)
        {
            switch (Parameters(rule).Does)
            {
                case "wake":
                    rule.Return(_test._sleeper);
                    _test._isOpen = true;
                    break;
                case "swap":
                    Swap(rule);
                    break;
                case "switch":
                    rule.ChangeVolume(new ChangeVolume(_test._volume) { IsOff = true });
                    rule.ChangeVolume(new ChangeVolume(_test._volume) { IsOff = false });
                    break;
            }
        }

        public void ReactInRole(RuleContext rule, in EnteredVolume happened, AsMember role)
        {
            if (Parameters(rule).Does == "switch")
            {
                Swap(rule);
            }
        }

        private void Swap(RuleContext rule) =>
            rule.SetLeader(new SetLeader(rule.Owner, rule.World.GetLeader(rule.Owner) == _test._one ? _test._other : _test._one));
    }

    private sealed record Decides : RuleParameters;

    private sealed class DecidesRule : Rule<Decides>, IRunEachStep
    {
        public StepPhase Phase => StepPhase.Decisions;

        public void Run(RuleContext rule)
        {
            rule.Attach(rule.Owner, new Listens(), Lasts.ByItself);
            rule.End();
        }
    }

    private readonly List<string> _told = [];
    private readonly RuleSchema _schema;
    private readonly EntityId _group;
    private readonly EntityId _one;
    private readonly EntityId _other;
    private readonly EntityId _sleeper;
    private readonly EntityId _volume;
    private World _world;
    private bool _isOpen;
    private bool _wasSeenOpen;
    private bool _isUnsure;

    public EndOfStepTests()
    {
        RuleSchemaBuilder rules = new();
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
            BlockingOf = (_, _) => _isUnsure ? throw new InvalidOperationException("The game does not know.") : BodyBlocking.KeepsPlace,
        });
        rules.AddVolumes(new VolumeOptions());
        rules.AddGroups(new GroupOptions());
        rules.AddRule("listens", 1, new ListensRule(_told));
        rules.AddRule("door", 1, new DoorRule(() => (_wasSeenOpen = _isOpen) ? Blocking.None : Blocking.Shots));
        rules.AddRule("leads", 1, new LeadsRule(this));
        rules.AddRule("decides", 1, new DecidesRule());
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1);
        _group = _world.Create(new NewEntity { IsGroup = true });
        _one = _world.Create(new NewEntity { Rules = [new Member(_group)] });
        _other = _world.Create(new NewEntity { Rules = [new Member(_group)] });
        _sleeper = _world.Create(new NewEntity
        {
            Body = new CylinderShape(0.3f, 1.8f),
            Place = new NavigationPlace(Vector3.Zero),
            Rules = [new Listens(), new Member(_group)],
        });
        _world.Leave(_sleeper, staysInVolumes: true);
        _world.Step();
        _volume = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(3), Vector3.Zero), Rules = [new Door()] });
        _world.Step();
        _world.Step();
        Assert.IsTrue(_world.Store.Has(_sleeper, _schema.EnteredAsleep));
    }

    [TestMethod]
    public void WhatANewLeaderLeadsToIsDoneBeforeASave()
    {
        ChangeLeader("wake");
        _world.Land();
        Assert.IsTrue(_wasSeenOpen);

        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray());
        _world.Step();

        Assert.AreSequenceEqual(["entered"], _told);
    }

    [TestMethod]
    public void TwoWhoBothWantToLeadStopNobodyElse()
    {
        _world.Attach(_one, new Decides());
        ChangeLeader("swap");
        _world.Step();

        AssertStopped();
        List<EntityId> rules = [];
        _world.View.FindRules(_one, rules);
        Assert.IsTrue(rules.Exists(rule => _world.View.GetParameters(rule) is Listens));
        _world.Step();
        Assert.IsEmpty(_world.Errors);
    }

    [TestMethod]
    public void ACircleOfALeaderAndAVolumeThatSleepsEnds()
    {
        _world.Leave(_volume, staysInVolumes: true);
        _world.Step();
        ChangeLeader("switch");
        _world.Land();

        AssertStopped();
    }

    [TestMethod]
    public void ABodyOfWhichTheGameCannotSayHowItIsInTheWayStopsNoStep()
    {
        _world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(new(9, 0, 0)), Rules = [new Door()] });
        _world.Step();
        _isUnsure = true;
        _world.Step();

        Assert.IsNotEmpty(_world.Errors);
        _isUnsure = false;
        _world.Step();
        Assert.IsEmpty(_world.Errors);
    }

    private void ChangeLeader(string does)
    {
        _world.Attach(_group, new Leads(does));
        _world.SetLeader(new SetLeader(_group, _other));
    }

    private void AssertStopped() => Assert.Contains($"for {_world.LongestChain} rounds", Assert.ContainsSingle(_world.Errors).Exception.Message);
}

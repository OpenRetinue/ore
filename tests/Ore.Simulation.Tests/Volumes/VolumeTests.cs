// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using CsCheck;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Volumes;

[TestClass]
public sealed class VolumeTests
{
    private sealed record Teller(string Name) : RuleParameters
    {
        // What it does to whom once somebody enters: to them, or to every volume.
        public string Does { get; init; } = "";
    }

    private sealed class TellerRule(List<string> told, Func<Life> life, List<EntityId> volumes)
        : Rule<Teller>, IReactTo<EnteredVolume>, IReactTo<LeftVolume>
    {
        private readonly List<string> _told = told;
        private readonly Func<Life> _life = life;
        private readonly List<EntityId> _volumes = volumes;

        public void React(RuleContext rule, in EnteredVolume happened)
        {
            _told.Add($"{Parameters(rule).Name}: in {_volumes.IndexOf(happened.Volume)}");
            switch (Parameters(rule).Does)
            {
                case "kill":
                    rule.Request(_life().Kill, new Kill(happened.Who));
                    break;
                case "put":
                    rule.PutBodies([new(happened.Who, At(0, 50))]);
                    break;
                case "remove":
                    foreach (EntityId volume in _volumes)
                    {
                        rule.Remove(volume);
                    }
                    break;
                case "shrink":
                    foreach (EntityId volume in _volumes)
                    {
                        rule.ChangeVolume(new ChangeVolume(volume) { Shape = VolumeShape.Sphere(0.2f) });
                    }
                    break;
                case "sleep":
                    foreach (EntityId volume in _volumes)
                    {
                        rule.Leave(volume, staysInVolumes: true);
                    }
                    break;
                case "switch":
                    foreach (EntityId volume in _volumes)
                    {
                        rule.ChangeVolume(new ChangeVolume(volume) { IsOff = true });
                        rule.ChangeVolume(new ChangeVolume(volume) { IsOff = false });
                    }
                    break;
            }
        }

        public void React(RuleContext rule, in LeftVolume happened)
        {
            List<EntityId> inside = [];
            rule.World.FindVolumesOf(happened.Who, inside);
            _told.Add($"{Parameters(rule).Name}: out {_volumes.IndexOf(happened.Volume)} {happened.Reason}, in {inside.Count} more");
        }
    }

    // Blesses whoever enters for as long as they are inside.
    private sealed record Font : RuleParameters;

    private sealed class FontRule : Rule<Font>, IReactTo<EnteredVolume>
    {
        public void React(RuleContext rule, in EnteredVolume happened) =>
            rule.Attach(new Attach(happened.Who, new Blessing()) { WhileInside = happened.Volume }, out _);
    }

    private sealed record Blessing : RuleParameters;

    private sealed class BlessingRule(List<string> told) : Rule<Blessing>, IReactTo<Ended>, IReactTo<Attached>, IReactTo<LeftVolume>
    {
        private readonly List<string> _told = told;

        protected internal override StackId? GetStack(Blessing parameters) => new StackId("blessing");

        protected internal override double? GetStrength(Blessing parameters) => 1;

        public void React(RuleContext rule, in Ended happened) => _told.Add($"blessing: {happened.Reason}");

        public void React(RuleContext rule, in Attached happened) => _told.Add("blessing: awake");

        public void React(RuleContext rule, in LeftVolume happened) => _told.Add("blessing: left");
    }

    // Gives its owner a volume to carry for as long as it is awake.
    private sealed record Aura(string Name) : RuleParameters;

    private sealed class AuraRule(List<EntityId> volumes) : Rule<Aura>, IReactTo<Attached>, IReactTo<Awoke>
    {
        private readonly List<EntityId> _volumes = volumes;

        public void React(RuleContext rule, in Attached happened) => Create(rule);

        public void React(RuleContext rule, in Awoke happened) => Create(rule);

        private void Create(RuleContext rule)
        {
            NewEntity aura = new()
            {
                Volume = new Volume(VolumeShape.Sphere(1), rule.Owner),
                Rules = [new Teller(Parameters(rule).Name)],
            };
            _volumes.Add(rule.Create(aura, Lasts.WhileAwake));
        }
    }

    private sealed record Watch : RuleParameters;

    private sealed class WatchRule(List<string> told, List<EntityId> volumes) : Rule<Watch>, IReactInRole<VolumeRemoved, AsPlace>
    {
        private readonly List<string> _told = told;
        private readonly List<EntityId> _volumes = volumes;

        public void ReactInRole(RuleContext rule, in VolumeRemoved happened, AsPlace role) => _told.Add($"{_volumes.IndexOf(happened.Volume)} is removed");
    }

    // Puts its owner somewhere after the bodies have moved in this step.
    private sealed record Late : RuleParameters;

    private sealed class LateRule : Rule<Late>, IRunEachStep
    {
        public StepPhase Phase => StepPhase.Hits;

        public void Run(RuleContext rule)
        {
            rule.PutBodies([new(rule.Owner, At(5, 0))]);
            rule.End();
        }
    }

    private sealed record Ground(string Name) : RuleParameters
    {
        public double Drag { get; init; }

        public double Life { get; init; }

        public bool IsHoly { get; init; }
    }

    private sealed class GroundRule(List<string> told)
        : Rule<Ground>, IContribute<Drag>, IContribute<FullLife>, IRefuse<Kill>, IReactInRole<Died, AsPlace>
    {
        private readonly List<string> _told = told;

        public void Contribute(RuleAnswer rule, in Drag question, Role role, Contributions to) =>
            to.Add(role is { IsPlace: true, IsTarget: false } ? Parameters(rule).Drag : double.NaN);

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions to) => to.Add(Parameters(rule).Life);

        public Refusal? Refuse(RuleAnswer rule, in Kill request, Role role) =>
            Parameters(rule).IsHoly ? new Refusal(Parameters(rule).Name) : null;

        public void ReactInRole(RuleContext rule, in Died happened, AsPlace role) => _told.Add($"{Parameters(rule).Name}: died here");
    }

    private readonly record struct Drag(EntityId Of);

    private sealed class DragValue : Value<Drag>
    {
        protected internal override void Describe(in Drag question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in Drag question, WorldView world) => 0;
    }

    // Adds a volume at 5, or to a carrier, or turns one on, after the bodies have moved in this step.
    private sealed record Later(EntityId Carrier, EntityId TurnsOn) : RuleParameters;

    private sealed class LaterRule(List<EntityId> volumes) : Rule<Later>, IRunEachStep
    {
        private readonly List<EntityId> _volumes = volumes;

        public StepPhase Phase => StepPhase.Hits;

        public void Run(RuleContext rule)
        {
            (EntityId carrier, EntityId turnsOn) = Parameters(rule);
            if (turnsOn != default)
            {
                rule.ChangeVolume(new ChangeVolume(turnsOn) { IsOff = false });
            }
            else
            {
                var shape = VolumeShape.Sphere(1);
                Volume volume = carrier == default ? new Volume(shape, new Vector3(5, 0, 0)) : new Volume(shape, carrier);
                _volumes.Add(rule.Create(new NewEntity { Volume = volume, Rules = [new Teller("new")] }, Lasts.ByItself));
            }
            rule.End();
        }
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private static readonly CylinderShape Person = new(0.3f, 1.8f);

    private readonly List<string> _told = [];
    private readonly List<EntityId> _volumes = [];
    private readonly DragValue _drag = new();
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly StateKind<int> _ghost;
    private readonly LinkKind _heldBy;
    private World _world;

    public VolumeTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Hundred());
        _ghost = rules.States.AddState("ghost", 1, RuleForms.Default.Int32);
        _heldBy = rules.States.AddLink("held-by", TargetRemoval.RemoveSource);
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
        rules.AddVolumes(new VolumeOptions
        {
            Counts = (world, volume, who) => world.Has(volume, _ghost) ? world.Has(who, _ghost)
                : world.Has(who, _life) && _life.GetCondition(world, who) != LifeCondition.Dead,
        });
        rules.AddRule("teller", 1, new TellerRule(_told, () => _life!, _volumes));
        rules.AddRule("ground", 1, new GroundRule(_told));
        rules.AddRule("font", 1, new FontRule());
        rules.AddRule("late", 1, new LateRule());
        rules.AddRule("later", 1, new LaterRule(_volumes));
        rules.AddRule("aura", 1, new AuraRule(_volumes));
        rules.AddRule("blessing", 1, new BlessingRule(_told));
        rules.AddRule("watch", 1, new WatchRule(_told, _volumes));
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    public void BothHearOfWhoeverPassesWholeInOneStepInTheOrderOfTheWay()
    {
        AddVolume(6, "far");
        AddVolume(3, "near");
        EntityId one = CreateAt(0, new Teller("one"));
        _world.Step();
        // Ten metres in one step.
        _world.Attach(one, new Fling(MathF.PI / 2, 10, 0.1f));
        _world.Step();

        AssertTold(
            "one: in 1", "near: in 1", "one: out 1 Outside, in 0 more", "near: out 1 Outside, in 0 more",
            "one: in 0", "far: in 0", "one: out 0 Outside, in 0 more", "far: out 0 Outside, in 0 more");
        _world.Step();
        AssertTold();
    }

    [TestMethod]
    [DataRow("kill", "Died")]
    [DataRow("put", "Outside")]
    [DataRow("remove", "Removed")]
    [DataRow("switch", "TurnedOff")]
    public void RestOfAWayDoesNotCountOnceAReactionHasEndedIt(string does, string reason)
    {
        AddVolume(3, "first", does);
        AddVolume(6, "second");
        EntityId one = CreateAt(0);
        _world.Step();
        _world.Attach(one, new Fling(MathF.PI / 2, 10, 0.1f));
        _world.Step();

        AssertTold("first: in 0", $"first: out 0 {reason}, in 0 more");
    }

    [TestMethod]
    public void NobodyEntersAVolumeThatFellAsleepOnTheirWay()
    {
        AddVolume(3, "first", "sleep");
        AddVolume(6, "second");
        EntityId one = CreateAt(0, new Teller("one"));
        _world.Step();
        _world.Attach(one, new Fling(MathF.PI / 2, 10, 0.1f));
        _world.Step();

        AssertTold("one: in 0", "first: in 0", "one: out 0 Outside, in 0 more");
    }

    [TestMethod]
    [DataRow("create")]
    [DataRow("carry")]
    [DataRow("switch")]
    public void NobodyHasPassedAVolumeThatCameAfterTheyMoved(string how)
    {
        EntityId one = CreateAt(0);
        // Stands where the volume comes to be, or where its carrier has passed.
        CreateAt(5);
        EntityId turnsOn = default;
        if (how == "switch")
        {
            AddVolume(5, "new");
            turnsOn = _volumes[0];
            _world.ChangeVolume(new ChangeVolume(turnsOn) { IsOff = true });
        }
        _world.Step();
        _world.Attach(one, new Fling(MathF.PI / 2, 10, 0.1f));
        _world.Attach(_world.Entity, new Later(how == "carry" ? one : default, turnsOn));
        _world.Step();
        AssertTold("new: in 0");
    }

    [TestMethod]
    public void WhoeverComesInAfterAVolumeHasShrunkIsJudgedByItsNewShape()
    {
        AddVolume(3, "trap", "shrink");
        EntityId first = CreateAt(0);
        EntityId second = CreateAt(-0.5f);
        _world.Step();
        _world.Attach(first, new Fling(MathF.PI / 2, 3, 0.1f));
        _world.Attach(second, new Fling(MathF.PI / 2, 3, 0.1f));
        _world.Step();
        AssertTold("trap: in 0");
        _world.Step();
        AssertTold();
    }

    [TestMethod]
    public void WhoeverAShrunkVolumeNoLongerReachesLeavesInTheSameStepWithAndWithoutASave()
    {
        AddVolume(0.5f, "trap", "shrink");
        CreateAt(0);
        _world.Step();
        AssertTold("trap: in 0");
        string save = Save();
        _world.Step();
        AssertTold("trap: out 0 Outside, in 0 more");

        _world = World.Load(_schema, Encoding.UTF8.GetBytes(save));
        Assert.AreEqual(save, Save());
        AssertTold();
        _world.Step();
        AssertTold("trap: out 0 Outside, in 0 more");
    }

    [TestMethod]
    public void AJumpPassesOverWhatIsLowAndAPutCrossesNothing()
    {
        AddVolume(3, "low");
        EntityId jumper = CreateAt(0, new Teller("jumper"));
        EntityId other = CreateAt(0, new Teller("other"));
        _world.Step();
        _world.Attach(jumper, new Jump(At(6, 0), seconds: 1, height: 4));
        _world.PutBodies([new(other, At(6, 0))]);
        Run(12);
        AssertTold();

        _world.PutBodies([new(other, At(3, 0))]);
        _world.StepPaused();
        AssertTold();
        _world.Step();
        AssertTold("other: in 0", "low: in 0");
        _world.PutBodies([new(other, At(3.5f, 0))]);
        _world.Step();
        AssertTold();
        _world.PutBodies([new(other, At(9, 0))]);
        _world.StepPaused();
        AssertTold("other: out 0 Outside, in 0 more", "low: out 0 Outside, in 0 more");
    }

    [TestMethod]
    public void WhateverTakesSomebodyOrAVolumeAwayTellsTheLeavingAtOnce()
    {
        AddVolume(0, "a");
        AddVolume(0, "b");
        EntityId one = CreateAt(0);
        List<EntityId> inside = [];
        Enter();
        _world.View.FindInside(_volumes[1], inside);
        Assert.AreSequenceEqual([one], inside);

        _world.Request(_life.Kill, new Kill(one));
        AssertLeaves("a: out 0 Died, in 0 more", "b: out 1 Died, in 0 more");
        _world.Step();
        AssertTold();
        _world.Request(_life.Revive, new Revive(one, 50));
        Enter();

        _world.Leave(one);
        AssertLeaves("a: out 0 Away, in 0 more", "b: out 1 Away, in 0 more");
        _world.Return(one);
        Enter();

        _world.Leave(_volumes[0]);
        AssertLeaves("a: out 0 Away, in 1 more");
        _world.Return(_volumes[0]);
        _world.Step();
        AssertTold("a: in 0");

        _world.ChangeVolume(new ChangeVolume(_volumes[0]) { IsOff = true });
        AssertLeaves("a: out 0 TurnedOff, in 1 more");
        _world.ChangeVolume(new ChangeVolume(_volumes[0]) { IsOff = false, Shape = VolumeShape.Sphere(20) });
        _world.Step();
        AssertTold("a: in 0");

        _world.Remove(_volumes[0]);
        AssertLeaves("a: out 0 Removed, in 1 more");
        _world.Remove(one);
        AssertLeaves("b: out 1 Removed, in 0 more");

        void Enter()
        {
            _world.Step();
            AssertTold("a: in 0", "b: in 1");
        }

        void AssertLeaves(params string[] expected)
        {
            _world.Land();
            AssertTold(expected);
        }
    }

    [TestMethod]
    public void WhoSleepsStaysInVolumesAlsoOverASaveAndEntersOneMadeAroundThem()
    {
        AddVolume(0, "a");
        EntityId one = CreateAt(0);
        EntityId elsewhere = CreateAt(0);
        _world.Step();
        AssertTold("a: in 0", "a: in 0");
        _world.Leave(elsewhere);
        _world.Leave(one, staysInVolumes: true);
        _world.Land();
        AssertTold("a: out 0 Away, in 0 more");
        _world.Leave(_volumes[0], staysInVolumes: true);
        _world.Step();
        AddVolume(0, "b");
        _world.Land();

        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
        List<EntityId> inside = [];
        _world.View.FindInside(_volumes[0], inside);
        Assert.AreSequenceEqual([one], inside);
        _world.Step();
        AssertTold("b: in 1");

        _world.Return(one);
        _world.Step();
        _world.Return(_volumes[0]);
        _world.Step();
        AssertTold();
        _world.PutBodies([new(one, At(9, 0))]);
        _world.Step();
        AssertTold("a: out 0 Outside, in 0 more", "b: out 1 Outside, in 0 more");
    }

    [TestMethod]
    public void WhoeverHoversIsInsideNothingOnTheGroundAlsoWhileTheySleep()
    {
        AddVolume(0, "gas");
        AddVolume(0, "fire", isOnGround: true);
        EntityId one = CreateAt(0);
        _world.Step();
        AssertTold("gas: in 0", "fire: in 1");

        EntityId hover = _world.Attach(one, new Hover());
        _world.Step();
        AssertTold("fire: out 1 NotCounted, in 1 more");

        _world.Leave(one, staysInVolumes: true);
        _world.ChangeVolume(new ChangeVolume(_volumes[1]) { IsOff = true });
        _world.Step();
        _world.ChangeVolume(new ChangeVolume(_volumes[1]) { IsOff = false });
        _world.Step();
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
        _world.Step();
        _world.Return(one);
        _world.Step();
        AssertTold();

        _world.End(hover);
        _world.Step();
        AssertTold("fire: in 1");

        _world.Attach(one, new Lift { Height = 0.1f });
        _world.Step();
        AssertTold("fire: out 1 NotCounted, in 1 more");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoWakesInAVolumeThatSleepsStaysInItAlsoOverASave(bool isLoaded)
    {
        AddVolume(0, "a");
        EntityId one = CreateAt(0);
        _world.Step();
        _world.Leave(one, staysInVolumes: true);
        _world.Leave(_volumes[0], staysInVolumes: true);
        _world.Step();
        _world.Return(one);
        _world.Step();
        AssertTold("a: in 0");

        if (isLoaded)
        {
            _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
        }
        _world.Step();
        AssertTold();
        List<EntityId> inside = [];
        _world.View.FindInside(_volumes[0], inside);
        Assert.AreSequenceEqual([one], inside);
    }

    [TestMethod]
    public void RulesOfEveryVolumeAroundTheTargetAnswerAsThePlace()
    {
        AddVolume(0, new Ground("a") { Drag = 1 });
        AddVolume(0, new Ground("b") { Drag = 10 });
        AddVolume(5, new Ground("elsewhere") { Drag = 100, IsHoly = true });
        _world.Attach(_world.Entity, new Ground("world") { Drag = 1000 });
        EntityId one = CreateAt(0);
        _world.Step();
        Assert.AreEqual(1011, _world.View.Get(_drag, new Drag(one)));

        // They are asked before the world, the one that was created first before the others.
        EntityId holy = _world.Attach(_volumes[1], new Ground("holy b") { IsHoly = true });
        _world.Attach(_volumes[0], new Ground("holy a") { IsHoly = true });
        _world.Attach(_world.Entity, new Ground("holy world") { IsHoly = true });
        _world.Land();
        Assert.AreEqual("holy a", Refused());
        _world.Remove(_volumes[0]);
        Assert.AreEqual("holy b", Refused());
        _world.End(holy);
        Assert.AreEqual("holy world", Refused());

        string? Refused()
        {
            _world.Land();
            return _world.Check(_life.Kill, new Kill(one))?.Reason;
        }
    }

    [TestMethod]
    public void VolumeHearsOfADeathThatEndsTheStay()
    {
        AddVolume(0, new Ground("a"));
        EntityId one = CreateAt(0);
        _world.Step();
        _world.Request(_life.Kill, new Kill(one));
        _world.Land();
        AssertTold(": in 0", "a: died here", ": out 0 Died, in 0 more");
    }

    [TestMethod]
    public void FullLifeFromAVolumeOnlyLimitsWhatIsRead()
    {
        AddVolume(0, new Ground("a") { Life = -40 });
        EntityId one = CreateAt(0);
        _world.Step();
        Assert.AreEqual(60, _world.View.Get(one, _life));
        _world.PutBodies([new(one, At(5, 0))]);
        _world.Land();
        Assert.AreEqual(100, _world.View.Get(one, _life));
    }

    [TestMethod]
    public void RevisionOfThoseInsideRisesWithWhatTheVolumeContributes()
    {
        AddVolume(0, new Ground("a"));
        AddVolume(0, "contributes nothing");
        EntityId one = CreateAt(5);
        EntityId other = CreateAt(5);
        _world.Step();
        long last = _world.View.GetRevision(one), before = _world.View.GetRevision(other);
        AssertRises(() => _world.PutBodies([new(one, At(0, 0))]));
        EntityId rule = default;
        AssertRises(() => rule = _world.Attach(_volumes[0], new Ground("new")));
        AssertRises(() => _world.End(rule));
        AssertRises(() => _world.ChangeVolume(new ChangeVolume(_volumes[0]) { IsOff = true }));
        _world.PutBodies([new(one, At(5, 0))]);
        _world.Step();
        Assert.AreEqual(last, _world.View.GetRevision(one));
        Assert.AreEqual(before, _world.View.GetRevision(other));

        void AssertRises(Action ask)
        {
            ask();
            _world.Step();
            Assert.IsGreaterThan(last, _world.View.GetRevision(one));
            last = _world.View.GetRevision(one);
        }
    }

    [TestMethod]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    [DataRow(false, true, false)]
    [DataRow(false, true, true)]
    [DataRow(true, false, false)]
    [DataRow(false, false, false)]
    public void EachHearsOnceWhoEnteredAsSoonAsTheyAreAwakeThemselves(bool volumeSleeps, bool bodySleeps, bool isLoaded)
    {
        EntityId one = TurnOnWhereSomebodyIs(volumeSleeps, bodySleeps);
        Assert.HasCount(volumeSleeps ? 0 : 1, BlessingsOf(one));
        if (isLoaded)
        {
            _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
        }
        int entered = 0;
        _world.Events.Deliver();
        _world.Events.Listen<EnteredVolume>(_ => entered++);
        foreach (EntityId entity in new[] { one, _volumes[0] }.Where(_world.View.IsAway))
        {
            _world.Return(entity);
        }
        _world.Step();

        Assert.HasCount(1, BlessingsOf(one));
        Assert.AreSequenceEqual([": in 0", "one: in 0"], _told.Where(static told => told.EndsWith("in 0", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        _world.Events.Deliver();
        Assert.AreEqual(volumeSleeps && !bodySleeps ? 1 : 0, entered);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASleeperWhoIsPutElsewhereIsInsideThereAtOnce(bool volumeSleeps)
    {
        AddVolume(0, "a");
        AddVolume(9, "b");
        EntityId one = CreateAt(0);
        _world.Step();
        _world.Leave(one, staysInVolumes: true);
        if (volumeSleeps)
        {
            _world.Leave(_volumes[1], staysInVolumes: true);
        }
        _world.Step();

        _world.PutBodies([new(one, At(9, 0))]);
        _world.Step();

        List<EntityId> inside = [];
        _world.View.FindInside(_volumes[1], inside);
        Assert.AreSequenceEqual([one], inside);
        _world.View.FindInside(_volumes[0], inside);
        Assert.IsEmpty(inside);
    }

    [TestMethod]
    [DataRow("goes")]
    [DataRow("off")]
    public void NobodyHearsOfWhoeverHasLeftBeforeTheyWoke(string how)
    {
        EntityId one = TurnOnWhereSomebodyIs(volumeSleeps: true, bodySleeps: true);
        if (how == "goes")
        {
            _world.Leave(one);
        }
        else
        {
            _world.ChangeVolume(new ChangeVolume(_volumes[0]) { IsOff = true });
        }
        _world.Step();
        if (how == "off")
        {
            _world.Return(one);
        }
        _world.Return(_volumes[0]);
        _world.Step();

        Assert.IsEmpty(BlessingsOf(one));
        AssertTold();
    }

    private EntityId TurnOnWhereSomebodyIs(bool volumeSleeps, bool bodySleeps)
    {
        AddVolume(0, new Font());
        _world.ChangeVolume(new ChangeVolume(_volumes[0]) { IsOff = true });
        EntityId one = CreateAt(0, new Teller("one"));
        _world.Step();
        if (volumeSleeps)
        {
            _world.Leave(_volumes[0], staysInVolumes: true);
        }
        if (bodySleeps)
        {
            _world.Leave(one, staysInVolumes: true);
        }
        _world.Step();
        AssertTold();
        _world.ChangeVolume(new ChangeVolume(_volumes[0]) { IsOff = false });
        _world.Step();
        return one;
    }

    [TestMethod]
    [DataRow("walk", EndReason.BondEnded)]
    [DataRow("put", EndReason.BondEnded)]
    [DataRow("off", EndReason.BondEnded)]
    [DataRow("remove volume", EndReason.BondEnded)]
    [DataRow("die", EndReason.OwnerDied)]
    [DataRow("leave", EndReason.OwnerLeft)]
    public void WhatAVolumeGaveForTheStayEndsWithIt(string how, EndReason reason)
    {
        AddVolume(0, new Font());
        EntityId one = CreateAt(0);
        _world.Step();
        Assert.HasCount(1, BlessingsOf(one));
        _told.Clear();
        switch (how)
        {
            case "walk":
                _world.Attach(one, new Fling(0, 5, 0.1f));
                break;
            case "put":
                _world.PutBodies([new(one, At(5, 0))]);
                break;
            case "off":
                _world.ChangeVolume(new ChangeVolume(_volumes[0]) { IsOff = true });
                break;
            case "remove volume":
                _world.Remove(_volumes[0]);
                break;
            case "die":
                _world.Request(_life.Kill, new Kill(one));
                break;
            case "leave":
                _world.Leave(one);
                break;
        }
        _world.Step();
        Assert.IsEmpty(BlessingsOf(one));
        Assert.AreEqual($"blessing: {reason}", _told[0]);
        Assert.HasCount(2, _told);
    }

    [TestMethod]
    public void SameBlessingOfAnotherVolumeTakesOverAtOnce()
    {
        AddVolume(0, new Font());
        AddVolume(1.5f, new Font());
        EntityId one = CreateAt(0.75f);
        _world.Step();
        Assert.AreSequenceEqual([true, false], BlessingsOf(one).Select(_world.View.IsAwake));
        _told.Clear();
        _world.Attach(one, new Fling(MathF.PI / 2, 1, 0.1f));
        _world.Step();
        Assert.AreSequenceEqual([true], BlessingsOf(one).Select(_world.View.IsAwake));
        Assert.AreEqual(_volumes[1], _world.View.GetSource(BlessingsOf(one)[0]));
        Assert.Contains("blessing: awake", _told);
    }

    [TestMethod]
    public void NothingIsGivenForAStayToWhoeverIsNotInside()
    {
        AddVolume(0, "a");
        EntityId one = CreateAt(5);
        _world.Step();
        Attach attach = new(one, new Blessing()) { WhileInside = _volumes[0] };
        Assert.Contains("not inside", _world.Check(attach)!.Reason);
        _world.PutBodies([new(one, At(0, 0))]);
        _world.Step();
        Assert.IsNull(_world.Check(attach));
    }

    [TestMethod]
    public void AuraPassesThoseWhoStandInTheOrderOfTheWay()
    {
        EntityId one = CreateAt(0, new Aura("aura"));
        _world.Step();
        AssertTold("aura: in 0");
        AddVolume(6, "far");
        CreateAt(4, new Teller("second"));
        CreateAt(2, new Teller("first"));
        _world.Step();
        AssertTold();

        _world.Attach(one, new Fling(MathF.PI / 2, 10, 0.1f));
        _world.Step();
        Volume aura = _world.View.GetVolume(_volumes[0]);
        Assert.AreEqual(one, aura.Carrier);
        Assert.AreEqual(10, aura.Position.X, 0.001f);
        // Those who stand have gone no way. Each of them leaves before the one who was created later enters.
        AssertTold(
            "second: in 0", "aura: in 0", "second: out 0 Outside, in 0 more", "aura: out 0 Outside, in 0 more",
            "first: in 0", "aura: in 0", "first: out 0 Outside, in 0 more", "aura: out 0 Outside, in 0 more",
            "far: in 1", "far: out 1 Outside, in 1 more");
    }

    [TestMethod]
    public void AuraPassesWhoeverComesTheOtherWayAndNobodyWhoWasPutThereLater()
    {
        EntityId one = CreateAt(0, new Aura("aura"));
        EntityId other = CreateAt(5);
        EntityId late = CreateAt(50);
        _world.Step();
        _told.Clear();
        _world.Attach(one, new Fling(MathF.PI / 2, 10, 0.1f));
        _world.Attach(other, new Fling(-MathF.PI / 2, 10, 0.1f));
        _world.Attach(late, new Late());
        _world.Step();
        Assert.AreEqual(5, _world.View.GetPlace(late).Position.X);
        AssertTold("aura: in 0", "aura: out 0 Outside, in 0 more");
    }

    [TestMethod]
    public void TheWorldHearsOnceOfAVolumeThatIsRemovedWithItsCarrier()
    {
        _world.Attach(_world.Entity, new Watch());
        EntityId one = CreateAt(0);
        _volumes.Add(_world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(1), one) }));
        _world.Step();
        _world.Remove(one);
        _world.Land();
        AssertTold("0 is removed");
    }

    [TestMethod]
    public void AuraGoesWithItsCarrier()
    {
        EntityId one = CreateAt(0, new Aura("aura"));
        EntityId other = CreateAt(0.5f);
        _world.Step();
        AssertTold("aura: in 0", "aura: in 0");

        // Both are put somewhere together, so the other one stays inside.
        _world.PutBodies([new(one, At(20, 0)), new(other, At(20.5f, 0))]);
        _world.Step();
        AssertTold();
        _world.PutBodies([new(one, At(0, 0))]);
        _world.Land();
        AssertTold("aura: out 0 Outside, in 0 more");
        _world.PutBodies([new(other, At(0, 0))]);
        _world.Step();
        AssertTold("aura: in 0");

        _world.Leave(one);
        _world.Land();
        Assert.IsFalse(_world.Exists(_volumes[0]));
        AssertTold("aura: out 0 Away, in 0 more", "aura: out 0 Away, in 0 more");
        _world.Return(one);
        _world.Step();
        AssertTold("aura: in 1", "aura: in 1");

        _world.Request(_life.Kill, new Kill(one));
        _world.Land();
        AssertTold("aura: out 1 Died, in 0 more", "aura: out 1 Removed, in 0 more");
        Assert.IsFalse(_world.Exists(_volumes[1]));
        _world.Request(_life.Revive, new Revive(one, 50));
        _world.Step();
        AssertTold("aura: in 2", "aura: in 2");
        _world.Remove(one);
        _world.Land();
        AssertTold("aura: out 2 Removed, in 0 more", "aura: out 2 Removed, in 0 more");
    }

    [TestMethod]
    public void GameHearsOfACrossingOnce()
    {
        int entered = 0;
        _world.Events.Listen<EnteredVolume>(_ => entered++);
        AddVolume(0, "a");
        CreateAt(0);
        _world.Step();
        _world.Events.Deliver();
        Assert.AreEqual(1, entered);
    }

    [TestMethod]
    public void AllHaveLeftBeforeAnybodyEntersOrHearsOfIt()
    {
        EntityId holder = _world.Create(new NewEntity());
        _world.Land();
        AddVolume(0, "a", holder: holder);
        AddVolume(0, "b", holder: holder);
        CreateAt(0);
        _world.Step();
        _told.Clear();
        _world.Remove(holder);
        _world.Land();
        AssertTold("a: out 0 Removed, in 0 more", "b: out 1 Removed, in 0 more");

        AddVolume(0, "c");
        _world.Step();
        _told.Clear();
        _world.ChangeVolume(new ChangeVolume(_volumes[2]) { Shape = VolumeShape.Box(new Vector3(0, 0, 0)) });
        _world.PutBodies([new(CreateAt(9), At(0.5f, 0))]);
        _world.Step();
        // The first is at the middle and stays. The second never was inside.
        AssertTold();
        AddVolume(0.5f, "d");
        _world.Step();
        AssertTold("d: in 3", "d: in 3");
        AddVolume(0, "e");
        _world.ChangeVolume(new ChangeVolume(_volumes[3]) { Shape = VolumeShape.Sphere(0.1f) });
        _world.Step();
        AssertTold("d: out 3 Outside, in 1 more", "e: in 4", "e: in 4");
    }

    [TestMethod]
    public void VolumesAreFoundWithNobodyInside()
    {
        AddVolume(5, "far");
        AddVolume(0, "near");
        AddVolume(1, "away");
        _world.ChangeVolume(new ChangeVolume(_volumes[0]) { IsOff = true });
        _world.Leave(_volumes[2]);
        _world.Land();
        List<EntityId> found = [];
        _world.View.FindVolumes(Vector3.Zero, 4.1f, found);
        Assert.AreSequenceEqual([_volumes[1], _volumes[0]], found);
        _world.View.FindVolumes(Vector3.Zero, 3.9f, found);
        Assert.AreSequenceEqual([_volumes[1]], found);
    }

    [TestMethod]
    public void WithoutAFunctionTheLivingCount()
    {
        RuleSchemaBuilder rules = new();
        Life life = rules.AddLife(new Hundred());
        rules.AddVolumes(new VolumeOptions());
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId volume = world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(5), Vector3.Zero) });
        EntityId living = CreateWith(life.WithFull());
        CreateWith(life.WithFull(), life.WithCondition(LifeCondition.Dead));
        CreateWith();
        world.Step();
        List<EntityId> inside = [];
        world.View.FindInside(volume, inside);
        Assert.AreSequenceEqual([living], inside);

        EntityId CreateWith(params StateValue[] states) =>
            world.Create(new NewEntity { Body = Person, Place = At(0, 0), States = states });
    }

    [TestMethod]
    public void BoxIsTurnedLikeABody()
    {
        // Long to where somebody looks who faces along x.
        _volumes.Add(_world.Create(new NewEntity
        {
            Volume = new Volume(VolumeShape.Box(new Vector3(1, 2, 8), facing: MathF.PI / 2), Vector3.Zero),
        }));
        EntityId along = CreateAt(3);
        EntityId beside = _world.Create(new NewEntity { Body = Person, Place = At(0, 3), States = [_life.WithFull()] });
        _world.Step();
        List<EntityId> inside = [];
        _world.View.FindInside(_volumes[0], inside);
        Assert.AreSequenceEqual([along], inside);
        _world.View.FindVolumesOf(beside, inside);
        Assert.IsEmpty(inside);
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void WhoIsInsideIsWhatAPlainCalculationSays()
    {
        int crossings = 0;
        int passes = 0;
        Gen.UInt.Array[24000].Sample(
            numbers =>
            {
                (int made, int passed) = PlayAndCompare(new Draws(numbers));
                Interlocked.Add(ref crossings, made);
                Interlocked.Add(ref passes, passed);
            },
            iter: 6,
            threads: 1,
            print: static _ => "draws");

        Assert.IsGreaterThan(200, Volatile.Read(ref crossings));
        Assert.IsGreaterThan(5, Volatile.Read(ref passes));
    }

    // A case that the random check has found: a way of three metres that nears the top of a strip by four millimetres and cuts its edge.
    [TestMethod]
    public void AWayAlmostAlongALongBoxGoesThroughIt()
    {
        VolumeShape strip = VolumeShape.Box(new Vector3(5.99399948f, 0.006f, 0.00600035721f), facing: 0.00601499062f);
        Vector3 start = new(0.0152341472f, 0.0046776277f, 0.0272392184f);
        Vector3 end = new(3.55258298f, 0.00101165916f, 0.0120099951f);
        Assert.IsTrue(strip.SweepPoint(new(0.0120007144f, 0.00100011902f, 0.0339608341f), start, end - start, out SweepHit hit));
        Assert.IsGreaterThan(hit.EnterFraction, hit.ExitFraction);
    }

    private (int Crossings, int Passes) PlayAndCompare(Draws random)
    {
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _volumes.Clear();
        List<EntityId> bodies = [];
        HashSet<(EntityId Volume, EntityId Who)> inside = [];
        HashSet<(EntityId Volume, EntityId Who)> entered = [];
        int crossings = 0, passes = 0;
        // Whoever are fewer, the bodies or the volumes, look for the others.
        int mostBodies = random.Next(2) == 0 ? 5 : 16;
        Listen();
        for (int step = 0; step < 400; step++)
        {
            bodies.RemoveAll(body => !_world.Exists(body));
            _volumes.RemoveAll(volume => !_world.Exists(volume));
            for (int count = random.Next(8); count >= 0; count--)
            {
                Ask();
            }
            Dictionary<EntityId, Vector3> before = [];
            entered.Clear();
            if (random.Next(4) == 0)
            {
                _world.StepPaused();
                _world.Events.Deliver();
                // Nothing is pending in a save, so sleepers are in a volume that came or was turned on asleep at once.
                Assert.IsTrue(entered.All(one => _world.View.IsAway(one.Volume) && _world.View.IsAway(one.Who)));
                AssertState(isAfterPhase: false);
            }
            HashSet<(EntityId Volume, EntityId Who)> insideBefore = [.. inside];
            _world.Step();
            foreach (BodyChange change in _world.BodyChanges)
            {
                before[change.Body] = change.PlaceBefore.Position;
            }
            _world.Events.Deliver();
            AssertState(isAfterPhase: true);
            AssertPasses(before, insideBefore);
            if (step % 25 == 0)
            {
                // The first save still has what ended in the last step.
                _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
                string saved = Save();
                _world = World.Load(_schema, Encoding.UTF8.GetBytes(saved));
                _world.ThrowsOnRuleError = true;
                Assert.AreEqual(saved, Save());
                Listen();
                AssertState(isAfterPhase: true);
            }
        }
        return (crossings, passes);

        void Listen()
        {
            _world.Events.Listen<EnteredVolume>(happened =>
            {
                crossings++;
                entered.Add((happened.Event.Volume, happened.Event.Who));
                Assert.IsTrue(inside.Add((happened.Event.Volume, happened.Event.Who)), "Somebody entered twice.");
            });
            _world.Events.Listen<LeftVolume>(happened =>
                Assert.IsTrue(inside.Remove((happened.Event.Volume, happened.Event.Who)), "Somebody left who was not inside."));
        }

        void Ask()
        {
            EntityId some = One(bodies);
            EntityId volume = One(_volumes);
            switch (some == default ? 0 : random.Next(volume == default ? 4 : 15))
            {
                case 0 or 1 when bodies.Count < mostBodies:
                    bodies.Add(_world.Create(new NewEntity
                    {
                        Body = Person,
                        Place = new NavigationPlace(Somewhere()),
                        States = random.Next(3) == 0 ? [_life.WithFull(), _ghost.WithValue(1)] : [_life.WithFull()],
                    }));
                    break;
                case 2 or 3 when _volumes.Count < 12:
                    bool isCarried = random.Next(3) == 0;
                    StateValue[] life = !isCarried && random.Next(3) == 0 ? [_life.WithFull()] : [];
                    _volumes.Add(_world.Create(new NewEntity
                    {
                        Volume = (isCarried ? new Volume(SomeShape(), some) : new Volume(SomeShape(), Somewhere()))
                            with
                        { IsOff = random.Next(5) == 0, IsByBody = random.Next(3) == 0 },
                        States = random.Next(4) == 0 ? [_ghost.WithValue(1), .. life] : life,
                        Rules = [new Font()],
                    }));
                    break;
                case 4 or 5 or 6:
                    _world.Attach(some, new Fling(random.NextSingle() * 6, random.NextSingle() * 15, 0.1f + (random.NextSingle() / 2)));
                    break;
                case 7:
                    _world.Attach(some, new Jump(new NavigationPlace(Somewhere()), random.NextSingle() + 0.1f, random.NextSingle() * 4));
                    break;
                case 8:
                    _world.PutBodies([new(some, new NavigationPlace(Somewhere()))]);
                    break;
                case 9:
                    _world.Leave(random.Next(2) == 0 ? some : volume, staysInVolumes: random.Next(2) == 0);
                    break;
                case 10:
                    foreach (EntityId entity in bodies.Concat(_volumes).Where(_world.View.IsAway))
                    {
                        _world.Return(entity);
                    }
                    break;
                case 11:
                    _world.Request(_life.Kill, new Kill(some));
                    break;
                case 12:
                    foreach (EntityId dead in bodies.Where(who => _world.Exists(who) && _life.GetCondition(_world.View, who) == LifeCondition.Dead))
                    {
                        _world.Request(_life.Revive, new Revive(dead, 50));
                    }
                    break;
                case 13:
                    _world.ChangeVolume(new ChangeVolume(volume)
                    {
                        IsOff = random.Next(2) == 0,
                        Shape = random.Next(2) == 0 ? SomeShape() : null,
                    });
                    break;
                case 14 when random.Next(3) == 0:
                    _world.Remove(random.Next(2) == 0 ? some : volume);
                    break;
            }
        }

        EntityId One(List<EntityId> entities)
        {
            EntityId[] created = [.. entities.Where(_world.Exists)];
            return created.Length > 0 ? created[random.Next(created.Length)] : default;
        }

        Vector3 Somewhere() => new(random.NextSingle() * 12, random.NextSingle(), random.NextSingle() * 12);

        VolumeShape SomeShape() => random.Next(3) switch
        {
            0 => VolumeShape.Sphere(random.NextSingle() * 4),
            1 => VolumeShape.Cylinder(random.NextSingle() * 4, random.NextSingle() * 3),
            _ => VolumeShape.Box(new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * 6, random.NextSingle() * 6),
        };

        void AssertState(bool isAfterPhase)
        {
            List<EntityId> found = [];
            foreach (EntityId volume in _volumes.Where(_world.Exists))
            {
                _world.View.FindInside(volume, found);
                Assert.AreSequenceEqual(inside.Where(pair => pair.Volume == volume).Select(pair => pair.Who).OrderBy(who => who.Serial), found);
                Volume state = _world.View.GetVolume(volume);
                foreach (EntityId who in bodies.Where(_world.Exists))
                {
                    bool mayBe = !state.IsOff && !HasGoneElsewhere(volume) && !HasGoneElsewhere(who) && IsCounted(volume, who);
                    // While a volume sleeps it keeps who was inside, and one that is carried takes in nobody who sleeps.
                    bool isCompared = !_world.View.IsAway(volume) && (state.Carrier == default || !_world.View.IsAway(who) || found.Contains(who));
                    float outside = mayBe ? HowFarOutside(state, _world.View.GetPlace(who).Position) : 0;
                    if (!mayBe)
                    {
                        Assert.DoesNotContain(who, found);
                    }
                    else if (isAfterPhase && isCompared && Math.Abs(outside) > 0.001f)
                    {
                        Assert.AreEqual(outside < 0, found.Contains(who), $"{who} in {volume}");
                    }
                }
            }
            Assert.IsTrue(inside.All(pair => _world.Exists(pair.Volume) && _world.Exists(pair.Who)));
            foreach (EntityId who in bodies.Where(_world.Exists))
            {
                // A ghost that dies stays inside, but the blessing ends with its life.
                List<EntityId> blessers = [.. BlessingsOf(who).Select(_world.View.GetSource)];
                Assert.IsTrue(blessers.All(volume => inside.Contains((volume, who))));
                // A volume that sleeps hears of whoever entered once it wakes.
                Assert.IsTrue(inside.Where(pair => pair.Who == who && !_world.View.Has(pair.Volume, _ghost) && !_world.View.IsAway(pair.Volume)).All(pair => blessers.Contains(pair.Volume)));
            }
        }

        void AssertPasses(Dictionary<EntityId, Vector3> before, HashSet<(EntityId Volume, EntityId Who)> insideBefore)
        {
            foreach (EntityId volume in _volumes.Where(volume => _world.Exists(volume) && !_world.View.IsAway(volume)))
            {
                Volume state = _world.View.GetVolume(volume);
                Vector3 carried = before.TryGetValue(state.Carrier, out Vector3 carrier) ? state.Position - carrier : Vector3.Zero;
                foreach (EntityId who in bodies.Where(who => _world.Exists(who) && !_world.View.IsAway(who)))
                {
                    // Its way as seen from the volume.
                    Vector3 end = _world.View.GetPlace(who).Position;
                    Vector3 start = before.GetValueOrDefault(who, end) + carried;
                    if (!state.IsOff && IsCounted(volume, who) && HowFarOutside(state, start) > 0.001f && HowFarOutside(state, end) > 0.001f)
                    {
                        const int Parts = 400;
                        float deepest = start == end
                            ? HowFarOutside(state, start)
                            : Enumerable.Range(0, Parts + 1).Min(part => HowFarOutside(state, Vector3.Lerp(start, end, part / (float)Parts)));
                        // Between two points it can be deeper by half of what lies between them, so a long way can go through something narrow unseen.
                        float unseen = Vector3.Distance(start, end) / Parts / 2;
                        // Whoever was in a volume that has become smaller only leaves it.
                        if (deepest < -0.001f && !insideBefore.Contains((volume, who)))
                        {
                            passes++;
                            Assert.Contains((volume, who), entered);
                        }
                        else if (deepest - unseen > 0.001f)
                        {
                            Assert.DoesNotContain((volume, who), entered);
                        }
                    }
                }
            }
        }

        bool HasGoneElsewhere(EntityId entity) => _world.View.IsAway(entity) && !_world.Store.Has(entity, _schema.StaysInVolumes);

        bool IsCounted(EntityId volume, EntityId who) =>
            _world.View.Has(volume, _ghost) ? _world.View.Has(who, _ghost) : _life.GetCondition(_world.View, who) != LifeCondition.Dead;
    }

    [TestMethod]
    public void SaveWithSomethingForAStayThatIsNoneIsRefused()
    {
        AddVolume(0, new Font());
        CreateAt(0);
        _world.Step();
        string json = Save();
        int start = json.IndexOf("\"ore:inside\"", StringComparison.Ordinal);
        int lists = json.IndexOf("\"lists\":[", start, StringComparison.Ordinal) + 9;
        int end = lists;
        for (int depth = 0; depth > 0 || end == lists; end++)
        {
            depth += json[end] == '[' ? 1 : json[end] == ']' ? -1 : 0;
        }
        // Nobody is inside any more.
        json = json[..lists] + json[end..];
        Assert.Contains("was to last", Assert.ThrowsExactly<InvalidDataException>(() => World.Load(_schema, Encoding.UTF8.GetBytes(json))).Message);
    }

    [TestMethod]
    [DataRow("\"ore:volume\"", "\"Position\":[0,0,0]", "\"Position\":[1e39,0,0]")]
    [DataRow("\"ore:volume-off\"", "\"ore:volume-off\":{\"version\":1,\"entities\":[]", "\"ore:volume-off\":{\"version\":1,\"entities\":[VOLUME]")]
    [DataRow("\"ore:inside\"", null, null)]
    public void SaveWithAVolumeThatCannotBeIsRefused(string kind, string? part, string? broken)
    {
        AddVolume(0, "a");
        CreateAt(0);
        _world.Step();
        string json = Save();
        Assert.Contains(kind, json);
        if (part is null)
        {
            // Somebody is in another person instead of a volume.
            int start = json.IndexOf(kind, StringComparison.Ordinal);
            int end = json.IndexOf('}', start);
            string inside = json[start..end];
            string id = $"{_volumes[0].Value}";
            Assert.Contains(id, inside);
            json = json[..start] + inside.Replace(id, $"{_world.Entity.Value}") + json[end..];
        }
        else
        {
            Assert.Contains(part, json);
            json = json.Replace(part, broken!.Replace("VOLUME", $"{_volumes[0].Value}"));
        }
        Assert.ThrowsExactly<InvalidDataException>(() => World.Load(_schema, Encoding.UTF8.GetBytes(json)));
    }

    // Below 0 inside. Only whether it is far from 0 and on which side counts.
    private static float HowFarOutside(Volume volume, Vector3 point)
    {
        Vector3 from = point - volume.Position;
        Vector3 size = volume.Shape.Size;
        if (volume.IsByBody)
        {
            (float sine, float cosine) = MathF.SinCos(volume.Shape.Facing);
            float above = Math.Max(from.Y, -from.Y - Person.Height);
            float level = volume.Shape.Kind == VolumeShapeKind.Box
                ? new Vector2(Math.Max(0, Math.Abs((from.X * cosine) - (from.Z * sine)) - (size.X / 2)), Math.Max(0, Math.Abs((from.X * sine) + (from.Z * cosine)) - (size.Z / 2))).Length()
                : MathF.Sqrt((from.X * from.X) + (from.Z * from.Z));
            return volume.Shape.Kind == VolumeShapeKind.Sphere
                ? new Vector2(Math.Max(0, level - Person.Radius), Math.Max(0, above)).Length() - (size.X / 2)
                : Math.Max(level - Person.Radius - (volume.Shape.Kind == VolumeShapeKind.Cylinder ? size.X / 2 : 0), above - (size.Y / 2));
        }
        switch (volume.Shape.Kind)
        {
            case VolumeShapeKind.Sphere:
                return from.Length() - (size.X / 2);
            case VolumeShapeKind.Cylinder:
                return Math.Max(MathF.Sqrt((from.X * from.X) + (from.Z * from.Z)) - (size.X / 2), Math.Abs(from.Y) - (size.Y / 2));
            default:
                (float sin, float cos) = MathF.SinCos(volume.Shape.Facing);
                float along = (from.X * sin) + (from.Z * cos);
                float aside = (from.X * cos) - (from.Z * sin);
                return Math.Max(Math.Max(Math.Abs(aside) - (size.X / 2), Math.Abs(along) - (size.Z / 2)), Math.Abs(from.Y) - (size.Y / 2));
        }
    }

    private List<EntityId> BlessingsOf(EntityId who)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(who, rules);
        rules.RemoveAll(rule => _world.View.GetParameters(rule) is not Blessing);
        return rules;
    }

    private static NavigationPlace At(float x, float z) => new(new Vector3(x, 0, z));

    private void AddVolume(float x, string name, string does = "", EntityId holder = default, bool isOnGround = false) => _volumes.Add(_world.Create(new NewEntity
    {
        States = holder == default ? [] : [_heldBy.WithTarget(holder)],
        Volume = new Volume(VolumeShape.Cylinder(radius: 1, height: 2), new Vector3(x, 0, 0)) { IsOnGround = isOnGround },
        Rules = [new Teller(name) { Does = does }],
    }));

    private void AddVolume(float x, RuleParameters rule)
    {
        AddVolume(x, "");
        _world.Attach(_volumes[^1], rule);
    }

    private EntityId CreateAt(float x, params RuleParameters[] rules) =>
        _world.Create(new NewEntity { Body = Person, Place = At(x, 0), States = [_life.WithFull()], Rules = rules });

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
        }
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    private string Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        return Encoding.UTF8.GetString(snapshot.ToJson());
    }
}

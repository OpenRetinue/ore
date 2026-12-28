// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Triggers;

/// <summary>A trigger as a rule: it fires when somebody is in one of two volumes after the guard has died.</summary>
[TestClass]
public sealed partial class AmbushTests
{
    private const int TicksPerSecond = 10;

    private enum AmbushTimer
    {
        Cooldown,
    }

    private sealed record Ambush(EntityId Near, EntityId Far, EntityId Guard, bool NeedsDeath) : RuleParameters;

    private sealed class AmbushRule(List<long> fired)
        : Rule<Ambush, TriggerState>, IReactTo<Attached>, IReactTo<Awoke>, IReactToTimer<AmbushTimer>,
            IReactToWatched<EnteredVolume>, IReactToWatched<LeftVolume>, IReactToWatched<Died>
    {
        private const int SomebodyIsIn = 0;
        private const int GuardIsDead = 1;

        private static readonly TriggerSettings WithDeath = new() { Conditions = 2, HasCooldown = true };
        private static readonly TriggerSettings WithoutDeath = new() { Conditions = 1, HasCooldown = true };

        private readonly List<long> _fired = fired;

        public void React(RuleContext rule, in Attached happened)
        {
            (EntityId near, EntityId far, EntityId guard, _) = Parameters(rule);
            rule.Watch(near);
            rule.Watch(far);
            rule.Watch(guard);
            Look(rule, State(rule));
        }

        public void React(RuleContext rule, in Awoke happened) => Look(rule, State(rule));

        public void ReactToWatched(RuleContext rule, EntityId watched, in EnteredVolume happened) => Look(rule, State(rule));

        public void ReactToWatched(RuleContext rule, EntityId watched, in LeftVolume happened) => Look(rule, State(rule));

        public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened) =>
            Look(rule, State(rule).WithHappened(GuardIsDead));

        public void ReactToTimer(RuleContext rule, AmbushTimer timer, int times) => Look(rule, State(rule).AfterCooldown());

        private void Look(RuleContext rule, TriggerState state)
        {
            List<EntityId> inside = [];
            rule.World.FindInside(Parameters(rule).Near, inside);
            bool isSomebodyIn = inside.Count > 0;
            rule.World.FindInside(Parameters(rule).Far, inside);
            isSomebodyIn |= inside.Count > 0;
            if (state.WithHolding(SomebodyIsIn, isSomebodyIn)
                .TryFire(Parameters(rule).NeedsDeath ? WithDeath : WithoutDeath, out TriggerState next))
            {
                _fired.Add(rule.Tick);
                rule.StartTimer(AmbushTimer.Cooldown, 1);
            }
            SetState(rule, next);
        }
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    [JsonSerializable(typeof(TriggerState))]
    private sealed partial class TriggerForms : JsonSerializerContext;

    private readonly List<long> _fired = [];
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private World _world;

    public AmbushTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Hundred());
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
        rules.AddVolumes(new VolumeOptions());
        rules.AddRule("ambush", 1, new AmbushRule(_fired), TriggerForms.Default.TriggerState);
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, TicksPerSecond, seed: 1) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    public void TwoVolumesThatOverlapAreOnePlace()
    {
        EntityId one = CreateAt(0);
        Lay(needsDeath: false);
        Run(2);
        Assert.IsEmpty(_fired);

        // Through both, then back after the cooldown.
        Fling(one, MathF.PI / 2);
        Run(20);
        Assert.HasCount(1, _fired);
        Fling(one, -MathF.PI / 2);
        Run(20);
        Assert.HasCount(2, _fired);
    }

    [TestMethod]
    public void WhoeverStandsThereFromTheStartCounts()
    {
        // Only in the far one.
        CreateAt(6);
        Lay(needsDeath: false);
        Run(40);

        Assert.HasCount(1, _fired);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeathBeforeSomebodyComesIsNotForgottenAlsoInASave(bool isSaved)
    {
        EntityId one = CreateAt(0);
        EntityId guard = Lay(needsDeath: true);
        Run(2);
        _world.Request(_life.Kill, new Kill(guard));
        Run(20);
        Assert.IsEmpty(_fired);
        if (isSaved)
        {
            _world.Land();
            _world = Load();
        }

        Fling(one, MathF.PI / 2);
        Run(20);
        Assert.HasCount(1, _fired);
        Fling(one, -MathF.PI / 2);
        Run(20);
        Assert.HasCount(1, _fired);
    }

    private EntityId CreateAt(float x) => _world.Create(new NewEntity
    {
        Body = new CylinderShape(0.3f, 1.8f),
        Place = new NavigationPlace(new Vector3(x, 0, 0)),
        States = [_life.WithFull()],
    });

    private EntityId Lay(bool needsDeath)
    {
        EntityId guard = CreateAt(-50);
        _world.Create(new NewEntity { Rules = [new Ambush(AddVolume(4), AddVolume(5.5f), guard, needsDeath)] });
        return guard;
    }

    private EntityId AddVolume(float x) => _world.Create(new NewEntity
    {
        Volume = new Volume(VolumeShape.Cylinder(radius: 1, height: 4), new Vector3(x, 0, 0)),
    });

    private void Fling(EntityId who, float direction) => _world.Attach(who, new Fling(direction, 10, 0.5f));

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
        }
    }

    private World Load()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return World.Load(_schema, json.ToArray());
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Tests.Rules;

namespace Ore.Simulation.Tests.Combat;

[JsonSerializable(typeof(BlowNumbers))]
[JsonSerializable(typeof(HarmRange))]
internal sealed partial class BlowForms : JsonSerializerContext;

[TestClass]
public sealed class BlowTests
{
    private static readonly DefinitionId Steel = new("steel");
    private static readonly DefinitionId Fire = new("fire");
    private static readonly DefinitionId Dodge = new("dodge");
    private static readonly DefinitionId Block = new("block");

    private sealed class LifeValue : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 1000;
    }

    // What its owner does to the numbers of a blow, whatever part the owner has in it.
    private sealed record GearParameters : RuleParameters
    {
        /// <summary>The only kind of harm it is about, or null for any.</summary>
        public DefinitionId? Kind { get; init; }

        public double Least { get; init; }

        public double Most { get; init; }

        public double Share { get; init; }

        public double Chance { get; init; }

        public double Hits { get; init; }

        public double Critical { get; init; }

        public double Dodges { get; init; }

        public double Blocks { get; init; }

        public double LandingShare { get; init; }

        public double LandingHits { get; init; }

        public double LandingAdds { get; init; }

        public double Resists { get; init; }

        public bool OnlyBelowHalf { get; init; }

        [JsonConverter(typeof(HarmRangesJsonConverter))]
        public HarmList<HarmRange> Adds { get; init; }
    }

    private sealed class Gear(Func<Life> life) : Rule<GearParameters>, IAddHarm, IContribute<HarmBound<AtRelease>>,
        IContribute<HarmBound<AtLanding>>, IContribute<PartChance<AtRelease>>, IContribute<HitChance<AtRelease>>,
        IContribute<HitChance<AtLanding>>, IContribute<CriticalChance<AtRelease>>, IContribute<Resistance>,
        IContribute<AvoidanceChance>
    {
        private readonly Func<Life> _life = life;

        public void AddHarm(RuleAnswer rule, in HarmContext context, Role role, HarmAdditions additions)
        {
            Assert.AreEqual(default, context.Target);
            foreach (HarmRange part in Parameters(rule).Adds)
            {
                additions.Add(part);
            }
        }

        public void Contribute(RuleAnswer rule, in HarmBound<AtRelease> question, Role role, Contributions to)
        {
            Assert.AreEqual(default, question.Context.Target);
            if (IsAbout(rule, question.Kind))
            {
                to.Add(question.IsMost ? Parameters(rule).Most : Parameters(rule).Least);
                to.Scale(Parameters(rule).Share);
            }
        }

        public void Contribute(RuleAnswer rule, in HarmBound<AtLanding> question, Role role, Contributions to)
        {
            to.Add(Parameters(rule).LandingAdds);
            if (!Parameters(rule).OnlyBelowHalf || rule.World.Get(question.Context.Target, _life()) < 500)
            {
                to.Scale(Parameters(rule).LandingShare);
            }
        }

        public void Contribute(RuleAnswer rule, in PartChance<AtRelease> question, Role role, Contributions to) =>
            to.Add(IsAbout(rule, question.Kind) ? Parameters(rule).Chance : 0);

        public void Contribute(RuleAnswer rule, in HitChance<AtRelease> question, Role role, Contributions to) =>
            to.Add(Parameters(rule).Hits);

        public void Contribute(RuleAnswer rule, in HitChance<AtLanding> question, Role role, Contributions to) =>
            to.Add(Parameters(rule).LandingHits);

        public void Contribute(RuleAnswer rule, in CriticalChance<AtRelease> question, Role role, Contributions to) =>
            to.Add(Parameters(rule).Critical);

        public void Contribute(RuleAnswer rule, in AvoidanceChance question, Role role, Contributions to) =>
            to.Add(!role.IsTarget ? 0 : question.Kind == Dodge ? Parameters(rule).Dodges : Parameters(rule).Blocks);

        public void Contribute(RuleAnswer rule, in Resistance question, Role role, Contributions to) =>
            to.Add(role.IsTarget && IsAbout(rule, question.Kind) ? Parameters(rule).Resists : 0);

        private static bool IsAbout(RuleAnswer rule, DefinitionId kind) =>
            Parameters(rule).Kind is not { } only || only == kind;
    }

    private sealed record ShieldParameters(double Absorbs, DefinitionId? Kind = null, double? LeastLife = null) : RuleParameters;

    // Is used up by the first blow, unless it keeps life.
    private sealed class Shield(List<string> told) : Rule<ShieldParameters>, IReplace<HarmOutcome>,
        IReactTo<OutcomeReplaced<HarmOutcome>>
    {
        private readonly List<string> _told = told;

        public ReplaceStage Stage => ReplaceStage.Absorb;

        public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role)
        {
            if (!role.IsTarget)
            {
                return outcome;
            }
            if (Parameters(rule).LeastLife is { } least)
            {
                return outcome.KeepLife(least);
            }
            rule.EndIfApplied();
            return Parameters(rule).Kind is { } kind
                ? outcome.Absorb(kind, Parameters(rule).Absorbs)
                : outcome.Absorb(Parameters(rule).Absorbs);
        }

        public void React(RuleContext rule, in OutcomeReplaced<HarmOutcome> happened) => _told.Add("shielded");
    }

    private sealed record ProtectedParameters(EntityId By, double Share) : RuleParameters;

    // Somebody else takes a share of the harm.
    private sealed class Protected(Func<Life> life) : Rule<ProtectedParameters>, IReplace<HarmOutcome>,
        IReactTo<OutcomeReplaced<HarmOutcome>>
    {
        private readonly Func<Life> _life = life;

        public ReplaceStage Stage => ReplaceStage.Absorb;

        public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role) =>
            outcome.Absorb(outcome.Left * Parameters(rule).Share);

        public void React(RuleContext rule, in OutcomeReplaced<HarmOutcome> happened) => rule.Request(
            _life().Harm, new Harm(Parameters(rule).By, happened.After.Absorbed - happened.Before.Absorbed));
    }

    private sealed record AnswerParameters([property: JsonIgnore] Action<RuleContext, HarmOutcome> Act) : RuleParameters;

    // Does what the test says when its owner is attacked, or has attacked.
    private sealed class Answer : Rule<AnswerParameters>, IReactTo<Attacked>, IReactInRole<Attacked, AsSource>
    {
        public void React(RuleContext rule, in Attacked happened) => Parameters(rule).Act(rule, happened.Outcome);

        public void ReactInRole(RuleContext rule, in Attacked happened, AsSource role) =>
            Parameters(rule).Act(rule, happened.Outcome);
    }

    private sealed record LevelArmourParameters : RuleParameters;

    // Takes 1% off for each level of who shot the arrow.
    private sealed class LevelArmour(StateKind<int> level) : Rule<LevelArmourParameters>, IContribute<HarmBound<AtLanding>>
    {
        private readonly StateKind<int> _level = level;

        public void Contribute(RuleAnswer rule, in HarmBound<AtLanding> question, Role role, Contributions to) =>
            to.Scale(rule.World.TryGet(question.Context.Means, _level, out int level) ? -0.01 * level : 0);
    }

    private sealed record EarParameters(string Name) : RuleParameters;

    private sealed class Ear(List<string> told) : Rule<EarParameters>, IReactTo<Attacked>, IReactTo<Struck>, IReactTo<Harmed>,
        IReactTo<LifeChanged>, IReactInRole<Attacked, AsSource>, IReactInRole<Struck, AsSource>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Attacked happened) =>
            Hear(rule, $"attacked {happened.Outcome.Result.End} {happened.Outcome.BeforeResistance}");

        public void React(RuleContext rule, in Struck happened) => Hear(rule, "struck");

        public void React(RuleContext rule, in Harmed happened) => Hear(rule, "harmed");

        public void React(RuleContext rule, in LifeChanged happened) => Hear(rule, $"life {happened.After}");

        public void ReactInRole(RuleContext rule, in Attacked happened, AsSource role) => Hear(rule, "has attacked");

        public void ReactInRole(RuleContext rule, in Struck happened, AsSource role) => Hear(rule, "has struck");

        private void Hear(RuleContext rule, string what) => _told.Add($"{Parameters(rule).Name} {what}");
    }

    // Ends blows as the test says, and blocks a part of those that hit.
    private sealed class GameSteps(Func<BlowEnd?> end, Func<double> blocks)
        : BlowSteps([new AvoidanceStep { Kind = Dodge }, new AvoidanceStep { Kind = Block, End = BlowEnd.Blocked, Kept = 0.5 }])
    {
        private readonly Func<BlowEnd?> _end = end;
        private readonly Func<double> _blocks = blocks;

        protected internal override BlowResult DrawResult(in Strike strike, in BlowNumbers numbers, OperationRolls rolls) =>
            _end() is { } end ? new BlowResult(end) : base.DrawResult(strike, numbers, rolls);

        protected internal override HarmOutcome BlockPart(in Strike strike, in HarmOutcome outcome, OperationRolls rolls) =>
            outcome.Absorb(_blocks());
    }

    private readonly List<string> _told = [];
    private readonly StateKind<BlowNumbers> _numbers;
    private readonly StateKind<int> _level;
    private readonly Life _life;
    private readonly World _world;
    private readonly EntityId _source;
    private readonly EntityId _target;
    private BlowEnd? _end;
    private double _blocks;

    public BlowTests()
    {
        RuleSchemaBuilder rules = new();
        _numbers = rules.States.AddState("numbers", 1, BlowForms.Default.BlowNumbers);
        _level = rules.States.AddState("level", 1, WildForms.Default.Int32);
        _life = rules.AddLife(new LifeValue(), steps: new GameSteps(() => _end, () => _blocks));
        rules.AddRule("gear", 1, new Gear(() => _life));
        rules.AddRule("shield", 1, new Shield(_told));
        rules.AddRule("protected", 1, new Protected(() => _life));
        rules.AddRule("answer", 1, new Answer());
        rules.AddRule("level armour", 1, new LevelArmour(_level));
        rules.AddRule("ear", 1, new Ear(_told));
        rules.AddRule("last blow", 1, new LastBlow());
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        _source = CreateActor();
        _target = CreateActor();
        _world.StepPaused();
    }

    private EntityId CreateActor(params RuleParameters[] rules) =>
        _world.Create(new NewEntity { States = [_life.WithFull()], Rules = rules });

    private static HarmRange Part(DefinitionId kind, double amount, double chance = 1) => new(kind, amount, amount, chance);

    private static BlowNumbers Numbers(params HarmRange[] parts) => new([.. parts]);

    private EntityId Give(EntityId owner, RuleParameters parameters)
    {
        EntityId rule = _world.Attach(owner, parameters);
        _world.StepPaused();
        return rule;
    }

    private double LifeOf(EntityId actor) => _world.View.Get(actor, _life);

    // The life that a strike costs.
    private double Land(Strike strike)
    {
        double before = LifeOf(strike.Target);
        _world.Request(_life.Strike, strike);
        _world.StepPaused();
        Assert.IsEmpty(_world.Errors);
        return before - LifeOf(strike.Target);
    }

    private Strike Blow(params HarmRange[] parts) => new(_target, _source, Numbers(parts));

    [TestMethod]
    [DataRow(1, 1, "Dodged 100", 0)]
    [DataRow(0, 1, "Blocked 50", 50)]
    [DataRow(0, 0, "Hit 100", 100)]
    public void AvoidanceStepsAreTakenInOrderAndEndOrReduceTheBlow(double dodges, double blocks, string told, double harm)
    {
        Give(_target, new GearParameters { Dodges = dodges, Blocks = blocks });
        Give(_target, new EarParameters("target"));
        Assert.AreEqual(harm, Land(Blow(Part(Steel, 100))), 1e-9);
        Assert.Contains($"target attacked {told}", _told);
    }

    [TestMethod]
    [DataRow(true, 300)]
    [DataRow(false, 100)]
    public void ACriticalMultipliesByItsFactorUnlessTheBlowCannotBeCritical(bool canBeCritical, double harm)
    {
        Give(_source, new GearParameters { Critical = 1 });
        BlowNumbers numbers = Numbers(Part(Steel, 100)) with { CriticalFactor = 3, CanBeCritical = canBeCritical };
        Assert.AreEqual(harm, Land(new Strike(_target, _source, numbers)), 1e-9);
    }

    [TestMethod]
    public void EachPartIsResistedAndAbsorbedByItself()
    {
        Give(_target, new GearParameters { Kind = Steel, Resists = 0.5 });
        Give(_target, new GearParameters { Kind = Fire, Resists = 0.2 });
        Assert.AreEqual(50 + 32, Land(Blow(Part(Steel, 100), Part(Fire, 40))), 1e-9);

        Give(_target, new ShieldParameters(1000, Fire));
        Assert.AreEqual(50, Land(Blow(Part(Steel, 100), Part(Fire, 40))), 1e-9);

        // 41 of 82 is half of each part, and then a shield against fire finds 16 of it.
        Give(_target, new ShieldParameters(41));
        Give(_target, new ShieldParameters(1000, Fire));
        Assert.AreEqual(25, Land(Blow(Part(Steel, 100), Part(Fire, 40))), 1e-9);

        Give(_target, new ShieldParameters(1000));
        Assert.AreEqual(0, Land(Blow(Part(Steel, 1.1), Part(Fire, 2.3), Part(default, 0.7))));
    }

    [TestMethod]
    public void ShieldAgainstOneKindMeetsAllItsPartsTogether()
    {
        // Parts with a chance stay apart, also when a bonus makes them certain.
        Give(_source, new GearParameters { Chance = 1 });
        Give(_target, new ShieldParameters(20, Fire));
        Assert.AreEqual(25, Land(Blow(Part(Fire, 10, chance: 0.5), Part(Fire, 30, chance: 0.5), Part(Steel, 5))), 1e-9);
    }

    [TestMethod]
    public void NothingHarmsWhoeverIsInvulnerableAndTheyCanStrike()
    {
        List<HarmRefused> refused = [];
        _world.Events.Listen<HarmRefused>(told => refused.Add(told.Event));
        Give(_target, new Invulnerable());
        _world.Request(_life.Harm, new Harm(_target, 5) { Source = _source });
        _world.Request(_life.Kill, new Kill(_target));
        Assert.AreEqual(0, Land(Blow(Part(Steel, 5))));
        Assert.AreEqual(1000, LifeOf(_target));
        _world.Events.Deliver();
        HarmRefused told = Assert.ContainsSingle(refused);
        Assert.AreEqual((_target, _source, "ore:invulnerable"), (told.Context.Target, told.Context.Source, told.Why.Kind.Value));
        Assert.AreEqual(5, Land(new Strike(_source, _target, Numbers(Part(Steel, 5)))), 1e-9);
    }

    private sealed record LastBlowParameters : RuleParameters;

    // Ends with the blow that it allows, so it adds nothing to that one.
    private sealed class LastBlow : Rule<LastBlowParameters>, IRefuse<Strike>, IAddHarm
    {
        public Refusal? Refuse(RuleAnswer rule, in Strike request, Role role)
        {
            rule.EndIfApplied();
            return null;
        }

        public void AddHarm(RuleAnswer rule, in HarmContext context, Role role, HarmAdditions additions) =>
            additions.Add(Part(Fire, 100));
    }

    [TestMethod]
    public void UsedUpRuleAddsNoPart()
    {
        EntityId rule = Give(_source, new LastBlowParameters());
        Assert.AreEqual(5, Land(Blow(Part(Steel, 5))));
        Assert.IsFalse(_world.View.Exists(rule));
    }

    [TestMethod]
    public void HarmByARuleBeginsAtTheLanding()
    {
        Give(_source, new GearParameters { Share = 1, LandingShare = 1, Adds = [Part(Fire, 500)] });
        Give(_target, new GearParameters { LandingShare = -0.5, Kind = Fire, Resists = 1 });
        Give(_target, new EarParameters("target"));
        _world.Request(_life.Harm, new Harm(_target, [Part(Steel, 20), Part(Fire, 40)]) { Source = _source });
        _world.StepPaused();
        Assert.AreSequenceEqual(["target harmed", "target life 990"], _told);

        // With the bonuses of its source, asked for by itself.
        BlowNumbers dealt = _life.Release(_world.View, _source, default, Numbers(Part(Steel, 20)));
        _world.Request(_life.Harm, new Harm(_target, dealt.Parts));
        _world.StepPaused();
        Assert.AreEqual(970, LifeOf(_target));
    }

    [TestMethod]
    public void SwordAndArrowDoTheSame()
    {
        BlowNumbers numbers = Numbers(Part(Steel, 100));
        EntityId sword = _world.Create(new NewEntity());
        EntityId arrow = _world.Create(new NewEntity());

        // A bonus for everything, and one against whoever is hit. For the arrow that is a rule of its own.
        Give(_source, new GearParameters { Share = 0.2, LandingShare = 0.2 });
        Give(arrow, new GearParameters { LandingShare = 0.2 });
        AssertBoth(144);

        EntityId armour = Give(_target, new GearParameters { LandingShare = -0.5 });
        AssertBoth(84);
        _world.End(armour);

        // One of the sword or bow counts once, and so does one of the world in either round.
        Give(sword, new GearParameters { Share = 0.3 });
        AssertBoth(180);
        EntityId world = Give(_world.Entity, new GearParameters { Share = 0.5 });
        AssertBoth(240);
        _world.End(world);
        Give(_world.Entity, new GearParameters { LandingShare = 0.8 });
        AssertBoth(300);

        _world.Request(_life.Heal, new Heal(_target, 1000));
        _world.StepPaused();

        // A bonus makes one of two parts certain. They stay apart, so what is added at the landing counts for each.
        numbers = Numbers(Part(Fire, 10), Part(Fire, 20, chance: 0.5));
        Give(_source, new GearParameters { Chance = 0.5 });
        Give(_target, new GearParameters { LandingAdds = 5 });
        double inHand = Land(new Strike(_target, _source, numbers));
        BlowNumbers dealt = _life.Release(_world.View, _source, default, numbers);
        Assert.AreEqual(inHand, Land(new Strike(_target, _source, dealt) { Means = arrow, HasLeft = true }), 1e-9);

        void AssertBoth(double expected)
        {
            BlowNumbers released = _life.Release(_world.View, _source, sword, numbers);
            Assert.AreEqual(expected, Land(new Strike(_target, _source, numbers) { Means = sword }), 1e-9);
            Assert.AreEqual(expected, Land(new Strike(_target, _source, released) { Means = arrow, HasLeft = true }), 1e-9);
            _world.Request(_life.Heal, new Heal(_target, 1000));
            _world.StepPaused();
        }
    }

    [TestMethod]
    public void BlowThatHasLeftKeepsItsNumbers()
    {
        EntityId bow = _world.Create(new NewEntity { Rules = [new GearParameters { Share = 1 }] });
        _world.StepPaused();
        BlowNumbers released = _life.Release(_world.View, _source, bow, Numbers(Part(Steel, 50)));
        Assert.AreEqual(Numbers(Part(Steel, 100)), released);
        EntityId arrow = _world.Create(new NewEntity { States = [_numbers.WithValue(released)] });
        Give(arrow, new GearParameters { LandingShare = 0.5, OnlyBelowHalf = true });
        Strike shot = new(_target, _source, _world.View.Get(arrow, _numbers)) { Means = arrow, HasLeft = true };

        Assert.AreEqual(100, Land(shot));
        Give(_source, new GearParameters { Share = 5, LandingShare = 5, Hits = -1, LandingHits = -1, Adds = [Part(Fire, 1)] });
        Assert.AreEqual(100, Land(shot));
        _world.Remove(bow);
        _world.Request(_life.Kill, new Kill(_source));
        Assert.AreEqual(100, Land(shot));
        _world.Remove(_source);
        Assert.AreEqual(100, Land(shot));
        _world.Request(_life.Harm, new Harm(_target, 101));
        _world.StepPaused();

        // The bonus of the arrow looks at the target when it lands.
        Assert.AreEqual(150, Land(shot));
        Assert.AreEqual(0, Land(shot with { HasLeft = false }));
    }

    [TestMethod]
    public void ChancesAreLimitedOnlyAfterBothRounds()
    {
        Give(_source, new GearParameters { Hits = 0.5, Critical = 0.25 });
        BlowNumbers released = _life.Release(_world.View, _source, default, Numbers(Part(Steel, 5)));
        Assert.AreEqual(new BlowNumbers([Part(Steel, 5)], 1.5, 0.25), released);

        Give(_target, new GearParameters { LandingHits = -0.5 });
        for (int i = 0; i < 50; i++)
        {
            Assert.AreNotEqual(0, Land(new Strike(_target, _source, released) { HasLeft = true }));
        }
    }

    [TestMethod]
    public void NumbersOfABlowAreSaved()
    {
        BlowNumbers numbers = new([new HarmRange(Steel, 0.1, 2), new HarmRange(default, 3, 4, 0.1)], 0.7, 0.05);
        string json = JsonSerializer.Serialize(numbers, BlowForms.Default.BlowNumbers);
        Assert.AreEqual(numbers, JsonSerializer.Deserialize(json, BlowForms.Default.BlowNumbers));
        Assert.AreEqual(
            new BlowNumbers([Part(Fire, 1)], HitChance: 1),
            JsonSerializer.Deserialize(
                """{"Parts":[{"kind":"fire","least":1,"most":1}]}""", BlowForms.Default.BlowNumbers));
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize("""{"Parts":[{"kind":"fire"}]}""", BlowForms.Default.BlowNumbers));
    }

    [TestMethod]
    public void PartWithoutAChanceIsAlwaysThere() => Assert.AreEqual(
        new HarmRange(Fire, 1, 2),
        JsonSerializer.Deserialize("""{"Kind":"fire","Least":1,"Most":2}""", BlowForms.Default.HarmRange));

    [TestMethod]
    public void BlowThatDoesNotHitUsesUpNoShield()
    {
        Give(_target, new ShieldParameters(5));
        Give(_target, new EarParameters("target"));
        Give(_source, new EarParameters("source"));
        foreach (BlowEnd end in new[] { BlowEnd.Missed, BlowEnd.Dodged, BlowEnd.Blocked })
        {
            _end = end;
            Assert.AreEqual(0, Land(Blow(Part(Steel, 20))));
            Assert.AreSequenceEqual([$"target attacked {end} 20", "source has attacked"], _told);
            _told.Clear();
        }

        _end = BlowEnd.Hit;
        Assert.AreEqual(15, Land(Blow(Part(Steel, 20))));
        Assert.AreSequenceEqual(
            [
                "shielded", "target attacked Hit 20", "source has attacked", "target struck", "source has struck",
                "target life 985",
            ],
            _told);
    }

    [TestMethod]
    public void PartialBlockIsAHit()
    {
        _blocks = 15;
        HarmOutcome? told = null;
        Give(_target, new ShieldParameters(2));
        Give(_target, new AnswerParameters((_, outcome) => told = outcome));

        Assert.AreEqual(3, Land(Blow(Part(Steel, 20))));
        Assert.AreEqual(BlowEnd.Hit, told?.Result.End);
        Assert.AreEqual(17, told?.Absorbed);
    }

    [TestMethod]
    public void BlockedBlowCanStillHarmThoseAround()
    {
        EntityId neighbour = CreateActor();
        Give(_source, new AnswerParameters((rule, outcome) =>
        {
            Assert.AreEqual(0, outcome.Left);
            rule.Request(_life.Harm, new Harm(neighbour, outcome.AfterResistance / 2));
        }));
        _end = BlowEnd.Blocked;

        Assert.AreEqual(0, Land(Blow(Part(Steel, 40))));
        Assert.AreEqual(980, LifeOf(neighbour));
    }

    [TestMethod]
    public void PartsAndAmountsAreDrawn()
    {
        Give(_target, new GearParameters { Kind = Fire, Resists = 0.5 });
        Strike blow = new(
            _target, _source, new BlowNumbers([new HarmRange(Steel, 10, 14), Part(Fire, 200, chance: 0.15)], 0.6, 0.3));
        Give(_source, new GearParameters { Kind = Fire, Chance = 0.1 });
        (int hits, int criticals, int burns) = (0, 0, 0);
        for (int i = 0; i < 2000; i++)
        {
            double lost = Land(blow);
            _world.Request(_life.Heal, new Heal(_target, 1000));
            _world.StepPaused();
            bool isCritical = lost is > 19 and < 29 or > 219;
            double steel = (isCritical ? lost / 2 : lost) % 100;
            Assert.IsTrue(lost == 0 || steel is > 9.99 and < 14.01, $"{lost}");
            hits += lost > 0 ? 1 : 0;
            criticals += isCritical ? 1 : 0;
            burns += lost > 100 ? 1 : 0;
        }
        Assert.AreEqual(1200, hits, 100);
        Assert.AreEqual(360, criticals, 80);
        Assert.AreEqual(300, burns, 70);
    }

    [TestMethod]
    public void MostIsRaisedToTheLeastAfterEachRound()
    {
        EntityId ring = Give(_source, new GearParameters { Least = 5 });
        Assert.AreEqual(8, Land(Blow(Part(Steel, 3))));
        Assert.AreEqual(Numbers(Part(Steel, 8)), _life.Release(_world.View, _source, default, Numbers(Part(Steel, 3))));
        _world.End(ring);

        // Neither counts as less than 0.
        Give(_source, new GearParameters { Least = -50, Most = -50 });
        Give(_target, new GearParameters { LandingShare = -3 });
        Assert.AreEqual(0, Land(Blow(Part(Steel, 3))));
        Assert.AreEqual(0, Land(Blow(new HarmRange(Steel, 60, 70))));
    }

    [TestMethod]
    public void RulesAddParts()
    {
        Give(_source, new GearParameters { Adds = [Part(Fire, 7, chance: 0.5), Part(Fire, 5), Part(Steel, 1)] });
        EntityId oil = _world.Create(new NewEntity { Rules = [new GearParameters { Adds = [new HarmRange(Fire, 1, 2)] }] });
        _world.StepPaused();

        // What is always there of one kind is added up, and a bonus counts for what others add.
        Give(_source, new GearParameters { Kind = Fire, Share = 1 });
        Assert.AreEqual(
            Numbers(Part(Steel, 11), Part(Fire, 14, chance: 0.5), new HarmRange(Fire, 12, 14)),
            _life.Release(_world.View, _source, oil, Numbers(Part(Steel, 4), Part(Steel, 6))));
        Assert.AreEqual(Numbers(), _life.Release(_world.View, _target, default, Numbers()));
    }

    [TestMethod]
    public void NinthPartIsAnErrorOfTheRuleThatAddsIt()
    {
        HarmRange[] parts = [.. Enumerable.Range(1, 9).Select(i => Part(new DefinitionId($"kind {i}"), i))];
        Give(_source, new GearParameters { Adds = [parts[7]] });
        EntityId second = Give(_source, new GearParameters { Adds = [parts[0], parts[8]] });
        _world.Request(_life.Strike, Blow(parts[..7]));
        _world.StepPaused();

        Assert.AreEqual(second, Assert.ContainsSingle(_world.Errors).Use);
        Assert.AreEqual(1000 - 36, LifeOf(_target));
        Assert.Throws<ArgumentException>(() => Blow(parts));
        Assert.Throws<ArgumentOutOfRangeException>(() => Land(Blow(Part(Fire, -1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => Land(new Strike(_target, _source, new BlowNumbers([], double.NaN))));
    }

    [TestMethod]
    public void FactsOfAnArrowAreReadFromIt()
    {
        EntityId arrow = _world.Create(new NewEntity { States = [_level.WithValue(20)] });
        int told = 0;
        Give(_target, new LevelArmourParameters());
        Give(_target, new AnswerParameters((rule, outcome) => told += rule.World.Get(outcome.Context.Means, _level)));
        Strike shot = Blow(Part(Steel, 100)) with { Means = arrow, HasLeft = true };

        Assert.AreEqual(80, Land(shot), 1e-9);
        _world.Remove(arrow);
        Assert.AreEqual(80, Land(shot), 1e-9);
        Assert.AreEqual(40, told);
    }

    [TestMethod]
    public void OnlyWhoIsUpCanStrikeAndAnythingCanBeStruck()
    {
        Strike inHand = Blow(Part(Steel, 1));
        EntityId trap = _world.Create(new NewEntity());
        Assert.AreEqual(1, Land(inHand with { Source = trap }));
        _world.Request(_life.Kill, new Kill(_source));
        Assert.AreEqual(0, Land(inHand));
        Assert.AreEqual(1, Land(inHand with { HasLeft = true }));
        Assert.IsNotNull(_world.Check(_life.Strike, inHand with { Target = _source, Source = trap }));

        EntityId door = _world.Create(new NewEntity { Rules = [new EarParameters("door")] });
        _world.Request(_life.Strike, inHand with { Target = door, Source = trap });
        _world.StepPaused();
        Assert.AreSequenceEqual(["door attacked Hit 1", "door struck"], _told);
        Assert.IsEmpty(_world.Errors);
    }

    [TestMethod]
    public void BlowsInOneStepStopAtTheLeastLife()
    {
        _world.Request(_life.SetLife, new SetLife(_target, 10));
        Give(_target, new ShieldParameters(0, LeastLife: 1));
        Give(_target, new EarParameters("target"));
        _told.Clear();

        _world.Request(_life.Strike, Blow(Part(Steel, 8)));
        _world.Request(_life.Strike, Blow(Part(Steel, 8)));
        _world.StepPaused();
        Assert.AreSequenceEqual(
            [
                "shielded", "target attacked Hit 8", "target struck", "target life 2",
                "shielded", "target attacked Hit 8", "target struck", "target life 1",
            ],
            _told);
    }

    [TestMethod]
    public void ThornsAnswerEachBlowOnce()
    {
        foreach (EntityId actor in new[] { _source, _target })
        {
            Give(actor, new AnswerParameters((rule, outcome) =>
            {
                if (outcome.Context.Target == rule.Owner && outcome.Context.IsInHand)
                {
                    rule.Request(_life.Harm, new Harm(outcome.Context.Source, outcome.AfterResistance / 2));
                }
            }));
        }

        Assert.AreEqual(40, Land(Blow(Part(Steel, 40))));
        Assert.AreEqual(980, LifeOf(_source));
        Assert.AreEqual(40, Land(Blow(Part(Steel, 40)) with { HasLeft = true }));
        Assert.AreEqual(980, LifeOf(_source));
    }

    [TestMethod]
    public void EachProtectorTakesAShareOfWhatIsLeft()
    {
        EntityId first = CreateActor();
        EntityId second = CreateActor();
        Give(_target, new ProtectedParameters(first, 0.3));
        Give(_target, new ProtectedParameters(second, 0.3));

        Assert.AreEqual(49, Land(Blow(Part(Steel, 100))), 1e-9);
        Assert.AreEqual(970, LifeOf(first), 1e-9);
        Assert.AreEqual(979, LifeOf(second), 1e-9);
    }

    [TestMethod]
    public void ArrowThatBouncesOnKeepsItsNumbers()
    {
        EntityId next = CreateActor();
        Give(_source, new GearParameters { Share = 1 });
        BlowNumbers released = _life.Release(_world.View, _source, default, Numbers(Part(Steel, 10)));
        Strike shot = new(_target, _source, released) { HasLeft = true };
        Give(_target, new AnswerParameters((rule, _) => rule.Request(_life.Strike, shot with { Target = next })));
        _world.Remove(_source);

        Assert.AreEqual(20, Land(shot));
        Assert.AreEqual(980, LifeOf(next));
    }

    [TestMethod]
    [DoNotParallelize]
    public void SteadyBlowsAllocateNothing()
    {
        EntityId sword = _world.Create(new NewEntity { Rules = [new GearParameters { Share = 0.1, Adds = [Part(Fire, 1)] }] });
        Give(_target, new GearParameters { Kind = Fire, Resists = 0.5 });
        Give(_target, new ShieldParameters(0, LeastLife: 1));
        Give(_target, new ShieldParameters(0, LeastLife: 2));
        Strike blow = Blow(new HarmRange(Steel, 2, 3), Part(Fire, 3)) with { Means = sword };
        _told.EnsureCapacity(10000);
        Run(50);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Run(500);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                _world.Request(_life.Strike, blow);
                _world.Request(_life.Heal, new Heal(_target, 50));
                _world.StepPaused();
            }
        }
    }
}

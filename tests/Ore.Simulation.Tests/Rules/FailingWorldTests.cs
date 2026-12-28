// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CsCheck;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Rules;

[JsonSerializable(typeof(FailingWorldTests.Made))]
internal sealed partial class FailingForms : JsonSerializerContext;

/// <summary>A random world in which every function of the game fails now and then. There is no model beside it: it checks what has to hold whatever
/// has failed. The step ends, the failure is among the errors, the world can be saved and loaded to the same text, a loaded world goes on alike, and
/// no rule has the claims of another.</summary>
[TestClass]
public sealed partial class FailingWorldTests
{
    // As for the other random checks, more when asked for.
    private static readonly int Runs = int.Parse(Environment.GetEnvironmentVariable("ORE_RULE_CHECK_RUNS") ?? "8", NumberStyles.None, CultureInfo.InvariantCulture);

    private const int Steps = 150;
    private const int StepsOfTheTwin = 5;
    private const int MostActors = 12;

    private static readonly EquipmentLayout Layout = new(new DefinitionId("actor"))
    {
        Slots = new() { ["hand"] = new("weapon"), ["other_hand"] = new("weapon") },
        Sets = [["hand"], ["other_hand"]],
    };

    private readonly StateSnapshot _snapshot;
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly Amount _mana;
    private readonly ConditionKind _marked;
    private readonly ConditionKind _held;
    private readonly TradeOperation _trade;
    private readonly SortedDictionary<string, int> _failed = new(StringComparer.Ordinal);
    private readonly HashSet<(EntityId Of, EntityId Ended)> _heard = [];
    private readonly HashSet<EntityId> _ended = [];
    private readonly Dictionary<EntityId, EntityId> _broken = [];
    private long _tick;
    private bool _mayFail;
    private int _failures;

    public FailingWorldTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new FullLifeValue(this), settings: (_, who) => Try("settings", who, new LifeSettings { CanGoDown = true, DeathLine = 20, WakesAt = 0.1 }));
        _mana = rules.AddAmount("mana", new FullManaValue(this), static who => new FullMana(who));
        rules.AddRegaining(_mana, new ManaRate(this));
        rules.AddItems(new ItemOptions
        {
            CanWear = (_, who, _, _) => Try<Refusal?>("wear", who, null, oneIn: 2),
            LayoutOf = (_, _) => Call("layout", Layout),
            SwitchSeconds = (_, who) => Try("switch", who, 0.3f, oneIn: 5),
            RoomOf = (_, who) => Try<ItemRoom?>("room of", who, null, oneIn: 5),
        });
        rules.ItemNeeds = new Needs(this);
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings { LeastProgressMeters = 0.05f, WaitSeconds = 1, ForceSeconds = 1, StallSeconds = 4, BlockedSeconds = 10, ArrivalMeters = 0.05f, NearGoalMeters = 0.5f, NearGoalSeconds = 1 },
            AgentTypes = [Person],
            PathNodesPerStep = 1,
            AgentTypeOf = (_, _) => Call<NavigationAgentType?>("agent type", null),
            BlockingOf = (_, who) => Call("blocking", who.Serial % 2 == 0 ? BodyBlocking.MayBeMoved : BodyBlocking.KeepsPlace),
            PrecedenceOf = (_, _) => Call("precedence", 0),
            AvoidanceLayersOf = (_, _) => Call("avoidance layers", 1u),
            AvoidanceMaskOf = (_, _) => Call("avoidance mask", 1u),
            WeightOf = (_, _) => Call("weight", 1f),
            PathPriorityOf = (_, _) => Call("path priority", 0),
            TurnRateOf = (_, _) => Call("turn rate", 3f),
        });
        rules.AddVolumes(new VolumeOptions { Counts = (_, _, who) => Try("counts", who, true) });
        _marked = rules.AddClaim("marked");
        _held = rules.AddClaim("held", new ClaimOptions { HoldsTarget = true, MayPass = (in Attach order, WorldView _) => Try("pass", order.Owner, false, oneIn: 2) });
        _trade = new TradeOperation(this);
        rules.AddOperation("trade", _trade);
        rules.AddRule("wild", 1, new WildRule(this), FailingForms.Default.Made);
        rules.AddRule("fragile", 1, new FragileRule(this));
        _schema = rules.Build(new ContentReader());
        _snapshot = new StateSnapshot(_schema.States);
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void WhateverFailsTheWorldGoesOnAndCanBeSaved()
    {
        Gen.UInt.Array[8000].Sample(numbers => Play(new Draws(numbers)), iter: Runs, threads: 1, print: static _ => "draws");

        string[] all =
        [
            "answered", "asleep", "attached", "broken", "claims", "conclude", "contribute", "counts", "died", "duration", "ended", "entered", "full life", "full mana", "harmed", "heard", "left", "life changed", "needs", "pass", "rate", "refuse", "replace", "resolve", "room of", "settings", "stack",
            "strength", "switch", "timer", "trade check", "traded", "wear",
        ];
        // In a few worlds it is chance whether a rare one is reached.
        if (Runs >= 100)
        {
            Assert.IsEmpty(all.Except(_failed.Keys), "These never failed: " + string.Join(", ", all.Except(_failed.Keys)));
        }
    }

    private void Play(Draws draws)
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        List<EntityId> actors = [];
        for (int step = 0; step < Steps; step++)
        {
            Action<World, List<EntityId>>[] asked = DrawStep(draws, world, actors);
            TakeStep(world, asked, actors);
            if (step % 15 != 0)
            {
                continue;
            }
            // The first save still has what ended in the last step.
            byte[] saved = Save(Load(Save(world)));
            World loaded = Load(saved);
            Assert.AreEqual(Encoding.UTF8.GetString(saved), Encoding.UTF8.GetString(Save(loaded)), "A save is another one once it was loaded.");
            // The same people, though who comes later can have another slot there.
            List<EntityId> same = [.. actors];
            for (int count = 0; count < StepsOfTheTwin; count++)
            {
                asked = DrawStep(draws, world, actors);
                same.RemoveAll(who => !loaded.Exists(who));
                TakeStep(world, asked, actors);
                TakeStep(loaded, asked, same);
                (List<string> here, List<string> there) = (ListRows(Save(world)), ListRows(Save(loaded)));
                Assert.IsTrue(
                    here.SequenceEqual(there),
                    $"Step {step}, {count} later: a loaded world goes on in another way. Only the first has {string.Join(" and ", here.Except(there).Take(6))}. Only the loaded one has {string.Join(" and ", there.Except(here).Take(6))}.");
            }
            (world, actors) = (loaded, same);
        }
    }

    // What happens is drawn once, for the world and its twin.
    private Action<World, List<EntityId>>[] DrawStep(Draws draws, World world, List<EntityId> actors)
    {
        actors.RemoveAll(who => !world.Exists(who));
        return [.. Enumerable.Range(0, draws.Next(5)).Select(_ => Draw(draws, actors.Count))];
    }

    private Action<World, List<EntityId>> Draw(Draws draws, int actors)
    {
        int choice = actors == 0 ? 0 : draws.Next(16);
        int some = actors == 0 ? 0 : draws.Next(actors);
        int other = actors == 0 ? 0 : draws.Next(actors);
        Wild wild = new(draws.Next(12) == 0 ? Math.Min(8, draws.Next(6, 10)) : draws.Next(6), draws.Next(3) == 0, draws.Next(3) == 0, draws.Next(4) == 0);
        // An order in a line, which somebody held cannot begin.
        wild = draws.Next(5) == 0 ? new Wild(4, false, false, Competes: true) : wild;
        RuleParameters given = draws.Next(3) == 0 ? new Fragile(wild.Marks) : wild;
        int number = draws.Next(1, 80);
        SlotSet slots = draws.Next(3) switch { 0 => default, 1 => SlotSet.Of(0), _ => SlotSet.Of(1) };
        NavigationPlace place = new(new Vector3(number % 7, 0, 0));
        switch (choice)
        {
            case 0 or 1 when actors < MostActors:
                return Add(new NewEntity
                {
                    States = [draws.Next(2) == 0 ? _life.WithFull() : _life.WithValue(number), _mana.WithValue(number)],
                    Body = new CylinderShape(0.3f, 1.8f),
                    Place = place,
                    Rules = [given],
                });
            case 2 or 3 or 4:
                return (one, all) => one.Attach(all[some], given);
            case 6:
                return (one, all) =>
                {
                    List<EntityId> held = [];
                    one.View.FindHeld(all[some], held);
                    if (held.Count > 0)
                    {
                        one.MoveItems(new MoveItems([new ItemMove(held[number % held.Count], all[some], all[some]) { Slots = SlotSet.Of(number % 2) }]));
                    }
                };
            case 5:
                return (one, all) => one.Create(new NewEntity { Item = new NewItem(all[some], slots), Rules = [given] });
            case 7:
                return (one, all) => one.ChooseSet(new ChooseSet(all[some], 1 - one.View.GetChosenSet(all[some])));
            case 8 or 9:
                return (one, all) => one.Request(_life.Harm, new Harm(all[some], number) { Source = all[other] });
            case 10:
                return (one, all) => one.Request(_life.Revive, new Revive(all[some], number));
            case 11:
                return (one, all) =>
                {
                    if (one.View.IsAway(all[some]))
                    {
                        one.Return(all[some]);
                    }
                    else
                    {
                        one.Leave(all[some]);
                    }
                };
            case 12 when number < 30:
                return (one, all) => one.Remove(all[some]);
            case 12:
                return (one, all) => one.Request(_life.Kill, new Kill(all[some]));
            case 13:
                return (one, all) => one.ChangeAmount(new ChangeAmount(all[some], _mana, number - 40));
            case 14:
                return (one, all) => one.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(2), place.Position), Rules = [wild] });
            default:
                return (one, all) => one.Request(_trade, new Trade(all[some], all[other]));
        }
    }

    private static Action<World, List<EntityId>> Add(NewEntity entity) => (one, all) => all.Add(one.Create(entity));

    private void TakeStep(World world, Action<World, List<EntityId>>[] asked, List<EntityId> actors)
    {
        (_tick, _mayFail) = (world.Tick, true);
        _heard.Clear();
        _ended.Clear();
        _broken.Clear();
        foreach (Action<World, List<EntityId>> ask in asked)
        {
            try
            {
                ask(world, actors);
            }
            catch (Exception error) when (error is OnPurposeException or InvalidOperationException or ArgumentException)
            {
                // Whoever asks from outside hears of it at once.
            }
        }
        _failures = 0;
        world.Step();
        (int failures, _mayFail) = (_failures, false);
        world.Events.Deliver();
        Assert.IsTrue(failures == 0 || world.Errors.Count > 0, "Something failed, and nobody was told.");
        foreach (RuleError error in world.Errors)
        {
            Assert.IsTrue(IsOnPurpose(error.Exception), $"Something else failed: {error.Exception}");
        }
        CheckClaims(world, actors);
        foreach ((EntityId use, EntityId asker) in _broken)
        {
            Assert.IsFalse(world.Exists(use), "A rule goes on that ends when it throws.");
            if (world.Exists(asker) && !world.Store.Has(asker, _schema.Asleep))
            {
                Assert.Contains((asker, use), _heard, "Whoever attached a rule has not heard that it has ended.");
            }
        }
    }

    private static bool IsOnPurpose(Exception? error) =>
        error is not null && (error is OnPurposeException || error.Message.StartsWith("More than", StringComparison.Ordinal) || IsOnPurpose(error.InnerException));

    private void CheckClaims(World world, List<EntityId> actors)
    {
        foreach (EntityId who in actors.Where(world.Exists))
        {
            foreach (HeldClaim claim in world.View.GetClaims(who, _marked))
            {
                Assert.IsTrue(world.View.GetParameters(claim.Rule) is Wild { Marks: true } or Fragile { Marks: true }, "A rule has a claim that it does not declare.");
            }
            foreach (HeldClaim claim in world.View.GetClaims(who, _held))
            {
                Assert.IsTrue(world.View.GetParameters(claim.Rule) is Wild { Holds: true }, "A rule holds somebody without saying so.");
            }
            Assert.IsGreaterThanOrEqualTo(0, world.View.Get(who, _mana));
        }
    }

    private byte[] Save(World world)
    {
        world.CopyTo(_snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            _snapshot.Write(writer);
        }
        return json.ToArray();
    }

    // Everything in a save, without the order in which the storage has it, which a load does not keep.
    private static List<string> ListRows(byte[] saved)
    {
        List<string> rows = [];
        using JsonDocument save = JsonDocument.Parse(saved);
        rows.AddRange(save.RootElement.GetProperty("entities").EnumerateArray().Select(static entity => entity.GetRawText()));
        foreach (JsonProperty state in save.RootElement.GetProperty("states").EnumerateObject())
        {
            foreach (JsonProperty part in state.Value.EnumerateObject())
            {
                rows.AddRange(part.Value.ValueKind == JsonValueKind.Array
                    ? part.Value.EnumerateArray().Select(row => $"{state.Name} {row.GetRawText()}")
                    : [$"{state.Name} {part.Name} {part.Value.GetRawText()}"]);
            }
        }
        // The slot of an identifier is where the storage had room, and its serial says which one it is.
        rows = [.. rows.Select(static row => Identifiers().Replace(row, static found => $"#{ulong.Parse(found.ValueSpan, CultureInfo.InvariantCulture) >> 32}"))];
        rows.Sort(StringComparer.Ordinal);
        return rows;
    }

    [GeneratedRegex("(?<![0-9.])[0-9]{10,}(?![0-9.])")]
    private static partial Regex Identifiers();

    // A formula that fails is as broken when a player loads.
    private World Load(byte[] saved)
    {
        _mayFail = true;
        World loaded = World.Load(_schema, saved);
        _mayFail = false;
        Assert.IsEmpty(loaded.LoadProblems);
        return loaded;
    }

    // Fails for the same reasons in a world and its twin, and all through a step.
    private T Try<T>(string what, EntityId who, T answer, bool isAlways = false, uint oneIn = 29, int salt = 0)
    {
        if (!_mayFail || _calls is not null)
        {
            return Call(what, answer);
        }
        uint mixed = 17;
        foreach (char letter in what)
        {
            mixed = (mixed * 31) + letter;
        }
        mixed = (((mixed * 31) + (isAlways ? 0 : (uint)_tick)) * 31) + who.Serial;
        mixed += (uint)salt * 7919;
        mixed ^= mixed >> 15;
        mixed *= 2654435761;
        mixed ^= mixed >> 13;
        return mixed % oneIn == 0 ? Fail<T>(what) : answer;
    }

    private T Fail<T>(string what)
    {
        _failures++;
        _failed[what] = _failed.GetValueOrDefault(what) + 1;
        throw new OnPurposeException(what);
    }

    private sealed class OnPurposeException(string what) : Exception($"'{what}' fails on purpose.");

    private sealed class FullLifeValue(FailingWorldTests test) : Value<FullLife>
    {
        private readonly FailingWorldTests _test = test;

        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => _test.Try("full life", question.Of, 100);
    }

    private readonly record struct FullMana(EntityId Of);

    private sealed class FullManaValue(FailingWorldTests test) : Value<FullMana>
    {
        private readonly FailingWorldTests _test = test;

        protected internal override void Describe(in FullMana question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullMana question, WorldView world) => _test.Try("full mana", question.Of, 50);
    }

    private sealed class ManaRate(FailingWorldTests test) : Value<Regain>
    {
        private readonly FailingWorldTests _test = test;

        protected internal override void Describe(in Regain question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in Regain question, WorldView world) => _test.Try("rate", question.Of, 3);
    }

    // A need reads only what tells that it changes, so one that fails goes on failing until then. A load asks all of them again.
    private sealed class Needs(FailingWorldTests test) : IItemNeeds
    {
        private readonly FailingWorldTests _test = test;

        public bool HasNeeds(WorldView world, EntityId item) => item.Serial % 2 == 0;

        public IReadOnlyList<DefinitionId> FindUnmet(WorldView world, EntityId wearer, EntityId item) =>
            _test.Try<IReadOnlyList<DefinitionId>>("needs", item, item.Serial % 4 == 0 ? [new("too_heavy")] : [], isAlways: true, oneIn: 7);
    }

    private readonly record struct Trade(EntityId From, EntityId To);

    private readonly record struct Traded(EntityId From, EntityId To, double Mana);

    private sealed class TradeOperation(FailingWorldTests test) : Operation<Trade, Traded>
    {
        private readonly FailingWorldTests _test = test;

        protected internal override void Describe(in Trade request, OperationScope scope)
        {
            scope.AddTarget(request.To);
            scope.SetSource(request.From);
            scope.AllowChange(request.To, _test._mana);
        }

        protected internal override Refusal? Check(in Trade request, WorldView world) => _test.Try("trade check", request.To, world.Has(request.To, _test._mana) ? null : new Refusal("they have none"));

        protected internal override Traded Resolve(in Trade request, OperationRolls rolls) => new(request.From, request.To, _test.Try("resolve", request.To, rolls.Random.Next(9)));

        protected internal override Traded Conclude(in Trade request, in Traded outcome, WorldView world) => _test.Try("conclude", request.To, outcome);

        protected internal override void Apply(in Trade request, in Traded outcome, OperationChanges changes) => changes.Change(request.To, _test._mana, outcome.Mana - 4);

        protected internal override void Tell(in Trade request, in Traded outcome, OperationEvents events) => events.Tell(outcome);
    }

    /// <summary>The number of what the rule asked for last, which may not have landed yet.</summary>
    internal readonly record struct Made(ulong Last, bool IsRule);

    private void Hear(RuleContext rule, in StartedRuleEnded happened) =>
        Assert.IsTrue(_heard.Add((rule.Id, happened.Rule)), "Somebody hears twice that a rule has ended.");

    private sealed record Fragile(bool Marks) : RuleParameters;

    /// <summary>It ends when it throws, which it does in whatever it hears, also when it has ended or sleeps already.</summary>
    private sealed class FragileRule(FailingWorldTests test)
        : Rule<Fragile>, IReactTo<Attached>, IReactTo<LifeChanged>, IReactTo<Died>, IReactTo<Left>, IReactTo<FellAsleep>, IReactTo<StartedRuleEnded>, IReactTo<Ended>, IReactToTimer<WildTimer>
    {
        private readonly FailingWorldTests _test = test;

        protected internal override bool EndsWhenItThrows => true;

        protected internal override IEnumerable<Claim> GetClaims(Fragile parameters, EntityId owner) => parameters.Marks ? [_test._marked.On(owner)] : [];

        public void React(RuleContext rule, in Attached happened)
        {
            rule.StartTimer(WildTimer.Now, 0.3f, repeat: true);
            Act(rule);
        }

        public void React(RuleContext rule, in LifeChanged happened) => Act(rule);

        public void ReactToTimer(RuleContext rule, WildTimer timer, int times) => Act(rule);

        public void React(RuleContext rule, in Died happened) => MayBreak(rule, "died");

        public void React(RuleContext rule, in Left happened) => MayBreak(rule, "left");

        public void React(RuleContext rule, in FellAsleep happened) => MayBreak(rule, "asleep");

        public void React(RuleContext rule, in StartedRuleEnded happened)
        {
            _test.Hear(rule, happened);
            MayBreak(rule, "heard");
        }

        public void React(RuleContext rule, in Ended happened)
        {
            Assert.IsTrue(_test._ended.Add(rule.Id), "A rule ends twice.");
            _test.Try("ended", rule.Id, 0, oneIn: 3);
        }

        // Ends itself, its owner or what it has begun, or asks for something, and may throw after it.
        private void Act(RuleContext rule)
        {
            switch (rule.Random.Next(8))
            {
                case 0 or 1:
                    rule.Attach(rule.Wearer, new Fragile(rule.Random.Next(3) == 0), rule.Random.Next(2) == 0 ? Lasts.WithRule : Lasts.ByItself);
                    break;
                case 2:
                    rule.Attach(rule.Wearer, new Wild(rule.Random.Next(3), false, Holds: rule.Random.Next(3) == 0, false), Lasts.WithRule);
                    break;
                case 3 or 4:
                    rule.Request(_test._trade, new Trade(rule.Owner, rule.Wearer)).Then((asker, _) => MayBreak(asker, "answered")).IfRefused((asker, _) => MayBreak(asker, "answered"));
                    if (rule.Random.Next(4) == 0)
                    {
                        rule.Remove(rule.Owner);
                    }
                    break;
                case 5 when rule.Random.Next(3) == 0:
                    rule.End();
                    break;
                case 6:
                    rule.Request(_test._life.Harm, new Harm(rule.Wearer, 5)).MayBeRefused();
                    break;
            }
            MayBreak(rule, "broken");
        }

        private void MayBreak(RuleContext rule, string what)
        {
            try
            {
                _test.Try(what, rule.Id, 0, oneIn: 5);
            }
            catch (OnPurposeException)
            {
                _test._broken[rule.Id] = rule.World.GetAttachedBy(rule.Id);
                throw;
            }
        }
    }

    private sealed record Wild(int Kind, bool Marks, bool Holds, bool Competes) : RuleParameters;

    private enum WildTimer
    {
        Now,
    }

    private sealed class WildRule(FailingWorldTests test)
        : Rule<Wild, Made>, IReactTo<Attached>, IReactTo<Harmed>, IReactTo<LifeChanged>, IReactTo<Died>, IReactTo<Traded>, IReactTo<EnteredVolume>, IReactTo<StartedRuleEnded>, IReactTo<Ended>, IReactToTimer<WildTimer>,
            IRefuse<Trade>, IReplace<Traded>, IContribute<FullMana>
    {
        private readonly FailingWorldTests _test = test;

        public ReplaceStage Stage => ReplaceStage.Absorb;

        // These are asked again and again about the same parameters, and answer or fail alike each time.
        private T Known<T>(string what, Wild parameters, int failing, T answer) => parameters.Kind == failing ? _test.Fail<T>(what) : answer;

        protected internal override float GetDuration(Wild parameters) => Known("duration", parameters, 6, parameters.Kind == 5 ? float.PositiveInfinity : parameters.Kind + 0.5f);

        protected internal override IEnumerable<Claim> GetClaims(Wild parameters, EntityId owner)
        {
            if (parameters.Marks)
            {
                yield return _test._marked.On(owner);
            }
            if (parameters.Holds)
            {
                yield return _test._held.On(owner);
            }
            _ = _test.Try("claims", owner, 0, isAlways: true, oneIn: 7, salt: parameters.Kind);
        }

        protected internal override StackId? GetStack(Wild parameters) => Known<StackId?>("stack", parameters, 7, !parameters.Competes ? null : parameters.Kind == 4 ? new StackId("orders") { IsLine = true } : new StackId("wild"));

        protected internal override double? GetStrength(Wild parameters) => Known<double?>("strength", parameters, 8, parameters.Competes && parameters.Kind != 4 ? parameters.Kind : null);

        public void React(RuleContext rule, in Attached happened)
        {
            rule.StartTimer(WildTimer.Now, 0.2f * (1 + Parameters(rule).Kind), repeat: true);
            Act(rule, "attached");
        }

        public void React(RuleContext rule, in Harmed happened) => Act(rule, "harmed");

        public void React(RuleContext rule, in LifeChanged happened) => Act(rule, "life changed");

        public void React(RuleContext rule, in Died happened) => _test.Try("died", rule.Owner, 0, oneIn: 2);

        public void React(RuleContext rule, in Traded happened) => Act(rule, "traded");

        public void React(RuleContext rule, in EnteredVolume happened) => Act(rule, "entered");

        public void React(RuleContext rule, in StartedRuleEnded happened) => _test.Hear(rule, happened);

        public void React(RuleContext rule, in Ended happened) => _test.Try("ended", rule.Owner, 0);

        public void ReactToTimer(RuleContext rule, WildTimer timer, int times) => Act(rule, "timer");

        public Refusal? Refuse(RuleAnswer rule, in Trade request, Role role) => _test.Try("refuse", rule.Owner, Parameters(rule).Kind == 0 ? new Refusal("no") : null);

        public Traded Replace(RuleAnswer rule, in Traded outcome, Role role)
        {
            SetStateIfApplied(rule, State(rule));
            return _test.Try("replace", rule.Owner, outcome with { Mana = outcome.Mana + 1 });
        }

        public void Contribute(RuleAnswer rule, in FullMana question, Role role, Contributions to)
        {
            to.Add(Parameters(rule).Kind);
            _ = _test.Try("contribute", rule.Owner, 0);
        }

        // Asks for something new, or gives up what it asked for last, and may fail after it.
        private void Act(RuleContext rule, string what)
        {
            EntityId last = new(State(rule).Last);
            switch (rule.Random.Next(9))
            {
                case 0:
                    SetState(rule, new Made(rule.Create(new NewEntity { Rules = [new Wild(1, false, false, false)] }, Lasts.WithRule).Value, IsRule: false));
                    break;
                case 1:
                    SetState(rule, new Made(rule.Attach(rule.Wearer, rule.Random.Next(3) == 0 ? new Fragile(false) : new Wild(rule.Random.Next(3), rule.Random.Next(3) == 0, false, rule.Random.Next(3) == 0), Lasts.WithRule).Value, IsRule: true));
                    break;
                case 2 or 3 or 4 when last != default:
                    if (State(rule).IsRule)
                    {
                        rule.End(last);
                    }
                    else
                    {
                        rule.Remove(last);
                    }
                    break;
                case 7:
                    rule.Request(_test._trade, new Trade(rule.Owner, rule.Wearer)).MayBeRefused();
                    break;
                case 5:
                    rule.Request(_test._life.Harm, new Harm(rule.Wearer, 5)).MayBeRefused();
                    break;
                case 6 when rule.Random.Next(4) == 0:
                    rule.End();
                    break;
            }
            _ = _test.Try(what, rule.Id, 0, oneIn: 9);
        }
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using System.Text.Json;
using CsCheck;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Groups;

[TestClass]
public sealed class GroupTests
{
    private sealed record Teller(string Name) : RuleParameters
    {
        public double Life { get; init; }

        public bool IsHoly { get; init; }
    }

    private sealed class TellerRule(List<string> told, Func<EntityId, string> name)
        : Rule<Teller>, IReactTo<MemberJoined>, IReactTo<MemberLeft>, IReactTo<LeaderChanged>, IReactInRole<Died, AsMember>,
            IContribute<FullLife>, IRefuse<Kill>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<Ended>
    {
        private readonly List<string> _told = told;
        private readonly Func<EntityId, string> _name = name;

        public void React(RuleContext rule, in MemberJoined happened) => Tell(rule, $"{_name(happened.Who)} joined");

        public void React(RuleContext rule, in MemberLeft happened) => Tell(rule, $"{_name(happened.Who)} left {happened.Reason}");

        public void React(RuleContext rule, in LeaderChanged happened) =>
            Tell(rule, $"{_name(happened.Before)} to {_name(happened.Now)}");

        public void ReactInRole(RuleContext rule, in Died happened, AsMember role) => Tell(rule, $"{_name(role.Who)} died");

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions to) =>
            to.Add(role is { IsMember: true, IsTarget: false } ? Parameters(rule).Life : 0);

        public Refusal? Refuse(RuleAnswer rule, in Kill request, Role role) =>
            Parameters(rule).IsHoly && role.IsMember ? new Refusal("holy") : null;

        public void React(RuleContext rule, in FellAsleep happened) => Tell(rule, "asleep");

        public void React(RuleContext rule, in Awoke happened) => Tell(rule, "awake");

        public void React(RuleContext rule, in Ended happened) => Tell(rule, "ended");

        private void Tell(RuleContext rule, string what) => _told.Add($"{Parameters(rule).Name}: {what}");
    }

    private sealed record InScene : RuleParameters;

    private sealed class InSceneRule(ConditionKind holds) : Rule<InScene>
    {
        private readonly ConditionKind _holds = holds;

        protected internal override IEnumerable<Claim> GetClaims(InScene parameters, EntityId owner) => [_holds.On(owner)];
    }

    // What a group gives its members.
    private sealed record Careful : RuleParameters;

    private sealed class CarefulRule : Rule<Careful>;

    private sealed record Decider : RuleParameters;

    private sealed class DeciderRule(List<EntityId> leaders) : Rule<Decider>, IRunEachStep
    {
        private readonly List<EntityId> _leaders = leaders;

        public StepPhase Phase => StepPhase.Decisions;

        public void Run(RuleContext rule) => _leaders.Add(rule.World.GetLeader(rule.Owner));
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private readonly List<EntityId> _leadersAtDecisions = [];
    private readonly Dictionary<EntityId, string> _names = [];
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private World _world;
    private bool _isUnsure;

    public GroupTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Hundred());
        ConditionKind scene = rules.AddClaim("scene", new ClaimOptions { HoldsTarget = true });
        rules.AddRule("in-scene", 1, new InSceneRule(scene));
        rules.AddGroups(new GroupOptions { CanLead = (world, _, who) => _isUnsure ? throw new InvalidOperationException("The game does not know.") : !world.Has(who, scene) });
        rules.AddRule("teller", 1, new TellerRule(_told, who => _names.GetValueOrDefault(who, "nobody")));
        rules.AddRule("careful", 1, new CarefulRule());
        rules.AddRule("decider", 1, new DeciderRule(_leadersAtDecisions));
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    public void RuleOfAGroupTakesPartInWhatHappensToItsMembers()
    {
        EntityId group = CreateGroup("pack", new Teller("pack") { Life = 20 });
        EntityId one = CreateActor("one", group);
        EntityId other = CreateActor("other");
        _world.Land();

        Assert.AreEqual(120, _world.View.GetMaximum(one, _life));
        Assert.AreEqual(100, _world.View.GetMaximum(other, _life));
        Request(new Kill(one));
        Request(new Kill(other));
        _world.Land();
        Assert.Contains("pack: one died", _told);
        Assert.DoesNotContain("pack: other died", _told);

        long before = _world.View.GetRevision(one);
        _world.Attach(group, new Teller("holy") { IsHoly = true });
        _world.Land();
        Assert.IsGreaterThan(before, _world.View.GetRevision(one));
        Request(new Revive(one, 1));
        _world.Land();
        Assert.IsNotNull(_world.Check(_life.Kill, new Kill(one)));
        Assert.IsNull(_world.Check(_life.Kill, new Kill(CreateActorNow("third"))));
    }

    [TestMethod]
    public void JoiningAnotherGroupEndsTheFirstMembershipWithWhatWasBoundToIt()
    {
        EntityId pack = CreateGroup("pack", new Teller("pack"));
        EntityId party = CreateGroup("party", new Teller("party"));
        _world.SetLeader(new SetLeader(party, default));
        _world.Step();
        Assert.IsTrue(_world.Exists(party), "A new group waits for its first member.");
        EntityId one = CreateActor("one", pack);
        EntityId two = CreateActor("two", pack);
        _world.Land();
        _world.Attach(two, new Teller("two"));
        EntityId careful = _world.Attach(new Attach(one, new Careful()) { BoundTo = [_world.View.GetMembership(one)] });
        _world.Attach(one, new Member(pack));
        _world.Land();
        Assert.IsTrue(_world.Exists(careful), "Whoever joins their own group again changes nothing.");
        _told.Clear();

        _world.Attach(one, new Member(party));
        _world.Land();
        AssertTold(
            "pack: one left Replaced", "two: one left Replaced", "party: one joined",
            "pack: one to two", "two: one to two", "party: nobody to one");
        Assert.IsFalse(_world.Exists(careful));

        _world.End(_world.View.GetMembership(two));
        _world.Land();
        AssertTold("pack: two left Cancelled", "two: two left Cancelled", "pack: ended");
        Assert.IsFalse(_world.Exists(pack));

        _world.Remove(party);
        _world.Land();
        AssertTold("party: ended");
        Assert.IsFalse(_world.View.TryGetGroup(one, out _));
    }

    [TestMethod]
    public void SomebodyStandsInForALeaderWhoCannotLeadAndOnlyOnceInAStep()
    {
        EntityId group = CreateGroup("pack", new Teller("pack"), new Decider());
        EntityId[] members = [.. Enumerable.Range(0, 4).Select(index => CreateActor($"{index}", group))];
        _world.Land();
        _world.SetLeader(new SetLeader(group, members[2]));
        _world.Land();
        _told.Clear();

        // The next one in line dies in the same step as the leader.
        Request(new Kill(members[2]));
        Request(new Kill(members[0]));
        _world.Step();
        AssertTold("pack: 2 died", "pack: 0 died", "pack: 2 to 1");
        Assert.AreEqual(members[1], _leadersAtDecisions[^1]);

        _world.Leave(members[1]);
        _world.Step();
        AssertTold("pack: 1 to 3");

        Request(new Revive(members[2], 1));
        _world.Step();
        AssertTold("pack: 3 to 2");
        Assert.AreEqual(members[2], _world.View.GetLeader(group));
    }

    [TestMethod]
    public void SomebodyStandsInWhileTheGameLetsTheLeaderNotLead()
    {
        EntityId group = CreateGroup("pack", new Teller("pack"));
        EntityId one = CreateActor("one", group);
        EntityId two = CreateActor("two", group);
        _world.SetLeader(new SetLeader(group, one));
        _world.Step();
        _told.Clear();

        EntityId scene = _world.Attach(one, new InScene());
        _world.Step();
        AssertTold("pack: one to two");
        EntityId other = _world.Attach(two, new InScene());
        _world.Step();
        AssertTold("pack: two to nobody");
        _world.End(other);
        _world.Step();
        AssertTold("pack: nobody to two");
        _world.End(scene);
        _world.Step();
        AssertTold("pack: two to one");
    }

    [TestMethod]
    public void AGroupHasALeaderAlsoIfTheGameFailsToSayWhoCanLead()
    {
        EntityId group = CreateGroup("pack");
        EntityId one = CreateActor("one", group);
        _world.ThrowsOnRuleError = false;
        _isUnsure = true;

        _world.Step();

        Assert.AreEqual(one, _world.View.GetLeader(group));
        Assert.IsNotEmpty(_world.Errors);
        _world.Step();
    }

    [TestMethod]
    public void GroupIsAwayWhileAllItsMembersAre()
    {
        EntityId group = CreateGroup("pack", new Teller("pack"));
        EntityId one = CreateActor("one", group);
        EntityId two = CreateActor("two", group);
        _world.Step();
        _told.Clear();
        _world.Leave(one);
        _world.Step();
        AssertTold("pack: one to two");
        _world.Leave(two);
        _world.Step();
        AssertTold("pack: asleep");
        Assert.AreEqual(two, _world.View.GetLeader(group));
        _world.Leave(group);
        _world.Return(group);
        _world.Step();
        Assert.IsTrue(_world.View.IsAway(group), "It goes by its members alone.");

        _world.Return(one);
        _world.Step();
        AssertTold("pack: two to one", "pack: awake");
    }

    [TestMethod]
    [DataRow("\"ore:leader\"")]
    [DataRow("\"ore:group\"")]
    public void SaveThatContradictsItselfIsRefused(string kind)
    {
        EntityId group = CreateGroup("pack", new Teller("pack"));
        CreateActor("one", group);
        EntityId stranger = CreateActor("stranger");
        _world.Step();
        string json = Save(_world);
        World.Load(_schema, Encoding.UTF8.GetBytes(json));
        int start = json.IndexOf(kind, StringComparison.Ordinal);
        int end = json.IndexOf(']', start);
        string part = json[start..end];
        string changed = kind == "\"ore:group\""
            ? part.Replace($"{group.Value}", $"{stranger.Value}", StringComparison.Ordinal)
            : part.Replace($"{_world.View.GetLeader(group).Value}", $"{stranger.Value}", StringComparison.Ordinal);
        Assert.AreNotEqual(part, changed);
        Assert.ThrowsExactly<InvalidDataException>(
            () => World.Load(_schema, Encoding.UTF8.GetBytes(json[..start] + changed + json[end..])));
    }

    // One change to the groups, with shares of ranges, so that it does not depend on how many actors and groups there are.
    private readonly record struct Change(int Kind, double Who, double Group, bool OneInThree, bool OneInFour);

    private readonly record struct Moment(Change[] Changes, bool Loads);

    private static readonly Gen<Change> Changes = Gen.Select(
        Gen.Int[0, 8], Gen.Double[0, 1], Gen.Double[0, 1], Gen.Int[0, 2], Gen.Int[0, 3],
        static (kind, who, group, third, fourth) => new Change(kind, who, group, third == 0, fourth == 0));

    private static readonly Gen<Moment> Moments = Gen.Select(
        Changes.Array[0, 3], Gen.Int[0, 19], static (changes, load) => new Moment(changes, load == 0));

    private static int Pick(double share, int count) => Math.Min(count - 1, (int)(share * count));

    [TestMethod]
    public void GroupsFollowFromWhoJoinedInAnySequenceAndAfterALoad()
    {
        int loads = 0;
        int standIns = 0;
        Moments.List[1, 400].Sample(
            moments => Run(moments, ref loads, ref standIns),
            iter: 20,
            threads: 1,
            print: moments => $"{moments.Count} moments");

        Assert.IsGreaterThan(20, Volatile.Read(ref loads));
        Assert.IsGreaterThan(100, Volatile.Read(ref standIns));
    }

    private void Run(List<Moment> moments, ref int totalLoads, ref int totalStandIns)
    {
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _told.Clear();
        _leadersAtDecisions.Clear();
        _names.Clear();
        List<EntityId> actors = [];
        // Each group with its members in the order of joining, and the one that was named to lead it.
        Dictionary<EntityId, (List<EntityId> Members, EntityId Named, EntityId Leader)> groups = [];
        HashSet<EntityId> away = [];
        HashSet<EntityId> dead = [];
        int loads = 0;
        int standIns = 0;
        foreach ((int step, Moment moment) in moments.Index())
        {
            HashSet<EntityId> changed = [];
            foreach (Change change in moment.Changes)
            {
                EntityId who = actors.Count > 0 ? actors[Pick(change.Who, actors.Count)] : default;
                EntityId group = groups.Count > 0 ? groups.Keys.ElementAt(Pick(change.Group, groups.Count)) : default;
                EntityId old = groups.FirstOrDefault(entry => entry.Value.Members.Contains(who)).Key;
                switch (change.Kind)
                {
                    case 0 when groups.Count < 4:
                        groups.Add(CreateGroup("group"), ([], default, default));
                        break;
                    case 1 when actors.Count < 10:
                        actors.Add(CreateActor("actor"));
                        break;
                    case 2 or 3 when who != default && group != default && old != group:
                        _world.Attach(who, new Member(group));
                        Forget(who, old);
                        groups[group].Members.Add(who);
                        changed.Add(group);
                        break;
                    case 4 when old != default && change.OneInThree:
                        _world.End(_world.View.GetMembership(who));
                        Forget(who, old);
                        _world.Land();
                        break;
                    case 5 when who != default && change.OneInFour:
                        _world.Remove(who);
                        Forget(who, old);
                        actors.Remove(who);
                        away.Remove(who);
                        dead.Remove(who);
                        break;
                    case 6 when who != default && !away.Contains(who):
                        if (dead.Remove(who))
                        {
                            Request(new Revive(who, 1));
                        }
                        else
                        {
                            Request(new Kill(who));
                            dead.Add(who);
                        }
                        break;
                    case 7 when who != default:
                        if (away.Remove(who))
                        {
                            _world.Return(who);
                        }
                        else
                        {
                            _world.Leave(who);
                            away.Add(who);
                        }
                        break;
                    case 8 when old != default:
                        _world.SetLeader(new SetLeader(old, who));
                        groups[old] = groups[old] with { Named = who };
                        break;
                }
                _world.Land();
                Compare();
            }
            _world.Step();
            Compare();
            if (moment.Loads)
            {
                _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save(_world)));
                _world.ThrowsOnRuleError = true;
                loads++;
            }

            void Forget(EntityId who, EntityId group)
            {
                if (group == default)
                {
                    return;
                }
                groups[group].Members.Remove(who);
                if (groups[group].Named == who)
                {
                    groups[group] = groups[group] with { Named = default };
                }
                changed.Add(group);
            }

            void Compare()
            {
                foreach ((EntityId group, (List<EntityId> members, EntityId named, EntityId leader)) in groups.ToArray())
                {
                    if (members.Count == 0 && changed.Contains(group))
                    {
                        Assert.IsFalse(_world.Exists(group), $"Step {step}: {group} has nobody.");
                        groups.Remove(group);
                        continue;
                    }
                    List<EntityId> found = [];
                    _world.View.FindMembers(group, found);
                    Assert.AreSequenceEqual(members, found);
                    bool isAway = members.Count > 0 && members.TrueForAll(away.Contains);
                    Assert.AreEqual(isAway, _world.View.IsAway(group), $"Step {step}: {group} is away.");
                    EntityId expected = isAway && members.Contains(leader) ? leader
                        : CanLead(named) ? named
                        : members.Find(CanLead);
                    standIns += expected != named && named != default ? 1 : 0;
                    groups[group] = (members, named, expected);
                    Assert.AreEqual(expected, _world.View.GetLeader(group), $"Step {step}: the leader of {group}.");
                }
            }

            bool CanLead(EntityId who) => who != default && !away.Contains(who) && !dead.Contains(who);
        }
        Interlocked.Add(ref totalLoads, loads);
        Interlocked.Add(ref totalStandIns, standIns);
    }

    private EntityId CreateGroup(string name, params RuleParameters[] rules)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = rules });
        _names[group] = name;
        return group;
    }

    private EntityId CreateActor(string name, EntityId group = default)
    {
        EntityId actor = _world.Create(new NewEntity
        {
            States = [_life.WithValue(100)],
            Rules = group == default ? [] : [new Member(group)],
        });
        _names[actor] = name;
        return actor;
    }

    private EntityId CreateActorNow(string name)
    {
        EntityId actor = CreateActor(name);
        _world.Land();
        return actor;
    }

    private void Request(in Kill request) => _world.Request(_life.Kill, request);

    private void Request(in Revive request) => _world.Request(_life.Revive, request);

    private static string Save(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            snapshot.Write(writer);
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }
}

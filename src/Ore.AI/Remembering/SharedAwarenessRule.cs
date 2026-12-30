// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

internal sealed class SharedAwarenessRule(
    AwarenessOptions options, Awareness awareness, GroupMemory memory, ShareOperation share)
    : Rule<SharedAwareness>, IRunEachStep, ITellsGathered, IReactTo<FellAsleep>, IReactInRole<Noticed, AsMember>, IReactInRole<Harmed, AsMember>, IReactInRole<Attacked, AsMember>, IReactInRole<AbilityUsed, AsMember>
{
    // Whoever looks as often as this can wait for their own look.
    private const float LongestPeriod = 0.5f;

    private static readonly Refusal SharesLikeThat = new("they share like that already") { Kind = new("ore:same-as-present") };

    private readonly AwarenessOptions _options = options;
    private readonly Awareness _awareness = awareness;
    private readonly GroupMemory _memory = memory;
    private readonly ShareOperation _share = share;

    public StepPhase Phase => Gathering.Phase;

    protected override StackId? GetStack(SharedAwareness parameters) => GroupMemory.Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<SharedAwareness> arriving) =>
        present.Parameters == arriving.Parameters ? StackAnswer.KeepPresent(SharesLikeThat) : StackAnswer.Replace;

    protected override string? FindFault(SharedAwareness parameters) =>
        !(parameters.Share >= 0 && double.IsFinite(parameters.Share)) || !(parameters.Range > 0) || parameters.AtOnce < 0 ? Fault(parameters) : null;

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Fault(SharedAwareness parameters) => $"nobody shares like {parameters}";

    protected override Refusal? Check(SharedAwareness parameters, EntityId owner, WorldView world) =>
        !world.IsGroup(owner) ? Mistakes.Mistake("it is not a group") : null;

    public void ReactInRole(RuleContext rule, in Noticed happened, AsMember role)
    {
        WorldView world = rule.World;
        EntityId who = role.Who;
        EntityId other = happened.Other;
        if (happened.How == NoticedBy.Friend || IsMember(rule, other))
        {
            return;
        }
        if (other == default || !world.TryGetPlace(who, out NavigationPlace from))
        {
            TellAtOnce(rule, who, other, happened.Place, null);
            return;
        }
        SharedAwareness shared = Parameters(rule);
        // What a member has seen a moment ago is brought up to date by their looks.
        if (!_memory.Knows(world, rule.Id, shared.Range, from.Position, other, world.Tick - world.TicksPerSecond))
        {
            rule.Request(_share, new ShareSightings(rule.Id, who, shared.Range) { Other = other, Place = happened.Place })
                .Then((Rule: this, Who: who, Other: other, happened.Place), static (rule, outcome, told) =>
                {
                    if (outcome.IsNew)
                    {
                        told.Rule.TellAtOnce(rule, told.Who, told.Other, told.Place, outcome);
                    }
                })
                .MayBeRefused();
        }
    }

    /// <summary>Whether a member hears from the group itself whom another one notices, now or when they look.</summary>
    internal static bool Hears(WorldView world, AwarenessOptions options, SharedAwareness shared, EntityId who, EntityId friend) =>
        options.Life.CheckThatItCanAct(world, friend) is null && IsNear(world, who, friend, shared.Range);

    // Of somebody new to a part of the group only those are told whom nothing reached before. Without a change all are.
    private void TellAtOnce(RuleContext rule, EntityId who, EntityId other, NavigationPlace place, SharedSightings? change)
    {
        WorldView world = rule.World;
        using RentedList<EntityId> friends = new();
        FindFriends(rule, who, other, friends.List);
        if (change is { } changed)
        {
            SharedAwareness shared = Parameters(rule);
            using RentedList<GroupSighting> sightings = new();
            _memory.Find(world, rule.Id, other, long.MinValue, sightings.List);
            for (int index = friends.List.Count - 1; index >= 0; index--)
            {
                bool isReached = _memory.Reach(world, sightings.List, shared.Range, friends.List[index], changed, out Exception? error);
                if (error is not null)
                {
                    rule.ReportFailure(GroupMemory.MemoryQuestion, friends.List[index], error);
                }
                if (isReached)
                {
                    friends.List.RemoveAt(index);
                }
            }
            if (friends.List.Count > shared.AtOnce)
            {
                LeaveOutTheFar(world, who, friends.List, shared.AtOnce);
            }
        }
        Vector3? heardFrom = world.TryGetPlace(who, out NavigationPlace from) ? from.Position : null;
        foreach (EntityId friend in friends.List)
        {
            _awareness.TellFriend(rule, friend, other, 0, place, heardFrom);
        }
    }

    // Keeps the nearest, and of the others those who would not learn of it soon by themselves.
    private static void LeaveOutTheFar(WorldView world, EntityId who, List<EntityId> friends, int most)
    {
        Vector3 from = world.GetPlace(who).Position;
        using RentedList<(float Distance, int Joined, EntityId Who)> sorted = new();
        for (int index = 0; index < friends.Count; index++)
        {
            float distance = world.TryGetPlace(friends[index], out NavigationPlace at) ? Vector3.DistanceSquared(at.Position, from) : float.PositiveInfinity;
            sorted.List.Add((distance, index, friends[index]));
        }
        sorted.List.Sort(static (one, two) => one.Distance != two.Distance ? one.Distance.CompareTo(two.Distance) : one.Joined.CompareTo(two.Joined));
        friends.Clear();
        for (int index = 0; index < sorted.List.Count; index++)
        {
            if (index < most || !LooksSoon(world, sorted.List[index].Who))
            {
                friends.Add(sorted.List[index].Who);
            }
        }
    }

    private static bool LooksSoon(WorldView world, EntityId who) =>
        world.TryFindRule(who, out EntityId rule, out Sight? sight) && sight.Period <= LongestPeriod && world.IsAwake(rule);

    private static bool IsMember(RuleContext rule, EntityId who) =>
        who != default && rule.World.Exists(who) && rule.World.TryGetGroup(who, out EntityId group) && group == rule.Owner;

    public void ReactInRole(RuleContext rule, in Harmed happened, AsMember role) => Gather(rule, role.Who, happened.Outcome.Context.Source, happened.Outcome.LifeLost, happened.Outcome.Context);

    public void ReactInRole(RuleContext rule, in Attacked happened, AsMember role) => Gather(rule, role.Who, happened.Outcome.Context.Source, happened.Outcome.LifeLost, happened.Outcome.Context);

    public void ReactInRole(RuleContext rule, in AbilityUsed happened, AsMember role)
    {
        if (happened.Target.Who == role.Who && !happened.TurnsOff)
        {
            Gather(rule, role.Who, happened.User, 0, null);
        }
    }

    private void Gather(RuleContext rule, EntityId member, EntityId source, double amount, HarmContext? harm)
    {
        WorldView world = rule.World;
        SharedAwareness shared = Parameters(rule);
        float? range = float.IsPositiveInfinity(shared.Range) ? null : shared.Range;
        if (source != default && world.Exists(source) && !IsMember(rule, source) && (world.TryGetPlace(member, out NavigationPlace from) || range is null))
        {
            _awareness.Gathering.Add(rule, rule.Id, new Gathered(
                new WeakId(member), new WeakId(source), from.Position, range, shared.Share * amount, NoticedBy.Friend, harm is { } context ? HarmMeans.Of(context) : null));
        }
    }

    // What waits would be old news once the group wakes.
    public void React(RuleContext rule, in FellAsleep happened) => _awareness.Gathering.Drop(rule);

    public void Run(RuleContext rule) => _awareness.Gathering.Tell(rule, this);

    public void FindListeners(RuleContext rule, List<Gathered> rows, List<EntityId> listeners) => rule.World.FindMembers(rule.Owner, listeners);

    public bool CanTellOf(RuleContext rule, EntityId source, in Gathered one) => !IsMember(rule, source) && (one.Harm is null || rule.World.TryGetPlace(source, out _));

    public bool Hears(RuleContext rule, EntityId listener, EntityId source, in Gathered one, out double threat)
    {
        threat = 0;
        return true;
    }

    public bool TryFindNews(RuleContext rule, EntityId listener, in Deed deed, List<Deed> deeds, in Gathered first, out MemoryChange news)
    {
        if (first.Harm is { } harm)
        {
            news = Awareness.HarmTo(listener, deed.Source, deed.Amount, deed.How, harm.ToContext(rule.World, first.To, deed.Source), deed.Nearest);
            return _awareness.IsNews(rule.World, news);
        }
        news = default;
        // Its harm says as much.
        return !HearsOfHarm(deeds, deed.Source) && _awareness.TryFindAttack(rule.World, listener, deed.Source, out news);
    }

    private static bool HearsOfHarm(List<Deed> deeds, EntityId source)
    {
        foreach (Deed deed in deeds)
        {
            if (deed.IsHeard && deed.IsHarm && deed.Source == source)
            {
                return true;
            }
        }
        return false;
    }

    // The other members who can act, unless it is about one of them. It can be about nobody, such as a noise.
    private void FindFriends(RuleContext rule, EntityId who, EntityId about, List<EntityId> friends)
    {
        WorldView world = rule.World;
        if (IsMember(rule, about))
        {
            return;
        }
        world.FindMembers(rule.Owner, friends);
        for (int index = friends.Count - 1; index >= 0; index--)
        {
            EntityId friend = friends[index];
            if (friend == who || !Hears(world, _options, Parameters(rule), who, friend))
            {
                friends.RemoveAt(index);
            }
        }
    }

    private static bool IsNear(WorldView world, EntityId who, EntityId member, float range) =>
        float.IsPositiveInfinity(range) || (world.TryGetPlace(who, out NavigationPlace from) && world.TryGetPlace(member, out _) && Awareness.IsInRange(world, from.Position, member, range));
}

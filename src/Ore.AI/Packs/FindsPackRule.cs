// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Packs;

internal enum PackTimer
{
    /// <summary>The regular looks begin.</summary>
    First,
    Look,

    /// <summary>They look as soon as it is their turn.</summary>
    Turn,

    /// <summary>They have stayed alone for long enough after they left a group, and the regular looks begin.</summary>
    Alone,
}

internal sealed class FindsPackRule(EntityDefinitions definitions, Func<WorldView, EntityId, EntityId, bool> isHostile, FactNames names, TurnKind looks)
    : Rule<FindsPack>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<MemberJoined>, IReactTo<MemberLeft>, IReactToTimer<PackTimer>
{
    private readonly EntityDefinitions _definitions = definitions;
    private readonly Func<WorldView, EntityId, EntityId, bool> _isHostile = isHostile;
    private readonly FactNames _names = names;
    private readonly TurnKind _looks = looks;

    protected override Lifetime? GetLifetime(FindsPack parameters) => Lifetime.UntilRemoved;

    // For whoever got it from a nest and is made again without it.
    protected override bool IsLasting(FindsPack parameters) => true;

    protected override StackId? GetStack(FindsPack parameters) => new("ai:finds-pack");

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<FindsPack> arriving) => StackAnswer.Replace;

    protected override string? FindFault(FindsPack parameters) =>
        !(parameters.Within > 0 && float.IsFinite(parameters.Within)) ? "'within' is above 0"
        : parameters.Most < 2 ? "'most' is 2 or more"
        : !(parameters.Every > 0 && float.IsFinite(parameters.Every)) ? "'every' is above 0"
        : parameters.FirstAfter is not (null or (>= 0 and < float.PositiveInfinity)) ? "'firstAfter' is 0 or more"
        : !(parameters.RejoinsAfter >= 0 && float.IsFinite(parameters.RejoinsAfter)) ? "'rejoinsAfter' is 0 or more"
        : ReadsAnother(parameters.With) ? "'with' reads only the other, without a role"
        : ReadsAnother(parameters.Leads) ? "'leads' reads only the owner, without a role"
        : null;

    private bool ReadsAnother(Condition? condition) => condition is not null && _names.RolesIn(condition).Any(static role => role != FactNames.Owner);

    protected override Refusal? Check(FindsPack parameters, EntityId owner, WorldView world) =>
        parameters.Every * world.TicksPerSecond >= 1 ? null : Mistakes.Mistake("nobody looks about as often as {Subject}", subject: parameters);

    // Those who come together look one after the other.
    public void React(RuleContext rule, in Attached happened)
    {
        FindsPack finds = Parameters(rule);
        float untilRegular = (float)(rule.Random.NextDouble() * finds.Every);
        if (finds.FirstAfter is { } seconds)
        {
            rule.StartTimer(PackTimer.Turn, seconds);
            untilRegular += seconds;
        }
        rule.StartTimer(PackTimer.First, untilRegular);
    }

    // Whoever is made again from a record hears only this, and is in no group. Many wake in the same step, such as those of a region.
    public void React(RuleContext rule, in Awoke happened)
    {
        if (!rule.World.TryGetGroup(rule.Owner, out _) && !StaysAlone(rule.World, rule.Id))
        {
            rule.StartTimer(PackTimer.Turn, 0);
            rule.StartTimer(PackTimer.First, (float)(rule.Random.NextDouble() * Parameters(rule).Every));
        }
    }

    public void React(RuleContext rule, in MemberJoined happened)
    {
        if (happened.Who != rule.Owner)
        {
            return;
        }
        rule.StopTimer(PackTimer.First);
        rule.StopTimer(PackTimer.Look);
        rule.StopTimer(PackTimer.Turn);
        rule.StopTimer(PackTimer.Alone);
        FindsPack finds = Parameters(rule);
        WorldView world = rule.World;
        if (finds.Leads is { } leads && IsPackOf(world, happened.Group, finds) && Holds(world, rule.Owner, leads)
            && !(world.GetLeader(happened.Group) is var leader && leader != default && leader != rule.Owner && Holds(world, leader, leads)))
        {
            rule.SetLeader(new SetLeader(happened.Group, rule.Owner)).MayBeRefused();
        }
    }

    public void React(RuleContext rule, in MemberLeft happened)
    {
        if (happened.Who == rule.Owner && !rule.World.TryGetGroup(rule.Owner, out _))
        {
            rule.StartTimer(PackTimer.Alone, Parameters(rule).RejoinsAfter);
        }
    }

    public void ReactToTimer(RuleContext rule, PackTimer timer, int times)
    {
        if (rule.World.TryGetGroup(rule.Owner, out _))
        {
            rule.StopTimer(PackTimer.Look);
            return;
        }
        if (timer == PackTimer.Turn && !rule.TryTakeTurn(_looks))
        {
            rule.StartTimer(PackTimer.Turn, 1f / rule.World.TicksPerSecond);
            return;
        }
        if (timer is PackTimer.First or PackTimer.Alone)
        {
            rule.StartTimer(PackTimer.Look, Parameters(rule).Every, repeat: true);
        }
        // This is the look that they wait for.
        rule.StopTimer(PackTimer.Turn);
        Look(rule);
    }

    private void Look(RuleContext rule)
    {
        WorldView world = rule.World;
        EntityId owner = rule.Owner;
        if (!world.IsUp(owner) || !world.TryGetPlace(owner, out NavigationPlace place))
        {
            return;
        }
        FindsPack finds = Parameters(rule);
        using RentedList<EntityId> near = new();
        world.FindNear(place.Position, finds.Within, near.List);
        EntityId pack = default, friend = default;
        float toPack = float.PositiveInfinity, toFriend = float.PositiveInfinity;
        foreach (EntityId other in near.List)
        {
            if (other == owner || !world.IsUp(other))
            {
                continue;
            }
            float distance = Vector3.DistanceSquared(place.Position, world.GetPlace(other).Position);
            bool isMember = world.TryGetGroup(other, out EntityId group);
            // A pack goes before somebody alone, however far it is.
            if (isMember ? distance < toPack && IsPackOf(world, group, finds) && HasRoom(world, group, finds.Most) && MayJoin(world, owner, other, finds)
                : pack == default && distance < toFriend && LooksForTheSame(world, other, finds) && MayJoin(world, owner, other, finds))
            {
                (pack, toPack) = isMember ? (group, distance) : (pack, toPack);
                (friend, toFriend) = isMember ? (friend, toFriend) : (other, distance);
            }
        }
        if (pack != default)
        {
            Join(rule, owner, pack);
        }
        else if (friend != default)
        {
            pack = Make(rule, finds);
            Join(rule, owner, pack);
            Join(rule, friend, pack);
        }
    }

    // Once for each pack.
    [IgnoreAllocation]
    private EntityId Make(RuleContext rule, FindsPack finds) => rule.Create(_definitions.Make(finds.What.Definition), Lasts.ByItself);

    // Once for each who joins.
    [IgnoreAllocation]
    private static void Join(RuleContext rule, EntityId who, EntityId pack) => rule.Attach(new Attach(who, new Member(pack)), out _).MayBeRefused();

    private bool MayJoin(WorldView world, EntityId owner, EntityId other, FindsPack finds) =>
        !_isHostile(world, owner, other) && !_isHostile(world, other, owner)
        && (finds.With is not { } with || Holds(world, other, with))
        && (world.FindParameters<FindsPack>(other)?.With is not { } withOther || Holds(world, owner, withOther))
        && world.IsClear(owner, other, SolidFor.Sight);

    private bool IsPackOf(WorldView world, EntityId group, FindsPack finds) =>
        _definitions.TryGet(world, group, out EntityDefinition? definition) && definition.Id == finds.What.Id;

    private static bool LooksForTheSame(WorldView world, EntityId other, FindsPack finds) =>
        world.TryFindRule(other, out EntityId rule, out FindsPack? others, alsoIdle: false) && others.What.Id == finds.What.Id && !StaysAlone(world, rule);

    private static bool StaysAlone(WorldView world, EntityId rule) => world.GetSecondsOfTimer(rule, PackTimer.Alone) is not null;

    private static bool HasRoom(WorldView world, EntityId group, int most)
    {
        using RentedList<EntityId> members = new();
        world.FindMembers(group, members.List);
        int alive = 0;
        foreach (EntityId member in members.List)
        {
            alive += world.IsDead(member) ? 0 : 1;
        }
        return alive < most;
    }

    private bool Holds(WorldView world, EntityId who, Condition condition)
    {
        FactScope scope = FactScope.Rent(_names, world, (FactNames.Owner, who));
        bool holds = condition.Holds(scope);
        scope.Return();
        return holds;
    }
}

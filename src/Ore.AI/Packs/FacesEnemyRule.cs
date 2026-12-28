// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Targets;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Packs;

// Its state is whom the group faces.
internal sealed class FacesEnemyRule(Awareness awareness, Operation<FaceFormation, FormationFaced> face, Func<WorldView, EntityId, EntityId, bool> isHostile)
    : Rule<FacesEnemy, WeakId>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<LeaderChanged>, IReactTo<Ended>, IReactToTimer<PackTimer>
{
    // By how much the score of another has to be higher before the group turns to them. Turning takes the whole formation along, so it is more than for one actor.
    private const double TurnMargin = 0.27;

    // In metres. Nearer than this there is no direction.
    private const float LeastWay = 0.1f;

    // Whom a look has found already.
    [ThreadStatic]
    private static HashSet<EntityId>? _found;

    private readonly Awareness _awareness = awareness;
    private readonly Operation<FaceFormation, FormationFaced> _face = face;
    private readonly Func<WorldView, EntityId, EntityId, bool> _isHostile = isHostile;

    protected override StackId? GetStack(FacesEnemy parameters) => new("ai:faces-enemy");

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<FacesEnemy> arriving) => StackAnswer.Replace;

    protected override string? FindFault(FacesEnemy parameters) => parameters.Every > 0 && float.IsFinite(parameters.Every) ? null : "'every' is above 0";

    protected override Refusal? Check(FacesEnemy parameters, EntityId owner, WorldView world) =>
        !world.IsGroup(owner) ? Mistakes.Mistake("it is not a group")
            : parameters.Every * world.TicksPerSecond >= 1 ? null
            : Mistakes.Mistake("nobody looks about as often as {Subject}", subject: parameters);

    public void React(RuleContext rule, in Attached happened) => Begin(rule);

    public void React(RuleContext rule, in Awoke happened) => Begin(rule);

    public void React(RuleContext rule, in LeaderChanged happened) => Look(rule);

    public void React(RuleContext rule, in Ended happened) => rule.Request(_face, new FaceFormation(rule.Owner, null)).MayBeRefused();

    public void ReactToTimer(RuleContext rule, PackTimer timer, int times) => Look(rule);

    private void Begin(RuleContext rule)
    {
        rule.StartTimer(PackTimer.Look, Parameters(rule).Every, repeat: true);
        Look(rule);
    }

    private void Look(RuleContext rule)
    {
        WorldView world = rule.World;
        EntityId leader = world.GetLeader(rule.Owner);
        EntityId faced = default;
        float? facing = null;
        if (leader != default && !world.IsAway(leader) && world.TryGetPlace(leader, out NavigationPlace from))
        {
            using RentedList<KnownOther> enemies = new();
            HashSet<EntityId> found = _found ??= [];
            found.Clear();
            FindEnemies(world, leader, enemies.List, found, onlyThreats: true);
            if (enemies.List.Count == 0)
            {
                using RentedList<EntityId> members = new();
                world.FindMembers(rule.Owner, members.List);
                foreach (EntityId member in members.List)
                {
                    FindEnemies(world, member, enemies.List, found, onlyThreats: false);
                }
            }
            if (enemies.List.Count > 0)
            {
                world.TryResolve(State(rule), out EntityId present);
                KnownOther chosen = Choose(enemies.List, from.Position, present);
                Vector3 way = chosen.Place.Position - from.Position;
                if (new Vector2(way.X, way.Z).Length() < LeastWay)
                {
                    return;
                }
                (faced, facing) = (chosen.Other, MathF.Atan2(way.X, way.Z));
            }
        }
        SetState(rule, new WeakId(faced));
        rule.Request(_face, new FaceFormation(rule.Owner, facing)).MayBeRefused();
    }

    private static KnownOther Choose(List<KnownOther> enemies, Vector3 from, EntityId present)
    {
        double greatest = 0;
        float reach = 0;
        foreach (KnownOther enemy in enemies)
        {
            greatest = Math.Max(greatest, enemy.Threat);
            reach = Math.Max(reach, DistanceTo(enemy));
        }
        KnownOther best = default;
        double highest = double.NegativeInfinity;
        foreach (KnownOther enemy in enemies)
        {
            double score = EnemyScores.GetUsual(enemy.Threat, greatest, DistanceTo(enemy), reach) + (enemy.Other == present ? TurnMargin : 0);
            if (score > highest)
            {
                (best, highest) = (enemy, score);
            }
        }
        return best;

        float DistanceTo(in KnownOther enemy) => Vector3.Distance(from, enemy.Place.Position);
    }

    // Adds those whom the observer knows and who are not in the list yet. What others than the leader feel is no threat to the leader.
    private void FindEnemies(WorldView world, EntityId observer, List<KnownOther> enemies, HashSet<EntityId> found, bool onlyThreats)
    {
        using RentedList<KnownOther> known = new();
        _awareness.FindKnown(world, observer, known.List);
        foreach (KnownOther other in known.List)
        {
            if (other.Other != default && (!onlyThreats || other.Threat > 0) && !found.Contains(other.Other) && world.IsUp(other.Other) && _isHostile(world, observer, other.Other))
            {
                found.Add(other.Other);
                enemies.Add(onlyThreats ? other : other with { Threat = 0 });
            }
        }
    }
}

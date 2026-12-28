// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.AI.Targets;

/// <summary>What the names of a choice against enemies give while a formula about one of them is read.</summary>
internal sealed class EnemyNames
{
    // Of nobody. They keep the names out of formulas that are not about a known enemy, or that have nothing to give for them.
    public const string Role = "known enemy";
    public const string RoleOfShare = "greatest threat among the enemies";
    public const string RoleOfNearness = "enemy within a distance";

    // A formula is read at once and asks for no other enemy, so one is enough.
    [ThreadStatic]
    private static EnemyNames? _lent;

    private double _threat, _threatShare, _nearness, _secondsSinceThreat;
    private bool _isAttackedByLeader, _isSeen;
    private EntityId _actor, _who, _leader;
    private BrainOptions? _options;

    public static EnemyNames Of(EntityId actor, in KnownEnemy enemy, float reach, double greatestThreat, BrainOptions options)
    {
        EnemyNames lent = _lent ??= new EnemyNames();
        lent._threat = enemy.Threat;
        lent._threatShare = greatestThreat > 0 ? enemy.Threat / greatestThreat : 0;
        lent._nearness = NearnessOf(enemy.Distance, reach);
        lent._secondsSinceThreat = enemy.SecondsSinceThreat;
        lent._isAttackedByLeader = enemy.IsAttackedByLeader;
        lent._isSeen = enemy.IsSeen;
        (lent._actor, lent._who, lent._leader, lent._options) = (actor, enemy.Who, enemy.Leader, options);
        return lent;
    }

    /// <summary>1 beside the actor, and 0 at the reach and beyond it.</summary>
    public static double NearnessOf(float distance, float reach) => reach > 0 ? Math.Max(0, 1 - (distance / reach)) : 0;

    // Looked up only for a formula that reads it.
    private double FindThreatToLeader(WorldView world) =>
        _leader != default && _options!.Awareness.TryGetKnown(world, _leader, _who, out KnownOther known) ? known.Threat : 0;

    private double FindAttackRoom(WorldView world) => _options!.Orders.GetAttackRoom(world, _who, _actor);

    /// <summary>What is wrong with the names that a formula about a known enemy reads, or null.</summary>
    /// <param name="what">What the formula is called in the text.</param>
    /// <param name="roles">What it reads.</param>
    /// <param name="namesSource">Whether it names the source itself.</param>
    /// <param name="hasShare">Whether the greatest threat is known.</param>
    public static string? FindFault(string what, IReadOnlySet<string> roles, bool namesSource, bool hasShare) =>
        !hasShare && roles.Contains(RoleOfShare) ? $"{what} cannot read 'threat_share', since it decides among whom the greatest threat is found"
        : namesSource || roles.Any(static role => role is not (FactNames.Owner or CombatRules.Source or CombatRules.Target or Role or RoleOfShare or RoleOfNearness))
            ? $"{what} reads a role that is not there: there are only the actor, without a role, and the '{CombatRules.Target}'"
        : null;

    public static void AddTo(FactNames names)
    {
        names.AddRole(CombatRules.Source);
        names.AddRole(CombatRules.Target);
        Add("threat", FormulaType.Number, [Role], static enemy => enemy._threat);
        Add("threat_share", FormulaType.Number, [Role, RoleOfShare], static enemy => enemy._threatShare);
        Add("nearness", FormulaType.Number, [Role, RoleOfNearness], static enemy => enemy._nearness);
        Add("seconds_since_threat", FormulaType.Number, [Role], static enemy => enemy._secondsSinceThreat);
        Add("attacked_by_leader", FormulaType.Flag, [Role], static enemy => enemy._isAttackedByLeader ? 1 : 0);
        Add("in_sight", FormulaType.Flag, [Role], static enemy => enemy._isSeen ? 1 : 0);
        names.AddName(new GameName("threat_to_leader", FormulaType.Number, static scope => scope.About is EnemyNames enemy ? (float)enemy.FindThreatToLeader(scope.World) : 0) { Roles = [Role] });
        names.AddName(new GameName("attack_room", FormulaType.Number, static scope => scope.About is EnemyNames enemy ? (float)enemy.FindAttackRoom(scope.World) : 0) { Roles = [Role] });

        void Add(string name, FormulaType type, string[] roles, Func<EnemyNames, double> read) =>
            names.AddName(new GameName(name, type, scope => scope.About is EnemyNames enemy ? (float)read(enemy) : 0) { Roles = roles });
    }
}

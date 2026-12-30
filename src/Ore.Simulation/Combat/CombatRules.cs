// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Adds what conditions about blows read, and the rule that gives a bonus by them.</summary>
public static class CombatRules
{
    /// <summary>The role of who strikes, in the condition of a <see cref="HarmBonus"/>.</summary>
    public const string Source = "source";

    /// <summary>The role of who is struck.</summary>
    public const string Target = "target";

    /// <summary>Adds the rules <c>ore:harm-bonus</c>, <c>ore:weapon-harm</c> and <c>ore:weapon-number</c>, the roles <c>source</c> and <c>target</c>, and these names:
    /// <list type="bullet">
    /// <item><c>bearing</c>: where the source is seen from the target, in radians from 0 in front of it to π behind it;</item>
    /// <item><c>behind</c>: whether the bearing is beyond <paramref name="behindRadians"/>;</item>
    /// <item><c>height</c>: how far the ground under the source is above that under the target, in metres;</item>
    /// <item><c>distance</c>: how far these two are apart, in metres;</item>
    /// <item><c>life_share</c> of each role and of the owner: the life left, where 1 is full;</item>
    /// <item><c>is_down</c> of each role and of the owner: whether they are down, and not dead.</item>
    /// <item><c>seconds_since_down</c> of each role and of the owner: how long ago they went down for the last time, see <see cref="Life.GetSecondsSinceDown"/>.</item>
    /// </list>
    /// A formula that reads the first four has to fill both roles. In an ability its user is the source.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="life">The life of the game.</param>
    /// <param name="behindRadians">The bearing beyond which the source is behind.</param>
    public static void AddHarmBonuses(this GameSetup setup, Life life, float behindRadians = 3 * MathF.PI / 4)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(life);
        ArgumentOutOfRangeException.ThrowIfNegative(behindRadians);
        FactNames names = setup.Facts;
        names.AddRole(Source);
        names.AddRole(Target);
        string[] both = [Source, Target];
        names.AddName(new GameName("bearing", FormulaType.Number, static scope => Bearing(scope)) { Roles = both });
        names.AddName(new GameName("behind", FormulaType.Flag, scope => Bearing(scope) > behindRadians ? 1 : 0) { Roles = both });
        names.AddName(new GameName("height", FormulaType.Number, static scope => Between(scope).Y) { Roles = both });
        names.AddName(new GameName("distance", FormulaType.Number, static scope => Between(scope).Length()) { Roles = both });
        names.AddName(new ActorName("life_share", FormulaType.Number, (world, who) => (float)LifeShare(world, who, life)) { IsSteady = false });
        names.AddName(new ActorName("is_down", FormulaType.Flag, (world, who) => world.Has(who, life) && life.GetCondition(world, who) == LifeCondition.Down ? 1 : 0) { IsSteady = false });
        names.AddName(new ActorName("seconds_since_down", FormulaType.Number, (world, who) => (float)life.GetSecondsSinceDown(world, who)) { IsSteady = false });
        setup.Rules.AddEngineRule(HarmBonusRule.Name, 1, new HarmBonusRule(names, life.Kinds));
        setup.Rules.AddEngineRule(WeaponHarmRule.Name, 1, new WeaponHarmRule(names, () => setup.Entities));
        setup.Rules.AddEngineRule(WeaponNumberBonusRule.Name, 1, new WeaponNumberBonusRule(names));
    }

    /// <summary>Adds what harms and heals without a blow: the rules <c>ore:harm-over-time</c> and <c>ore:heal-over-time</c>, those that protect somebody,
    /// <c>ore:absorbs</c> and <c>ore:shares-harm</c>, the role <c>source</c>, the names <c>life_coming</c> and <c>shield_left</c>, and the commands
    /// <c>harm {who} {amount} {kind} {source}</c>, of which the last two may be left out, and <c>heal {who} {amount} {source}</c>, of which the last may be.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="life">The life of the game.</param>
    public static void AddLifeEffects(this GameSetup setup, Life life)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(life);
        setup.Facts.AddRole(Source);
        setup.Facts.AddActorNumber("life_coming", (world, who) => (float)world.GetComing(who, life));
        setup.Facts.AddActorNumber("shield_left", static (world, who) => (float)world.GetShield(who).Left);
        setup.Rules.AddEngineRule(HarmOverTimeRule.Name, 1, new HarmOverTimeRule(setup.Facts, life), RuleForms.Default.OverTimeState);
        setup.Rules.AddEngineRule(HealOverTimeRule.Name, 1, new HealOverTimeRule(setup.Facts, life, FindAmount), RuleForms.Default.OverTimeState);
        TellOperation<ShieldBroken> tellBroken = new(static broken => broken.Who);
        setup.Rules.AddOperation("combat:shield-broken", tellBroken);
        setup.Rules.AddEngineRule(AbsorbsRule.Name, 1, new AbsorbsRule(setup.Facts, life, tellBroken), RuleForms.Default.AbsorbsState);
        setup.Rules.AddEngineRule(SharesHarmRule.Name, 1, new SharesHarmRule(setup.Facts, life));
        setup.Commands.Add(
            "harm",
            [
                CommandParameter.Somebody("who"),
                CommandParameter.Formula("amount", least: 0),
                CommandParameter.Known("kind", "a kind of harm", name => DefinitionId.TryCreate(name, out DefinitionId kind) && life.Kinds?.Knows(kind) != false).AsOptional(),
                CommandParameter.Somebody("source").AsPresent().AsOptional(),
            ],
            life.Harm,
            call =>
            {
                DefinitionId kind = call.FindText("kind") is { } name ? new DefinitionId(name) : default;
                EntityId source = SourceOf(call);
                return new Harm(call["who"], HarmKinds.GetDealtAmount(life.Kinds, call.World, source, kind, call.GetNumber("amount")), kind) { Source = source, Ability = call.Ability, IsReaction = call.IsReaction };
            });
        setup.Commands.Add(
            "heal",
            [CommandParameter.Somebody("who"), CommandParameter.Formula("amount", least: 0), CommandParameter.Somebody("source").AsOptional()],
            life.Heal,
            static call => new Heal(call["who"], call.GetNumber("amount")) { Source = SourceOf(call), Ability = call.Ability });
        setup.Commands.MarkAsKeepingNothing("harm");
        setup.Commands.MarkAsKeepingNothing("heal");

        static EntityId SourceOf(CommandCall call) => call.Has("source") ? call["source"] : call.Source;

        // By the name in content, or by that in a save for one that the game declares itself.
        Amount? FindAmount(string name) => setup.Amounts?.ByName.GetValueOrDefault(name) ?? setup.Rules.FindAmount(name);
    }

    /// <summary>Adds the file of content with the steps of a blow and the limits of resistance, and the kinds of mitigation step
    /// <c>armour</c>, <c>share</c> and <c>threshold</c>. Without the file, a blow hits or misses and nothing lowers it but resistance.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="path">The file, which a mod can replace.</param>
    /// <param name="make">With the file and the names that its formulas read, makes steps of the game's own from the file, or null for <see cref="BlowSteps"/>.</param>
    /// <returns>The steps, for <see cref="RuleSchemaBuilder.AddLife"/>.</returns>
    public static BlowSteps AddBlowSteps(this GameSetup setup, string path = "combat/blows.json", Func<ContentRecord<BlowSettings>, FactNames, BlowSteps>? make = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        setup.Facts.AddRole(Source);
        setup.Facts.AddRole(Target);
        ContentRecord<BlowSettings> record = setup.Content.AddRecord<BlowSettings>(path, optional: true);
        setup.Content.AddVariant<MitigationStep, ArmourStep>("armour");
        setup.Content.AddVariant<MitigationStep, ShareStep>("share");
        setup.Content.AddVariant<MitigationStep, ThresholdStep>("threshold");
        setup.AddLastStep(() => record.ValueOrDefault is { } settings
            ? settings.FindFaults(setup.Facts).Select(fault => new ContentProblem
            {
                Path = record.Path,
                Code = ContentErrors.Invalid,
                Message = fault.Fault,
                JsonPath = fault.Member,
            })
            : []);
        return make?.Invoke(record, setup.Facts) ?? new BlowSteps(record, setup.Facts);
    }

    /// <summary>Adds the file of content that says what a fall does to whoever fell, in <see cref="FallHarm"/>, and the names <c>fall_height</c>, <c>fall_speed</c>
    /// and <c>impact_speed</c>, which only its formulas can read.
    /// Without the file, a fall does no harm.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="life">The life of the game.</param>
    /// <param name="path">The file, which a mod can replace.</param>
    /// <exception cref="ArgumentException">It is added already.</exception>
    public static void AddFallHarm(this GameSetup setup, Life life, string path = "combat/falls.json")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(life);
        if (setup.Rules.FallHarms is not null)
        {
            throw new ArgumentException("The harm of falls is added already.", nameof(setup));
        }
        FallHarms harms = new(setup.Facts, life, setup.Content.AddRecord<FallHarm>(path, optional: true));
        setup.Facts.AddName(new GameName(FallHarms.HeightName, FormulaType.Number, static scope => scope.About is FallHarms.Fall fall ? fall.Height : 0) { Roles = [FallHarms.FallRole] });
        setup.Facts.AddName(new GameName(FallHarms.SpeedName, FormulaType.Number, static scope => scope.About is FallHarms.Fall fall ? fall.Speed : 0) { Roles = [FallHarms.FallRole] });
        setup.Facts.AddName(new GameName(FallHarms.ImpactSpeedName, FormulaType.Number, static scope => scope.About is FallHarms.Impact impact ? impact.Speed : 0) { Roles = [FallHarms.ImpactRole] });
        setup.Facts.AddRole(FallHarms.OtherRole);
        setup.Rules.FallHarms = harms;
        setup.AddLastStep(harms.FindProblems);
    }

    /// <summary>Adds the rule <c>ore:hold</c> for these conditions, which content attaches, such as an ability that reacts to a hit.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="conditions">The conditions that hold their target, such as stunned or frozen.</param>
    public static void AddHolds(this GameSetup setup, params IReadOnlyList<ConditionKind> conditions)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(conditions);
        if (conditions.FirstOrDefault(static condition => !condition.Options.HoldsTarget) is { } other)
        {
            throw new ArgumentException($"'{other.Name}' does not hold its target.", nameof(conditions));
        }
        HoldRule holds = new([.. conditions]);
        setup.Rules.AddEngineRule(HoldRule.Name, 1, holds);
        setup.Rules.AddEngineRule(HeldRule.Name, 1, new HeldRule(holds));
    }

    /// <summary>Copies of the bonuses of a source and of what it wears, for a blow that leaves it, such as a shot, to carry as its own rules. Their
    /// conditions then read the target where the blow lands, and where it left from in place of where the source stands.</summary>
    /// <param name="world">The world.</param>
    /// <param name="source">Who shoots.</param>
    /// <param name="from">Where the blow leaves from, see <see cref="BlowStart.Of"/>.</param>
    public static IReadOnlyList<HarmBonus> CarryBonuses(WorldView world, EntityId source, BlowStart from)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Exists(source))
        {
            return [];
        }
        using RentedList<(EntityId Rule, EntityId Owner, HarmBonus Bonus)> rules = new();
        world.FindActing(source, rules.List);
        List<HarmBonus>? carried = null;
        foreach ((_, _, HarmBonus bonus) in rules.List)
        {
            if (bonus.From is null)
            {
                (carried ??= []).Add(bonus with { From = from });
            }
        }
        return carried ?? (IReadOnlyList<HarmBonus>)[];
    }

    /// <summary>Whether a formula reads nobody but the <see cref="FactNames.Owner"/> and the <see cref="Source"/>. It is asked for each dose and shield that begins.</summary>
    internal static bool ReadsOnlyOwnerAndSource(FactNames names, Formula formula)
    {
        IReadOnlySet<string> roles = names.RolesIn(formula);
        return roles.Count == (roles.Contains(FactNames.Owner) ? 1 : 0) + (roles.Contains(Source) ? 1 : 0);
    }

    // From the target to where the blow came from: the source, or where a blow that carries a copy left from.
    private static Vector3 Between(FactScope scope)
    {
        if (!scope.World.TryGetTarget(scope[Target], out TargetShape target))
        {
            return default;
        }
        Vector3 from;
        bool isFromGround = true;
        if (scope.World.PerWorld<BlowOrigin>().Place is { } start)
        {
            isFromGround = start.Ground is not null;
            from = start.Point with { Y = start.Ground ?? start.Point.Y };
        }
        else
        {
            // An ability has a user in place of a source.
            if (!scope.World.TryGetPlace(scope[scope.Has(Source) ? Source : AbilityPlan.User], out NavigationPlace source))
            {
                return default;
            }
            from = source.Position;
        }
        return from - (isFromGround && !target.IsVolume ? target.Bottom : target.GetStruckPoint(from));
    }

    private static float Bearing(FactScope scope)
    {
        Vector3 between = Between(scope);
        if (between.X == 0 && between.Z == 0)
        {
            return 0;
        }
        EntityId target = scope[Target];
        float facing = scope.World.IsVolume(target) ? scope.World.GetVolume(target).Shape.Facing : scope.World.GetFacing(target);
        return MathF.Abs(Turning.Normalize(MathF.Atan2(between.X, between.Z) - facing));
    }

    private static double LifeShare(WorldView world, EntityId who, Life life) =>
        world.Has(who, life) ? world.Get(who, life) / life.GetMaximum(world, who) : 0;
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Abilities.Bars;
using Ore.Simulation.Amounts;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The setup call for abilities.</summary>
public static class AbilityRules
{
    /// <summary>Adds abilities from the content, the rules <c>abilities:known</c> and <c>abilities:change</c>, and the command
    /// <c>use {who} {ability} {target}</c>, which uses an ability once and is done when that has ended. The target is somebody, or a volume of a
    /// level for a point. Cooldowns need <see cref="Things.ClockRules.AddClocks"/>.</summary>
    /// <exception cref="ArgumentException">They are added already, or the actions are not in a line.</exception>
    public static Abilities AddAbilities(this GameSetup setup, AbilityOptions options) => setup.AddAbilities<AbilityDefinition>(options);

    /// <summary>Adds the rule <c>abilities:bar</c>, with which somebody has an action bar.</summary>
    /// <param name="setup">The game, after <see cref="AddAbilities(GameSetup, AbilityOptions)"/>.</param>
    /// <param name="attack">The mark of the abilities that are an attack, for <see cref="BarActionKind.Attack"/>.</param>
    /// <exception cref="InvalidOperationException">The game has no abilities yet.</exception>
    public static ActionBars AddActionBars(this GameSetup setup, string attack = "attack")
    {
        ArgumentNullException.ThrowIfNull(setup);
        Abilities abilities = setup.Abilities ?? throw new InvalidOperationException("The abilities are added before the action bars.");
        ActionBars bars = new(abilities, setup.Rules.States.AddList("abilities:bar-places", 1, BarForms.Default.BarPlace, isLasting: true),
            setup.Rules.States.AddList("abilities:bar-stored", 1, StoredForms.Default.StoredPlace, isLasting: true), new(attack));
        setup.Rules.AddOperation("abilities:put-on-bar", bars.Put);
        setup.Rules.AddOperation("abilities:ready-on-bar", bars.Ready);
        setup.Rules.AddOperation("abilities:move-on-bar", bars.Move);
        setup.Rules.AddOperation("abilities:store-ready", bars.Store);
        setup.Rules.AddOperation("abilities:recall-ready", bars.Recall);
        setup.Rules.AddOperation("abilities:settle-bar", bars.Settle);
        setup.Rules.AddRule(ActionBarRule.Name, 1, new ActionBarRule(bars));
        return bars;
    }

    /// <inheritdoc cref="AddAbilities(GameSetup, AbilityOptions)"/>
    /// <typeparam name="T">The game's own kind of definition.</typeparam>
    public static Abilities AddAbilities<T>(this GameSetup setup, AbilityOptions options)
        where T : AbilityDefinition
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Actions.IsLine)
        {
            throw new ArgumentException($"'{options.Actions}' is not a line, in which one action waits for the other.", nameof(options));
        }
        if (options.Actions == options.Orders.Line)
        {
            throw new ArgumentException($"'{options.Actions}' is the line of the orders, in which an ability would wait for its own order.", nameof(options));
        }
        if (!(options.SpareRange >= 0 && float.IsFinite(options.SpareRange)) || !(options.SpareShare >= 0 && float.IsFinite(options.SpareShare)) || !(options.LeastShare is >= 0 and <= 1))
        {
            throw new ArgumentException("The spare range is in metres, its share of the range is not below 0, and the least share is from 0 to 1.", nameof(options));
        }
        if (options.SettlesAt is not (>= 0 and <= 1) || options.MoveEndsUntil is not (>= 0 and <= 1))
        {
            throw new ArgumentException("The reach settles, and a walk ends a use until, a share of the wind-up from 0 to 1.", nameof(options));
        }
        if (!(options.PriceWaitSeconds > 0 && float.IsFinite(options.PriceWaitSeconds)))
        {
            throw new ArgumentException("An order waits for its price for more than 0 seconds.", nameof(options));
        }
        Abilities? abilities = null;
        DefinitionCatalog<T> catalog = setup.Content.AddDefinitions<T>(options.Folder, optional: true, check: ability => abilities!.FindFaults(ability));
        abilities = new Abilities(options, setup.Facts, setup.Commands, Find)
        {
            GetAmounts = () => setup.Amounts,
            HasCooldowns = () => setup.Rules.HasRule("things:cooldown"),
            IsAnswered = name => catalog.All.Any(ability => ability.On.Contains(name)),
            GetAll = () => catalog.All,
            CanGiveOverTime = () => setup.Rules.HasRule(HealOverTimeRule.Name),
            Weapons = new ContentWeapons(options.Entities, setup.Facts, () => setup.Hands),
        };
        setup.Abilities = abilities;
        options.Orders.Actions = options.Actions;
        setup.AddLastStep(() => setup.Content.FindAll<AmountDefinition>()
            .Where(one => options.Amounts.Keys.Contains(one.Value.Id.Value, StringComparer.OrdinalIgnoreCase))
            .Select(static one => one.Problem($"The game gives the abilities an amount '{one.Value.Id}' of its own.", ".id")));
        setup.AddLastStep(() => setup.Content.FindAll<Deflects>(nested: true).SelectMany(
            one => FindMarksOfNoShot(one.Value, catalog.All),
            static (one, mark) => one.Problem($"No ability with the mark '{mark}' shoots, so there is nothing to turn away.")));
        setup.AddLastStep(() => setup.Content.FindAll<EntityDefinition>().Where(static one => one.Value.Volume is not null).SelectMany(
            static one => one.Value.Rules.Values.OfType<Deflects>().Select(DeflectsRule.FindFaultOnVolume).OfType<string>(),
            static (one, fault) => one.Problem($"It cannot turn shots away like that: {fault}.", ".rules")));
        setup.AddLastStep(() => setup.Content.FindAll<Guarded>(nested: true).SelectMany(
            one => FindUnknown(one.Value.Marks.Concat(one.Value.ExceptMarks)),
            static (one, mark) => one.Problem($"No ability has the mark '{mark}', so nobody steps in for one.")));
        DefinitionId[] numbers = [.. AbilityNumbers.All, .. options.Numbers];
        setup.AddLastStep(() => setup.Content.FindAll<ChangeAbilities>(nested: true).Where(one => !numbers.Contains(one.Value.What))
            .Select(one => one.Problem($"Abilities have no number '{one.Value.What}' to change. They have {string.Join(", ", numbers)}.", ".what")));
        setup.AddLastStep(() => setup.Content.FindAll<ChangeAbilities>(nested: true).SelectMany(
            one => FindUnknown(one.Value.Marks), static (one, mark) => one.Problem($"No ability has the mark '{mark}', so nothing of one changes.", ".marks")));
        setup.AddLastStep(() => setup.Content.FindAll<ReplacesNextUse>(nested: true).SelectMany(
            one => one.Value.Of.Where(mark => !catalog.All.Any(ability => ability.Repeats && ability.HasAnyMark([mark]))),
            static (one, mark) => one.Problem($"No ability that repeats has the mark '{mark}', so no use of one is replaced.", ".of")));
        setup.AddLastStep(() => setup.Content.FindAll<AbilityHits>(nested: true).SelectMany(
            one => FindUnknown(one.Value.Marks.Concat(one.Value.ExceptMarks)), static (one, mark) => one.Problem($"No ability has the mark '{mark}', so no blow comes from one.")));
        setup.AddLastStep(() => setup.Content.FindAll<AvoidanceStep>(nested: true).SelectMany(
            one => FindUnknown(one.Value.Marks.Concat(one.Value.ExceptMarks)), static (one, mark) => one.Problem($"No ability has the mark '{mark}', so no blow comes from one.")));
        setup.AddLastStep(() => setup.Content.FindAll<T>().SelectMany(
            one => one.Value.EndedBy.Where(mark => !catalog.All.Any(ability => ability.Id != one.Value.Id && ability is { IsImmediate: false, On.Count: 0 } && ability.HasAnyMark([mark]))),
            static (one, mark) => one.Problem($"No other ability that takes its turn in the orders has the mark '{mark}', so none ends it.", ".endedBy")));
        setup.Facts.AddRole(AbilityPlan.User);
        setup.Facts.AddRole(AbilityPlan.Target);
        setup.Facts.AddRole(AbilityPlan.Maker);
        setup.Facts.AddRole(AbilityPlan.Held);
        setup.Facts.AddRole(ItemInUse.RoleName);
        AddNumberOfItem("left", static item => item.Left);
        AddNumberOfItem("count", static item => item.Count);
        AddNumberOfItem("offered", static item => item.Offered);
        setup.Facts.AddName(new GameName(ChainTurn.Name, FormulaType.Number, static scope => scope.Lent is ChainTurn turn ? turn.Number : 0) { Roles = [ChainTurn.RoleName] });
        setup.Facts.AddName(new GameName(DrawnNumber.Name, FormulaType.Number, static scope => (float)scope.Drawn) { Roles = [DrawnNumber.RoleName] });
        AddNumberOfHarm("done", static harm => harm.Done);
        AddNumberOfHarm("life_lost", static harm => harm.LifeLost);
        AddNumberOfHarm("kept_off", static harm => harm.KeptOff);
        AddNumberOfHarm("critical", static harm => harm.Critical);
        setup.Facts.AddFunction(GameFunction.Of<WeaponNumberName>(
            $"{AbilityPlan.User}.weapon", FormulaType.Number, (scope, number) => abilities.GetWeaponNumber(scope, scope[AbilityPlan.User], number.Id.Value)));
        setup.Facts.AddFunction(GameFunction.Of<WeaponNumberName>(
            AnsweredHarm.WeaponName, FormulaType.Number, static (scope, number) => scope.AlsoLent is AnsweredHarm { WeaponNumbers: { } numbers } ? numbers.GetValueOrDefault(number.Id.Value) : 0,
            needs: AnsweredHarm.RoleName));
        setup.Facts.AddFunction(ActorFunction.Of<AbilityDefinition>(
            "circling", FormulaType.Number, static (world, who, ability) => PlannedShooting.CountOrbiting(world, who, ability),
            static ability => PlannedShooting.HasOrbits(ability) ? null : $"'{ability.Id}' is no ability whose shots have 'orbits', so nothing of it circles.", isSteady: false));
        RuleSchemaBuilder rules = setup.Rules;
        rules.AbilityHasAnyMark = (id, marks) => Find(id)?.HasAnyMark(marks) == true;
        abilities.Begun = rules.States.AddState("abilities:begun", 1, AbilityForms.Default.Int32);
        abilities.TellStarted = new(abilities.Begun);
        TellOperation<AbilityMissed> missed = new(static told => told.User);
        TellOperation<AbilityRefused> refused = new(static told => told.User);
        rules.AddOperation("abilities:tell-started", abilities.TellStarted);
        rules.AddOperation("abilities:tell-ended", abilities.TellEnded);
        rules.AddOperation("abilities:tell-missed", missed);
        rules.AddOperation("abilities:tell-refused", refused);
        rules.AddRule("abilities:known", 1, new KnownAbilitiesRule(abilities));
        rules.AddRule("abilities:change", 1, new ChangeAbilitiesRule());
        abilities.AddTo(rules, abilities.TellStarted, abilities.TellEnded, missed, refused);
        foreach (string rule in (string[])["abilities:known", "abilities:change", "abilities:replaces-next-use", "abilities:use", "abilities:action"])
        {
            rules.CountChanges(rule, rules.ChangeAspects.Abilities);
        }
        setup.Commands.Add(
            "use",
            [CommandParameter.Actor("who"), CommandParameter.Definition("ability", Find), CommandParameter.Somebody("target").AsPresent()],
            (rule, call, giver) =>
            {
                UseAbility order = Abilities.MakeOrder(call.GetDefinition<AbilityDefinition>("ability"), AimOf(call), isOnce: true) with { IsReaction = call.IsReaction };
                giver.FollowRule(rule, abilities.Orders.Place(call.World, call["who"], order));
            },
            limit: 30);
        setup.Commands.AddEffectTime(
            "use",
            static read => ((AbilityDefinition)read["ability"]).WindUp is { } windUp && Abilities.TryGetConstant(windUp, out float seconds) ? seconds : 0,
            call => abilities.GetSecondsToEffect(call.World, call["who"], call.GetDefinition<AbilityDefinition>("ability"), AimOf(call)));
        return abilities;

        static AbilityTarget AimOf(CommandCall call) =>
            call["target"] is var target && call.World.IsVolume(target) && !call.World.TryGetTarget(target, out _) ? new(EntityMaker.PlaceAt(call.World, target).Place) : new(target);

        void AddNumberOfItem(string name, Func<ItemInUse, double> read) => setup.Facts.AddName(
            new GameName($"{ItemInUse.RoleName}.{name}", FormulaType.Number, scope => scope.Lent is ItemInUse item ? (float)read(item) : 0) { Roles = [ItemInUse.RoleName] });

        void AddNumberOfHarm(string name, Func<AnsweredHarm, double> read) => setup.Facts.AddName(
            new GameName($"harm.{name}", FormulaType.Number, scope => scope.AlsoLent is AnsweredHarm harm ? (float)read(harm) : 0) { Roles = [AnsweredHarm.RoleName] });

        static IEnumerable<DefinitionId> FindMarksOfNoShot(Deflects deflects, IReadOnlyList<T> all) => deflects.Marks.Concat(deflects.ExceptMarks)
            .Where(mark => !all.Any(ability => ability.OnHit.Count > 0 && ability.HasAnyMark([mark])));

        IEnumerable<DefinitionId> FindUnknown(IEnumerable<DefinitionId> marks) => marks.Where(mark => !catalog.All.Any(ability => ability.HasAnyMark([mark])));

        AbilityDefinition? Find(DefinitionId id) => catalog.TryGet(id, out T? found) ? found : null;
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Growth;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Attributes;

/// <summary>The setup call for attributes.</summary>
public static class AttributeRules
{
    /// <summary>Adds attributes from the content and the rule <c>attributes:change</c>. Formulas read one by its id: <c>strength</c> of their owner and
    /// <c>target.strength</c> of a role, and <c>base(strength)</c> without what rules contribute. <c>experience(level)</c> and <c>progress(level)</c> say how far
    /// they are in one that grows. The command
    /// <c>gain_experience {who} {attribute} {amount}</c> gives experience in one that grows.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="folder">The folder of the attributes, which may be empty.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static GameAttributes AddAttributes(this GameSetup setup, string folder = "attributes")
    {
        ArgumentNullException.ThrowIfNull(setup);
        FactNames names = setup.Facts;
        HashSet<DefinitionId> unusable = [];
        AttributeCircles? circles = null;
        DefinitionCatalog<AttributeDefinition>? catalog = null;
        catalog = setup.Content.AddDefinitions<AttributeDefinition>(folder, optional: true, check: FindFaults);
        ListKind<OwnGrowth> own = setup.Rules.States.AddList(
            "growth:own", 1, GrowthForms.Default.OwnGrowth, isLasting: true,
            comesBackAs: entries => catalog.WithCurrentIds(entries, static own => own.Attribute, static (own, id) => own with { Attribute = id }));
        own.ChangesValues = true;
        GameAttributes attributes = new(names, Find, () => catalog!.All, () => setup.Entities, own);
        setup.Attributes = attributes;
        setup.Rules.AddOperation("growth:gain", attributes.Gain);
        setup.Rules.AddOperation("growth:buy", attributes.Buy);
        setup.Rules.AddLoadCheck(attributes.TakeLost);
        names.AddName(new GameName(Rank, FormulaType.Number, static scope =>
            scope.Rank ?? throw new InvalidOperationException($"'{Rank}' is there only for the costs and needs of a rank that is bought.")));
        names.AddFunction(ActorFunction.Of<AttributeDefinition>(
            AttributeCircles.Experience, FormulaType.Number, (world, who, attribute) => (float)attributes.GetProgress(world, who, attribute).Experience, DoesNotGrow));
        names.AddFunction(ActorFunction.Of<AttributeDefinition>(
            AttributeCircles.Progress, FormulaType.Number, (world, who, attribute) => (float)attributes.GetProgress(world, who, attribute).Part, DoesNotGrow));
        setup.Commands.Add(
            "gain_experience",
            [CommandParameter.Actor("who"), CommandParameter.Definition("attribute", id => Find(id) is { Grows: not null } found ? found : null, "an attribute that grows"), CommandParameter.Formula("amount", least: 0)],
            attributes.Gain,
            static call => new GainExperience(call["who"], call.GetDefinition<AttributeDefinition>("attribute"), call.GetNumber("amount")));
        setup.AddFirstStep(() =>
        {
            foreach (DefinitionId id in setup.Content.FindIds(folder))
            {
                if (!FormulaVariables.TryGetName(id, out string name) || names.IsTaken(name))
                {
                    unusable.Add(id);
                    continue;
                }
                Lazy<AttributeDefinition> attribute = new(() => attributes[id]);
                names.AddName(new ActorName(name, FormulaType.Number, (world, who) => (float)attributes.Get(world, who, attribute.Value))
                {
                    ReadBase = (world, who) => (float)attributes.GetBase(world, who, attribute.Value),
                });
            }
        });
        setup.Rules.AddRule("attributes:change", 1, new AttributeChangeRule(names));
        setup.Rules.AddRule("growth:on-level", 1, new OnLevelRule());
        setup.AddLastStep(() => setup.Content.FindAll<AttributeChange>()
            .Where(one => one.Value.Formulas.Any(ReadsOthers))
            .Select(static one => one.Problem(OnlyOwner)));
        setup.AddLastStep(() => attributes.NamedInCode.Where(id => Find(id) is null).Select(id => new ContentProblem
        {
            Path = folder,
            Code = ContentErrors.UnknownDefinition,
            Message = $"The game needs an attribute '{id}'.",
        }));
        setup.AddLastStep(() =>
        {
            int rank = names.IndexOf(Rank)!.Value;
            return Find<Formula>(static formula => formula.Variables).Concat(Find<Condition>(static condition => condition.Variables));

            IEnumerable<ContentProblem> Find<T>(Func<T, IEnumerable<int>> read)
                where T : class =>
                setup.Content.FindAll<T>()
                    .Where(one => read(one.Value).Contains(rank) && !CanReadRank(one.JsonPath))
                    .Select(static one =>
                        one.Problem($"'{Rank}' is there only for the costs and needs of a rank that is bought. An attribute gives its own ranks by its id."));
        });
        attributes.FindFaults = FindFaultsOf;
        attributes.FindUnsteady = condition => Circles().FindUnsteady(condition.Variables, condition.Calls);
        attributes.FindDeciding = () =>
        {
            EntityDefinition[] entities = [.. setup.Entities?.All ?? []];
            return Circles().FindAllRead(
                entities.SelectMany(static one => one.Needs).SelectMany(static need => need.If.Variables)
                    .Concat(names.Variables.Select((variable, index) => (variable.Name, index))
                        .Where(one => FormulaVariables.TryGetId(one.Name, out DefinitionId id) && Find(id) is { Gives.Count: > 0 }).Select(static one => one.index)),
                entities.SelectMany(static one => one.Attributes).SelectMany(static own => own.Value.Formulas.Select(formula => (new DefinitionId(own.Key), formula)))
                    .ToLookup(static one => one.Item1, static one => one.formula));
        };
        setup.Rules.RuleGivers = attributes;
        return attributes;

        AttributeDefinition? Find(DefinitionId id) => catalog!.TryGet(id, out AttributeDefinition? found) ? found : null;

        bool ReadsOthers(Formula formula) => !formula.IsConstant && names.RolesIn(formula).Any(static role => role != FactNames.Owner);

        AttributeCircles Circles() => circles ??= new(names, Find, setup.Content.FindAll<AttributeChange>().Select(static one => one.Value));

        IEnumerable<DefinitionFault> FindFaults(AttributeDefinition attribute)
        {
            if (unusable.Contains(attribute.Id))
            {
                yield return new("$.id", $"Formulas cannot read '{attribute.Id}': it is no name for them, or the game has something else that is called so.");
            }
            else if (attribute.Formulas.Any(ReadsOthers) || attribute.Buy?.Needs.Any(need => names.RolesIn(need.If).Any(static role => role != FactNames.Owner)) == true)
            {
                yield return new("$", OnlyOwner);
            }
            else if (attribute.Buy?.Costs.Keys.FirstOrDefault(name => !DefinitionId.TryCreate(name, out DefinitionId id) || Find(id) is null) is { } unknown)
            {
                yield return new($"$.buy.costs.{unknown}", $"There is no attribute '{unknown}' for these points.");
            }
            else if (Circles().FindFault(attribute, new Dictionary<string, LimitedFormula>()) is { } circle)
            {
                yield return new("$.is", circle);
            }
            else if (attribute.Gives.Count > 0 && Circles().FindUnsteady(attribute) is { } unsteady)
            {
                yield return new("$.gives", $"What depends on '{unsteady}' cannot give rules, since nothing tells when that changes.");
            }
        }

        IEnumerable<DefinitionFault> FindFaultsOf(IReadOnlyDictionary<string, LimitedFormula> own)
        {
            bool? mayHaveCircle = null;
            foreach ((string name, LimitedFormula formula) in own)
            {
                string? problem = !DefinitionId.TryCreate(name, out DefinitionId id) || Find(id) is not { } attribute ? $"There is no attribute '{name}'."
                    // A circle that is not in the attributes themselves goes through a formula here that reads something, and is found from there.
                    : formula.IsConstant ? null
                    : formula.Formulas.Any(ReadsOthers) ? OnlyOwner
                    : (mayHaveCircle ??= Circles().MayHaveCircle(own)) ? Circles().FindFault(attribute, own)
                    : null;
                if (problem is not null)
                {
                    yield return new($"$.attributes.{name}", problem);
                }
            }
        }
    }

    private static string? DoesNotGrow(AttributeDefinition attribute) =>
        attribute.Grows is null ? $"'{attribute.Id}' does not grow with experience, so nothing can ask how far somebody is in it." : null;

    private const string Rank = "rank";

    private static bool CanReadRank(string path) =>
        path.StartsWith("$.buy.costs.", StringComparison.Ordinal) || path.StartsWith("$.buy.needs[", StringComparison.Ordinal);

    private const string OnlyOwner = "An attribute is worked out from its owner alone, so its formulas have no names with a role such as 'target.strength'.";
}

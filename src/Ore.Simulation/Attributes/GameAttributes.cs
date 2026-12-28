// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Characters.Progression;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Growth;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Attributes;

/// <summary>The attributes of a game, from <see cref="AttributeRules.AddAttributes"/>.</summary>
/// <remarks>Nothing of them is saved. The base value comes from the definitions, so a number that is corrected there counts in old saves too.</remarks>
public sealed class GameAttributes : IRuleGivers
{
    private readonly FactNames _names;
    private readonly Func<DefinitionId, AttributeDefinition?> _find;
    private readonly Func<IEnumerable<AttributeDefinition>> _getAll;
    private readonly Func<EntityDefinitions?> _getEntities;
    private readonly CurrentAttribute _current;
    private readonly ListKind<OwnGrowth> _own;
    private HashSet<DefinitionId>? _deciding;

    internal GameAttributes(
        FactNames names, Func<DefinitionId, AttributeDefinition?> find, Func<IEnumerable<AttributeDefinition>> getAll, Func<EntityDefinitions?> getEntities,
        ListKind<OwnGrowth> own)
    {
        (_names, _find, _getAll, _getEntities, _own) = (names, find, getAll, getEntities, own);
        _current = new CurrentAttribute(this);
        Gain = new GainExperienceOperation(this, own);
        Buy = new BuyRanksOperation(this, own);
    }

    /// <summary>Gives somebody experience. It is refused for whoever does not learn.</summary>
    public Operation<GainExperience, ExperienceGain> Gain { get; }

    /// <summary>Buys ranks with points, all that are asked for or none.</summary>
    public Operation<BuyRanks, RanksBought> Buy { get; }

    /// <summary>Finds what is wrong with the attributes of a definition.</summary>
    internal Func<IReadOnlyDictionary<string, LimitedFormula>, IEnumerable<DefinitionFault>> FindFaults { get; set; } = static _ => [];

    /// <summary>The name of something that can change unnoticed, among what these variables lead to, or null.</summary>
    internal Func<Condition, string?> FindUnsteady { get; set; } = static _ => null;

    internal HashSet<DefinitionId> NamedInCode { get; } = [];

    /// <summary>All attributes, such as for a page that shows them.</summary>
    public IEnumerable<AttributeDefinition> All => _getAll();

    /// <summary>An attribute by its id.</summary>
    /// <exception cref="KeyNotFoundException">There is none.</exception>
    public AttributeDefinition this[DefinitionId id] => Find(id) ?? throw new KeyNotFoundException($"There is no attribute '{id}'.");

    /// <summary>An attribute by its id, or null if there is none.</summary>
    public AttributeDefinition? Find(DefinitionId id) => _find(id);

    /// <summary>The current value of an attribute, with what rules contribute.</summary>
    /// <inheritdoc cref="WorldView.Get{TQuestion}(Value{TQuestion}, in TQuestion)" path="/exception"/>
    public double Get(WorldView world, EntityId who, AttributeDefinition attribute)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(attribute);
        return world.Kept.Get(who, attribute.Id, (This: this, world, who, attribute), static asked =>
            asked.world.Get(asked.This._current, new(asked.who, asked.attribute)));
    }

    /// <summary>Lists what rules contribute to the current value of an attribute, as in "strength 17: 12 own, belt +3, blessing +2".</summary>
    /// <inheritdoc cref="WorldView.Explain"/>
    public Explanation Explain(WorldView world, EntityId who, AttributeDefinition attribute, List<Contribution> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(attribute);
        return world.Explain(_current, new(who, attribute), found);
    }

    /// <summary>The attributes that the start of an attribute reads for somebody, in the order of its formula, such as strength for "life 120",
    /// so that a screen can explain those in turn. A value that a definition gives reads none.</summary>
    public IReadOnlyList<AttributeRead> FindRead(WorldView world, EntityId who, AttributeDefinition attribute)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(attribute);
        if (world.TryGetGiven(who, attribute.Id, out _))
        {
            return [];
        }
        Formula formula = OwnOf(attribute, world, who)?.Is ?? attribute.Is;
        List<AttributeRead> found = [];
        foreach (int variable in formula.Variables)
        {
            if (FormulaVariables.TryGetId(_names.Variables[variable].Name, out DefinitionId id) && _find(id) is { } read)
            {
                bool readsCurrent = formula.Current.Contains(variable);
                if (readsCurrent)
                {
                    found.Add(new(read, IsBase: false));
                }
                if (!readsCurrent || formula.ReadsBase(variable))
                {
                    found.Add(new(read, IsBase: true));
                }
            }
        }
        return found;
    }

    /// <summary>The base value of an attribute, which is one's own.</summary>
    public double GetBase(WorldView world, EntityId who, AttributeDefinition attribute)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(attribute);
        return Limit(attribute, world, who, isBase: true, Evaluate(attribute, world, who, isBase: true));
    }

    /// <summary>Whether somebody gains experience, which their definition says.</summary>
    public bool Learns(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return _getEntities()?.TryGet(world, who, out EntityDefinition? definition) == true && definition.Learns;
    }

    /// <summary>How far somebody is in an attribute that grows with experience.</summary>
    /// <exception cref="ArgumentException">It does not.</exception>
    public LevelProgress GetProgress(WorldView world, EntityId who, AttributeDefinition attribute)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(attribute);
        AttributeGrowth growth = attribute.Grows ?? throw new ArgumentException($"'{attribute.Id}' does not grow with experience.", nameof(attribute));
        (double start, double gained) = GetExperience(world, who, attribute);
        int level = growth.GetLevel(start, gained);
        return new(
            level, growth.GetWhole(start, gained), growth.Curve.GetExperience(level), level == growth.Curve.MaxLevel ? null : growth.Curve.GetExperience(level + 1));
    }

    /// <summary>The rules of skills that whoever is made from a definition can have.</summary>
    internal IReadOnlyList<(DefinitionId Giver, RuleParameters Rule)> GetGiven(EntityDefinition definition)
    {
        if (!definition.Learns && definition.Attributes.Count == 0)
        {
            return [];
        }
        List<(DefinitionId, RuleParameters)>? given = null;
        foreach (AttributeDefinition skill in All)
        {
            if (skill.Gives.Count > 0 && (definition.Learns || definition.Attributes.ContainsKey(skill.Id.Value)))
            {
                foreach (RuleParameters rule in skill.Gives)
                {
                    (given ??= []).Add((skill.Id, rule));
                }
            }
        }
        return given ?? (IReadOnlyList<(DefinitionId, RuleParameters)>)[];
    }

    /// <summary>Finds the attributes that decide whether an item or a skill counts.</summary>
    internal Func<HashSet<DefinitionId>> FindDeciding { get; set; } = static () => [];

    // A rule of the game that contributes to attributes may contribute to any.
    bool IRuleGivers.CanDecide(RuleParameters rule) => rule is not AttributeChange change || (_deciding ??= FindDeciding()).Contains(change.Of.Id);

    bool IRuleGivers.IsKnown(DefinitionId name) => Find(name) is not null;

    bool IRuleGivers.IsGiven(WorldView world, EntityId who, DefinitionId giver) => Find(giver) is { } skill && Get(world, who, skill) > 0;

    /// <summary>How many ranks of an attribute somebody has bought.</summary>
    public int GetBought(WorldView world, EntityId who, AttributeDefinition attribute)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(attribute);
        return GetBought(world, who, attribute, GetOwn(world, who, attribute));
    }

    /// <summary>A plan of what somebody buys, for a screen that adds and takes back before <see cref="Buy"/>. It says what stands in the way of a rank and
    /// which points are left.</summary>
    public RankPlan GetPlan(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new(
            All.Where(static attribute => attribute.Buy is not null)
                .Select(attribute => KeyValuePair.Create(attribute.Id, GetBought(world, who, attribute)))
                .Where(static one => one.Value > 0)
                .ToImmutableDictionary(),
            new CharacterRanks(this, _names, world, who));
    }

    /// <summary>For <see cref="WorldView.AsIf{T}(AsIf, Func{WorldView, T})"/>: somebody has bought these ranks and no others, such as <see cref="RankPlan.Bought"/>.</summary>
    public AsIf AsIfBought(WorldView world, EntityId who, IReadOnlyDictionary<DefinitionId, int> bought)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(bought);
        return new AsIf
        {
            Ranks =
            [
                .. All.Where(static attribute => attribute.Buy is not null)
                    .Select(attribute => new GivenRanks(who, attribute.Id, bought.GetValueOrDefault(attribute.Id)))
                    .Where(given => given.Bought != GetBought(world, who, attribute: this[given.Name])),
            ],
        };
    }

    /// <summary>Answers a question of the engine with the current value of an attribute, such as <see cref="Actors.FullLife"/> or
    /// <see cref="Movement.MoveSpeed"/>. Rules that contribute to the question itself count on top. It is a problem of the content if the attribute is
    /// missing.</summary>
    /// <param name="attribute">The id of the attribute.</param>
    /// <param name="who">Whose it is. The rules of them are asked, and those of everybody who takes part in an <see cref="INamesParticipants"/>.</param>
    /// <param name="workOut">Works out the answer from the question and the attribute, such as a speed from the given one and a factor. Without it, the
    /// attribute is the answer.</param>
    public Value<TQuestion> AsValue<TQuestion>(string attribute, Func<TQuestion, EntityId> who, Func<TQuestion, double, double>? workOut = null)
        where TQuestion : struct
    {
        ArgumentNullException.ThrowIfNull(who);
        DefinitionId id = new(attribute);
        NamedInCode.Add(id);
        return new ValueOfAttribute<TQuestion>(this, id, who, workOut);
    }

    internal double Evaluate(AttributeDefinition attribute, WorldView world, EntityId who, bool isBase)
    {
        if (world.TryGetGiven(who, attribute.Id, out double given))
        {
            return given;
        }
        double start = GetStart(attribute, world, who, isBase);
        if (attribute.Grows is null && attribute.Buy is null)
        {
            return start;
        }
        OwnGrowth own = GetOwn(world, who, attribute);
        return (attribute.Grows?.GetLevel(start, own.Experience) ?? start) + GetBought(world, who, attribute, own);
    }

    /// <summary>The level from which somebody began, and the experience that they have gained since.</summary>
    internal (double Start, double Gained) GetExperience(WorldView world, EntityId who, AttributeDefinition attribute) =>
        (GetStart(attribute, world, who, isBase: true), GetOwn(world, who, attribute).Experience);

    /// <summary>Takes out of a save what was gained in an attribute that is gone or no longer grows, and what was bought of one that nobody can buy any more.
    /// The points are free again then, since what is left of them is worked out.</summary>
    internal IEnumerable<ContentProblem> TakeLost(LoadedState loaded)
    {
        HashSet<string> problems = [];
        List<EntityId> all = [];
        List<OwnGrowth> entries = [];
        loaded.FindWith(_own, all);
        foreach (EntityId who in all)
        {
            loaded.GetList(who, _own, entries);
            OwnGrowth[] kept = [.. entries.Select(Keep).Where(static own => own.Experience > 0 || own.Bought > 0)];
            if (!kept.SequenceEqual(entries))
            {
                loaded.SetList<OwnGrowth>(who, _own, kept);
            }
        }
        return problems.Select(static what => new ContentProblem { Path = "save", Code = ContentErrors.UnknownDefinition, Message = what });

        OwnGrowth Keep(OwnGrowth own)
        {
            AttributeDefinition? attribute = Find(own.Attribute);
            if (own.Experience > 0 && attribute?.Grows is null)
            {
                problems.Add($"'{own.Attribute}' no longer grows with experience, so what was gained in it is dropped.");
                own = own with { Experience = 0 };
            }
            if (own.Bought > 0 && attribute?.Buy is null)
            {
                problems.Add($"'{own.Attribute}' can no longer be bought, so its ranks are dropped and their points are free.");
                own = own with { Bought = 0 };
            }
            return own;
        }
    }

    internal double GetRate(WorldView world, EntityId who, AttributeDefinition attribute) =>
        attribute.Grows?.Rate is { } rate ? EvaluateOf(rate, attribute, world, who, isBase: false) : 1;

    private double GetStart(AttributeDefinition attribute, WorldView world, EntityId who, bool isBase) =>
        EvaluateOf(OwnOf(attribute, world, who)?.Is ?? attribute.Is, attribute, world, who, isBase);

    private OwnGrowth GetOwn(WorldView world, EntityId who, AttributeDefinition attribute)
    {
        foreach (ListEntry<OwnGrowth> entry in world.ListOf(who, _own))
        {
            if (entry.Value.Attribute == attribute.Id)
            {
                return entry.Value;
            }
        }
        return default;
    }

    private static int GetBought(WorldView world, EntityId who, AttributeDefinition attribute, OwnGrowth own) =>
        attribute.Buy is null ? 0 : world.FindGivenRanks(who, attribute.Id) ?? own.Bought;

    internal double Limit(AttributeDefinition attribute, WorldView world, EntityId who, bool isBase, double value)
    {
        LimitedFormula? own = OwnOf(attribute, world, who);
        (Formula? least, Formula? most) = (own?.Least ?? attribute.Least, own?.Most ?? attribute.Most);
        if (least is null && most is null)
        {
            return value;
        }
        FactScope scope = ScopeOf(world, who, isBase);
        try
        {
            value = least is null ? value : Math.Max(value, Evaluate(least, attribute, scope));
            return most is null ? value : Math.Min(value, Evaluate(most, attribute, scope));
        }
        finally
        {
            scope.Return();
        }
    }

    private LimitedFormula? OwnOf(AttributeDefinition attribute, WorldView world, EntityId who) =>
        _getEntities()?.TryGet(world, who, out EntityDefinition? definition) == true ? definition.Attributes.GetValueOrDefault(attribute.Id.Value) : null;

    private FactScope ScopeOf(WorldView world, EntityId who, bool isBase)
    {
        FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, who);
        scope.ReadsBase = isBase;
        return scope;
    }

    private double EvaluateOf(Formula formula, AttributeDefinition attribute, WorldView world, EntityId who, bool isBase)
    {
        FactScope scope = ScopeOf(world, who, isBase);
        try
        {
            return Evaluate(formula, attribute, scope);
        }
        finally
        {
            scope.Return();
        }
    }

    private static double Evaluate(Formula formula, AttributeDefinition attribute, FactScope scope)
    {
        float value = formula.Evaluate(scope);
        return float.IsFinite(value) ? value
            : throw new QuestionException($"The attribute '{attribute.Id}' of {scope[FactNames.Owner]} comes out as {value}, from '{formula}'.");
    }
}

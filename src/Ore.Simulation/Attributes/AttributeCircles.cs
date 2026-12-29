// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Text;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;

namespace Ore.Simulation.Attributes;

/// <summary>Finds attributes that are worked out from themselves.</summary>
/// <param name="names">The names that the formulas were read with.</param>
/// <param name="find">Finds an attribute.</param>
/// <param name="changes">All rules of the content that change one. They count as if somebody had them all, so that no two of them can meet in play and
/// ask for each other without end.</param>
internal sealed class AttributeCircles(FactNames names, Func<DefinitionId, AttributeDefinition?> find, IEnumerable<AttributeChange> changes)
{
    public const string Experience = "experience";
    public const string Progress = "progress";

    // Several threads check entities at once.
    private readonly ConcurrentDictionary<Step, Step[]> _known = [];
    private readonly ConcurrentDictionary<string, bool> _mayHaveCircle = new(StringComparer.Ordinal);
    private readonly ILookup<DefinitionId, Formula> _changes =
        changes.SelectMany(static change => change.Formulas.Select(formula => (change.Of.Id, formula))).ToLookup(static one => one.Id, static one => one.formula);

    /// <summary>What to say of a circle through an attribute, or null.</summary>
    /// <param name="from">The attribute.</param>
    /// <param name="own">The formulas of an entity that stand for those of the attributes.</param>
    public string? FindFault(AttributeDefinition from, IReadOnlyDictionary<string, LimitedFormula> own) =>
        !ReadsAny(from, own) ? null
        : (Find(from, Reading.Base, own) ?? Find(from, Reading.Start, own)) is { } first ? $"The attributes are worked out from each other: {first}."
        : Find(from, Reading.Current, own) is { } second
            ? $"The attributes are worked out from each other, together with the rules that change them: {second}. Reading 'base(...)' in one of these places breaks it."
        : null;

    /// <summary>Whether something that the formulas of an entity lead to may be worked out from itself. This is one search for all of them, where
    /// <see cref="FindFault"/> needs several for each and says which it is.</summary>
    /// <param name="own">The formulas of the entity. A plain number counts as if it were not there, so a circle that it breaks is found too.</param>
    public bool MayHaveCircle(IReadOnlyDictionary<string, LimitedFormula> own)
    {
        Dictionary<string, LimitedFormula> read = own.Where(static one => !one.Value.IsConstant && DefinitionId.TryCreate(one.Key, out _)).ToDictionary(StringComparer.OrdinalIgnoreCase);
        // Most entities differ only in their numbers.
        string reads = Describe(read);
        if (!_mayHaveCircle.TryGetValue(reads, out bool may))
        {
            Dictionary<Step, bool> isDone = [];
            _mayHaveCircle[reads] = may = read.Keys.Select(static name => new DefinitionId(name)).Any(id =>
                LeadsBack(new(id, Reading.Base), read, isDone) || LeadsBack(new(id, Reading.Start), read, isDone) || LeadsBack(new(id, Reading.Current), read, isDone));
        }
        return may;
    }

    // All that StepsFrom looks at.
    private static string Describe(Dictionary<string, LimitedFormula> read)
    {
        StringBuilder text = new();
        foreach ((string name, LimitedFormula limited) in read)
        {
            text.Append(name);
            Add(limited.Is);
            Add(limited.Least);
            Add(limited.Most);
            text.Append(';');
        }
        return text.ToString();

        void Add(Formula? formula)
        {
            text.Append(formula is null ? ":-" : ":");
            foreach (int variable in formula?.Variables ?? [])
            {
                text.Append(variable).Append(formula!.Current.Contains(variable) ? "c" : "").Append(formula.ReadsBase(variable) ? "b " : " ");
            }
            foreach ((int function, DefinitionId argument) in formula?.Calls ?? [])
            {
                text.Append(function).Append('(').Append(argument.Value).Append(')');
            }
        }
    }

    // What is not done yet lies on the way to where it is asked again.
    private bool LeadsBack(Step at, Dictionary<string, LimitedFormula> own, Dictionary<Step, bool> isDone)
    {
        if (isDone.TryGetValue(at, out bool isAtDone))
        {
            return !isAtDone;
        }
        isDone.Add(at, false);
        foreach (Step next in own.ContainsKey(at.Id.Value) ? StepsFrom(at, own) : KnownStepsFrom(at))
        {
            if (LeadsBack(next, own, isDone))
            {
                return true;
            }
        }
        isDone[at] = true;
        return false;
    }

    // Most are plain numbers, and a circle goes on from none of them.
    private bool ReadsAny(AttributeDefinition attribute, IReadOnlyDictionary<string, LimitedFormula> own)
    {
        LimitedFormula? other = own.GetValueOrDefault(attribute.Id.Value);
        return Reads(other?.Is ?? attribute.Is) || Reads(other?.Least ?? attribute.Least) || Reads(other?.Most ?? attribute.Most) || _changes[attribute.Id].Any(Reads);

        static bool Reads(Formula? formula) => formula is { IsConstant: false };
    }

    private string? Find(AttributeDefinition from, Reading reading, IReadOnlyDictionary<string, LimitedFormula> own)
    {
        HashSet<Step> seen = [];
        Step start = new(from.Id, reading);
        return Search(start) is { } way ? string.Join(", ", way.Append(start)) : null;

        IEnumerable<Step>? Search(Step at)
        {
            foreach (Step next in own.ContainsKey(at.Id.Value) ? StepsFrom(at, own) : KnownStepsFrom(at))
            {
                if (next == start)
                {
                    return [at];
                }
                if (seen.Add(next) && Search(next) is { } way)
                {
                    return [at, .. way];
                }
            }
            return null;
        }
    }

    /// <summary>What something reads, also through attributes, that can change without <see cref="Rules.KeptValues"/> being told, or null.</summary>
    /// <param name="variables">The variables that it reads.</param>
    /// <param name="calls">The functions that it asks.</param>
    public string? FindUnsteady(IEnumerable<int> variables, IEnumerable<(int Function, DefinitionId Argument)> calls)
    {
        HashSet<DefinitionId> seen = [];
        HashSet<DefinitionId> asked = [];
        return Search(variables, calls);

        string? SearchAll(IEnumerable<Formula> formulas) =>
            formulas.Select(formula => Search(formula.Variables, formula.Calls)).FirstOrDefault(static name => name is not null);

        string? Search(IEnumerable<int> read, IEnumerable<(int Function, DefinitionId Argument)> calls)
        {
            foreach (int variable in read)
            {
                string name = names.Variables[variable].Name;
                if (!names.IsSteady(variable))
                {
                    return name;
                }
                if (FormulaVariables.TryGetId(name, out DefinitionId id) && find(id) is { } attribute && seen.Add(id)
                    && SearchAll(FormulasOf(attribute)) is { } other)
                {
                    return other;
                }
            }
            if (calls.Where(call => !names.IsSteadyFunction(call.Function)).Select(call => names.Functions[call.Function].Name).FirstOrDefault() is { } function)
            {
                return function;
            }
            return calls.Where(call => ReadsStart(call.Function) && asked.Add(call.Argument)).Select(call => find(call.Argument)).OfType<AttributeDefinition>()
                .Select(attribute => SearchAll([attribute.Is])).FirstOrDefault(static name => name is not null);
        }
    }

    /// <summary>The attributes that any of these variables reads, also through others.</summary>
    /// <param name="variables">The variables.</param>
    /// <param name="own">The formulas of entities that stand for those of the attributes.</param>
    public HashSet<DefinitionId> FindAllRead(IEnumerable<int> variables, ILookup<DefinitionId, Formula> own)
    {
        HashSet<DefinitionId> seen = [];
        Stack<int> left = new(variables);
        while (left.TryPop(out int variable))
        {
            if (FormulaVariables.TryGetId(names.Variables[variable].Name, out DefinitionId id) && find(id) is { } attribute && seen.Add(id))
            {
                foreach (Formula formula in attribute.Formulas.Concat(_changes[id]).Concat(own[id]))
                {
                    foreach (int next in formula.Variables)
                    {
                        left.Push(next);
                    }
                }
            }
        }
        return seen;
    }

    /// <summary>What an attribute reads that can change without <see cref="Rules.KeptValues"/> being told, or null.</summary>
    public string? FindUnsteady(AttributeDefinition attribute) =>
        FindUnsteady(FormulasOf(attribute).SelectMany(static one => one.Variables), FormulasOf(attribute).SelectMany(static one => one.Calls));

    private IEnumerable<Formula> FormulasOf(AttributeDefinition attribute) =>
        new[] { attribute.Is, attribute.Least, attribute.Most }.OfType<Formula>().Concat(_changes[attribute.Id]);

    // How far somebody is depends on where they began, which is the base value of 'is' alone.
    private bool ReadsStart(int function) => names.Functions[function].Name is Experience or Progress;

    // Most entities have formulas of their own for a few attributes, so the others are gone through again for each of them.
    private Step[] KnownStepsFrom(Step at)
    {
        if (!_known.TryGetValue(at, out Step[]? steps))
        {
            _known[at] = steps = [.. StepsFrom(at, new Dictionary<string, LimitedFormula>())];
        }
        return steps;
    }

    private IEnumerable<Step> StepsFrom(Step at, IReadOnlyDictionary<string, LimitedFormula> own)
    {
        if (find(at.Id) is not { } attribute)
        {
            yield break;
        }
        LimitedFormula? other = own.GetValueOrDefault(at.Id.Value);
        IEnumerable<Formula?> formulas = at.Reading == Reading.Start ? [other?.Is ?? attribute.Is]
            : [other?.Is ?? attribute.Is, other?.Least ?? attribute.Least, other?.Most ?? attribute.Most, .. at.Reading == Reading.Base ? [] : _changes[at.Id]];
        foreach (Formula formula in formulas.OfType<Formula>())
        {
            foreach (int variable in formula.Variables)
            {
                string name = names.Variables[variable].Name;
                if (names.RoleOf(name) != FactNames.Owner || !FormulaVariables.TryGetId(name, out DefinitionId id))
                {
                    continue;
                }
                bool readsCurrent = at.Reading == Reading.Current && formula.Current.Contains(variable);
                yield return new(id, readsCurrent ? Reading.Current : Reading.Base);
                if (readsCurrent && formula.ReadsBase(variable))
                {
                    yield return new(id, Reading.Base);
                }
            }
            foreach ((int function, DefinitionId argument) in formula.Calls)
            {
                if (ReadsStart(function))
                {
                    yield return new(argument, Reading.Start);
                }
            }
        }
    }

    private enum Reading
    {
        Current,
        Base,

        /// <summary>Where it began and what was gained since, without its limits.</summary>
        Start,
    }

    private readonly record struct Step(DefinitionId Id, Reading Reading)
    {
        public override string ToString() => Reading switch
        {
            Reading.Base => $"base({Id})",
            Reading.Start => $"{Experience}({Id})",
            _ => Id.Value,
        };
    }
}

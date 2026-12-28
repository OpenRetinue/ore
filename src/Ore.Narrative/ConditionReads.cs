// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content.Formulas;
using Ore.Narrative.Quests;
using Ore.Simulation.Facts;

namespace Ore.Narrative;

/// <summary>What the conditions of some content read, which says when to look at it again.</summary>
internal class ConditionReads
{
    protected ConditionReads(IEnumerable<Condition?> conditions, IEnumerable<Formula?> formulas, IEnumerable<FactChange> changes, FactNames names)
    {
        List<int> variables = [];
        List<int> functions = [];
        HashSet<string> roles = new(StringComparer.Ordinal);
        foreach (Condition condition in conditions.OfType<Condition>())
        {
            variables.AddRange(condition.Variables);
            functions.AddRange(condition.Functions);
            roles.UnionWith(names.RolesIn(condition));
        }
        foreach (Formula formula in formulas.OfType<Formula>())
        {
            variables.AddRange(formula.Variables);
            functions.AddRange(formula.Functions);
            roles.UnionWith(names.RolesIn(formula));
        }
        FactName?[] facts = [.. variables.Select(variable => names.Find(names.Variables[variable].Name))];
        Facts = facts.OfType<FactName>().Select(name => name.Fact.Id.Value).ToHashSet(StringComparer.Ordinal);
        roles.UnionWith(changes.Select(static change => change.Fact.Role).OfType<string>());
        Roles = roles;
        AsksForQuests = functions.Any(IsAboutQuests);
        AsksForWhatIsNotTold = facts.Contains(null) || !functions.All(IsAboutQuests);

        bool IsAboutQuests(int function) => QuestLog.FunctionNames.Contains(names.Functions[function].Name);
    }

    public IReadOnlySet<string> Facts { get; }

    public IReadOnlySet<string> Roles { get; }

    public bool AsksForQuests { get; }

    public bool AsksForWhatIsNotTold { get; }
}

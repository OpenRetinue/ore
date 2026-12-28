// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Combat;

/// <summary>The setup call for kinds of harm.</summary>
public static class HarmKindRules
{
    /// <summary>Adds the kinds of harm of the content, for <see cref="Rules.RuleSchemaBuilder.AddLife"/>. If there are any, content can name no others, so
    /// that a slip is found.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="codeKinds">Kinds that only code knows, which content can name all the same.</param>
    /// <param name="folder">The folder of the kinds, which may be empty.</param>
    public static HarmKinds AddHarmKinds(this GameSetup setup, IReadOnlyCollection<DefinitionId>? codeKinds = null, string folder = "harm")
    {
        ArgumentNullException.ThrowIfNull(setup);
        FactNames names = setup.Facts;
        HarmKinds? kinds = null;
        DefinitionCatalog<HarmKind> catalog = setup.Content.AddDefinitions<HarmKind>(folder, optional: true, check: FindFaults);
        kinds = new(names, id => catalog.TryGet(id, out HarmKind? found) ? found : null) { Knows = Knows };
        setup.AddLastStep(() => setup.Content.FindAll<INamesHarmKind>()
            .SelectMany(static one => one.Value.Named, static (one, named) => (At: one, named.Member, named.Kind))
            .Where(one => one.Kind != default && !Knows(one.Kind))
            .Select(static one => one.At.Problem($"There is no kind of harm '{one.Kind}'.", one.Member, ContentErrors.UnknownDefinition)));
        return kinds;

        bool Knows(DefinitionId kind) => catalog.All.Count == 0 || catalog.TryGet(kind, out _) || codeKinds?.Contains(kind) == true;

        IEnumerable<DefinitionFault> FindFaults(HarmKind kind)
        {
            HashSet<DefinitionId> seen = [kind.Id];
            for (HarmKind? family = kinds!.FamilyOf(kind); family is not null; family = kinds.FamilyOf(family))
            {
                if (family.Id == kind.Id)
                {
                    yield return new("$.of", $"'{kind.Id}' belongs to itself, through {string.Join(", ", seen)}.");
                }
                if (!seen.Add(family.Id))
                {
                    break;
                }
            }
            foreach ((string member, _) in kind.Formulas.Where(one => names.RolesIn(one.Formula).Any(static role => role != FactNames.Owner)))
            {
                yield return new($"$.{member}", "A share reads only whom it is about, so it has no names with a role such as 'target.strength'.");
            }
        }
    }
}

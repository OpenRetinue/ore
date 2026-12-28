// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Groups of marks, such as in <see cref="ItemModifier{TGift}.Fits"/>.</summary>
public static class MarkGroups
{
    /// <summary>Whether there is a mark of every group among <paramref name="marks"/>.</summary>
    public static bool Fit(IReadOnlyList<IReadOnlyList<DefinitionId>> groups, IReadOnlySet<DefinitionId> marks)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(marks);
        foreach (IReadOnlyList<DefinitionId> group in groups)
        {
            if (!HasAny(group, marks))
            {
                return false;
            }
        }
        return true;
    }

    private static bool HasAny(IReadOnlyList<DefinitionId> group, IReadOnlySet<DefinitionId> marks)
    {
        for (int index = 0; index < group.Count; index++)
        {
            if (marks.Contains(group[index]))
            {
                return true;
            }
        }
        return false;
    }
}
